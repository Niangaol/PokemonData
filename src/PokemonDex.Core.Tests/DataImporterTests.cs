using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class DataImporterTests : IDisposable
{
    private readonly TestEnvironment _env;

    public DataImporterTests()
    {
        _env = new TestEnvironment();
    }

    public void Dispose() => _env.Dispose();

    private DataImporter NewImporter() => new(_env.DataRoot, _env.ConnectionString);

    [Fact]
    public async Task Import_CreatesSchemaAndRows()
    {
        var importer = NewImporter();
        var imported = await importer.ImportAsync();

        Assert.True(imported);

        await using var conn = new SqliteConnection(_env.ConnectionString);
        await conn.OpenAsync();

        Assert.Equal(7, ScalarInt(conn, "SELECT COUNT(*) FROM pokemon"));
        Assert.Equal(7, ScalarInt(conn, "SELECT COUNT(*) FROM pokemon_forms"));
        Assert.True(ScalarInt(conn, "SELECT COUNT(*) FROM type_effectiveness") > 0);
        Assert.Equal(3, ScalarInt(conn, "SELECT COUNT(*) FROM moves"));
        Assert.Equal(2, ScalarInt(conn, "SELECT COUNT(*) FROM abilities"));
        Assert.Equal(2, ScalarInt(conn, "SELECT COUNT(*) FROM items"));

        // 版本记录
        var sha = ScalarString(conn, "SELECT value FROM app_settings WHERE key = 'source_sha'");
        Assert.False(string.IsNullOrEmpty(sha));
        Assert.Equal(sha, importer.ComputeSourceSha());
        Assert.Equal("7", ScalarString(conn, "SELECT value FROM app_settings WHERE key = 'pokemon_count'"));

        // 列表行字段
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT name_zh, name_en, types, gen, stat_total, height_cm, weight_kg, catch_rate, catch_rate_value FROM pokemon WHERE national_no = 1";
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("妙蛙种子", reader.GetString(0));
            Assert.Equal("Bulbasaur", reader.GetString(1));
            Assert.Equal("草,毒", reader.GetString(2));
            Assert.Equal(1, reader.GetInt32(3));
            Assert.Equal(318, reader.GetInt32(4));
            Assert.Equal(70, reader.GetDouble(5));      // 0.7m → 70cm
            Assert.Equal(6.9, reader.GetDouble(6));
            Assert.Equal("45（5.9%）", reader.GetString(7));
            Assert.Equal(45, reader.GetInt32(8));
        }
    }

    [Fact]
    public async Task Import_IsIdempotent_SkipsOnSameVersion()
    {
        var importer = NewImporter();
        Assert.True(await importer.ImportAsync());

        var second = await importer.ImportAsync();
        Assert.False(second); // 同版本跳过

        await using var conn = new SqliteConnection(_env.ConnectionString);
        await conn.OpenAsync();
        Assert.Equal(7, ScalarInt(conn, "SELECT COUNT(*) FROM pokemon"));
    }

    [Fact]
    public async Task Import_ReimportsWhenDataChanged()
    {
        var importer = NewImporter();
        Assert.True(await importer.ImportAsync());

        // 修改数据 → 哈希变化 → 重导（用 JsonNode 改写，避免 raw 文本替换的编码风险）
        var target = Path.Combine(_env.DataRoot, "pokemon", "0001-妙蛙种子.json");
        var json = await File.ReadAllTextAsync(target);
        var node = JsonNode.Parse(json)!;
        node["name_zh"] = "妙蛙种子改";
        await File.WriteAllTextAsync(target, node.ToJsonString());

        var reimported = await importer.ImportAsync();
        Assert.True(reimported);

        await using var conn = new SqliteConnection(_env.ConnectionString);
        await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh FROM pokemon WHERE national_no = 1";
        Assert.Equal("妙蛙种子改", await cmd.ExecuteScalarAsync() as string);
    }

    [Fact]
    public async Task Import_ReportsProgress()
    {
        var importer = NewImporter();
        var last = -1.0;
        var progress = new Progress<double>(v => last = v);
        await importer.ImportAsync(progress);
        Assert.Equal(1.0, last);
    }

    [Fact]
    public async Task Import_InvalidDataRoot_Throws()
    {
        var badRoot = Path.Combine(_env.Root, "no-data");
        Directory.CreateDirectory(badRoot);
        var importer = new DataImporter(badRoot, _env.ConnectionString);
        await Assert.ThrowsAsync<DataDirectoryNotFoundException>(() => importer.ImportAsync());
    }

    [Fact]
    public void ComputeSourceSha_IsStable()
    {
        var importer = NewImporter();
        var sha1 = importer.ComputeSourceSha();
        var sha2 = importer.ComputeSourceSha();
        Assert.Equal(sha1, sha2);
        Assert.Equal(64, sha1.Length);
    }

    // ------------------------------------------------------------------

    private static int ScalarInt(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static string? ScalarString(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar() as string;
    }
}
