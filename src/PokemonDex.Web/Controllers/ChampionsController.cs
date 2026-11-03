using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;

namespace PokemonDex.Web.Controllers;

/// <summary>
/// championslab.xyz（Pokémon Champions 权威双打站）数据端点。
///
/// 数据由 tools/clab_meta.py 与 tools/clab_pokedex.py 生成到 tools/cache/clab/；
/// 文件缺失时一律返回空结构（而不是 500），前端据此回落到旧数据源。
/// 站点口径：Doubles（Champions VGC）· Bring 6 Pick 4 · 50 级 · 无太晶。
/// </summary>
[ApiController]
[Route("api/battle")]
public class ChampionsController : ControllerBase
{
    private readonly string _connectionString;

    public ChampionsController()
    {
        _connectionString = PokedexPaths.GetConnectionString();
    }

    /// <summary>定位 tools/cache/clab 目录（与 PokemonController 读 champions.json 的方式一致）。</summary>
    internal static string? ClabDir() => RuntimePaths.CacheDir("clab");

    internal static JsonElement? ReadJson(string fileName)
    {
        var dir = ClabDir();
        if (dir == null) return null;
        var path = Path.Combine(dir, fileName);
        if (!System.IO.File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        catch { return null; }
    }

    /// <summary>
    /// 双打使用率榜。排名与使用率/胜率来自 championslab 的官方双打天梯；
    /// 中文名/属性/立绘从本地图鉴库补齐（英文名对不上时按前缀匹配）。
    /// </summary>
    [HttpGet("clab-rank")]
    public ActionResult ClabRank()
    {
        var meta = ReadJson("meta.json");
        if (meta is null || !meta.Value.TryGetProperty("rankings", out var rankings))
            return Ok(new { source = "championslab", items = Array.Empty<object>() });

        var ladder = rankings.TryGetProperty("ladder", out var l) && l.ValueKind == JsonValueKind.Array
            ? l
            : default;

        // rankingsExtra 提供首发率、上场率、前八率与平均名次；旧缓存可能没有这一段。
        var extraByName = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (meta.Value.TryGetProperty("rankingsExtra", out var extra) &&
            extra.TryGetProperty("ladder", out var extraLadder) &&
            extraLadder.ValueKind == JsonValueKind.Array)
        {
            foreach (var ex in extraLadder.EnumerateArray())
            {
                var key = ex.TryGetProperty("name", out var en) ? en.GetString() ?? "" : "";
                if (!string.IsNullOrEmpty(key)) extraByName[key] = ex;
            }
        }

        var items = new List<object>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        foreach (var row in ladder.EnumerateArray())
        {
            var nameEn = row.TryGetProperty("nameEn", out var ne) ? ne.GetString() ?? "" : "";
            var rank = row.TryGetProperty("rank", out var rk) && rk.TryGetInt32(out var r) ? r : items.Count + 1;
            var usage = row.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : (double?)null;
            var wr = row.TryGetProperty("winRate", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : (double?)null;

            double? Extra(string k) =>
                extraByName.TryGetValue(nameEn, out var ex) &&
                ex.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number
                    ? v.GetDouble()
                    : null;

            var hit = Lookup(conn, nameEn);
            var roster = RosterHit(nameEn);
            var no = hit?.No ?? roster?.No ?? 0;
            items.Add(new
            {
                rank,
                no,
                nameZh = FormNameZh(nameEn, hit?.NameZh ?? ""),
                nameEn,
                types = roster?.Types ?? hit?.Types ?? "",
                image = no > 0 ? "/img/dex/" + no + ".png" : "",
                usage,
                winRate = wr,
                bringRate = Extra("bringRate"),
                leadRate = Extra("leadRate"),
                topCutRate = Extra("topCutRate"),
                avgPlacement = Extra("avgPlacement"),
            });
        }

        return Ok(new
        {
            source = "championslab",
            updatedAt = meta.Value.TryGetProperty("updatedAt", out var up) ? up.GetString() : null,
            season = meta.Value.TryGetProperty("season", out var sn) ? sn.GetString() : null,
            items,
        });
    }

    private static readonly Dictionary<string, string> EnTypeZh = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NORMAL"] = "一般", ["FIRE"] = "火", ["WATER"] = "水", ["ELECTRIC"] = "电", ["GRASS"] = "草",
        ["ICE"] = "冰", ["FIGHTING"] = "格斗", ["POISON"] = "毒", ["GROUND"] = "地面", ["FLYING"] = "飞行",
        ["PSYCHIC"] = "超能力", ["BUG"] = "虫", ["ROCK"] = "岩石", ["GHOST"] = "幽灵", ["DRAGON"] = "龙",
        ["DARK"] = "恶", ["STEEL"] = "钢", ["FAIRY"] = "妖精",
    };

    private static readonly string[] FormPrefixes =
    {
        "Mega", "Primal", "Alolan", "Galarian", "Hisuian", "Paldean", "Eternal",
        "Heat", "Frost", "Wash", "Fan", "Mow", "Origin", "Therian", "Incarnate",
        "Crowned", "Eternamax", "Ultra", "Dusk", "Dawn", "Black", "White"
    };

    private static readonly string[] FormSuffixes =
    {
        "-Male", "-Female", "-M", "-F", "-Rapid-Strike", "-Single-Strike",
        "-Low-Key", "-High-Key", "-Dusk-Mane", "-Dawn-Wings", "-Crowned", "-Eternamax",
        "-Midday", "-Midnight", "-Dusk", "-Green", "-Blue", "-Yellow", "-White"
    };

    /// <summary>把 championslab 的英文形态名还原成基础物种英文名，用于匹配本地图鉴。</summary>
    internal static string BaseSpeciesEn(string nameEn)
    {
        var value = (nameEn ?? "").Trim();
        var paren = value.IndexOf('(');
        if (paren > 0) value = value[..paren].Trim();
        foreach (var prefix in FormPrefixes)
        {
            if (!value.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)) continue;
            value = value[(prefix.Length + 1)..].Trim();
            break;
        }
        if (value.Length > 2 && value[^2] == ' ' && value[^1] is 'X' or 'Y' or 'Z' or 'Ｘ' or 'Ｙ' or 'Ｚ')
            value = value[..^2].Trim();
        foreach (var suffix in FormSuffixes)
        {
            if (!value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            value = value[..^suffix.Length].Trim();
            break;
        }
        return value;
    }

    /// <summary>把英文形态名显示成中文：超级、地区形态、洛托姆家电、帕底亚肯泰罗等。</summary>
    internal static string FormNameZh(string nameEn, string baseZh)
    {
        if (string.IsNullOrWhiteSpace(baseZh)) return nameEn;
        var value = (nameEn ?? "").Trim();
        if (value.StartsWith("Mega ", StringComparison.OrdinalIgnoreCase))
        {
            var suffix = value.Length > 2 && value[^2] == ' ' && value[^1] is 'X' or 'Y' or 'Z'
                ? value[^1] switch { 'X' => "Ｘ", 'Y' => "Ｙ", _ => "Ｚ" }
                : "";
            return "超级" + baseZh + suffix;
        }
        if (value.StartsWith("Primal ", StringComparison.OrdinalIgnoreCase)) return "原始回归" + baseZh;
        if (value.StartsWith("Alolan ", StringComparison.OrdinalIgnoreCase)) return "阿罗拉" + baseZh;
        if (value.StartsWith("Galarian ", StringComparison.OrdinalIgnoreCase)) return "伽勒尔" + baseZh;
        if (value.StartsWith("Hisuian ", StringComparison.OrdinalIgnoreCase)) return "洗翠" + baseZh;
        if (value.StartsWith("Paldean ", StringComparison.OrdinalIgnoreCase))
        {
            if (value.Contains("(Blaze)", StringComparison.OrdinalIgnoreCase)) return baseZh + "（帕底亚·火炽种）";
            if (value.Contains("(Aqua)", StringComparison.OrdinalIgnoreCase)) return baseZh + "（帕底亚·水澜种）";
            return baseZh + "（帕底亚·斗战种）";
        }
        if (value.StartsWith("Eternal ", StringComparison.OrdinalIgnoreCase)) return baseZh + "（永恒之花）";
        if (value.StartsWith("Heat ", StringComparison.OrdinalIgnoreCase)) return "加热" + baseZh;
        if (value.StartsWith("Frost ", StringComparison.OrdinalIgnoreCase)) return "结冰" + baseZh;
        if (value.StartsWith("Wash ", StringComparison.OrdinalIgnoreCase)) return "清洗" + baseZh;
        if (value.StartsWith("Fan ", StringComparison.OrdinalIgnoreCase)) return "旋转" + baseZh;
        if (value.StartsWith("Mow ", StringComparison.OrdinalIgnoreCase)) return "切割" + baseZh;
        if (value.EndsWith("-Midday", StringComparison.OrdinalIgnoreCase)) return baseZh + "（白昼）";
        if (value.EndsWith("-Midnight", StringComparison.OrdinalIgnoreCase)) return baseZh + "（黑夜）";
        if (value.EndsWith("-Dusk", StringComparison.OrdinalIgnoreCase)) return baseZh + "（黄昏）";
        if (value.EndsWith("-Green", StringComparison.OrdinalIgnoreCase)) return baseZh + "（绿羽毛）";
        if (value.EndsWith("-Blue", StringComparison.OrdinalIgnoreCase)) return baseZh + "（蓝羽毛）";
        if (value.EndsWith("-Yellow", StringComparison.OrdinalIgnoreCase)) return baseZh + "（黄羽毛）";
        if (value.EndsWith("-White", StringComparison.OrdinalIgnoreCase)) return baseZh + "（白羽毛）";
        if (value.EndsWith("-M", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith("-Male", StringComparison.OrdinalIgnoreCase)) return baseZh + "（雄性）";
        if (value.EndsWith("-F", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith("-Female", StringComparison.OrdinalIgnoreCase)) return baseZh + "（雌性）";
        return baseZh;
    }

    internal static bool IsMegaName(string nameEn)
        => (nameEn ?? "").TrimStart().StartsWith("Mega ", StringComparison.OrdinalIgnoreCase);

    private static readonly Lazy<Dictionary<string, (int No, string Types)>> RosterIndex = new(LoadRosterIndex);

    private static Dictionary<string, (int No, string Types)> LoadRosterIndex()
    {
        var result = new Dictionary<string, (int No, string Types)>(StringComparer.OrdinalIgnoreCase);
        var root = ReadJson("pokedex.json");
        if (root is null || !root.Value.TryGetProperty("roster", out var roster) ||
            roster.ValueKind != JsonValueKind.Array) return result;
        foreach (var entry in roster.EnumerateArray())
        {
            var name = entry.TryGetProperty("nameEn", out var n) ? n.GetString() ?? "" : "";
            var no = entry.TryGetProperty("no", out var nn) && nn.TryGetInt32(out var value) ? value : 0;
            if (string.IsNullOrWhiteSpace(name) || no <= 0) continue;
            var types = new List<string>();
            if (entry.TryGetProperty("types", out var ts) && ts.ValueKind == JsonValueKind.Array)
                foreach (var t in ts.EnumerateArray())
                {
                    var en = t.GetString() ?? "";
                    types.Add(EnTypeZh.TryGetValue(en, out var zh) ? zh : en);
                }
            result[name] = (no, string.Join(",", types));
        }
        return result;
    }

    private static (int No, string Types)? RosterHit(string nameEn)
        => RosterIndex.Value.TryGetValue(nameEn, out var hit) ? hit : null;

    /// <summary>
    /// championslab 官方速度线（346 条，50 级 / IV31）：+性格满SP / 满SP / 无SP / -性格无SP / 围巾。
    /// 中文名、属性、立绘由本地图鉴库补齐；Mega 形态作为独立行返回（isMega=true）。
    /// </summary>
    [HttpGet("clab-speed")]
    public ActionResult ClabSpeed()
    {
        var meta = ReadJson("meta.json");
        if (meta is null || !meta.Value.TryGetProperty("speedTiers", out var st) ||
            !st.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            return Ok(new { source = "championslab", items = Array.Empty<object>() });

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        var items = new List<object>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rows.EnumerateArray())
        {
            var nameEn = r.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string G(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            double? Num(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            var rowKey = string.Join("|", nameEn, G("tier"), Num("base"), Num("plusNature"), Num("neutral"),
                Num("uninvested"), Num("minusNature"), G("scarfPlus"), G("scarf"));
            if (!seen.Add(rowKey)) continue;

            var hit = LookupEn(conn, nameEn);
            var roster = RosterHit(nameEn);
            var no = hit?.No ?? roster?.No ?? 0;
            var types = new List<string>();
            if (r.TryGetProperty("types", out var tarr) && tarr.ValueKind == JsonValueKind.Array)
                foreach (var t in tarr.EnumerateArray())
                {
                    var en = t.GetString() ?? "";
                    types.Add(EnTypeZh.TryGetValue(en, out var zh) ? zh : en);
                }
            if (types.Count == 0 && roster != null)
                types.AddRange(roster.Value.Types.Split(',', StringSplitOptions.RemoveEmptyEntries));
            items.Add(new
            {
                no,
                nameZh = FormNameZh(nameEn, hit?.NameZh ?? ""),
                nameEn,
                types,
                image = no > 0 ? "/img/dex/" + no + ".png" : "",
                tier = G("tier"),
                baseSp = Num("base"),
                plusNature = Num("plusNature"),
                neutral = Num("neutral"),
                uninvested = Num("uninvested"),
                minusNature = Num("minusNature"),
                scarfPlus = G("scarfPlus"),
                scarf = G("scarf"),
                isMega = IsMegaName(nameEn),
            });
        }
        return Ok(new
        {
            source = "championslab",
            updatedAt = meta.Value.TryGetProperty("updatedAt", out var up) ? up.GetString() : null,
            season = meta.Value.TryGetProperty("season", out var sn) ? sn.GetString() : null,
            note = st.TryGetProperty("note", out var nt) ? nt.GetString() : null,
            items,
        });
    }

    /// <summary>
    /// 核心搭档（Core Pairs）：championslab 收录的锦标赛核心组合，含分级/胜率/使用率/说明。
    /// 传 no 时只返回包含该宝可梦的组合。
    /// </summary>
    [HttpGet("clab-core-pairs")]
    public ActionResult ClabCorePairs([FromQuery] int no = 0)
    {
        var meta = ReadJson("meta.json");
        if (meta is null || !meta.Value.TryGetProperty("corePairs", out var cp) || cp.ValueKind != JsonValueKind.Array)
            return Ok(new { source = "championslab", items = Array.Empty<object>() });

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        var items = new List<object>();
        foreach (var p in cp.EnumerateArray())
        {
            var pair = p.TryGetProperty("pair", out var pr) && pr.ValueKind == JsonValueKind.Array
                ? pr.EnumerateArray().Select(x => x.GetString() ?? "").ToList()
                : new List<string>();
            if (pair.Count != 2) continue;
            var a = LookupEn(conn, pair[0]);
            var b = LookupEn(conn, pair[1]);
            var involves = no <= 0 || (a != null && a.Value.No == no) || (b != null && b.Value.No == no);
            if (!involves) continue;
            items.Add(new
            {
                grade = p.TryGetProperty("grade", out var g) ? g.GetString() : null,
                pair = new[] { FormNameZh(pair[0], a?.NameZh ?? ""), FormNameZh(pair[1], b?.NameZh ?? "") },
                pairNos = new[] { a?.No ?? 0, b?.No ?? 0 },
                winRate = p.TryGetProperty("winRate", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : (double?)null,
                usage = p.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDouble() : (double?)null,
                note = p.TryGetProperty("note", out var nt) ? nt.GetString() : null,
            });
        }
        return Ok(new { source = "championslab", items });
    }

    /// <summary>
    /// 单只宝可梦的冠军推荐配置（Suggested Builds）：特性/道具/性格/招式/SP，
    /// 英文值已用本地图鉴库翻译成中文。
    /// </summary>
    [HttpGet("clab-usage")]
    public ActionResult ClabUsage([FromQuery] int no = 0)
    {
        if (no <= 0) return Ok(new { found = false, message = "缺少编号" });
        var entry = Agents.ClabStore.FindRoster(no);
        if (entry is null) return Ok(new { found = false, message = "championslab 数据中无此宝可梦" });
        var e = entry.Value;

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        string EnOf(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var nameEn = EnOf("nameEn");

        // 中文名优先用图鉴库（站点是纯英文站）
        var nameZh = "";
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT name_zh FROM pokemon WHERE national_no=@n LIMIT 1";
            cmd.Parameters.AddWithValue("@n", no);
            nameZh = cmd.ExecuteScalar()?.ToString() ?? "";
        }

        var sets = new List<object>();
        if (e.TryGetProperty("sets", out var sArr) && sArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in sArr.EnumerateArray())
            {
                string S(string k) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                var moves = new List<string>();
                if (s.TryGetProperty("moves", out var mv) && mv.ValueKind == JsonValueKind.Array)
                    foreach (var m in mv.EnumerateArray())
                        if (m.ValueKind == JsonValueKind.String) moves.Add(Agents.ClabStore.TranslateMove(conn, m.GetString() ?? ""));

                sets.Add(new
                {
                    name = S("name"),
                    nature = Agents.ClabStore.TranslateNature(S("nature")),
                    ability = Agents.ClabStore.TranslateAbility(S("ability")),
                    preMegaAbility = S("preMegaAbility") == "" ? null : Agents.ClabStore.TranslateAbility(S("preMegaAbility")),
                    item = S("item") == "" ? null : Agents.ClabStore.TranslateItem(conn, S("item")),
                    moves,
                    sp = s.TryGetProperty("sp", out var sp) ? sp : default(JsonElement?),
                    notes = S("notes"),
                });
            }
        }

        return Ok(new
        {
            found = sets.Count > 0,
            source = "championslab",
            data = new
            {
                no,
                nameZh = nameZh == "" ? nameEn : nameZh,
                nameEn,
                tier = EnOf("tier"),
                usageRate = e.TryGetProperty("usageRate", out var ur) && ur.ValueKind == JsonValueKind.Number ? ur.GetDouble() : (double?)null,
                hasMega = e.TryGetProperty("hasMega", out var hm) && hm.ValueKind == JsonValueKind.True,
                forms = e.TryGetProperty("forms", out var fm) && fm.ValueKind == JsonValueKind.Array
                    ? fm.EnumerateArray().Select(f => f.TryGetProperty("name", out var fn) ? fn.GetString() : null).ToList()
                    : new List<string?>(),
                sets,
            },
        });
    }

    /// <summary>元数据概览：赛季、核心搭档、速度线条数，供后续页面使用。</summary>
    [HttpGet("clab-meta")]
    public ActionResult ClabMeta()
    {
        var meta = ReadJson("meta.json");
        if (meta is null) return Ok(new { available = false });
        var core = meta.Value.TryGetProperty("corePairs", out var cp) && cp.ValueKind == JsonValueKind.Array
            ? cp.GetArrayLength() : 0;
        var speed = meta.Value.TryGetProperty("speedTiers", out var st) && st.TryGetProperty("rows", out var rows)
            && rows.ValueKind == JsonValueKind.Array ? rows.GetArrayLength() : 0;
        return Ok(new
        {
            available = true,
            updatedAt = meta.Value.TryGetProperty("updatedAt", out var up) ? up.GetString() : null,
            season = meta.Value.TryGetProperty("season", out var sn) ? sn.GetString() : null,
            corePairs = core,
            speedTierRows = speed,
        });
    }

    /// <summary>英文名 → 编号/中文名（championslab 为纯英文站）。</summary>
    private (int No, string NameZh)? LookupEn(SqliteConnection conn, string nameEn)
    {
        if (string.IsNullOrWhiteSpace(nameEn)) return null;
        var baseName = BaseSpeciesEn(nameEn);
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

    private (int No, string NameZh, string Types)? Lookup(SqliteConnection conn, string nameEn)
    {
        if (string.IsNullOrWhiteSpace(nameEn)) return null;
        var baseName = BaseSpeciesEn(nameEn);
        var candidates = new List<string> { nameEn };
        if (!string.Equals(baseName, nameEn, StringComparison.OrdinalIgnoreCase)) candidates.Add(baseName);

        foreach (var cand in candidates)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT national_no, name_zh, types FROM pokemon WHERE LOWER(name_en) = @e LIMIT 1";
            cmd.Parameters.AddWithValue("@e", cand.ToLowerInvariant());
            using var r = cmd.ExecuteReader();
            if (r.Read()) return (r.GetInt32(0), r.GetString(1), r.GetString(2));
        }

        using var like = conn.CreateCommand();
        like.CommandText = "SELECT national_no, name_zh, types FROM pokemon WHERE LOWER(name_en) LIKE @p ORDER BY national_no LIMIT 1";
        like.Parameters.AddWithValue("@p", baseName.ToLowerInvariant() + "%");
        using var lr = like.ExecuteReader();
        return lr.Read() ? (lr.GetInt32(0), lr.GetString(1), lr.GetString(2)) : null;
    }
}
