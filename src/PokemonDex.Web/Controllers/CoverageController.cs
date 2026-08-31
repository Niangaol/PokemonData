using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using PokemonDex.Core.Data;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/battle")]
public class CoverageController : ControllerBase
{
    static Dictionary<string, Dictionary<string, double>>? _chart;
    static HashSet<string>? _zhTypes;
    static HashSet<int>? _champ;

    public class CoverageRequest
    {
        public int AttackerNo { get; set; }
        public int AttackerForm { get; set; } = 0;
        public List<int?> MoveNos { get; set; } = new();
        public int Level { get; set; } = 50;
        public string AtkPreset { get; set; } = "max";      // max=252+10%性格, none=0
        public string DefPreset { get; set; } = "bulky";    // hp252=252HP, none=0全0
        public string? Weather { get; set; }
        public int AtkBoost { get; set; } = 0;
    }

    public record MoveInfo(int No, string Name, string Type, string Category, int Power);
    record Target(int No, string NameZh, string Types, int Hp, string BestMove, double MinPct, double MaxPct, int Hits, bool Ko);

    static SqliteConnection Open()
    {
        var conn = new SqliteConnection(PokedexConn.String);
        conn.Open();
        return conn;
    }

    static void LoadChart()
    {
        if (_chart != null) return;
        var path = Path.Combine(Directory.GetCurrentDirectory(), "typechart.json");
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

    static int EvBonus(string preset, string stat) => preset switch
    {
        "hp252" when stat == "hp" => 63,
        "bulky" when stat == "hp" => 63,
        "bulky" when stat is "def" or "spd" => 63,
        "physwall" when stat is "hp" or "def" => 63,
        "spcwall" when stat is "hp" or "spd" => 63,
        "physical" when stat is "hp" or "atk" => 63,
        "special" when stat is "hp" or "spa" => 63,
        "speedy" when stat is "hp" or "speed" => 63,
        "max" when stat is "atk" or "spa" => 63,
        _ => 0
    };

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
        LoadChart();
        var L = req.Level <= 0 ? 50 : req.Level;
        using var conn = Open();

        // 攻击方信息
        var (atkName, atkTypes, atkBase) = LoadMon(conn, req.AttackerNo);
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
                            if (f.TryGetProperty("Stats", out var f9s))
                            {
                                int G(string k) => f9s.TryGetProperty(k, out var v) ? v.GetInt32() : 0;
                                atkBase = (G("attack"), G("sp_attack"));
                            }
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
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT national_no, name_zh, types, hp, defense, sp_defense FROM pokemon";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                int no = r.GetInt32(0);
                if (champ.Count > 0 && !champ.Contains(no)) continue;
                if (no == req.AttackerNo) continue;
                string defTypes = r.GetString(2);
                int hpB = r.GetInt32(3), defB = r.GetInt32(4), spdB = r.GetInt32(5);
                int hp = (int)((2.0 * hpB + 31 + (req.DefPreset != "none" ? 63 : 0)) * L / 100.0) + L + 10;
                string defP = req.DefPreset;
                int def = Stat(defB, L, defP, "def", 1.0);
                int spd = Stat(spdB, L, defP, "spd", 1.0);

                MoveInfo? best = null; double bMin = 0, bMax = 0; int bHits = 999;
                foreach (var mv in moves)
                {
                    bool isPhys = mv.Category == "物理";
                    int atkStat = Stat(isPhys ? atkBase.atk : atkBase.spa, L, req.AtkPreset, isPhys ? "atk" : "spa", 1.1);
                    if (req.AtkBoost > 0) atkStat = (int)Math.Floor(atkStat * (2.0 + req.AtkBoost) / 2.0);
                    else if (req.AtkBoost < 0) atkStat = (int)Math.Floor(atkStat * 2.0 / (2.0 - req.AtkBoost));
                    int dStat = isPhys ? def : spd;
                    double eff = Effectiveness(mv.Type, defTypes);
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
                    targets.Add(new Target(no, r.GetString(1), defTypes, hp, "无效", 0, 0, 999, false));
                else
                    targets.Add(new Target(no, r.GetString(1), defTypes, hp, best.Name, Math.Round(bMin, 1), Math.Round(bMax, 1), bHits, bHits <= 3));
            }
        }
        var sorted = targets.OrderBy(x => x.Ko ? 0 : 1).ThenBy(x => x.Hits).ThenByDescending(x => x.MaxPct).ToList();
        return Ok(new
        {
            attacker = atkName,
            moves = moves.Select(m => new { m.Name, m.Type, m.Power }),
            total = sorted.Count,
            koCount = sorted.Count(x => x.Ko),
            targets = sorted.Select(x => new { x.No, x.NameZh, x.Types, x.Hp, x.BestMove, x.MinPct, x.MaxPct, x.Hits, x.Ko })
        });
    }

    static int Stat(int b, int L, string preset, string stat, double nature)
    {
        int ev = EvBonus(preset, stat);
        int v = (int)Math.Floor((2.0 * b + 31 + ev) * L / 100.0) + 5;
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

    (string?, string, (int atk, int spa)) LoadMon(SqliteConnection conn, int no)
    {
        using var c = conn.CreateCommand();
        c.CommandText = "SELECT name_zh, types, attack, sp_attack FROM pokemon WHERE national_no=@no";
        c.Parameters.AddWithValue("@no", no);
        using var r = c.ExecuteReader();
        if (!r.Read()) return (null, "", (0, 0));
        return (r.GetString(0), r.GetString(1), (r.GetInt32(2), r.GetInt32(3)));
    }
}
