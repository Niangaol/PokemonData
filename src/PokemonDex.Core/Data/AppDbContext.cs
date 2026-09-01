using Microsoft.Data.Sqlite;

namespace PokemonDex.Core.Data;

/// <summary>
/// SQLite 连接与 Schema 管理。所有数据访问类共用同一连接字符串。
/// </summary>
public class AppDbContext
{
    public string ConnectionString { get; }
    public string DatabasePath { get; }

    public AppDbContext(string? connectionString = null)
    {
        ConnectionString = connectionString ?? PokedexPaths.GetConnectionString();
        var builder = new SqliteConnectionStringBuilder(ConnectionString);
        DatabasePath = builder.DataSource;
        if (!string.IsNullOrEmpty(DatabasePath) && !IsMemory(DatabasePath))
        {
            var full = Path.GetFullPath(DatabasePath);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }
    }

    private static bool IsMemory(string path)
        => path.Equals(":memory:", StringComparison.OrdinalIgnoreCase)
           || path.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    public SqliteConnection CreateConnection() => new(ConnectionString);

    /// <summary>建表（幂等）。</summary>
    public void EnsureCreated()
    {
        using var conn = CreateConnection();
        conn.Open();
        EnsureCreatedSafe(conn);
    }

    /// <summary>在已打开的连接上执行建表（幂等），并为旧库补齐缺失列。</summary>
    public static void EnsureCreatedSafe(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        foreach (var sql in SchemaStatements)
        {
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        foreach (var (table, column, type) in ColumnMigrations)
        {
            if (ColumnExists(conn, table, column)) continue;
            cmd.CommandText = $"ALTER TABLE [{table}] ADD COLUMN [{column}] {type}";
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>列定义与代码演进后才补进建表语句的字段，此处为旧库兜底补列。</summary>
    private static readonly (string Table, string Column, string Type)[] ColumnMigrations =
    {
        ("moves", "effect_json", "TEXT"),
        ("chat_messages", "thinking", "TEXT"),
    };

    private static bool ColumnExists(SqliteConnection conn, string table, string column)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info([{table}])";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            if (reader.GetString(1).Equals(column, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static readonly string[] SchemaStatements =
    {
        // ---- 主数据 ----
        """
        CREATE TABLE IF NOT EXISTS pokemon (
            national_no        INTEGER PRIMARY KEY,
            name_zh            TEXT NOT NULL,
            name_ja            TEXT,
            name_en            TEXT,
            types              TEXT NOT NULL,
            gen                INTEGER NOT NULL,
            hp                 INTEGER NOT NULL DEFAULT 0,
            attack             INTEGER NOT NULL DEFAULT 0,
            defense            INTEGER NOT NULL DEFAULT 0,
            sp_attack          INTEGER NOT NULL DEFAULT 0,
            sp_defense         INTEGER NOT NULL DEFAULT 0,
            speed              INTEGER NOT NULL DEFAULT 0,
            stat_total         INTEGER NOT NULL DEFAULT 0,
            height_cm          REAL NOT NULL DEFAULT 0,
            weight_kg          REAL NOT NULL DEFAULT 0,
            color              TEXT,
            category           TEXT,
            catch_rate         TEXT,
            catch_rate_value   INTEGER,
            image              TEXT,
            description        TEXT,
            profile            TEXT,
            detail_json        TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS pokemon_forms (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            national_no   INTEGER NOT NULL,
            form_index    INTEGER NOT NULL,
            name          TEXT NOT NULL,
            types         TEXT,
            abilities     TEXT,
            height        TEXT,
            weight        TEXT,
            category      TEXT,
            color         TEXT,
            catch_rate    TEXT,
            egg_groups    TEXT,
            gender_ratio  TEXT,
            shape         TEXT,
            footprint     TEXT,
            image         TEXT
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS type_effectiveness (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            national_no    INTEGER NOT NULL,
            form           TEXT,
            attacking_type TEXT NOT NULL,
            damage         REAL NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS moves (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            move_no     INTEGER,
            name_zh     TEXT,
            name_ja     TEXT,
            name_en     TEXT,
            type        TEXT,
            category    TEXT,
            power       TEXT,
            accuracy    TEXT,
            pp          TEXT,
            description TEXT,
            generation  INTEGER,
            effect_json TEXT
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS abilities (
            ability_no   INTEGER PRIMARY KEY,
            name_zh      TEXT,
            name_ja      TEXT,
            name_en      TEXT,
            description  TEXT,
            common_count INTEGER,
            hidden_count INTEGER,
            generation   INTEGER,
            caption      TEXT
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS items (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            category    TEXT,
            name_zh     TEXT,
            name_ja     TEXT,
            name_en     TEXT,
            description TEXT,
            icon        TEXT
        )
        """,
        // ---- 用户数据 ----
        """
        CREATE TABLE IF NOT EXISTS user_favorites (
            national_no    INTEGER PRIMARY KEY,
            favorite_time  TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS user_tags (
            name       TEXT PRIMARY KEY,
            created_at TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS pokemon_tags (
            national_no INTEGER NOT NULL,
            tag         TEXT NOT NULL,
            PRIMARY KEY (national_no, tag)
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS user_notes (
            national_no INTEGER PRIMARY KEY,
            note        TEXT NOT NULL,
            updated_at  TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS app_settings (
            key   TEXT PRIMARY KEY,
            value TEXT
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS chat_messages (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            role       TEXT NOT NULL,
            content    TEXT NOT NULL,
            thinking   TEXT,
            created_at TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS coverage_cache (
            cache_key   TEXT PRIMARY KEY,
            result_json TEXT NOT NULL,
            created_at  TEXT NOT NULL
        )
        """
    };
}
