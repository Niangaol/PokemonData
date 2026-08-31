namespace PokemonDex.Core.Data;

/// <summary>
/// 数据根目录与数据库路径解析。
/// 数据根：环境变量 POKEMON_DATA_DIR 覆盖，否则 AppContext.BaseDirectory/data。
/// 数据库：环境变量 POKEMON_DB_PATH 覆盖，否则 %LOCALAPPDATA%\PokemonDex\pokedex.db。
/// </summary>
public static class PokedexPaths
{
    /// <summary>
    /// 解析数据目录（含 pokemon/ 与 pokedex/ 的 data 目录本身）。
    /// POKEMON_DATA_DIR 可能指向「含 data/ 子目录」的根目录，也可能直接指向 data 目录，
    /// 这里统一归一化到 data 目录。
    /// </summary>
    public static string GetDataRoot()
    {
        var env = Environment.GetEnvironmentVariable("POKEMON_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(env))
        {
            var full = Path.GetFullPath(env);
            if (Directory.Exists(Path.Combine(full, "data", "pokemon")))
                return Path.Combine(full, "data");
            return full;
        }
        return Path.Combine(AppContext.BaseDirectory, "data");
    }

    /// <summary>数据目录是否有效：含 pokemon/ 目录且含 pokedex/national.json。</summary>
    public static bool IsValidDataRoot(string? dataRoot)
    {
        if (string.IsNullOrWhiteSpace(dataRoot)) return false;
        var root = Path.GetFullPath(dataRoot);
        // 兼容「根/data/pokemon」与「根/pokemon」两种布局
        var dataDir = Directory.Exists(Path.Combine(root, "data", "pokemon"))
            ? Path.Combine(root, "data")
            : root;
        return Directory.Exists(Path.Combine(dataDir, "pokemon"))
               && File.Exists(Path.Combine(dataDir, "pokedex", "national.json"));
    }

    public static string GetDatabasePath()
    {
        var env = Environment.GetEnvironmentVariable("POKEMON_DB_PATH");
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local))
            local = AppContext.BaseDirectory;
        var dir = Path.Combine(local, "PokemonDex");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "pokedex.db");
    }

    public static string GetConnectionString(string? dbPath = null)
    {
        var builder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = dbPath ?? GetDatabasePath(),
            Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate,
            Pooling = true
        };
        return builder.ToString();
    }
}
