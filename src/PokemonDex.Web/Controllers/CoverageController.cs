using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using PokemonDex.Core.Data;
using PokemonDex.Core.Store;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/battle")]
public class CoverageController : ControllerBase
{
    static Dictionary<string, Dictionary<string, double>>? _chart;
    static HashSet<string>? _zhTypes;
    static HashSet<int>? _champ;
    private readonly DerivedStore _derived;

    public CoverageController(DerivedStore derived) => _derived = derived;

    // 缓存序列化保持与 MVC 一致的 camelCase，前端契约不变
    private static readonly JsonSerializerOptions CamelJson = new(JsonSerializerDefaults.Web);

    public class CoverageRequest
    {
        public int AttackerNo { get; set; }
        public int AttackerForm { get; set; } = 0;
        public List<int?> MoveNos { get; set; } = new();
        public int Level { get; set; } = 50;
        public string AtkPreset { get; set; } = "max";      // max=攻击项 SP32（+10% 性格语义保留）, none=0
        public string DefPreset { get; set; } = "bulky";    // hp32=HP32, none=全 0
        public string? Weather { get; set; }
        public int AtkBoost { get; set; } = 0;
        // 自定义攻击方配置（可选，优先于 preset）
        public Dictionary<string, int>? AtkSp { get; set; }    // hp/atk/def/spa/spd/spe → 0..32（SP）
        public string? AtkNature { get; set; }                   // adamant/modest/jolly/timid/bold/impish/calm/careful/naive/hasty
        public Dictionary<string, int>? AtkBase { get; set; }    // 覆盖种族值
    }

    public record MoveInfo(int No, string Name, string Type, string Category, int Power);
    record Target(int No, int FormIdx, string NameZh, string Types, int Hp, string BestMove, double MinPct, double MaxPct, int Hits, bool Ko);

    static readonly string[] HiddenFormNames = { "超极巨化", "TOTEM", "LOW POWER MODE", "DRIVE MODE", "AQUATIC MODE", "GLIDE MODE" };

    static bool HiddenForm(string? name)
        => name != null && HiddenFormNames.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 取第 formIdx 个形态（0=基础形态）的六维。优先 Forms[i].Stats（小写键 dict，真实数据集自带），
    /// 回退根级 Stats 数组（Data 嵌套 PascalCase 或 StatBlock 平铺）。找不到有效数值返回 null。
    /// </summary>
    internal static (int hp, int atk, int def, int spa, int spd, int spe)? GetFormStats(JsonElement detail, int formIdx)
    {
        if (detail.TryGetProperty("Forms", out var forms) && forms.GetArrayLength() > formIdx &&
            forms[formIdx].TryGetProperty("Stats", out var fs) && fs.ValueKind == JsonValueKind.Object &&
            fs.TryGetProperty("hp", out var fh) && fh.ValueKind == JsonValueKind.Number)
        {
            int GD(string k) => fs.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
            return (GD("hp"), GD("attack"), GD("defense"), GD("sp_attack"), GD("sp_defense"), GD("speed"));
        }
        if (detail.TryGetProperty("Stats", out var sts) && sts.GetArrayLength() > formIdx)
        {
            var s = sts[formIdx];
            var data = s.TryGetProperty("Data", out var dv) ? dv
                : s.TryGetProperty("data", out var dv2) ? dv2 : s;
            if (data.ValueKind != JsonValueKind.Object) return null;
            int G(string k, params string[] alt)
            {
                if (data.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number) return v.GetInt32();
                foreach (var a in alt)
                    if (data.TryGetProperty(a, out var v2) && v2.ValueKind == JsonValueKind.Number) return v2.GetInt32();
                return 0;
            }
            return (G("Hp", "hp"), G("Attack", "attack", "Atk", "atk"), G("Defense", "defense", "Def", "def"),
                    G("SpAttack", "sp_attack", "Spa", "spa"), G("SpDefense", "sp_defense", "Spd", "spd"),
                    G("Speed", "speed", "Spe", "spe"));
        }
        return null;
    }

    static SqliteConnection Open()
    {
        var conn = new SqliteConnection(PokedexConn.String);
        conn.Open();
        return conn;
    }

