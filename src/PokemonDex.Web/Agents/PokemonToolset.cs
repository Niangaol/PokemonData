using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;
using PokemonDex.Web.Controllers;

namespace PokemonDex.Web.Agents;

/// <summary>
/// Agent 可调用的宝可梦查询/计算工具集。
/// 从原 ChatController 抽出：只依赖连接串与派生数据缓存，不依赖 HTTP 上下文，
/// 因此可被 Web.Tests 直接实例化测试。
/// </summary>
public class PokemonToolset
{
    private readonly string _connectionString;
    private readonly PokemonDex.Core.Store.DerivedStore _derived;
    private readonly ReferenceCatalog? _reference;

    /// <summary>属性相克表（typechart.json），进程内缓存。</summary>
    private static readonly Lazy<JsonElement> _chart = new(LoadChart);

    public PokemonToolset(string connectionString, PokemonDex.Core.Store.DerivedStore? derived = null,
        ReferenceCatalog? reference = null)
    {
        _connectionString = connectionString;
        _derived = derived ?? new PokemonDex.Core.Store.DerivedStore(connectionString);
        _reference = reference;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        AppDbContext.EnsureCreatedSafe(conn);
        return conn;
    }

    // ------------------------------------------------------------------
    // 工具实现（internal 供 Web.Tests 直接测试）
    // ------------------------------------------------------------------


    // ---- 参数小助手 ----
    private static string? S(JsonElement args, string prop)
        => args.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int I(JsonElement args, string prop, int def)
        => args.TryGetProperty(prop, out var v) && v.TryGetInt32(out var i) ? i : def;

