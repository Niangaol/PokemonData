using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;

namespace PokemonDex.Core.Sync;

/// <summary>
/// GitHub 数据同步：
/// CheckForUpdates 比对远端 commit SHA 与本地 source_sha；
/// DownloadAndApply 流式下载 tar.gz → 解包 → 校验（national.json 存在、精灵数 &gt; 500）
/// → 原子替换（旧 data → data.bak，data.new → data）→ 重导 → 记录 source_sha/last_updated_at。
/// 失败自动回滚，旧数据不受影响；429/网络错误返回 Error 不抛。
/// </summary>
public class UpdateService : IUpdateService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private const string CommitsUrl = "https://api.github.com/repos/42arch/pokemon-dataset-zh/commits?path=data&per_page=1";
    private const string TarballUrl = "https://codeload.github.com/42arch/pokemon-dataset-zh/tar.gz/refs/heads/main";

    private readonly string _dataRoot;
    private readonly string _connectionString;
    private readonly HttpClient _http;
    private readonly DataImporter _importer;
    private readonly SqliteUserStore _settings;

    public UpdateService(string? dataRoot = null, string? connectionString = null, HttpClient? http = null)
    {
        _dataRoot = dataRoot ?? PokedexPaths.GetDataRoot();
        _connectionString = connectionString ?? PokedexPaths.GetConnectionString();
        _http = http ?? new HttpClient();
        _importer = new DataImporter(_dataRoot, _connectionString);
        _settings = new SqliteUserStore(_connectionString);
    }

    public string DataRoot => _dataRoot;

    // ------------------------------------------------------------------
    // 更新检查
    // ------------------------------------------------------------------

    public async Task<UpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            var remote = await FetchRemoteCommitAsync(ct);
            if (remote.Error != null)
                return new UpdateInfo { HasUpdate = false, Error = remote.Error };

            var localSha = _settings.GetSetting("source_sha");
            return new UpdateInfo
            {
                HasUpdate = !string.IsNullOrEmpty(remote.Sha) && remote.Sha != localSha,
                RemoteSha = remote.Sha,
                RemoteDate = remote.Date
            };
        }
        catch (Exception ex)
        {
            return new UpdateInfo { HasUpdate = false, Error = ex.Message };
        }
    }

    // ------------------------------------------------------------------
    // 下载并应用
    // ------------------------------------------------------------------

    public async Task<UpdateResult> DownloadAndApplyAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!_importer.IsDataAvailable())
            return new UpdateResult { Error = "本地数据目录不存在，无法执行更新。" };

        var tempDir = Path.Combine(Path.GetTempPath(), "pokemondex_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            // 1. 流式下载（429/网络错误 → 返回 Error，不抛）
            var tarGzPath = Path.Combine(tempDir, "src.tar.gz");
            var downloadError = await TryDownloadAsync(tarGzPath, progress, ct);
            if (downloadError != null)
                return new UpdateResult { Error = downloadError };

            // 2. 解包
            var extractDir = Path.Combine(tempDir, "extract");
            Directory.CreateDirectory(extractDir);
            await using (var gz = new GZipStream(File.OpenRead(tarGzPath), CompressionMode.Decompress))
            {
                System.Formats.Tar.TarFile.ExtractToDirectory(gz, extractDir, overwriteFiles: true);
            }

            // 3. 定位 data 目录并校验（校验失败：旧数据未动，直接返回 Error）
            var dataNew = LocateDataDir(extractDir);
            if (dataNew == null)
                return new UpdateResult { Error = "压缩包内未找到有效 data 目录。" };

            var validationError = ValidateDataDir(dataNew);
            if (validationError != null)
                return new UpdateResult { Error = validationError };

            // 4. 原子替换 + 重导 + 记录版本（失败回滚）
            var dataBak = _dataRoot + ".bak";
            if (Directory.Exists(dataBak))
                Directory.Delete(dataBak, true);
            Directory.Move(_dataRoot, dataBak);

            try
            {
                Directory.Move(dataNew, _dataRoot);
                await new DataImporter(_dataRoot, _connectionString).ImportAsync(progress, ct);

                // source_sha 优先记录远端 commit SHA（下次检查可正确比对）；
                // 拉取失败时回退到新数据的本地哈希。
                var remoteSha = await TryFetchRemoteShaAsync(ct);
                _settings.SetSetting("source_sha",
                    remoteSha ?? new DataImporter(_dataRoot, _connectionString).ComputeSourceSha());
                _settings.SetSetting("last_updated_at",
                    DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture));

                if (Directory.Exists(dataBak))
                    Directory.Delete(dataBak, true);
                return new UpdateResult { Success = true };
            }
            catch (Exception ex)
            {
                // 回滚：新数据删除，旧数据还原
                try
                {
                    if (Directory.Exists(_dataRoot))
                        Directory.Delete(_dataRoot, true);
                    if (Directory.Exists(dataBak))
                        Directory.Move(dataBak, _dataRoot);
                }
                catch
                {
                    // 尽力回滚，仍向上返回错误
                }

                return new UpdateResult { Error = ex.Message };
            }
        }
        catch (Exception ex)
        {
            // 解包等本地操作失败：旧数据未动
            return new UpdateResult { Error = ex.Message };
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
            }
            catch
            {
                // 忽略清理失败
            }
        }
    }

    // ------------------------------------------------------------------
    // 私有辅助
    // ------------------------------------------------------------------

    private async Task<(string? Sha, DateTime? Date, string? Error)> FetchRemoteCommitAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, CommitsUrl);
        req.Headers.TryAddWithoutValidation("User-Agent", "PokemonDex");
        req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");

        using var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.TooManyRequests)
            return (null, null, "GitHub API 限流（429），请稍后再试。");
        if (!resp.IsSuccessStatusCode)
            return (null, null, $"GitHub API 返回 {(int)resp.StatusCode}");

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            return (null, null, "远端无提交记录");

        var first = doc.RootElement[0];
        var sha = first.TryGetProperty("sha", out var shaProp) ? shaProp.GetString() : null;

        DateTime? date = null;
        if (first.TryGetProperty("commit", out var commit) &&
            commit.TryGetProperty("committer", out var committer) &&
            committer.TryGetProperty("date", out var dateProp) &&
            dateProp.TryGetDateTime(out var dt))
        {
            date = dt;
        }

        return (sha, date, null);
    }

    private async Task<string?> TryFetchRemoteShaAsync(CancellationToken ct)
    {
        try
        {
            var remote = await FetchRemoteCommitAsync(ct);
            return remote.Error == null ? remote.Sha : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>下载 tar.gz 到本地文件。成功返回 null；失败返回错误文案（不抛）。</summary>
    private async Task<string?> TryDownloadAsync(string targetPath, IProgress<double>? progress, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, TarballUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "PokemonDex");

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
                return "GitHub 下载限流（429），请稍后再试。";
            if (!resp.IsSuccessStatusCode)
                return $"下载失败：HTTP {(int)resp.StatusCode}";

            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var fs = File.Create(targetPath);
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[81920];
            long read = 0;
            int n;
            while ((n = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, n), ct);
                read += n;
                if (total > 0)
                    progress?.Report(Math.Min(1.0, (double)read / total));
            }

            return null;
        }
        catch (HttpRequestException ex)
        {
            return $"网络错误：{ex.Message}";
        }
        catch (TaskCanceledException)
        {
            return "下载超时或已取消。";
        }
    }

    /// <summary>在解包目录中定位含 data 的目录（顶层仓库目录/&lt;repo&gt;-main/data）。</summary>
    private static string? LocateDataDir(string extractDir)
    {
        var direct = Path.Combine(extractDir, "data");
        if (IsValidDataDir(direct))
            return direct;

        foreach (var top in Directory.GetDirectories(extractDir))
        {
            var candidate = Path.Combine(top, "data");
            if (IsValidDataDir(candidate))
                return candidate;
        }

        return null;
    }

    private static bool IsValidDataDir(string dir)
        => Directory.Exists(Path.Combine(dir, "pokemon"))
           && File.Exists(Path.Combine(dir, "pokedex", "national.json"));

    /// <summary>校验：national.json 存在、精灵数 &gt; 500。返回错误文案或 null（通过）。</summary>
    private static string? ValidateDataDir(string dir)
    {
        if (!File.Exists(Path.Combine(dir, "pokedex", "national.json")))
            return "更新数据缺少 pokedex/national.json";

        var count = Directory.Exists(Path.Combine(dir, "pokemon"))
            ? Directory.GetFiles(Path.Combine(dir, "pokemon"), "*.json").Length
            : 0;
        if (count <= 500)
            return $"更新数据精灵数异常：{count}（需 > 500）";

        return null;
    }
}