    static void LoadChart()
    {
        if (_chart != null) return;
        // 兼容 dotnet run（CWD=项目目录）与发布/测试进程（CWD≠程序目录）
        string path = "";
        foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var candidate = Path.Combine(dir, "typechart.json");
            if (System.IO.File.Exists(candidate)) { path = candidate; break; }
        }
        if (path == "") throw new FileNotFoundException("typechart.json 未找到（CWD 与程序目录均不存在）");
        var root = JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement;
        _chart = new Dictionary<string, Dictionary<string, double>>();
        var zh = root.GetProperty("zh");
        var en2zh = new Dictionary<string, string>();
        foreach (var p in zh.EnumerateObject()) en2zh[p.Name] = p.Value.GetString()!;
        _zhTypes = new HashSet<string>(en2zh.Values);
        var chart = root.GetProperty("chart");
        foreach (var atk in chart.EnumerateObject())
        {
            var row = new Dictionary<string, double>();
            foreach (var def in atk.Value.EnumerateObject())
                if (def.Value.ValueKind == JsonValueKind.Number) row[en2zh.TryGetValue(def.Name, out var zd) ? zd : def.Name] = def.Value.GetDouble();
            _chart[en2zh.TryGetValue(atk.Name, out var za) ? za : atk.Name] = row;
        }
    }

    static HashSet<int> Champions()
    {
        if (_champ != null) return _champ;
        _champ = new HashSet<int>();
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "champions.json");
            var j = JsonSerializer.Deserialize<JsonElement>(System.IO.File.ReadAllText(path));
            foreach (var n in j.GetProperty("nos").EnumerateArray()) _champ.Add(n.GetInt32());
        }
        catch { }
        return _champ;
    }

    /// <summary>预设 → 各项 SP（Champions：总预算 66、单项上限 32）。</summary>
    static int SpBonus(string preset, string stat) => preset switch
    {
        "hp32" when stat == "hp" => 32,
        "bulky" when stat == "hp" => 32,
        "bulky" when stat is "def" or "spd" => 17,
        "physwall" when stat is "hp" or "def" => 32,
        "spcwall" when stat is "hp" or "spd" => 32,
        "physical" when stat is "hp" or "atk" => 32,
        "special" when stat is "hp" or "spa" => 32,
        "speedy" when stat is "hp" or "speed" => 32,
        "max" when stat is "atk" or "spa" => 32,
        _ => 0
    };

    static string AtkCustomPart(Dictionary<string, int>? evs, string? nature, Dictionary<string, int>? baseOver)
        => evs == null && nature == null && baseOver == null ? ""
           : (evs != null ? JsonSerializer.Serialize(evs) : "-") + "|" + (nature ?? "-") + "|" + (baseOver != null ? JsonSerializer.Serialize(baseOver) : "-");

    // ---- 自定义努力值/性格/种族值 ----
    // SpOf：自定义 SP（0-32，公式槽位为 SP×2）；未指定返回 -1，由调用方回落到 preset
    static int SpOf(Dictionary<string, int>? spMap, string stat)
        => spMap != null && spMap.TryGetValue(stat, out var v) ? Math.Clamp(v, 0, 32) : -1;

    static int BaseOf(Dictionary<string, int>? over, int fallback, string stat)
        => over != null && over.TryGetValue(stat, out var v) ? v : fallback;

    static double NatureMul(string? n, string stat)
    {
        if (string.IsNullOrEmpty(n)) return 1.0;
        var table = new Dictionary<string, (string up, string down)>
        {
            ["adamant"] = ("atk", "spa"), ["modest"] = ("spa", "atk"),
            ["jolly"] = ("spe", "spa"), ["timid"] = ("spe", "atk"),
            ["bold"] = ("def", "atk"), ["impish"] = ("def", "spa"),
            ["calm"] = ("spd", "atk"), ["careful"] = ("spd", "spa"),
            ["naive"] = ("spe", "spd"), ["hasty"] = ("spe", "def"),
        };
        if (table.TryGetValue(n.ToLowerInvariant(), out var t))
        {
            if (t.up == stat) return 1.1;
            if (t.down == stat) return 0.9;
        }
        return 1.0;
    }

    /// <summary>Stat 的自定义版：努力值/性格可被请求参数逐项覆盖，未指定回落 preset。</summary>
    static int StatEx(int b, int L, string preset, string stat, Dictionary<string, int>? spMap, string? nature)
    {
        var sp = SpOf(spMap, stat);
        if (sp < 0) sp = SpBonus(preset, stat);
        int v = (int)Math.Floor((2.0 * b + 31 + sp * 2) * L / 100.0) + 5;
        // 保留旧语义：max 预设 = 满努力 + 攻/特攻 10% 提升（除非显式指定性格）
        var mul = nature != null ? NatureMul(nature, stat)
            : preset == "max" && stat is "atk" or "spa" ? 1.1 : 1.0;
        return (int)Math.Floor(v * mul);
    }

    [HttpGet("roster")]
    public IActionResult Roster()
    {
        LoadChart();
        var champ = Champions();
        var items = new List<object>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no, name_zh, types, detail_json FROM pokemon";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            int no = r.GetInt32(0);
            if (champ.Count > 0 && !champ.Contains(no)) continue;
            items.Add(new { no, formIdx = 0, name = r.GetString(1), types = r.GetString(2) });
            try
            {
                var d = JsonDocument.Parse(r.GetString(3)).RootElement;
                if (d.TryGetProperty("Forms", out var forms))
                {
                    int i = 0;
                    foreach (var f in forms.EnumerateArray())
                    {
                        if (i++ == 0) continue;
                        var fn = f.TryGetProperty("Name", out var fnn) ? fnn.GetString() : "";
                        var ft = string.Join(",", f.TryGetProperty("Types", out var tys) ? tys.EnumerateArray().Select(x => x.GetString()) : Enumerable.Empty<string>());
                        items.Add(new { no, formIdx = i - 1, name = r.GetString(1) + " " + fn, types = ft });
                    }
                }
            }
            catch { }
        }
        return Ok(new { items });
    }

    [HttpPost("coverage")]
    public IActionResult Coverage([FromBody] CoverageRequest req)
    {
        var L = req.Level <= 0 ? 50 : req.Level;
        var cacheKey = DerivedStore.CoverageKey("web-cov", req.AttackerNo, req.AttackerForm,
            string.Join(",", req.MoveNos), L, req.AtkPreset, req.DefPreset, req.Weather ?? "", req.AtkBoost, AtkCustomPart(req.AtkSp, req.AtkNature, req.AtkBase));
        var cachedJson = _derived.GetCoverage(cacheKey);
        if (cachedJson != null) return Content(cachedJson, "application/json");

        LoadChart();
        using var conn = Open();

        // 攻击方信息
        var (atkName, atkTypes, atkBase0) = LoadMon(conn, req.AttackerNo);
        var atkBase = (atkBase0.atk, atkBase0.spa);
        if (atkName == null) return Ok(new { targets = Array.Empty<object>(), note = "攻击方不存在" });
        if (req.AttackerForm > 0)
        {
            using var c9 = conn.CreateCommand();
            c9.CommandText = "SELECT name_zh, detail_json FROM pokemon WHERE national_no=@no";
            c9.Parameters.AddWithValue("@no", req.AttackerNo);
            using var r9 = c9.ExecuteReader();
            if (r9.Read())
            {
                try
                {
                    var d9 = JsonDocument.Parse(r9.GetString(1)).RootElement;
                    if (d9.TryGetProperty("Forms", out var f9))
                    {
                        var arr9 = f9.EnumerateArray().ToList();
                        if (req.AttackerForm < arr9.Count)
                        {
                            var f = arr9[req.AttackerForm];
                            atkName = r9.GetString(0) + " " + (f.TryGetProperty("Name", out var f9n) ? f9n.GetString() : "");
                            atkTypes = string.Join(",", f.TryGetProperty("Types", out var f9t) ? f9t.EnumerateArray().Select(x => x.GetString()) : Enumerable.Empty<string>());
                            if (GetFormStats(d9, req.AttackerForm) is { } fst9)
                                atkBase = (fst9.atk, fst9.spa);
                        }
                    }
                }
                catch { }
            }
        }
        bool physPreset = req.AtkPreset == "max";

        // 招式（从 detail_json 学习集中取）
        var moveMap = new Dictionary<int, MoveInfo>();
        var (dn, _, _) = LoadMon(conn, req.AttackerNo);
        using (var c = conn.CreateCommand())
        {
            c.CommandText = "SELECT detail_json FROM pokemon WHERE national_no=@no";
            c.Parameters.AddWithValue("@no", req.AttackerNo);
            var dj = c.ExecuteScalar()?.ToString();
            if (dj != null)
            {
                var d = JsonDocument.Parse(dj).RootElement;
                foreach (var key in new[] { "LearnableMoves", "MachineMoves", "EggMoves" })
                    if (d.TryGetProperty(key, out var arr))
                        foreach (var m in arr.EnumerateArray())
                        {
                            int no = m.TryGetProperty("MoveNo", out var mn) ? mn.GetInt32() : 0;
                            int pw = 0;
                            if (m.TryGetProperty("Power", out var pw2) && int.TryParse(pw2.GetString(), out var pv)) pw = pv;
                            if (no > 0 && pw > 0 && !moveMap.ContainsKey(no))
                                moveMap[no] = new MoveInfo(no, m.GetProperty("Name").GetString()!, m.TryGetProperty("Type", out var tp) ? tp.GetString()! : "一般", m.TryGetProperty("Category", out var ct) ? ct.GetString()! : "物理", pw);
                        }
            }
        }
        var moves = req.MoveNos.Where(x => x.HasValue && moveMap.ContainsKey(x.Value)).Select(x => moveMap[x.Value]).ToList();
        // 请求里明确指定的招式若不在学习集，直接查 moves 表补齐（不依赖 detail_json 的 MoveNo）
        foreach (var no in req.MoveNos.Where(x => x.HasValue && !moveMap.ContainsKey(x.Value)).Select(x => x!.Value).Distinct())
        {
            using var c2 = conn.CreateCommand();
            c2.CommandText = "SELECT name_zh, type, category, power FROM moves WHERE move_no=@no";
            c2.Parameters.AddWithValue("@no", no);
            using var r2 = c2.ExecuteReader();
            if (r2.Read() && int.TryParse(r2.IsDBNull(3) ? "0" : r2.GetString(3), out var pw2v) && pw2v > 0)
                moves.Add(new MoveInfo(no, r2.GetString(0), r2.GetString(1), r2.GetString(2), pw2v));
        }
        if (moves.Count == 0)
                {
                    string[] skip = { "破坏光线", "终极冲击", "真气拳", "破坏之钳", "超极巨化冲击" };
                    var cand = moveMap.Values.Where(m => !skip.Contains(m.Name)).ToList();
                    var stab = cand.Where(m => atkTypes.Split(',').Contains(m.Type)).OrderByDescending(m => m.Power).Take(2).ToList();
                    moves = stab.Concat(cand.Where(m => !stab.Contains(m)).OrderByDescending(m => m.Power).Take(4 - stab.Count)).ToList();
                }
        if (moves.Count == 0) return Ok(new { targets = Array.Empty<object>(), note = "攻击方无输出招式" });

        var champ = Champions();
        var targets = new List<Target>();
        void FightTarget(int no, int formIdx, string name, string types, int hpB, int defB, int spdB)
        {
            int hp = (int)((2.0 * hpB + 31 + SpBonus(req.DefPreset, "hp") * 2) * L / 100.0) + L + 10;
            string defP = req.DefPreset;
            int def = Stat(defB, L, defP, "def", 1.0);
            int spd = Stat(spdB, L, defP, "spd", 1.0);

            MoveInfo? best = null; double bMin = 0, bMax = 0; int bHits = 999;
            foreach (var mv in moves)
            {
                bool isPhys = mv.Category == "物理";
                int atkStat = StatEx(BaseOf(req.AtkBase, isPhys ? atkBase.atk : atkBase.spa, isPhys ? "atk" : "spa"),
                    L, req.AtkPreset, isPhys ? "atk" : "spa", req.AtkSp, req.AtkNature);
                if (req.AtkBoost > 0) atkStat = (int)Math.Floor(atkStat * (2.0 + req.AtkBoost) / 2.0);
                else if (req.AtkBoost < 0) atkStat = (int)Math.Floor(atkStat * 2.0 / (2.0 - req.AtkBoost));
                int dStat = isPhys ? def : spd;
                double eff = Effectiveness(mv.Type, types);
                if (eff == 0) continue;
                double stab = atkTypes.Contains(mv.Type) ? 1.5 : 1.0;
                double weather = mv.Type switch
                {
                    "火" when req.Weather == "sun" => 1.5,
                    "水" when req.Weather == "sun" => 0.5,
                    "水" when req.Weather == "rain" => 1.5,
                    "火" when req.Weather == "rain" => 0.5,
                    _ => 1.0
                };
                double baseDmg = Math.Floor(Math.Floor(22.0 * mv.Power * atkStat / dStat) / 50.0) + 2;
                double dmg = baseDmg * stab * eff * weather;
                double min = Math.Floor(dmg * 0.85), max = Math.Floor(dmg);
                if (min < 1) min = 1;
                int hits = Math.Max(1, (int)Math.Ceiling(hp / min));
                if (hits < bHits || (hits == bHits && best != null && max > bMax))
                { bHits = hits; best = mv; bMin = min * 100.0 / hp; bMax = max * 100.0 / hp; }
            }
            if (best == null)
                targets.Add(new Target(no, formIdx, name, types, hp, "无效", 0, 0, 999, false));
            else
                targets.Add(new Target(no, formIdx, name, types, hp, best.Name, Math.Round(bMin, 1), Math.Round(bMax, 1), bHits, bHits <= 2));
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT national_no, name_zh, types, hp, defense, sp_defense, detail_json FROM pokemon";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int no = r.GetInt32(0);
                if (champ.Count > 0 && !champ.Contains(no)) continue;
                if (no == req.AttackerNo) continue;
                FightTarget(no, 0, r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5));

                // 特殊形态（Mega 等）也纳入打击面目标
                if (r.IsDBNull(6)) continue;
                try
                {
                    var d = JsonDocument.Parse(r.GetString(6)).RootElement;
                    if (!d.TryGetProperty("Forms", out var fms) || !d.TryGetProperty("Stats", out var sts)) continue;
                    for (int fi = 1; fi < fms.GetArrayLength(); fi++)
                    {
                        var f = fms[fi];
                        var fname = f.TryGetProperty("Name", out var fn) ? fn.GetString() : "";
                        if (HiddenForm(fname)) continue;
                        var fst = GetFormStats(d, fi);
                        if (fst == null) continue;
                        var ftypes = f.TryGetProperty("Types", out var fty)
                            ? string.Join(",", fty.EnumerateArray().Select(x => x.GetString()))
                            : r.GetString(2);
                        FightTarget(no, fi, r.GetString(1) + " " + fname, ftypes, fst.Value.hp, fst.Value.def, fst.Value.spd);
                    }
                }
                catch { }
            }
        }
        var sorted = targets.OrderBy(x => x.Ko ? 0 : 1).ThenBy(x => x.Hits).ThenByDescending(x => x.MaxPct).ToList();
        var response = new
        {
            attacker = atkName,
            moves = moves.Select(m => new { m.Name, m.Type, m.Power }),
            total = sorted.Count,
            koCount = sorted.Count(x => x.Ko),
            targets = sorted.Select(x => new { x.No, x.FormIdx, x.NameZh, x.Types, x.Hp, x.BestMove, x.MinPct, x.MaxPct, x.Hits, x.Ko })
        };
        // 打击面结果持久化：相同配置直接读库，数据更新时统一清空重算
        var covKey = DerivedStore.CoverageKey("web-cov", req.AttackerNo, req.AttackerForm,
            string.Join(",", req.MoveNos), L, req.AtkPreset, req.DefPreset, req.Weather ?? "", req.AtkBoost, AtkCustomPart(req.AtkSp, req.AtkNature, req.AtkBase));
        var json = JsonSerializer.Serialize(response, CamelJson);
        _derived.SetCoverage(covKey, json);
        return Content(json, "application/json");
    }

    static int Stat(int b, int L, string preset, string stat, double nature)
    {
        int sp = SpBonus(preset, stat);
        int v = (int)Math.Floor((2.0 * b + 31 + sp * 2) * L / 100.0) + 5;
        return (int)Math.Floor(v * nature);
    }

    double Effectiveness(string atkZh, string defTypes)
    {
        double m = 1.0;
        foreach (var dt in defTypes.Split(','))
        {
            var t = dt.Trim();
            if (_chart!.TryGetValue(atkZh, out var row) && row.TryGetValue(t, out var v)) m *= v;
        }
        return m;
    }

    (string?, string, (int atk, int spa, int spe)) LoadMon(SqliteConnection conn, int no)
    {
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT name_zh, types, attack, sp_attack, speed FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        using var r = c.ExecuteReader();
        if (!r.Read()) return (null, "", (0, 0, 0));
        return (r.GetString(0), r.GetString(1), (r.GetInt32(2), r.GetInt32(3), r.GetInt32(4)));
    }
    public class DuelRequest
    {
        public int AttackerNo { get; set; }
        public int AttackerForm { get; set; } = 0;
        public List<int?> MoveNos { get; set; } = new();
        public int Level { get; set; } = 50;
        public string AtkPreset { get; set; } = "max";
        public string DefPreset { get; set; } = "bulky";
        public string? Weather { get; set; }
        public int AtkBoost { get; set; } = 0;
        // 自定义攻击方配置（可选，优先于 preset）
        public Dictionary<string, int>? AtkSp { get; set; }
        public string? AtkNature { get; set; }
        public Dictionary<string, int>? AtkBase { get; set; }
    }

    record DuelTarget(int No, int FormIdx, string NameZh, string Types, bool Win, int Turns, double MyHpPct, double OppHpPct, string BestMove);

    [HttpPost("coverage-duel")]
    public IActionResult CoverageDuel([FromBody] DuelRequest req)
    {
        var L = req.Level <= 0 ? 50 : req.Level;
        var cacheKey = DerivedStore.CoverageKey("web-duel", req.AttackerNo, req.AttackerForm,
            string.Join(",", req.MoveNos), L, req.AtkPreset, req.DefPreset, req.Weather ?? "", req.AtkBoost, AtkCustomPart(req.AtkSp, req.AtkNature, req.AtkBase));
        var cachedJson = _derived.GetCoverage(cacheKey);
        if (cachedJson != null) return Content(cachedJson, "application/json");

        LoadChart();
        using var conn = Open();
        var (atkName, atkTypesRaw, ab) = LoadMon(conn, req.AttackerNo);
        if (atkName == null) return Ok(new { targets = Array.Empty<object>(), note = "攻击方不存在" });
        var atkTypes = atkTypesRaw;
        int fHp = HpOf(conn, req.AttackerNo), fDef = DefOf(conn, req.AttackerNo), fSpd = SpdOf(conn, req.AttackerNo);
        // 形态覆盖属性/种族值（含 HP/防御/特防/速度，Mega 形态六维通常全部不同）
        if (req.AttackerForm > 0)
        {
            using var cf = conn.CreateCommand();
            cf.CommandText = "SELECT detail_json FROM pokemon WHERE national_no=@no";
            cf.Parameters.AddWithValue("@no", req.AttackerNo);
            var dj = cf.ExecuteScalar()?.ToString();
            if (dj != null)
            {
                try
                {
                    var d = JsonDocument.Parse(dj).RootElement;
                    if (d.TryGetProperty("Forms", out var fms) && req.AttackerForm < fms.GetArrayLength())
                    {
                        var f = fms[req.AttackerForm];
                        atkName = atkName + " " + (f.TryGetProperty("Name", out var fn) ? fn.GetString() : "");
                        atkTypes = string.Join(",", f.GetProperty("Types").EnumerateArray().Select(x => x.GetString()));
                        if (GetFormStats(d, req.AttackerForm) is { } fst)
                        {
                            ab = (fst.atk, fst.spa, fst.spe);
                            fHp = fst.hp; fDef = fst.def; fSpd = fst.spd;
                        }
                    }
                }
                catch { }
            }
        }
        // 攻击方招式
        var moveMap = LoadLearnset(conn, req.AttackerNo);
        var moves = req.MoveNos.Where(x => x.HasValue && moveMap.ContainsKey(x.Value)).Select(x => moveMap[x.Value]).ToList();
        // 请求里明确指定的招式若不在学习集，直接查 moves 表补齐（不依赖 detail_json 的 MoveNo）
        foreach (var no in req.MoveNos.Where(x => x.HasValue && !moveMap.ContainsKey(x.Value)).Select(x => x!.Value).Distinct())
        {
            using var c2 = conn.CreateCommand();
            c2.CommandText = "SELECT name_zh, type, category, power FROM moves WHERE move_no=@no";
            c2.Parameters.AddWithValue("@no", no);
            using var r2 = c2.ExecuteReader();
            if (r2.Read() && int.TryParse(r2.IsDBNull(3) ? "0" : r2.GetString(3), out var pw2v) && pw2v > 0)
                moves.Add(new MoveInfo(no, r2.GetString(0), r2.GetString(1), r2.GetString(2), pw2v));
        }
        if (moves.Count == 0) moves = moveMap.Values.OrderByDescending(m => m.Power).Take(4).ToList();
        if (moves.Count == 0) return Ok(new { targets = Array.Empty<object>(), note = "无输出招式" });

        var champ = Champions();
        var targets = new List<DuelTarget>();
        // 攻击方能力值（含形态/自定义覆盖）与防守目标无关，提到循环外
        int hpSp = SpOf(req.AtkSp, "hp");
        int myHp = (int)((2.0 * BaseOf(req.AtkBase, fHp, "hp") + 31 + (hpSp >= 0 ? hpSp * 2 : (req.AtkPreset == "none" ? 0 : 64))) * L / 100.0) + L + 10;
        int mySpe = StatEx(BaseOf(req.AtkBase, ab.spe, "spe"), L, "none", "speed", req.AtkSp, req.AtkNature);
        int myDef = StatEx(BaseOf(req.AtkBase, fDef, "def"), L, "none", "def", req.AtkSp, req.AtkNature);
        int mySpd = StatEx(BaseOf(req.AtkBase, fSpd, "spd"), L, "none", "spd", req.AtkSp, req.AtkNature);
        int myAtk = StatEx(BaseOf(req.AtkBase, ab.atk, "atk"), L, req.AtkPreset, "atk", req.AtkSp, req.AtkNature);
        int mySpa = StatEx(BaseOf(req.AtkBase, ab.spa, "spa"), L, req.AtkPreset, "spa", req.AtkSp, req.AtkNature);

        void FightOne(int no, int formIdx, string name, string types, int hpB, int atkB, int defB, int spaB, int spdB, int speB)
        {
            // 防守方默认配置
            int hp = (int)((2.0 * hpB + 31 + SpBonus(req.DefPreset, "hp") * 2) * L / 100.0) + L + 10;
            int dDef = Stat(defB, L, req.DefPreset, "def", 1.0);
            int dSpd = Stat(spdB, L, req.DefPreset, "spd", 1.0);
            int dAtk = Stat(atkB, L, req.DefPreset, "atk", 1.0);
            int dSpa = Stat(spaB, L, req.DefPreset, "spa", 1.0);
            int dSpe = Stat(speB, L, req.DefPreset, "speed", 1.0);
            // 防守方招式（op.gg 常用，找不到就通用电光一闪/破坏光线）
            var dMoves = DefenderMoves(conn, no, atkTypes);
            var (win, turns, myPct, bestMove) = Simulate(atkTypes, moves, myHp, mySpe, myDef, mySpd, myAtk, mySpa,
                dAtk, dSpa, dDef, dSpd, hp, dSpe, dMoves, types, req.Weather, L, req.AtkPreset, req.DefPreset);
            targets.Add(new DuelTarget(no, formIdx, name, types, win, turns, myPct, 0, bestMove));
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT national_no, name_zh, types, hp, attack, defense, sp_attack, sp_defense, speed, detail_json FROM pokemon";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int no = r.GetInt32(0);
                if (champ.Count > 0 && !champ.Contains(no)) continue;
                if (no == req.AttackerNo) continue;
                FightOne(no, 0, r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8));

                // 特殊形态（Mega 等）也纳入打击面目标
                if (r.IsDBNull(9)) continue;
                try
                {
                    var d = JsonDocument.Parse(r.GetString(9)).RootElement;
                    if (!d.TryGetProperty("Forms", out var fms) || !d.TryGetProperty("Stats", out var sts)) continue;
                    for (int fi = 1; fi < fms.GetArrayLength(); fi++)
                    {
                        var f = fms[fi];
                        var fname = f.TryGetProperty("Name", out var fn) ? fn.GetString() : "";
                        if (HiddenForm(fname)) continue;
                        var fst = GetFormStats(d, fi);
                        if (fst == null) continue;
                        var ftypes = f.TryGetProperty("Types", out var fty)
                            ? string.Join(",", fty.EnumerateArray().Select(x => x.GetString()))
                            : r.GetString(2);
                        FightOne(no, fi, r.GetString(1) + " " + fname, ftypes,
                            fst.Value.hp, fst.Value.atk, fst.Value.def, fst.Value.spa, fst.Value.spd, fst.Value.spe);
                    }
                }
                catch { }
            }
        }
        var sorted = targets.OrderByDescending(x => x.Win).ThenBy(x => x.Turns).ToList();
        var response = new
        {
            attacker = atkName,
            total = sorted.Count,
            winCount = sorted.Count(x => x.Win),
            targets = sorted.Select(x => new { x.No, x.FormIdx, x.NameZh, x.Types, x.Win, x.Turns, x.MyHpPct, x.BestMove })
        };
        var json = JsonSerializer.Serialize(response, CamelJson);
        _derived.SetCoverage(cacheKey, json);
        return Content(json, "application/json");
    }

    Dictionary<int, MoveInfo> LoadLearnset(SqliteConnection conn, int no)
    {
        var map = new Dictionary<int, MoveInfo>();
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT detail_json FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        var dj = c.ExecuteScalar()?.ToString();
        if (dj == null) return map;
        try
        {
            var d = JsonDocument.Parse(dj).RootElement;
            foreach (var key in new[] { "LearnableMoves", "MachineMoves", "EggMoves" })
                if (d.TryGetProperty(key, out var arr))
                    foreach (var m in arr.EnumerateArray())
                    {
                        int mno = m.TryGetProperty("MoveNo", out var mn) ? mn.GetInt32() : 0;
                        int pw = 0;
                        if (m.TryGetProperty("Power", out var pw2) && int.TryParse(pw2.GetString(), out var pv)) pw = pv;
                        if (mno > 0 && pw > 0 && !map.ContainsKey(mno))
                            map[mno] = new MoveInfo(mno, m.GetProperty("Name").GetString()!, m.TryGetProperty("Type", out var tp) ? tp.GetString()! : "一般", m.TryGetProperty("Category", out var ct) ? ct.GetString()! : "物理", pw);
                    }
        }
        catch { }
        return map;
    }

    static int HpOf(SqliteConnection conn, int no)
    {
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT hp FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        var o = c.ExecuteScalar();
        return o == null ? 50 : Convert.ToInt32(o);
    }

    // 防守方常用招式：op.gg usage 里的 top 招式名 → moves 表查编号/威力/类型/分类
    List<MoveInfo> DefenderMoves(SqliteConnection conn, int defNo, string atkTypes)
    {
        var list = new List<MoveInfo>();
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "opgg_usage_by_no.json");
            if (System.IO.File.Exists(path))
            {
                var all = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
                if (all!.TryGetValue(defNo.ToString(), out var e) && e.TryGetProperty("moves", out var mv))
                {
                    foreach (var m in mv.EnumerateArray().Take(4))
                    {
                        var mname = m.GetProperty("name").GetString();
                        using var c = conn.CreateCommand();
                        c.CommandText = "SELECT move_no, name_zh, type, category, power FROM moves WHERE name_zh=@n LIMIT 1";
                        c.Parameters.AddWithValue("@n", mname);
                        using var r = c.ExecuteReader();
                        if (r.Read() && int.TryParse(r.IsDBNull(4) ? null : r.GetString(4), out var pw) && pw > 0)
                            list.Add(new MoveInfo(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), pw));
                    }
                }
            }
        }
        catch { }
        if (list.Count == 0)
            list.Add(new MoveInfo(0, "撞击", "一般", "物理", 40));
        return list;
    }

    // 1v1 回合制模拟：双方每回合选期望伤害最高的招式；速度决定先手
    (bool win, int turns, double myPct, string bestMove) Simulate(
        string atkTypes, List<MoveInfo> myMoves, int myMaxHp, int mySpe, int myDef, int mySpd, int myAtk, int mySpa,
        int dAtk, int dSpa, int dDef, int dSpd, int dMaxHp, int dSpe, List<MoveInfo> dMoves, string dTypes,
        string? weather, int L, string atkPreset, string defPreset)
    {
        double AvgRand = 0.925;
        double AtkExp(MoveInfo mv)
        {
            bool phys = mv.Category == "物理";
            int A = phys ? myAtk : mySpa;   // 传入的已是最终能力值，不再走 Stat 公式（避免二次叠加）
            int D = phys ? dDef : dSpd;
            double eff = Effectiveness(mv.Type, dTypes);
            if (eff == 0) return 0;
            double stab = atkTypes.Contains(mv.Type) ? 1.5 : 1.0;
            double w = mv.Type switch { "火" when weather == "sun" => 1.5, "水" when weather == "sun" => 0.5, "水" when weather == "rain" => 1.5, "火" when weather == "rain" => 0.5, _ => 1.0 };
            double baseDmg = Math.Floor(Math.Floor(22.0 * mv.Power * A / D) / 50.0) + 2;
            return baseDmg * stab * eff * w * AvgRand;
        }
        double DefExp(MoveInfo mv)
        {
            bool phys = mv.Category == "物理";
            int A = phys ? dAtk : dSpa;     // 同上，直接用最终能力值
            int D = phys ? myDef : mySpd;
            double eff = Effectiveness(mv.Type, atkTypes);
            if (eff == 0) return 0;
            double stab = dTypes.Contains(mv.Type) ? 1.5 : 1.0;
            double baseDmg = Math.Floor(Math.Floor(22.0 * mv.Power * A / D) / 50.0) + 2;
            return baseDmg * stab * eff * AvgRand;
        }
        double myHp = myMaxHp, oppHp = dMaxHp;
        int turns = 0;
        string best = "";
        while (myHp > 0 && oppHp > 0 && turns < 60)
        {
            turns++;
            var myBest = myMoves.OrderByDescending(AtkExp).First();
            var dBest = dMoves.OrderByDescending(DefExp).First();
            best = myBest.Name;
            bool myFirst = mySpe >= dSpe;
            var order = myFirst ? new[] { (true, myBest), (false, dBest) } : new[] { (false, dBest), (true, myBest) };
            foreach (var (isMe, mv) in order)
            {
                if (isMe)
                {
                    if (oppHp <= 0) break;
                    double d = AtkExp(mv);
                    oppHp -= d;
                    if (oppHp <= 0) break;
                }
                else
                {
                    if (myHp <= 0) break;
                    double d = DefExp(mv);
                    myHp -= d;
                }
            }
        }
        // 规则：两回合内打不赢的都算打不过（即使拖到后期对方倒下也不算赢）
        bool win = myHp > 0 && oppHp <= 0 && turns <= 2;
        return (win, turns, Math.Max(0, myHp) * 100.0 / myMaxHp, best);
    }

    static int DefOf(SqliteConnection conn, int no)
    {
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT defense FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        var o = c.ExecuteScalar();
        return o == null ? 50 : Convert.ToInt32(o);
    }
    static int SpdOf(SqliteConnection conn, int no)
    {
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT sp_defense FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        var o = c.ExecuteScalar();
        return o == null ? 50 : Convert.ToInt32(o);
    }

}