    private static bool B(JsonElement args, string prop)
        => args.TryGetProperty(prop, out var v) &&
           (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && v.GetString() == "true"));

    /// <summary>解析宝可梦编号：支持 no / name。</summary>
    private int ResolvePokemonNo(SqliteConnection conn, JsonElement args)
    {
        if (args.TryGetProperty("no", out var nv) && nv.TryGetInt32(out var no) && no > 0) return no;
        var name = S(args, "name") ?? S(args, "attackerName") ?? S(args, "defenderName") ?? S(args, "q");
        return name == null ? 0 : ResolveByName(conn, name);
    }

    private int ResolveByName(SqliteConnection conn, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no FROM pokemon WHERE name_zh LIKE @q OR name_en LIKE @q ORDER BY CASE WHEN name_zh=@exact THEN 0 ELSE 1 END, national_no LIMIT 1";
        cmd.Parameters.AddWithValue("@q", $"%{name.Trim()}%");
        cmd.Parameters.AddWithValue("@exact", name.Trim());
        var o = cmd.ExecuteScalar();
        return o == null ? 0 : Convert.ToInt32(o);
    }

    private int ResolveMoveNo(SqliteConnection conn, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT move_no FROM moves WHERE name_zh LIKE @q OR name_en LIKE @q ORDER BY CASE WHEN name_zh=@exact THEN 0 ELSE 1 END, move_no LIMIT 1";
        cmd.Parameters.AddWithValue("@q", $"%{name.Trim()}%");
        cmd.Parameters.AddWithValue("@exact", name.Trim());
        var o = cmd.ExecuteScalar();
        return o == null ? 0 : Convert.ToInt32(o);
    }

    // ---- 1. search_pokemon ----
    internal string ToolSearchPokemon(JsonElement args)
    {
        var q = S(args, "q");
        var type = S(args, "type");
        var gen = I(args, "gen", 0);
        var sort = S(args, "sort") ?? "";
        var limit = Math.Clamp(I(args, "limit", 8), 1, 20);
        bool noFilter = string.IsNullOrWhiteSpace(q) && string.IsNullOrWhiteSpace(type) && gen <= 0;
        if (!new[] { "stat_total", "hp", "attack", "defense", "sp_attack", "sp_defense", "speed", "name_zh", "name_en", "national_no" }.Contains(sort))
        {
            sort = noFilter ? "stat_total" : "national_no";
        }
        var numericSort = sort != "name_zh" && sort != "name_en" && sort != "national_no";
        var desc = args.TryGetProperty("desc", out var dv)
            ? (dv.ValueKind == JsonValueKind.True || (dv.ValueKind == JsonValueKind.String && dv.GetString() == "true"))
            : numericSort || noFilter;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        var where = new List<string>();
        if (!string.IsNullOrWhiteSpace(q))
        {
            where.Add("(name_zh LIKE @q OR name_en LIKE @q OR name_ja LIKE @q OR CAST(national_no AS TEXT)=@q)");
            cmd.Parameters.AddWithValue("@q", $"%{q.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(type))
        {
            var i = 0;
            foreach (var t in type.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                where.Add($"types LIKE @t{i}");
                cmd.Parameters.AddWithValue($"@t{i}", $"%{t.Trim()}%");
                i++;
            }
        }
        if (gen > 0)
        {
            where.Add("gen=@gen");
            cmd.Parameters.AddWithValue("@gen", gen);
        }
        var whereSql = where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "";

        cmd.CommandText = $"SELECT COUNT(*) FROM pokemon {whereSql}";
        var total = Convert.ToInt32(cmd.ExecuteScalar());

        cmd.CommandText = $@"SELECT national_no, name_zh, name_en, types, hp, attack, defense, sp_attack, sp_defense, speed, stat_total
                             FROM pokemon {whereSql}
                             ORDER BY {sort} {(desc ? "DESC" : "ASC")}, national_no LIMIT @lim";
        cmd.Parameters.AddWithValue("@lim", limit);
        var rows = new List<string>();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
                rows.Add($"#{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}) [{r.GetString(3)}] HP{r.GetInt32(4)} 攻{r.GetInt32(5)} 防{r.GetInt32(6)} 特攻{r.GetInt32(7)} 特防{r.GetInt32(8)} 速{r.GetInt32(9)} 合计{r.GetInt32(10)}");
        if (rows.Count == 0) return "无结果";
        return $"共 {total} 只符合，按 {sort} {(desc ? "降序" : "升序")} 显示前 {rows.Count}:\n" + string.Join("\n", rows);
    }

    // ---- 2. get_pokemon ----
    internal string ToolGetPokemon(JsonElement args)
    {
        using var conn = Open();
        var no = ResolvePokemonNo(conn, args);
        if (no <= 0) return "未找到该宝可梦";
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT name_zh, name_en, name_ja, types, gen, hp, attack, defense, sp_attack, sp_defense, speed, stat_total,
                                   height_cm, weight_kg, color, category, catch_rate, description, detail_json
                            FROM pokemon WHERE national_no=@no";
        cmd.Parameters.AddWithValue("@no", no);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "未找到该宝可梦";

        string zh = r.GetString(0), en = r.GetString(1), ja = r.IsDBNull(2) ? "" : r.GetString(2), types = r.GetString(3);
        int gen = r.GetInt32(4);
        int[] st = { r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9), r.GetInt32(10) };
        var detail = JsonDocument.Parse(r.GetString(18)).RootElement;

        var sb = new StringBuilder();
        sb.Append($"#{no} {zh}({en}/{ja}) [{types}] 第{gen}世代");
        if (!r.IsDBNull(15) && !string.IsNullOrEmpty(r.GetString(15))) sb.Append($" | {r.GetString(15)}");
        if (!r.IsDBNull(14) && !string.IsNullOrEmpty(r.GetString(14))) sb.Append($" 颜色:{r.GetString(14)}");
        sb.AppendLine();

        int speedRank;
        using (var c2 = conn.CreateCommand())
        {
            c2.CommandText = "SELECT COUNT(*)+1 FROM pokemon WHERE speed > @s";
            c2.Parameters.AddWithValue("@s", st[5]);
            speedRank = Convert.ToInt32(c2.ExecuteScalar());
        }
        sb.AppendLine($"种族值: HP{st[0]} 攻{st[1]} 防{st[2]} 特攻{st[3]} 特防{st[4]} 速{st[5]} 合计{r.GetInt32(11)}（速度排名 {speedRank}/1025）");
        if (!r.IsDBNull(12) && r.GetDouble(12) > 0) sb.Append($"身高 {r.GetDouble(12):0.#}cm");
        if (!r.IsDBNull(13) && r.GetDouble(13) > 0) sb.Append($" 体重 {r.GetDouble(13):0.#}kg");
        if (!r.IsDBNull(16) && !string.IsNullOrEmpty(r.GetString(16))) sb.Append($" 捕获率 {r.GetString(16)}");
        sb.AppendLine();

        // 特性（首个形态；支持 Name/NameEn 或 name/name_en 两种命名）
        if (detail.TryGetProperty("Forms", out var forms) && forms.GetArrayLength() > 0 &&
            forms[0].TryGetProperty("Abilities", out var abs) && abs.GetArrayLength() > 0)
        {
            var common = new List<string>();
            var hidden = new List<string>();
            foreach (var a in abs.EnumerateArray())
            {
                var nm = PStr(a, "Name") ?? PStr(a, "name") ?? "";
                var enAb = PStr(a, "NameEn") ?? PStr(a, "name_en") ?? "";
                var label = nm + (enAb == "" ? "" : $"({enAb})");
                var isHidden = (PStr(a, "IsHidden") ?? PStr(a, "is_hidden")) == "true" ||
                               (a.TryGetProperty("IsHidden", out var ih) && ih.ValueKind == JsonValueKind.True) ||
                               (a.TryGetProperty("is_hidden", out var ih2) && ih2.ValueKind == JsonValueKind.True);
                (isHidden ? hidden : common).Add(label);
            }
            var line = "特性: " + Join(common);
            if (hidden.Count > 0) line += " | 隐藏: " + Join(hidden);
            sb.AppendLine(line);
        }

        // 属性相克：用 typechart 对本属性行现算，不依赖 detail_json
        try
        {
            var chart = _chart.Value.GetProperty("chart");
            var zhMap = _chart.Value.GetProperty("zh");
            var defEn = types.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => ToEn(zhMap, t.Trim())).ToList();
            var weak = new List<string>();
            var resist = new List<string>();
            var immune = new List<string>();
            foreach (var p in zhMap.EnumerateObject())
            {
                double m = 1.0;
                foreach (var d in defEn)
                    if (chart.TryGetProperty(p.Name, out var row) && row.TryGetProperty(d, out var v)) m *= v.GetDouble();
                var zhn = p.Value.GetString() ?? "";
                if (m >= 2) weak.Add(m >= 4 ? $"{zhn}×4" : $"{zhn}×2");
                else if (m == 0) immune.Add(zhn);
                else if (m <= 0.5) resist.Add(m <= 0.25 ? $"{zhn}×0.25" : $"{zhn}×0.5");
            }
            sb.AppendLine($"受击相克: 弱 [{Join(weak)}] | 抗 [{Join(resist)}] | 免疫 [{Join(immune)}]");
        }
        catch { /* typechart 缺失时跳过 */ }

        // 形态（除首个形态外的种族值差异）
        if (detail.TryGetProperty("Stats", out var sts) && sts.GetArrayLength() > 1 &&
            detail.TryGetProperty("Forms", out var fms))
        {
            var statList = sts.EnumerateArray().ToList();
            var formLines = new List<string>();
            int fi = 0;
            foreach (var fm in fms.EnumerateArray())
            {
                if (fi > 0 && fi < statList.Count)
                {
                    var fn = PStr(fm, "Name") ?? PStr(fm, "name") ?? "";
                    var ft = "";
                    if (fm.TryGetProperty("Types", out var fty) || fm.TryGetProperty("types", out fty))
                        ft = string.Join(",", fty.EnumerateArray().Select(x => x.GetString()));
                    var dd = statList[fi].TryGetProperty("Data", out var dv) ? dv
                        : statList[fi].TryGetProperty("data", out var dv2) ? dv2 : default;
                    formLines.Add($"{fn}[{ft}] HP{JNum(dd, "Hp", "hp")} 攻{JNum(dd, "Attack", "attack")} 防{JNum(dd, "Defense", "defense")} 特攻{JNum(dd, "SpAttack", "sp_attack")} 特防{JNum(dd, "SpDefense", "sp_defense")} 速{JNum(dd, "Speed", "speed")}");
                }
                fi++;
            }
            if (formLines.Count > 0) sb.AppendLine("形态: " + string.Join(" | ", formLines.Take(6)));
        }

        // 招式汇总
        var (moveSummary, moveTop) = SummarizeMoves(detail);
        sb.AppendLine($"招式表: {moveSummary}");
        if (moveTop.Count > 0) sb.AppendLine("威力代表: " + string.Join(", ", moveTop));

        // 进化链（detail_json 常缺，回退读原始数据集）
        var evo = ReadRawField(conn, no, zh, "evolution_chains");
        if (evo != null) sb.AppendLine("进化: " + FormatEvolution(evo.Value));

        var desc = r.IsDBNull(17) ? "" : r.GetString(17);
        if (!string.IsNullOrEmpty(desc)) sb.AppendLine("图鉴: " + (desc.Length > 110 ? desc[..110] + "…" : desc));
        return sb.ToString().TrimEnd();
    }

    private static string? PStr(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int JNum(JsonElement el, params string[] keys)
    {
        if (el.ValueKind != JsonValueKind.Object) return 0;
        foreach (var k in keys)
            if (el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number) return v.GetInt32();
        return 0;
    }

    private static string Join(List<string> list) => list.Count == 0 ? "无" : string.Join(",", list);

    /// <summary>从原始数据集 JSON 读取 detail_json 缺失的字段（evolution_chains 等）。</summary>
    private JsonElement? ReadRawField(SqliteConnection conn, int no, string zh, string field)
    {
        try
        {
            var root = PokedexPaths.GetDataRoot();
            var pokemonDir = Path.Combine(root, "pokemon");
            var file = Path.Combine(pokemonDir, $"{no:D4}-{zh}.json");
            if (!System.IO.File.Exists(file))
            {
                var any = Directory.GetFiles(pokemonDir, $"{no:D4}-*.json").FirstOrDefault();
                if (any == null) return null;
                file = any;
            }
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(file));
            if (doc.RootElement.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0)
                return v.Clone();
        }
        catch { }
        return null;
    }

    private static string FormatEvolution(JsonElement chains)
    {
        var parts = new List<string>();
        foreach (var chain in chains.EnumerateArray())
        {
            var steps = new List<string>();
            foreach (var e in chain.EnumerateArray())
            {
                var nm = PStr(e, "name") ?? PStr(e, "Name") ?? "?";
                var cond = PStr(e, "text") ?? PStr(e, "Text");
                steps.Add(steps.Count == 0 ? nm : $"{nm}({cond})");
            }
            if (steps.Count > 1) parts.Add(string.Join(" → ", steps));
        }
        return parts.Count == 0 ? "无进化" : string.Join("；", parts);
    }

    /// <summary>取招式列表元素：兼容「扁平 MoveEntry 数组」（导入器产物）与「分组 {Form, Data} 数组」（脚本产物）两种形状。</summary>
    private static List<JsonElement> EntriesOf(JsonElement detail, string key)
    {
        var list = new List<JsonElement>();
        if (detail.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray())
            {
                if (PStr(e, "Name") != null || PStr(e, "name") != null)
                {
                    list.Add(e);
                    continue;
                }
                if ((e.TryGetProperty("Data", out var d) || e.TryGetProperty("data", out d)) && d.ValueKind == JsonValueKind.Array)
                    foreach (var m in d.EnumerateArray()) list.Add(m);
            }
        return list;
    }

    private static (string summary, List<string> top) SummarizeMoves(JsonElement detail)
    {
        var learn = EntriesOf(detail, "LearnableMoves");
        var machine = EntriesOf(detail, "MachineMoves");
        var egg = EntriesOf(detail, "EggMoves");

        var moves = new List<(string Name, string Type, string Cat, int Power)>();
        foreach (var m in learn.Concat(machine))
        {
            var name = PStr(m, "Name") ?? PStr(m, "name");
            var pw = PStr(m, "Power") ?? PStr(m, "power");
            if (name != null && int.TryParse(pw, out var power) && power > 0)
                moves.Add((name, PStr(m, "Type") ?? PStr(m, "type") ?? "",
                    PStr(m, "Category") ?? PStr(m, "category") ?? "", power));
        }
        var top = moves.Distinct().OrderByDescending(m => m.Power).Take(6)
            .Select(m => $"{m.Name}({m.Type}·{m.Cat}·{m.Power})").ToList();
        return ($"升级{learn.Count} / 招式学习器{machine.Count} / 遗传{egg.Count}", top);
    }

    // ---- 3/4. 招式 ----
    internal string ToolSearchMove(JsonElement args)
    {
        var q = (S(args, "q") ?? "").Trim();

        if (_reference?.Moves.Available == true)
        {
            var page = _reference.Moves.Search(new MoveQuery { Q = q, PageSize = 6 });
            bool NameHit(MoveReference m)
                => m.NameZh.Contains(q, StringComparison.OrdinalIgnoreCase)
                || m.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || m.NameJa.Contains(q, StringComparison.OrdinalIgnoreCase);
            var items = page.Items.Where(NameHit).ToList();
            if (items.Count == 0) items = page.Items.Take(6).ToList();
            if (items.Count > 0)
                return string.Join("\n", items.Select(m =>
                {
                    var effect = m.AdditionalEffect ?? m.ShortEffect ?? "";
                    effect = effect.Replace("\n", " ");
                    if (effect.Length > 90) effect = effect[..90] + "…";
                    return $"No.{m.No} {m.NameZh}({m.NameEn}) [{m.Type}·{m.Category}] 威力:{m.PowerText} 命中:{m.AccuracyText} PP:{m.PpText}" +
                           (effect == "" ? "" : " — " + effect);
                }));
        }

        using var conn = Open();
        List<string> Query(string pattern)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"SELECT move_no, name_zh, name_en, type, category, power, accuracy, description
                                FROM moves WHERE (name_zh LIKE @q OR name_en LIKE @q) AND move_no >= 1 ORDER BY move_no LIMIT 6";
            cmd.Parameters.AddWithValue("@q", pattern);
            var rows = new List<string>();
            using (var r = cmd.ExecuteReader())
                while (r.Read())
                {
                    var desc = r.IsDBNull(7) ? "" : r.GetString(7);
                    rows.Add($"No.{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}) [{r.GetString(3)}·{r.GetString(4)}] 威力:{(r.IsDBNull(5) ? "-" : r.GetString(5))} 命中:{(r.IsDBNull(6) ? "-" : r.GetString(6))}" +
                             (desc == "" ? "" : " — " + (desc.Length > 50 ? desc[..50] + "…" : desc)));
                }
            return rows;
        }

        // 先整串查；小模型常把中英文混在一起（如「喷射火焰 Fire Blast」），无结果时拆词重试
        var result = Query($"%{q}%");
        if (result.Count == 0 && q.Contains(' '))
            foreach (var token in q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct())
            {
                result = Query($"%{token}%");
                if (result.Count > 0) break;
            }
        return result.Count > 0 ? string.Join("\n", result) : "无结果（提示：q 请用纯中文名或纯英文名，如「十万伏特」或「thunderbolt」）";
    }

    internal string ToolGetMove(JsonElement args)
    {
        var no = I(args, "no", 0);
        var name = S(args, "name");
        if (no <= 0 && name == null) return "需要 no（招式编号）或 name（招式名）";

        if (_reference?.Moves.Available == true)
        {
            var move = no > 0 ? _reference.Moves.Get(no) : _reference.Moves.Resolve(name);
            if (move != null) return FormatMove(move);
        }

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = no > 0
            ? @"SELECT move_no, name_zh, name_en, name_ja, type, category, power, accuracy, pp, description, effect_json, generation
                FROM moves WHERE move_no=@no LIMIT 1"
            : @"SELECT move_no, name_zh, name_en, name_ja, type, category, power, accuracy, pp, description, effect_json, generation
                FROM moves WHERE move_no > 0 AND (name_zh LIKE @name OR name_en LIKE @name) ORDER BY move_no LIMIT 1";
        cmd.Parameters.AddWithValue("@no", no);
        cmd.Parameters.AddWithValue("@name", $"%{name ?? ""}%");
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "未找到该招式";
        var sb = new StringBuilder();
        sb.Append($"No.{r.GetInt32(0)} {r.GetString(1)}({r.GetString(2)}/{r.GetString(3)}) [{r.GetString(4)}·{r.GetString(5)}]");
        sb.Append($" 威力:{(r.IsDBNull(6) ? "-" : r.GetString(6))} 命中:{(r.IsDBNull(7) ? "-" : r.GetString(7))} PP:{(r.IsDBNull(8) ? "-" : r.GetString(8))} 第{r.GetInt32(11)}世代");
        var desc = r.IsDBNull(9) ? "" : r.GetString(9);
        if (desc != "") sb.Append("\n效果: ").Append(desc);
        if (!r.IsDBNull(10))
        {
            try
            {
                var tags = JsonSerializer.Deserialize<List<string>>(r.GetString(10));
                if (tags is { Count: > 0 }) sb.Append("\n标签: ").Append(string.Join("、", tags));
            }
            catch { }
        }
        return sb.ToString();
    }

    private static string FormatMove(MoveReference move)
    {
        var sb = new StringBuilder();
        sb.Append($"No.{move.No} {move.NameZh}({move.NameEn}/{move.NameJa}) [{move.Type}·{move.Category}]");
        var pp = move.Pp > 0 ? move.Pp.ToString() : move.PpText;
        sb.Append($" 威力:{move.PowerText} 命中:{move.AccuracyText} PP:{pp}");
        if (move.PpMax != null) sb.Append($"/{move.PpMax}");
        if (move.Generation != null) sb.Append($" 第{move.Generation}世代");
        if (!string.IsNullOrWhiteSpace(move.Range)) sb.Append("\n范围: ").Append(move.Range);
        var effect = move.AdditionalEffect ?? move.ShortEffect;
        if (!string.IsNullOrWhiteSpace(effect)) sb.Append("\n效果: ").Append(effect);
        if (!string.IsNullOrWhiteSpace(move.Details)) sb.Append("\n机制: ").Append(move.Details);
        if (!string.IsNullOrWhiteSpace(move.MoveChanges)) sb.Append("\n版本变化: ").Append(move.MoveChanges);
        if (move.EffectFlags.Count > 0) sb.Append("\n判定: ").Append(string.Join("、", move.EffectFlags));
        if (move.Holders.Total > 0) sb.Append("\n可学习宝可梦: ").Append(move.Holders.Total).Append(" 条（按来源分组）");
        return sb.ToString();
    }

    // ---- 5. 特性 ----
    private static Lazy<List<(string Zh, string Ja, string En, string Desc)>>? _abilities;

    internal string ToolSearchAbility(JsonElement args)
    {
        var query = (S(args, "q") ?? "").Trim();
        if (_reference?.Abilities.Available == true)
        {
            var page = _reference.Abilities.Search(new AbilityQuery { Q = query, PageSize = 6 });
            if (page.Total > 0)
                return string.Join("\n", page.Items.Select(a =>
                {
                    var text = a.Introduction ?? a.Description ?? "";
                    var effect = string.IsNullOrWhiteSpace(a.Effect) ? "" : " | 机制: " + a.Effect.Replace("\n", " ");
                    if (text.Length > 80) text = text[..80] + "…";
                    if (effect.Length > 120) effect = effect[..120] + "…";
                    return $"{a.NameZh}({a.NameEn}): {text}{effect}";
                }));
        }

        if (_abilities == null)
        {
            string? path = null;
            try { path = Path.Combine(RuntimePaths.DataRoot(), "ability_list.json"); }
            catch { path = null; }
            if (path == null || !System.IO.File.Exists(path)) return "特性数据文件不存在";
            var list = new List<(string Zh, string Ja, string En, string Desc)>();
            var arr = JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement;
            foreach (var a in arr.EnumerateArray())
                list.Add((
                    PStr(a, "name_zh") ?? "",
                    PStr(a, "name_ja") ?? "",
                    PStr(a, "name_en") ?? "",
                    PStr(a, "description") ?? ""));
            _abilities = new Lazy<List<(string Zh, string Ja, string En, string Desc)>>(() => list);
        }
        var q = (S(args, "q") ?? "").Trim();
        var hits = _abilities.Value
            .Where(a => q == "" || a.Zh.Contains(q) || a.Ja.Contains(q) || a.En.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Desc.Contains(q))
            .Take(6)
            .Select(a => $"{a.Zh}({a.En}): {a.Desc}");
        var arr2 = hits.ToList();
        return arr2.Count > 0 ? string.Join("\n", arr2) : "无结果";
    }

    // ---- 6. 伤害 ----
    internal string ToolCalcDamage(JsonElement args)
    {
        using var conn = Open();
        var atkNo = 0;
        if (args.TryGetProperty("attackerNo", out var av) && av.TryGetInt32(out var a1)) atkNo = a1;
        else if (args.TryGetProperty("attackerName", out _)) atkNo = ResolveByName(conn, S(args, "attackerName"));
        var defNo = 0;
        if (args.TryGetProperty("defenderNo", out var dvv) && dvv.TryGetInt32(out var d1)) defNo = d1;
        else if (args.TryGetProperty("defenderName", out _)) defNo = ResolveByName(conn, S(args, "defenderName"));
        var moveNo = 0;
        if (args.TryGetProperty("moveNo", out var mv) && mv.TryGetInt32(out var m1)) moveNo = m1;
        else if (args.TryGetProperty("moveName", out _)) moveNo = ResolveMoveNo(conn, S(args, "moveName"));
        if (atkNo == 0 || defNo == 0 || moveNo == 0)
            return "需要攻击方与防御方（编号 no 或名字）以及招式（编号或名字）";

        var level = I(args, "level", 50);
        var req = new BattleController.DamageRequest
        {
            AttackerNo = atkNo,
            DefenderNo = defNo,
            MoveNo = moveNo,
            Level = level,
            DefenderLevel = I(args, "defenderLevel", level),
            Crit = B(args, "crit"),
            AttackerBurned = B(args, "burned"),
            AtkBoost = Math.Clamp(I(args, "atkBoost", 0), -6, 6),
            SpaBoost = Math.Clamp(I(args, "spaBoost", 0), -6, 6),
            DefBoost = Math.Clamp(I(args, "defBoost", 0), -6, 6),
            SpdBoost = Math.Clamp(I(args, "spdBoost", 0), -6, 6),
            Weather = S(args, "weather"),
            Terrain = S(args, "terrain"),
            Item = S(args, "item"),
            Ability = S(args, "ability"),
            Nature = S(args, "nature"),
            AtkSp = SpDict(args, "atkSp"),
            DefSp = SpDict(args, "defSp"),
        };
        var res = BattleController.DamageCore(conn, req);
        if (res == null) return "宝可梦或招式不存在（变化招式不参与伤害计算）";
        var j = (JsonElement)JsonSerializer.SerializeToElement(res);
        var mods = string.Join(",", j.GetProperty("mods").EnumerateArray().Select(x => x.GetString()));
        return $"{j.GetProperty("effectivenessText").GetString()}: {j.GetProperty("attackerName").GetString()} 用 {j.GetProperty("move").GetString()} 打 {j.GetProperty("defenderName").GetString()}" +
               $" 伤害 {j.GetProperty("minDamage").GetInt32()}~{j.GetProperty("maxDamage").GetInt32()}" +
               $"（对方 HP{j.GetProperty("defenderMaxHp").GetDouble():0} 的 {j.GetProperty("hpPercentMin").GetDouble()}%~{j.GetProperty("hpPercentMax").GetDouble()}%）" +
               (mods == "" ? "" : $" 修正[{mods}]") +
               (j.GetProperty("guaranteedKo").GetBoolean() ? " 必定一击倒地" : j.GetProperty("possibleKo").GetBoolean() ? " 有概率一击倒地" : "");
    }

    // ---- 7. 打击面 ----
    internal string ToolCalcCoverage(JsonElement args)
    {
        using var conn = Open();
        var atkNo = args.TryGetProperty("attackerNo", out var an) && an.TryGetInt32(out var a2) && a2 > 0
            ? a2
            : ResolvePokemonNo(conn, args);
        if (atkNo <= 0) return "未找到攻击方";

        var moveNos = new List<int>();
        var unknownNames = new List<string>();
        if (args.TryGetProperty("moveNos", out var mns) && mns.ValueKind == JsonValueKind.Array)
            foreach (var m in mns.EnumerateArray())
                if (m.TryGetInt32(out var mn)) moveNos.Add(mn);
        // 也接受按名字传招式：moveNames 数组或逗号分隔字符串
        var names = new List<string>();
        if (args.TryGetProperty("moveNames", out var mnEls) && mnEls.ValueKind == JsonValueKind.Array)
            foreach (var m in mnEls.EnumerateArray())
                if (m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString())) names.Add(m.GetString()!.Trim());
        if (args.TryGetProperty("moveNames", out var mnStr) && mnStr.ValueKind == JsonValueKind.String)
            names.AddRange((mnStr.GetString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()));
        foreach (var nm in names)
        {
            var resolved = ResolveMoveNo(conn, nm);
            if (resolved > 0) moveNos.Add(resolved);
            else unknownNames.Add(nm);
        }
        moveNos = moveNos.Distinct().Take(4).ToList();
        if (moveNos.Count == 0)
            return "需要 moveNos 或 moveNames（最多4个招式）；可先用 get_pokemon 或 search_move 查到编号再调用" +
                   (unknownNames.Count > 0 ? "。以下名字未识别: " + string.Join("、", unknownNames) : "");

        var level = I(args, "level", 50);

        // 缓存命中直接返回（写入见方法末尾；数据更新时会统一清空）
        var cacheKey = PokemonDex.Core.Store.DerivedStore.CoverageKey("ai", atkNo, string.Join(",", moveNos), level);
        string? cached = null;
        try { cached = _derived.GetCoverage(cacheKey); } catch { }
        if (!string.IsNullOrEmpty(cached)) return cached;

        // 预载攻击方与各招式，一次性载入全部目标，之后循环纯内存计算——
        // 原实现对 1025 只目标 × 每招都重新查攻方/招式/目标三张表，一次调用上万次查询
        var attacker = BattleController.LoadPoke(conn, atkNo);
        var moves = new List<(int No, string Name, BattleController.MoveRow Row)>();
        foreach (var mno in moveNos)
        {
            var m = BattleController.LoadMove(conn, mno);
            if (m != null && m.Value.Power > 0) moves.Add((mno, m.Value.Name, m.Value));
        }
        if (moves.Count == 0) return "招式都不存在或为变化招式（威力0），无法计算打击面";

        var defenders = new List<(int No, string Name, string Types, BattleController.PokeRow Row)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT national_no, name_zh, types, hp, attack, defense, sp_attack, sp_defense, speed FROM pokemon ORDER BY national_no";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                defenders.Add((r.GetInt32(0), r.GetString(1), r.GetString(2),
                    new BattleController.PokeRow(r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8))));
        }

        var targets = new List<(int No, string Name, string Types, string Move, double MinPct, double MaxPct, double Eff, bool Gko, bool Pko)>();
        foreach (var d in defenders)
        {
            if (d.No == atkNo) continue;
            (string Move, double MinPct, double MaxPct, double Eff, bool Gko, bool Pko)? best = null;
            foreach (var (mno2, _, mrow) in moves)
            {
                var req = new BattleController.DamageRequest { AttackerNo = atkNo, DefenderNo = d.No, MoveNo = mno2, Level = level, DefenderLevel = level };
                var res = BattleController.DamageCore(req, mrow, attacker, d.Row);
                if (res == null) continue;
                var j = (JsonElement)JsonSerializer.SerializeToElement(res);
                var maxHp = j.GetProperty("defenderMaxHp").GetDouble();
                if (maxHp <= 0) continue;
                var minP = Math.Round(j.GetProperty("minDamage").GetDouble() / maxHp * 100, 1);
                var maxP = Math.Round(j.GetProperty("maxDamage").GetDouble() / maxHp * 100, 1);
                if (best == null || maxP > best.Value.MaxPct)
                    best = (j.GetProperty("move").GetString() ?? "", minP, maxP,
                        j.GetProperty("effectiveness").GetDouble(),
                        j.GetProperty("guaranteedKo").GetBoolean(), j.GetProperty("possibleKo").GetBoolean());
            }
            if (best != null)
                targets.Add((d.No, d.Name, d.Types, best.Value.Move, best.Value.MinPct, best.Value.MaxPct, best.Value.Eff, best.Value.Gko, best.Value.Pko));
        }
        if (targets.Count == 0) return "没有可计算的目标";

        var x2 = targets.Count(t => t.Eff >= 2);
        var immune = targets.Where(t => t.Eff == 0).ToList();
        var ohko = targets.Count(t => t.Gko);
        var maybe = targets.Count(t => t.Pko && !t.Gko);
        var twoHit = targets.Count(t => t.MaxPct >= 50);
        var sorted = targets.OrderByDescending(t => t.MaxPct).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"打击面（{level}级、无努力无性格修正；检查 {targets.Count} 只目标；招式: {string.Join("/", moves.Select(m => m.Name))}）:");
        sb.AppendLine($"效果拔群 {x2} 只 | 一击必杀 {ohko} 只 | 可能一击 {maybe} 只 | 两击内可倒 {twoHit} 只 | 完全无效 {immune.Count} 只");
        sb.AppendLine("打得最疼的目标:");
        foreach (var t in sorted.Take(8))
            sb.AppendLine($"  #{t.No} {t.Name}[{t.Types}] 用{t.Move} {t.MinPct}%~{t.MaxPct}%" + (t.Gko ? " 必杀" : t.Pko ? " 可能必杀" : ""));
        if (immune.Count > 0)
            sb.AppendLine("完全无效: " + string.Join("、", immune.Take(8).Select(t => $"{t.Name}#{t.No}")) + (immune.Count > 8 ? " 等" : ""));
        var result = sb.ToString().TrimEnd();

        // 结果持久化：数据更新时统一清空，下次同参查询直接命中
        try { _derived.SetCoverage(cacheKey, result); } catch { }
        return result;
    }


    /// <summary>解析 SP 对象（hp/atk/def/spa/spd/spe → 0..32）。</summary>
    private static Dictionary<string, int>? SpDict(JsonElement args, string prop)
    {
        if (!args.TryGetProperty(prop, out var v) || v.ValueKind != JsonValueKind.Object) return null;
        var d = new Dictionary<string, int>();
        foreach (var p in v.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var i))
                d[p.Name] = Math.Clamp(i, 0, 32);
        return d;
    }

    // ---- 8. 速度线 ----
    /// <summary>冠军双打速度线：优先 championslab 官方数据（346 条，IV31/50 级），缺失时用公式估算。</summary>
    internal string ToolSpeedTiers(JsonElement args)
    {
        using var conn = Open();
        var no = ResolvePokemonNo(conn, args);
        if (no <= 0) return "未找到该宝可梦";
        var zh = NameOf(conn, no);

        var meta = DataFile("clab", "meta.json");
        if (meta != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(meta));
                if (doc.RootElement.TryGetProperty("speedTiers", out var st) && st.TryGetProperty("rows", out var rows))
                {
                    // 两轮匹配：先跳过 Mega 行（与基础形态同编号），找不到才允许 Mega
                    foreach (var allowMega in new[] { false, true })
                        foreach (var r in rows.EnumerateArray())
                        {
                            var en = r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                            if (!allowMega && en.StartsWith("Mega ", StringComparison.OrdinalIgnoreCase)) continue;
                            var hit = LookupEn(conn, en);
                            if (hit == null || hit.Value.No != no) continue;
                            string G(string k)
                            {
                                if (!r.TryGetProperty(k, out var v)) return "";
                                if (v.ValueKind == JsonValueKind.Number) return v.GetDouble().ToString();
                                return v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                            }
                            var sb = new StringBuilder();
                            sb.AppendLine(zh + " 冠军双打速度线（championslab · 50级 · IV31）：");
                            sb.AppendLine("  种族速度 " + G("base") + " ｜ 分级 " + G("tier"));
                            sb.AppendLine("  +性格满SP " + G("plusNature") + " ｜ 满SP " + G("neutral")
                                + " ｜ 无SP " + G("uninvested") + " ｜ -性格无SP " + G("minusNature"));
                            sb.AppendLine("  讲究围巾(+性格满SP) " + G("scarfPlus") + " ｜ 讲究围巾(满SP) " + G("scarf"));
                            return sb.ToString().TrimEnd();
                        }
                }
            }
            catch { /* 落到公式估算 */ }
        }

        // 公式估算（championslab 数据缺失时的兜底）
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT speed FROM pokemon WHERE national_no=@no";
        cmd.Parameters.AddWithValue("@no", no);
        var o = cmd.ExecuteScalar();
        if (o == null) return "未找到该宝可梦";
        var baseSpeed = Convert.ToInt32(o);
        int rank;
        using (var c2 = conn.CreateCommand())
        {
            c2.CommandText = "SELECT COUNT(*)+1 FROM pokemon WHERE speed > @s";
            c2.Parameters.AddWithValue("@s", baseSpeed);
            rank = Convert.ToInt32(c2.ExecuteScalar());
        }
        int neutral = stat(baseSpeed, 32), uninv = stat(baseSpeed, 0);
        return zh + " 种族速度 " + baseSpeed + "（全图鉴第 " + rank + "/1025）\n" +
               "50级速度线(Champions): +性格满SP " + (int)Math.Floor(neutral * 1.1) + " | 满SP " + neutral +
               " | 无SP " + uninv + " | -性格无SP " + (int)Math.Floor(uninv * 0.9) + "\n" +
               "（championslab 官方速度线数据未生成，此为公式估算）";

        static int stat(int b, int sp) => (int)Math.Floor((2.0 * b + 31 + sp * 2) * 50 / 100.0) + 5;
    }

    // ---- 9. 相性 ----
    internal string ToolTypeEffect(JsonElement args)
    {
        var atk = S(args, "atkType") ?? "";
        var defs = new List<string>();
        if (args.TryGetProperty("defTypes", out var dt) && dt.ValueKind == JsonValueKind.Array)
            foreach (var x in dt.EnumerateArray()) defs.Add(x.GetString() ?? "");
        if (defs.Count == 0 && S(args, "defType") is { Length: > 0 } d1) defs.Add(d1);
        if (atk == "" || defs.Count == 0) return "需要 atkType 与 defTypes";
        var chart = _chart.Value.GetProperty("chart");
        var zhMap = _chart.Value.GetProperty("zh");
        var en = ToEn(zhMap, atk);
        double m = 1.0;
        foreach (var def in defs)
        {
            var den = ToEn(zhMap, def);
            if (chart.TryGetProperty(en, out var row) && row.TryGetProperty(den, out var v)) m *= v.GetDouble();
        }
        return $"{atk} → [{string.Join(",", defs)}] 倍数: x{m}";
    }

    private static string ToEn(JsonElement zhMap, string typeZh)
    {
        foreach (var p in zhMap.EnumerateObject())
            if (p.Value.GetString() == typeZh) return p.Name;
        return typeZh;
    }

    private static JsonElement LoadChart()
    {
        var path = RuntimePaths.TypeChartPath();
        if (path == null) throw new FileNotFoundException("typechart.json 未找到");
        return JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement.Clone();
    }

    // ------------------------------------------------------------------
    // 10. 对战使用数据（双打口径）
    // ------------------------------------------------------------------

    /// <summary>定位缓存目录下的抓取产物（与控制器/前端共用同一份文件）。</summary>
    private static string? DataFile(params string[] parts) => RuntimePaths.CacheFile(parts);

    private static string NameOf(SqliteConnection conn, int no)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh FROM pokemon WHERE national_no=@n";
        cmd.Parameters.AddWithValue("@n", no);
        return cmd.ExecuteScalar()?.ToString() ?? ("#" + no);
    }

    /// <summary>
    /// 取某只宝可梦的双打使用数据：招式/道具/性格/特性使用率与常见队友。
    /// 数据源优先级与前端一致：championslab 双打 → HOME 双打 → op.gg 单打（兜底）。
    /// </summary>
    internal string ToolGetUsage(JsonElement args)
    {
        using var conn = Open();
        var no = ResolvePokemonNo(conn, args);
        if (no <= 0) return "未找到该宝可梦";
        var zh = NameOf(conn, no);
        var form = I(args, "form", 0);

        // 1) championslab 推荐配置（官方口径，含 Stat Points，已翻译成中文）
        var clabEntry = ClabStore.FindRoster(no);
        if (clabEntry is not null)
        {
            var e = clabEntry.Value;
            var setArr = e.TryGetProperty("sets", out var sa) && sa.ValueKind == JsonValueKind.Array ? sa : default;
            if (setArr.ValueKind == JsonValueKind.Array && setArr.GetArrayLength() > 0)
            {
                var sb = new StringBuilder();
                var nameEn = e.TryGetProperty("nameEn", out var ne) ? ne.GetString() : "";
                sb.AppendLine(zh + (nameEn == "" ? "" : "(" + nameEn + ")") + " 冠军推荐配置（championslab · 双打）：");
                if (e.TryGetProperty("tier", out var tier) && tier.ValueKind == JsonValueKind.String)
                    sb.AppendLine("  分级 " + tier.GetString()
                        + (e.TryGetProperty("usageRate", out var ur) && ur.ValueKind == JsonValueKind.Number
                            ? " ｜ 使用率 " + ur.GetDouble() + "%" : ""));
                foreach (var st in setArr.EnumerateArray())
                    sb.AppendLine("  " + ClabStore.FormatSetText(conn, st));
                return sb.ToString().TrimEnd();
            }
        }

        var home = DataFile("home", "usage_41_1.json");
        if (home != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(home));
                if (doc.RootElement.TryGetProperty(no + "-" + form, out var entry))
                    return FormatUsage(zh, entry, "双打（HOME 第41赛季）");
            }
            catch { /* 落到下一个源 */ }
        }

        var opgg = DataFile("home", "opgg_usage_by_no.json");
        if (opgg != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(opgg));
                if (doc.RootElement.TryGetProperty(no.ToString(), out var entry))
                    return FormatUsage(zh, entry, "单打（op.gg，仅兜底）");
            }
            catch { /* 无数据 */ }
        }

        return zh + " 暂无对战使用数据（可先到设置页一键更新数据）";
    }

    private static string FormatSet(JsonElement set)
    {
        string S2(string k) => set.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var parts = new List<string>();
        var name = S2("name");
        if (name != "") parts.Add(name);
        if (set.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Number) parts.Add("使用率" + u.GetDouble() + "%");
        if (S2("item") != "") parts.Add("道具 " + S2("item"));
        if (S2("ability") != "") parts.Add("特性 " + S2("ability"));
        if (S2("nature") != "") parts.Add("性格 " + S2("nature"));
        var line = string.Join(" | ", parts);
        if (set.TryGetProperty("moves", out var mv) && mv.ValueKind == JsonValueKind.Array)
        {
            var ms = mv.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToList();
            if (ms.Count > 0) line += "  招式: " + string.Join("/", ms);
        }
        if (set.TryGetProperty("sp", out var sp) && sp.ValueKind == JsonValueKind.Object)
        {
            var sps = sp.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number && p.Value.GetInt32() > 0)
                .Select(p => p.Name + p.Value.GetInt32()).ToList();
            if (sps.Count > 0) line += "  SP: " + string.Join(" ", sps);
        }
        return line.Trim();
    }

    private static string FormatUsage(string zh, JsonElement entry, string source)
    {
        var sb = new StringBuilder();
        sb.AppendLine(zh + " 对战使用数据（" + source + "）：");

        void Block(string key, string title, int take)
        {
            if (!entry.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0) return;
            var items = new List<string>();
            foreach (var x in arr.EnumerateArray().Take(take))
            {
                var nm = x.TryGetProperty("name", out var n) ? n.GetString() : null;
                var val = x.TryGetProperty("val", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble()
                        : x.TryGetProperty("pct", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : (double?)null;
                if (nm == null) continue;
                items.Add(val == null ? nm : nm + " " + val + "%");
            }
            if (items.Count > 0) sb.AppendLine("  " + title + ": " + string.Join("、", items));
        }

        Block("moves", "招式使用率", 6);
        Block("items", "携带道具", 3);
        Block("abilities", "特性", 2);
        Block("natures", "性格", 3);
        // 不输出 tera：Pokémon Champions 没有太晶机制，HOME 抓取数据里的该字段对本项目是噪声

        if (entry.TryGetProperty("teamZh", out var team) && team.ValueKind == JsonValueKind.Array)
        {
            var names = team.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToList();
            if (names.Count > 0) sb.AppendLine("  常见队友: " + string.Join("、", names));
        }
        if (entry.TryGetProperty("partners", out var ps) && ps.ValueKind == JsonValueKind.Array)
        {
            var names = ps.EnumerateArray().Take(6)
                .Select(x => x.TryGetProperty("name", out var n) ? n.GetString() : null)
                .Where(x => x != null).ToList();
            if (names.Count > 0) sb.AppendLine("  常见搭档: " + string.Join("、", names));
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>英文名 → 中文名（championslab 只给英文名，直译会出错，必须查本地图鉴库）。</summary>
    private (int No, string NameZh)? LookupEn(SqliteConnection conn, string nameEn)
    {
        if (string.IsNullOrWhiteSpace(nameEn)) return null;
        var baseName = ChampionsController.BaseSpeciesEn(nameEn);
        var candidates = new List<string> { nameEn };
        if (!string.Equals(baseName, nameEn, StringComparison.OrdinalIgnoreCase)) candidates.Add(baseName);
        foreach (var cand in candidates)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT national_no, name_zh FROM pokemon WHERE LOWER(name_en)=@e ORDER BY national_no LIMIT 1";
            cmd.Parameters.AddWithValue("@e", cand.ToLowerInvariant());
            using var r = cmd.ExecuteReader();
            if (r.Read()) return (r.GetInt32(0), r.GetString(1));
        }
        using var like = conn.CreateCommand();
        like.CommandText = "SELECT national_no, name_zh FROM pokemon WHERE LOWER(name_en) LIKE @p ORDER BY national_no LIMIT 1";
        like.Parameters.AddWithValue("@p", baseName.ToLowerInvariant() + "%");
        using var lr = like.ExecuteReader();
        return lr.Read() ? (lr.GetInt32(0), lr.GetString(1)) : null;
    }

    /// <summary>双打使用率榜（前 N 名）：优先 championslab，回落 op.gg 双打榜。</summary>
    internal string ToolGetRanking(JsonElement args)
    {
        var top = Math.Clamp(I(args, "top", 15), 1, 50);
        var sb = new StringBuilder();

        var meta = DataFile("clab", "meta.json");
        if (meta != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(meta));
                if (doc.RootElement.TryGetProperty("rankings", out var rk) &&
                    rk.TryGetProperty("ladder", out var ladder) && ladder.ValueKind == JsonValueKind.Array)
                {
                    using var conn = Open();
                    sb.AppendLine("冠军双打使用率榜（championslab 官方天梯）：");
                    foreach (var x in ladder.EnumerateArray().Take(top))
                    {
                        var rank = x.TryGetProperty("rank", out var r) && r.TryGetInt32(out var ri) ? ri : 0;
                        var en = x.TryGetProperty("nameEn", out var n) ? n.GetString() ?? "" : "";
                        var hit = LookupEn(conn, en);
                        var usage = x.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : (double?)null;
                        var wr = x.TryGetProperty("winRate", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : (double?)null;
                        var displayZh = hit == null ? en : ChampionsController.FormNameZh(en, hit.Value.NameZh);
                        sb.AppendLine("  " + rank + ". " + displayZh + (hit == null ? "(" + en + ")" : "")
                            + (usage == null ? "" : " 使用率 " + usage + "%") + (wr == null ? "" : " 胜率 " + wr + "%"));
                    }
                    return sb.ToString().TrimEnd();
                }
            }
            catch { /* 回落 */ }
        }

        var opgg = DataFile("home", "opgg_double.json");
        if (opgg != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(opgg));
                if (doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                {
                    sb.AppendLine("冠军双打使用率榜（op.gg 双打）：");
                    foreach (var x in items.EnumerateArray().Take(top))
                    {
                        var rank = x.TryGetProperty("rank", out var r) && r.TryGetInt32(out var ri) ? ri : 0;
                        var nm = x.TryGetProperty("nameZh", out var n) ? n.GetString() : "?";
                        var types = x.TryGetProperty("types", out var t) ? t.GetString() : "";
                        sb.AppendLine("  " + rank + ". " + nm + (string.IsNullOrEmpty(types) ? "" : " [" + types + "]"));
                    }
                    return sb.ToString().TrimEnd();
                }
            }
            catch { /* 无数据 */ }
        }

        return "暂无排行榜数据（可先到设置页一键更新数据）";
    }
}
