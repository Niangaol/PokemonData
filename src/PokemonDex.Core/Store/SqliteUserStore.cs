using System.Globalization;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;

namespace PokemonDex.Core.Store;

/// <summary>SQLite 用户数据实现（收藏/标签/备注/设置）。</summary>
public class SqliteUserStore : IUserStore, IAppSettings
{
    private readonly string _connectionString;

    public SqliteUserStore(string? connectionString = null)
    {
        _connectionString = connectionString ?? PokedexPaths.GetConnectionString();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        AppDbContext.EnsureCreatedSafe(conn);
        return conn;
    }

    // ---- 收藏 ----

    public void ToggleFavorite(int nationalNo)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        bool exists;
        using (var check = conn.CreateCommand())
        {
            check.Transaction = tx;
            check.CommandText = "SELECT 1 FROM user_favorites WHERE national_no = @no";
            check.Parameters.AddWithValue("@no", nationalNo);
            exists = check.ExecuteScalar() != null;
        }

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        if (exists)
        {
            cmd.CommandText = "DELETE FROM user_favorites WHERE national_no = @no";
        }
        else
        {
            cmd.CommandText =
                "INSERT INTO user_favorites (national_no, favorite_time) VALUES (@no, @time)";
            cmd.Parameters.AddWithValue("@time", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        }

        cmd.Parameters.AddWithValue("@no", nationalNo);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    public bool IsFavorite(int nationalNo)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM user_favorites WHERE national_no = @no";
        cmd.Parameters.AddWithValue("@no", nationalNo);
        return cmd.ExecuteScalar() != null;
    }

