using System.Net;
using System.Text.Json;
using PokemonDex.Core.Data;
using PokemonDex.Core.Store;
using PokemonDex.Core.Sync;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

/// <summary>失败恢复路径：同步回滚、损坏/空文件导入。</summary>
public class ResilienceTests : IDisposable
{
    private readonly TestEnvironment _env = new();

    public void Dispose() => _env.Dispose();

    private SqliteUserStore Settings => new(_env.ConnectionString);

    private static FakeHttpMessageHandler TarballHandler(byte[] tarGz) => new()
    {
        Responder = req =>
        {
            if (req.RequestUri!.Host.Contains("api.github.com"))
                return FakeHttpMessageHandler.Json("[{\"sha\":\"bad-data-sha\",\"commit\":{\"committer\":{\"date\":\"2026-01-01T00:00:00Z\"}}}]");
            if (req.RequestUri!.Host.Contains("codeload.github.com"))
                return FakeHttpMessageHandler.Bytes(tarGz);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    };

    private static int PokemonFileCount(string dataRoot) =>
        Directory.GetFiles(Path.Combine(dataRoot, "pokemon"), "*.json").Length;

    // 新数据通过 >500 校验但导入时抛异常 → 必须回滚，旧数据原样保留
    [Fact]
    public async Task DownloadAndApply_CorruptNewData_RollsBackAndKeepsOldData()
    {
        var bulkDir = Path.Combine(_env.Root, "newdata");
        Directory.CreateDirectory(bulkDir);
        TestData.CreateBulkDataRoot(bulkDir, 520);
        var victim = Path.Combine(bulkDir, "pokemon", "0500-宝可梦500.json");
        File.WriteAllText(victim, "{ 这不是合法 JSON ");

        var svc = new UpdateService(_env.DataRoot, _env.ConnectionString, new HttpClient(TarballHandler(TestData.CreateTarGz(bulkDir))));
        Settings.SetSetting("source_sha", "old");

        var result = await svc.DownloadAndApplyAsync();

        Assert.False(result.Success);
        Assert.False(string.IsNullOrEmpty(result.Error));
        Assert.Equal("old", Settings.GetSetting("source_sha"));           // 版本号未被覆盖
        Assert.Equal(7, PokemonFileCount(_env.DataRoot));                 // 旧数据还原
        Assert.False(Directory.Exists(_env.DataRoot + ".bak"));           // 备份已移回
    }

    // 空 JSON 文件同样抛异常（导入器策略：宁失败回滚，不带坏数据）
    [Fact]
    public void Import_EmptyPokemonFile_Throws()
    {
        File.WriteAllText(Path.Combine(_env.DataRoot, "pokemon", "9999-空.json"), "");
        var importer = new DataImporter(_env.DataRoot, _env.ConnectionString);

        Assert.ThrowsAny<JsonException>(() => importer.ImportAsync().GetAwaiter().GetResult());
    }

    // 损坏 JSON：导入抛异常且不留下半成品（事务回滚）；修复后重导成功
    [Fact]
    public async Task Import_CorruptJson_ThrowsAndStaysAtomic()
    {
        var target = Path.Combine(_env.DataRoot, "pokemon", "0004-小火龙.json");
        var original = File.ReadAllText(target);
        File.WriteAllText(target, "{ broken");

        var importer = new DataImporter(_env.DataRoot, _env.ConnectionString);
        Assert.ThrowsAny<JsonException>(() => importer.ImportAsync().GetAwaiter().GetResult());

        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection(_env.ConnectionString))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM pokemon";
            Assert.Equal(0, Convert.ToInt32(cmd.ExecuteScalar())); // 事务回滚，无半成品
        }

        File.WriteAllText(target, original);
        Assert.True(await importer.ImportAsync());
    }
}
