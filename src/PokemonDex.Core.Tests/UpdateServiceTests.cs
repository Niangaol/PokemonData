using System.Net;
using PokemonDex.Core.Data;
using PokemonDex.Core.Store;
using PokemonDex.Core.Sync;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class UpdateServiceTests : IDisposable
{
    private readonly TestEnvironment _env;

    public UpdateServiceTests()
    {
        _env = new TestEnvironment();
    }

    public void Dispose() => _env.Dispose();

    private SqliteUserStore Settings => new(_env.ConnectionString);

    private static FakeHttpMessageHandler CommitsHandler(string sha, string? date = null)
    {
        var payload = new[]
        {
            new { sha, commit = new { committer = new { date = date ?? "2026-01-01T00:00:00Z" } } }
        };
        var json = System.Text.Json.JsonSerializer.Serialize(payload);
        return new FakeHttpMessageHandler
        {
            Responder = req =>
                req.RequestUri!.Host.Contains("api.github.com")
                    ? FakeHttpMessageHandler.Json(json)
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    [Fact]
    public async Task CheckForUpdates_NoUpdate_WhenSameSha()
    {
        Settings.SetSetting("source_sha", "abc123");
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(CommitsHandler("abc123")));

        var info = await svc.CheckForUpdatesAsync();
        Assert.False(info.HasUpdate);
        Assert.Null(info.Error);
        Assert.Equal("abc123", info.RemoteSha);
    }

    [Fact]
    public async Task CheckForUpdates_HasUpdate_WhenDifferentSha()
    {
        Settings.SetSetting("source_sha", "old-sha");
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(CommitsHandler("abc123", "2026-02-03T04:05:06Z")));

        var info = await svc.CheckForUpdatesAsync();
        Assert.True(info.HasUpdate);
        Assert.Equal("abc123", info.RemoteSha);
        Assert.NotNull(info.RemoteDate);
        Assert.Null(info.Error);
    }

    [Fact]
    public async Task CheckForUpdates_NetworkError_ReturnsErrorNotThrow()
    {
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(handler));

        var info = await svc.CheckForUpdatesAsync();
        Assert.False(info.HasUpdate);
        Assert.False(string.IsNullOrEmpty(info.Error));
    }

    [Fact]
    public async Task CheckForUpdates_Http429_ReturnsErrorNotThrow()
    {
        var handler = new FakeHttpMessageHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        };
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(handler));

        var info = await svc.CheckForUpdatesAsync();
        Assert.False(info.HasUpdate);
        Assert.Contains("429", info.Error);
    }

    [Fact]
    public async Task DownloadAndApply_Success_ReplacesDataAndRecordsSha()
    {
        // 构造含 520 只宝可梦的“新数据” tar.gz fixture
        var bulkDir = Path.Combine(_env.Root, "newdata");
        Directory.CreateDirectory(bulkDir);
        TestData.CreateBulkDataRoot(bulkDir, 520);
        var tarGz = TestData.CreateTarGz(bulkDir);

        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                if (req.RequestUri!.Host.Contains("api.github.com"))
                    return FakeHttpMessageHandler.Json("[{\"sha\":\"new-sha-abc\",\"commit\":{\"committer\":{\"date\":\"2026-05-06T07:08:09Z\"}}}]");
                if (req.RequestUri!.Host.Contains("codeload.github.com"))
                    return FakeHttpMessageHandler.Bytes(tarGz);
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        };
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(handler));

        Settings.SetSetting("source_sha", "old");
        var result = await svc.DownloadAndApplyAsync();

        Assert.True(result.Success, result.Error);
        Assert.Null(result.Error);

        // 数据已被替换为 520 只
        Assert.Equal(520, Directory.GetFiles(Path.Combine(_env.DataRoot, "pokemon"), "*.json").Length);
        // 版本记录：source_sha = 远端 SHA，last_updated_at 已写
        Assert.Equal("new-sha-abc", Settings.GetSetting("source_sha"));
        Assert.NotNull(Settings.GetSetting("last_updated_at"));

        // 旧数据备份已清理
        Assert.False(Directory.Exists(_env.DataRoot + ".bak"));
    }

    [Fact]
    public async Task DownloadAndApply_NetworkError_ReturnsErrorAndKeepsData()
    {
        var handler = new FakeHttpMessageHandler { ThrowOnSend = true };
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(handler));

        var result = await svc.DownloadAndApplyAsync();
        Assert.False(result.Success);
        Assert.False(string.IsNullOrEmpty(result.Error));
        Assert.Equal(7, Directory.GetFiles(Path.Combine(_env.DataRoot, "pokemon"), "*.json").Length);
    }

    [Fact]
    public async Task DownloadAndApply_InvalidData_ReturnsErrorAndKeepsData()
    {
        // 新数据只有 7 只（≤500）→ 校验失败，旧数据不受影响
        var smallDir = Path.Combine(_env.Root, "smalldata");
        Directory.CreateDirectory(smallDir);
        TestData.CreateDataRoot(smallDir);
        var tarGz = TestData.CreateTarGz(smallDir);

        var handler = new FakeHttpMessageHandler
        {
            Responder = req =>
            {
                if (req.RequestUri!.Host.Contains("api.github.com"))
                    return FakeHttpMessageHandler.Json("[{\"sha\":\"x\",\"commit\":{\"committer\":{\"date\":\"2026-01-01T00:00:00Z\"}}}]");
                if (req.RequestUri!.Host.Contains("codeload.github.com"))
                    return FakeHttpMessageHandler.Bytes(tarGz);
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        };
        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(handler));

        var result = await svc.DownloadAndApplyAsync();
        Assert.False(result.Success);
        Assert.Contains("500", result.Error);
        Assert.Equal(7, Directory.GetFiles(Path.Combine(_env.DataRoot, "pokemon"), "*.json").Length);
    }
}
