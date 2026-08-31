using PokemonDex.Core.Data;

namespace PokemonDex.Core.Tests.Helpers;

/// <summary>测试环境：临时数据根目录 + 临时 SQLite 数据库路径。</summary>
public sealed class TestEnvironment : IDisposable
{
    public string Root { get; }
    public string DataRoot { get; }
    public string DbPath { get; }
    public string ConnectionString { get; }

    public TestEnvironment(bool createData = true, int bulkCount = 0)
    {
        Root = Path.Combine(Path.GetTempPath(), "pokemondex-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        DataRoot = Path.Combine(Root, "data");
        Directory.CreateDirectory(DataRoot);
        if (createData)
        {
            if (bulkCount > 0)
                TestData.CreateBulkDataRoot(DataRoot, bulkCount);
            else
                TestData.CreateDataRoot(DataRoot);
        }

        DbPath = Path.Combine(Root, "test.db");
        ConnectionString = PokedexPaths.GetConnectionString(DbPath);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }
        catch
        {
            // 忽略清理失败
        }
    }
}
