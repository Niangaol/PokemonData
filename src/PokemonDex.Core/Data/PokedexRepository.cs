using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Models;

namespace PokemonDex.Core.Data;

/// <summary>
/// 图鉴查询仓储：参数化 SQL 搜索/过滤/排序/分页 + 详情读取（detail_json）。
/// </summary>
public class PokedexRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly string _connectionString;

    public PokedexRepository(string? connectionString = null)
    {
        _connectionString = connectionString ?? PokedexPaths.GetConnectionString();
    }

    public string ConnectionString => _connectionString;

    // ------------------------------------------------------------------
    // 列表查询
    // ------------------------------------------------------------------

    public PagedResult<PokedexEntry> Query(PokedexQuery query)
    {
        var (whereSql, parameters) = BuildWhere(query);

        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 5000);
        var offset = (page - 1) * size;

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        // 注意：总数与列表共用同一 JOIN，否则 FavoritesOnly 过滤时 COUNT 会引用不存在的列
        var total = ExecuteScalarInt(
            conn,
            "SELECT COUNT(*) FROM pokemon p LEFT JOIN user_favorites f ON f.national_no = p.national_no " + whereSql,
            parameters);

        var sort = BuildSort(query.SortBy, query.Descending);
        var sql =
            $"""
             SELECT p.national_no, p.name_zh, p.name_ja, p.name_en, p.types, p.gen,
                    p.hp, p.attack, p.defense, p.sp_attack, p.sp_defense, p.speed, p.stat_total,
                    p.height_cm, p.weight_kg, p.color, p.category, p.catch_rate, p.image,
                    CASE WHEN f.national_no IS NULL THEN 0 ELSE 1 END AS is_fav
             FROM pokemon p
             LEFT JOIN user_favorites f ON f.national_no = p.national_no
             {whereSql}
             ORDER BY {sort}
             LIMIT @limit OFFSET @offset
             """;

        var items = new List<PokedexEntry>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = sql;
            cmd.Parameters.AddRange(parameters.ToArray());
            cmd.Parameters.AddWithValue("@limit", size);
            cmd.Parameters.AddWithValue("@offset", offset);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                items.Add(ReadEntry(reader));
            }
        }

        return new PagedResult<PokedexEntry>
        {
            Items = items,
            Total = total,
            Page = page,
            PageSize = size
        };
    }

    public int Count(PokedexQuery? query = null)
    {
        var q = query ?? new PokedexQuery();
        var (whereSql, parameters) = BuildWhere(q);
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return ExecuteScalarInt(
            conn,
            "SELECT COUNT(*) FROM pokemon p LEFT JOIN user_favorites f ON f.national_no = p.national_no " + whereSql,
            parameters);
    }

    // ------------------------------------------------------------------
    // 详情
    // ------------------------------------------------------------------

    public PokemonDetail? GetDetail(int nationalNo)
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        string? json;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT detail_json FROM pokemon WHERE national_no = @no";
            cmd.Parameters.AddWithValue("@no", nationalNo);
            json = cmd.ExecuteScalar() as string;
        }

        if (json == null) return null;

        var detail = JsonSerializer.Deserialize<PokemonDetail>(json, JsonOpts);
        if (detail == null) return null;

        // 刷新收藏状态
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT favorite_time FROM user_favorites WHERE national_no = @no";
            cmd.Parameters.AddWithValue("@no", nationalNo);
            detail.Summary.IsFavorite = cmd.ExecuteScalar() != null;
        }

        // 填充招式效果描述 + 结构化标签（moves 表按名称/编号匹配，带进程级缓存）
        var (moveDesc, moveTags) = GetMoveEffectMaps(conn);
        foreach (var m in detail.LearnableMoves)
        {
            m.Description = moveDesc.GetValueOrDefault(m.Name);
            m.EffectTags = moveTags.GetValueOrDefault(m.Name) ?? new List<string>();
        }
        foreach (var m in detail.MachineMoves)
        {
            m.Description = moveDesc.GetValueOrDefault(m.Name);
            m.EffectTags = moveTags.GetValueOrDefault(m.Name) ?? new List<string>();
        }
        foreach (var m in detail.EggMoves)
        {
            m.Description = moveDesc.GetValueOrDefault(m.Name);
            m.EffectTags = moveTags.GetValueOrDefault(m.Name) ?? new List<string>();
        }

        // 将 detail_json 的嵌套 Data 映射到强类型 StatBlock（避免反序列化丢失）
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("Stats", out var statsEl))
            {
                var list = new List<StatBlock>();
                foreach (var el in statsEl.EnumerateArray())
                {
                    var form = el.TryGetProperty("Form", out var fv) ? fv.GetString() : "";
                    // 兼容两种形状：数据集原始形状嵌套在 "Data" 下；导入器序列化的 StatBlock 为平铺键
                    var data = el.TryGetProperty("Data", out var dv) ? dv : el;
                    int Get(params string[] keys)
                    {
                        foreach (var k in keys)
                            if (data.ValueKind != default && data.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number)
                                return v.GetInt32();
                        return 0;
                    }
                    list.Add(new StatBlock
                    {
                        Form = form ?? "",
                        Hp = Get("Hp", "hp"),
                        Atk = Get("Attack", "attack", "Atk"),
                        Def = Get("Defense", "defense", "Def"),
                        Spa = Get("SpAttack", "sp_attack", "Spa", "spAttack"),
                        Spd = Get("SpDefense", "sp_defense", "Spd", "spDefense"),
                        Spe = Get("Speed", "speed", "Spe")
                    });
                }
                if (list.Count > 0) detail.Stats = list;
            }
        }
        catch { /* 容错 */ }

        return detail;
    }

    private static (IReadOnlyDictionary<string, string?> Desc, IReadOnlyDictionary<string, List<string>> Tags)? _moveEffectCache;

    private static (IReadOnlyDictionary<string, string?>, IReadOnlyDictionary<string, List<string>>) GetMoveEffectMaps(SqliteConnection conn)
    {
        if (_moveEffectCache != null) return _moveEffectCache.Value;

        var desc = new Dictionary<string, string?>();
        var tags = new Dictionary<string, List<string>>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh, description, effect_json FROM moves";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var name = reader.IsDBNull(0) ? null : reader.GetString(0);
            if (string.IsNullOrEmpty(name)) continue;
            desc[name] = reader.IsDBNull(1) ? null : reader.GetString(1);
            if (!reader.IsDBNull(2))
            {
                try
                {
                    var list = JsonSerializer.Deserialize<List<string>>(reader.GetString(2), JsonOpts);
                    if (list is { Count: > 0 }) tags[name] = list;
                }
                catch (JsonException) { }
            }
        }
        _moveEffectCache = (desc, tags);
        return (desc, tags);
    }

    // ------------------------------------------------------------------
    // SQL 构建
    // ------------------------------------------------------------------

    private static (string WhereSql, List<SqliteParameter> Parameters) BuildWhere(PokedexQuery query)
    {
        var where = new List<string>();
        var ps = new List<SqliteParameter>();

        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            var t = query.Text.Trim();
            var isNumber = int.TryParse(t, out var num);
            var like = $"%{EscapeLike(t)}%";
            var conds = new List<string>
            {
                "p.name_zh LIKE @like ESCAPE '\\'",
                "p.name_en LIKE @like ESCAPE '\\'",
                "p.name_ja LIKE @like ESCAPE '\\'",
                "CAST(p.national_no AS TEXT) LIKE @like ESCAPE '\\'"
            };
            if (isNumber)
            {
                conds.Add("p.national_no = @num");
                ps.Add(new SqliteParameter("@num", num));
            }

            where.Add("(" + string.Join(" OR ", conds) + ")");
            ps.Add(new SqliteParameter("@like", like));
        }

        if (query.Types is { Length: > 0 })
        {
            // types 列是逗号拼接（如 "草,毒"），用 instr 做包含匹配
            var conds = new List<string>();
            for (var i = 0; i < query.Types.Length; i++)
            {
                var p = $"@t{i}";
                conds.Add($"instr(',' || p.types || ',', ',' || {p} || ',') > 0");
                ps.Add(new SqliteParameter(p, query.Types[i]));
            }

            where.Add("(" + string.Join(" OR ", conds) + ")");
        }

        if (query.Gens is { Length: > 0 })
        {
            var conds = new List<string>();
            for (var i = 0; i < query.Gens.Length; i++)
            {
                var p = $"@g{i}";
                conds.Add($"p.gen = {p}");
                ps.Add(new SqliteParameter(p, query.Gens[i]));
            }

            where.Add("(" + string.Join(" OR ", conds) + ")");
        }

        if (query.FavoritesOnly)
            where.Add("f.national_no IS NOT NULL");

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            where.Add(
                "EXISTS (SELECT 1 FROM pokemon_tags pt WHERE pt.national_no = p.national_no AND pt.tag = @tag)");
            ps.Add(new SqliteParameter("@tag", query.Tag));
        }

        var whereSql = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";
        return (whereSql, ps);
    }

    private static string BuildSort(string sortBy, bool descending)
    {
        var dir = descending ? "DESC" : "ASC";
        var key = PokedexQuery.ValidSortKeys.Contains(sortBy) ? sortBy : "no";
        return key switch
        {
            "name_en" => $"p.name_en COLLATE NOCASE {dir}",
            "name_zh" => $"p.name_zh COLLATE NOCASE {dir}",
            "name_ja" => $"p.name_ja COLLATE NOCASE {dir}",
            "stat_total" => $"p.stat_total {dir}",
            "hp" => $"p.hp {dir}",
            "attack" => $"p.attack {dir}",
            "defense" => $"p.defense {dir}",
            "sp_attack" => $"p.sp_attack {dir}",
            "sp_defense" => $"p.sp_defense {dir}",
            "speed" => $"p.speed {dir}",
            "height" => $"p.height_cm {dir}",
            "weight" => $"p.weight_kg {dir}",
            "catch_rate" => $"p.catch_rate_value {dir}",
            // 收藏时间排序：未收藏的排最后，再按时间排序
            "favorite_time" => $"CASE WHEN f.favorite_time IS NULL THEN 1 ELSE 0 END ASC, f.favorite_time {(descending ? "DESC" : "ASC")}",
            _ => $"p.national_no {dir}"
        };
    }

    private static string EscapeLike(string s)
        => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static int ExecuteScalarInt(SqliteConnection conn, string sql, List<SqliteParameter> parameters)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddRange(parameters.ToArray());
        var v = cmd.ExecuteScalar();
        return v == null || v == DBNull.Value ? 0 : Convert.ToInt32(v);
    }

    private static PokedexEntry ReadEntry(SqliteDataReader reader)
    {
        var entry = new PokedexEntry
        {
            NationalNo = reader.GetInt32(0),
            NameZh = reader.IsDBNull(1) ? "" : reader.GetString(1),
            NameJa = reader.IsDBNull(2) ? "" : reader.GetString(2),
            NameEn = reader.IsDBNull(3) ? "" : reader.GetString(3),
            Types = reader.IsDBNull(4) ? Array.Empty<string>() : reader.GetString(4).Split(',', StringSplitOptions.RemoveEmptyEntries),
            Gen = reader.IsDBNull(5) ? 0 : reader.GetInt32(5),
            Hp = reader.GetInt32(6),
            Attack = reader.GetInt32(7),
            Defense = reader.GetInt32(8),
            SpAttack = reader.GetInt32(9),
            SpDefense = reader.GetInt32(10),
            Speed = reader.GetInt32(11),
            StatTotal = reader.GetInt32(12),
            HeightCm = reader.IsDBNull(13) ? 0 : reader.GetDouble(13),
            WeightKg = reader.IsDBNull(14) ? 0 : reader.GetDouble(14),
            Color = reader.IsDBNull(15) ? null : reader.GetString(15),
            Category = reader.IsDBNull(16) ? null : reader.GetString(16),
            CatchRate = reader.IsDBNull(17) ? null : reader.GetString(17),
            Image = reader.IsDBNull(18) ? "" : reader.GetString(18),
            IsFavorite = !reader.IsDBNull(19) && reader.GetInt32(19) == 1
        };
        return entry;
    }
}