    public DateTime? GetFavoriteTime(int nationalNo)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT favorite_time FROM user_favorites WHERE national_no = @no";
        cmd.Parameters.AddWithValue("@no", nationalNo);
        var v = cmd.ExecuteScalar() as string;
        return v != null && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
            ? dt
            : null;
    }

    // ---- 标签 ----

    public void AddTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "INSERT INTO user_tags (name, created_at) VALUES (@name, @time) ON CONFLICT(name) DO NOTHING";
        cmd.Parameters.AddWithValue("@name", tag.Trim());
        cmd.Parameters.AddWithValue("@time", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public void DeleteTag(string tag)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var c1 = conn.CreateCommand())
        {
            c1.Transaction = tx;
            c1.CommandText = "DELETE FROM user_tags WHERE name = @name";
            c1.Parameters.AddWithValue("@name", tag);
            c1.ExecuteNonQuery();
        }

        using (var c2 = conn.CreateCommand())
        {
            c2.Transaction = tx;
            c2.CommandText = "DELETE FROM pokemon_tags WHERE tag = @name";
            c2.Parameters.AddWithValue("@name", tag);
            c2.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void RenameTag(string oldName, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;
        var target = newName.Trim();
        if (target == oldName) return;

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        // If target already exists, merge tags instead of failing
        using (var check = conn.CreateCommand())
        {
            check.Transaction = tx;
            check.CommandText = "SELECT 1 FROM user_tags WHERE name = @name AND name != @old";
            check.Parameters.AddWithValue("@name", target);
            check.Parameters.AddWithValue("@old", oldName);
            if (check.ExecuteScalar() != null)
            {
                // Target exists: merge pokemon_tags from old to target, then delete old tag
                using (var merge = conn.CreateCommand())
                {
                    merge.Transaction = tx;
                    merge.CommandText =
                        "UPDATE OR IGNORE pokemon_tags SET tag = @new WHERE tag = @old";
                    merge.Parameters.AddWithValue("@new", target);
                    merge.Parameters.AddWithValue("@old", oldName);
                    merge.ExecuteNonQuery();
                }
                using (var deleteOld = conn.CreateCommand())
                {
                    deleteOld.Transaction = tx;
                    deleteOld.CommandText = "DELETE FROM pokemon_tags WHERE tag = @old";
                    deleteOld.Parameters.AddWithValue("@old", oldName);
                    deleteOld.ExecuteNonQuery();
                }
                using (var deleteTag = conn.CreateCommand())
                {
                    deleteTag.Transaction = tx;
                    deleteTag.CommandText = "DELETE FROM user_tags WHERE name = @old";
                    deleteTag.Parameters.AddWithValue("@old", oldName);
                    deleteTag.ExecuteNonQuery();
                }
            }
            else
            {
                // Normal rename
                using (var c1 = conn.CreateCommand())
                {
                    c1.Transaction = tx;
                    c1.CommandText = "UPDATE user_tags SET name = @new WHERE name = @old";
                    c1.Parameters.AddWithValue("@new", target);
                    c1.Parameters.AddWithValue("@old", oldName);
                    c1.ExecuteNonQuery();
                }
                using (var c2 = conn.CreateCommand())
                {
                    c2.Transaction = tx;
                    c2.CommandText = "UPDATE pokemon_tags SET tag = @new WHERE tag = @old";
                    c2.Parameters.AddWithValue("@new", target);
                    c2.Parameters.AddWithValue("@old", oldName);
                    c2.ExecuteNonQuery();
                }
            }
        }

        tx.Commit();
    }

    public List<string> GetTags()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM user_tags ORDER BY name COLLATE NOCASE";
        var result = new List<string>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    public void SetPokemonTags(int nationalNo, IEnumerable<string> tags)
    {
        var list = (tags ?? Array.Empty<string>())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM pokemon_tags WHERE national_no = @no";
            del.Parameters.AddWithValue("@no", nationalNo);
            del.ExecuteNonQuery();
        }

        foreach (var tag in list)
        {
            // 确保标签存在
            using (var insTag = conn.CreateCommand())
            {
                insTag.Transaction = tx;
                insTag.CommandText =
                    "INSERT INTO user_tags (name, created_at) VALUES (@name, @time) ON CONFLICT(name) DO NOTHING";
                insTag.Parameters.AddWithValue("@name", tag);
                insTag.Parameters.AddWithValue("@time", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                insTag.ExecuteNonQuery();
            }

            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText =
                "INSERT INTO pokemon_tags (national_no, tag) VALUES (@no, @tag) ON CONFLICT(national_no, tag) DO NOTHING";
            ins.Parameters.AddWithValue("@no", nationalNo);
            ins.Parameters.AddWithValue("@tag", tag);
            ins.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public List<string> GetPokemonTags(int nationalNo)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT tag FROM pokemon_tags WHERE national_no = @no ORDER BY tag COLLATE NOCASE";
        cmd.Parameters.AddWithValue("@no", nationalNo);
        var result = new List<string>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    public List<int> GetPokemonIdsByTag(string tag)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no FROM pokemon_tags WHERE tag = @tag ORDER BY national_no";
        cmd.Parameters.AddWithValue("@tag", tag);
        var result = new List<int>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(reader.GetInt32(0));
        return result;
    }

    // ---- 备注 ----

    public void SetNote(int nationalNo, string note)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            INSERT INTO user_notes (national_no, note, updated_at)
            VALUES (@no, @note, @time)
            ON CONFLICT(national_no) DO UPDATE SET note = excluded.note, updated_at = excluded.updated_at
            """;
        cmd.Parameters.AddWithValue("@no", nationalNo);
        cmd.Parameters.AddWithValue("@note", note ?? "");
        cmd.Parameters.AddWithValue("@time", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public string? GetNote(int nationalNo)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT note FROM user_notes WHERE national_no = @no";
        cmd.Parameters.AddWithValue("@no", nationalNo);
        var v = cmd.ExecuteScalar() as string;
        return string.IsNullOrEmpty(v) ? null : v;
    }

    // ---- 应用设置 ----

    public string? GetSetting(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM app_settings WHERE key = @k";
        cmd.Parameters.AddWithValue("@k", key);
        return cmd.ExecuteScalar() as string;
    }

    public void SetSetting(string key, string? value)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "INSERT INTO app_settings (key, value) VALUES (@k, @v) ON CONFLICT(key) DO UPDATE SET value = excluded.value";
        cmd.Parameters.AddWithValue("@k", key);
        cmd.Parameters.AddWithValue("@v", (object?)value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}
