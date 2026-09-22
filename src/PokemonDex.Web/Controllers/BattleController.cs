using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/battle")]
public class BattleController : ControllerBase
{
    private static readonly Lazy<JsonElement> Chart = new(LoadChart);
    private readonly string _connStr;
    public BattleController() { _connStr = PokedexConn.String; }

    private static JsonElement LoadChart()
    {
        // 兼容 dotnet run（CWD=项目目录）与发布/测试进程（CWD≠程序目录）
        foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var path = Path.Combine(dir, "typechart.json");
            if (System.IO.File.Exists(path))
                return JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement.Clone();
        }
        throw new FileNotFoundException("typechart.json 未找到（CWD 与程序目录均不存在）");
    }

    // ---------- 名称搜索 ----------
    [HttpGet("search/pokemon")]
    public IActionResult SearchPokemon([FromQuery] string q)
    {
        if (string.IsNullOrWhiteSpace(q)) return Ok(new { items = Array.Empty<object>() });
        using var conn = PokedexConn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT national_no, name_zh, name_en, types, stat_total FROM pokemon
                            WHERE name_zh LIKE @q OR name_en LIKE @q OR name_ja LIKE @q OR CAST(national_no AS TEXT)=@q
                            ORDER BY national_no LIMIT 10";
        cmd.Parameters.AddWithValue("@q", $"%{q.Trim()}%");
        var champ = ChampionsNos();
        var items = new List<object>();
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                if (champ.Count > 0 && !champ.Contains(r.GetInt32(0))) continue;
                items.Add(new {
                    no = r.GetInt32(0), nameZh = r.GetString(1), nameEn = r.GetString(2),
                    types = r.GetString(3), statTotal = r.GetInt32(4)
                });
            }
        return Ok(new { items });
    }

    [HttpGet("search/moves")]
    public IActionResult SearchMoves([FromQuery] string q, [FromQuery] int? no = null)
    {
        if (string.IsNullOrWhiteSpace(q)) return Ok(new { items = Array.Empty<object>() });
        using var conn = PokedexConn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"SELECT move_no, name_zh, type, category, power, accuracy, pp FROM moves
                            WHERE (name_zh LIKE @q OR name_en LIKE @q OR name_ja LIKE @q) AND move_no >= 1
                            ORDER BY move_no LIMIT 12";
        cmd.Parameters.AddWithValue("@q", $"%{q.Trim()}%");
        var items = new List<object>();
        using (var r = cmd.ExecuteReader())
            while (r.Read()) items.Add(new {
                moveNo = r.GetInt32(0), nameZh = r.GetString(1), type = r.GetString(2),
                category = r.GetString(3), power = r.IsDBNull(4) ? null : r.GetString(4),
                accuracy = r.IsDBNull(5) ? null : r.GetString(5), pp = r.IsDBNull(6) ? null : r.GetString(6)
            });
        return Ok(new { items });
    }

    // ---------- 伤害计算 ----------
    public class DamageRequest
    {
        public int AttackerNo { get; set; }
        public int DefenderNo { get; set; }
        public int MoveNo { get; set; }
        public int Level { get; set; } = 50;
        public int DefenderLevel { get; set; } = 50;
        public bool Crit { get; set; }
        public bool AttackerBurned { get; set; }
        public int AtkBoost { get; set; }
        public int DefBoost { get; set; }
        public int SpaBoost { get; set; }
        public int SpdBoost { get; set; }
        public string? Weather { get; set; }      // sun/rain/sand/hail/fog/""
        public string? Terrain { get; set; }      // electric/grassy/psychic/misty
        public string? Item { get; set; }         // choice-band/choice-specs/life-orb/expert-belt/muscle-band/wise-glasses
        public string? Ability { get; set; }      // blaze/overgrow/torrent/swarm/adaptability/guts/solar-power
        public string? Nature { get; set; }       // adamant/modest/jolly/timid/naive/hasty/...
        // 自定义 Stat Points（可选）：hp/atk/def/spa/spd/spe → 0..32，未指定的项按 0 计。
        // Champions 规则：SP 总预算 66、单项上限 32，1 点 SP 等效 2 点主系列 EV/4 槽位贡献。
        public Dictionary<string, int>? AtkSp { get; set; }
        public Dictionary<string, int>? DefSp { get; set; }
    }

    [HttpPost("damage")]
    public IActionResult Damage([FromBody] DamageRequest req)
    {
        using var conn = PokedexConn.Open();
        var res = DamageCore(conn, req);
        if (res == null) return NotFound(new { message = "宝可梦或招式不存在" });
        return Ok(res);
    }

    public static object? DamageCore(SqliteConnection conn, DamageRequest req)
    {
        var move = LoadMove(conn, req.MoveNo);
        if (move == null) return null;
        var A = LoadPoke(conn, req.AttackerNo);
        var Df = LoadPoke(conn, req.DefenderNo);
        return DamageCore(req, move.Value, A, Df);
    }

    internal readonly record struct MoveRow(string Name, string TypeZh, string Category, int Power, int Accuracy);
    internal readonly record struct PokeRow(string Name, string Types, int Hp, int Atk, int Def, int Spa, int Spd, int Spe);

    internal static MoveRow? LoadMove(SqliteConnection conn, int moveNo)
    {
        using var mcmd = conn.CreateCommand();
        mcmd.CommandText = "SELECT name_zh, type, category, power, accuracy FROM moves WHERE move_no=@no";
        mcmd.Parameters.AddWithValue("@no", moveNo);
        using var mr = mcmd.ExecuteReader();
        if (!mr.Read()) return null;
        var power = mr.IsDBNull(3) ? 0 : (int.TryParse(mr.GetString(3), out var p0) ? p0 : 0);
        var accuracy = mr.IsDBNull(4) ? 100 : (int.TryParse(mr.GetString(4), out var a0) ? Math.Min(a0, 100) : 100);
        return new MoveRow(mr.GetString(0), mr.GetString(1), mr.GetString(2), power, accuracy);
    }

    /// <summary>预载攻防双方与招式后的纯计算版本：打击面对上千目标循环时避免每招每目标重复查库。</summary>
    internal static object? DamageCore(DamageRequest req, in MoveRow move, in PokeRow A, in PokeRow Df)
    {
        if (move.Power <= 0) return null; // 变化招式不参与伤害列表
        var chart = Chart.Value;
        if (A.Name == "?" || Df.Name == "?") return null;
        var moveName = move.Name; var moveTypeZh = move.TypeZh; var category = move.Category;
        var power = move.Power;
        var accuracy = move.Accuracy;
        var atkTypeEn = ToEn(chart, moveTypeZh) ?? moveTypeZh;
        var defTypesEn = Df.Types.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => ToEn(chart, t.Trim()) ?? t.Trim());
        var eff = Effectiveness(chart, atkTypeEn, defTypesEn);
        var stab = A.Types.Contains(moveTypeZh) ? 1.5 : 1.0;

        // 能力值：Champions 规则 —— IV 固定 31，SP 计入公式的槽位 = SP×2。
        // 验证依据：championslab 速度线（346 条）在「最大投入」列与该公式逐只吻合。
        double Att = category == "物理"
            ? Math.Floor((2.0 * A.Atk + 31 + SpQ(req.AtkSp, "atk")) * req.Level / 100) + 5
            : Math.Floor((2.0 * A.Spa + 31 + SpQ(req.AtkSp, "spa")) * req.Level / 100) + 5;
        double Dfd = category == "物理"
            ? Math.Floor((2.0 * Df.Def + 31 + SpQ(req.DefSp, "def")) * req.DefenderLevel / 100) + 5
            : Math.Floor((2.0 * Df.Spd + 31 + SpQ(req.DefSp, "spd")) * req.DefenderLevel / 100) + 5;
        double dhp = Math.Floor((2.0 * Df.Hp + 31 + SpQ(req.DefSp, "hp")) * req.DefenderLevel / 100) + req.DefenderLevel + 10;

        // 能力等级
        int atkBoost = category == "物理" ? req.AtkBoost : req.SpaBoost;
        int defBoost = category == "物理" ? req.DefBoost : req.SpdBoost;
        Att *= Boost(atkBoost); Dfd *= Boost(-defBoost);

        // 性格
        Att *= NatureBoost(req.Nature, category == "物理" ? "attack" : "spa");

        // 道具
        Att *= ItemBoost(req.Item, category == "物理" ? "attack" : "spa", ref critFlag);

        // 灼伤
        if (req.AttackerBurned && category == "物理") Att *= 0.5;

        // 特性
        double abilityMult = AbilityBoost(req.Ability, moveTypeZh, req.Weather, category);

        // 天气
        double weatherMult = WeatherBoost(req.Weather, moveTypeZh);
        double terrainMult = TerrainBoost(req.Terrain, moveTypeZh);

        // 修正乘完
        double mod = stab * eff * weatherMult * terrainMult * abilityMult * (req.Crit ? 1.5 : 1.0);
        int base2 = (int)(2.0 * req.Level / 5) + 2;
        var damages = new List<int>();
        for (var rand = 85; rand <= 100; rand++)
        {
            double dmg = Math.Floor(Math.Floor(base2 * power * Att / Dfd) / 50.0) + 2;
            dmg = Math.Floor(dmg * mod * rand / 100.0);
            if (eff > 0 && dmg < 1) dmg = 1;
            damages.Add((int)dmg);
        }

        // 多段连续攻击：按期望次数放大（2~5次平均3.17；亿万冲击10次）
        double multiHits = MultiHitHits(moveName);
        if (multiHits > 1)
        {
            for (var i = 0; i < damages.Count; i++) damages[i] = (int)(damages[i] * multiHits);
        }
        var mods = new List<string>();
        if (multiHits > 1) mods.Add($"连续攻击x{multiHits}");
        if (stab > 1) mods.Add($"本系x{stab}");
        if (weatherMult != 1) mods.Add($"天气x{weatherMult}");
        if (terrainMult != 1) mods.Add($"场地x{terrainMult}");
        if (abilityMult != 1) mods.Add($"特性x{abilityMult}");
        if (req.Crit) mods.Add("会心x1.5");
        if (eff != 1) mods.Add($"相性x{eff}");

        return new
        {
            move = moveName, moveType = moveTypeZh, category, power, accuracy,
            attacker = req.AttackerNo, attackerName = A.Name, defender = req.DefenderNo, defenderName = Df.Name,
            defenderTypes = Df.Types, level = req.Level, defenderLevel = req.DefenderLevel,
            stab, effectiveness = eff,
            effectivenessText = eff switch { 0 => "无效", <= 0.5 => "被抵抗", < 1 => "效果不好", 1 => "正常", < 2 => "效果拔群", _ => "效果绝佳" },
            mods,
            defenderMaxHp = dhp,
            atkUsed = Math.Round(Att, 1), defUsed = Math.Round(Dfd, 1),
            minDamage = damages.Min(), maxDamage = damages.Max(), damages,
            hpPercentMin = Math.Round(damages.Min() / dhp * 100, 1),
            hpPercentMax = Math.Round(damages.Max() / dhp * 100, 1),
            guaranteedKo = damages.Min() >= dhp, possibleKo = damages.Max() >= dhp
        };
    }

    /// <summary>SP → 公式槽位贡献：clamp 0..32 后 ×2（32 SP ≡ 主系列 252 努力值）。</summary>
    static int SpQ(Dictionary<string, int>? sp, string stat)
        => sp != null && sp.TryGetValue(stat, out var v) ? Math.Clamp(v, 0, 32) * 2 : 0;

    static bool critFlag; // 暂不实现道具会心

    static double Boost(int n) => n >= 0 ? (2.0 + n) / 2 : 2.0 / (2 - n);
    static double NatureBoost(string? n, string stat)
    {
        if (string.IsNullOrEmpty(n)) return 1.0;
        var table = new Dictionary<string, (string up, string down)>
        {
            ["adamant"] = ("attack","spa"), ["modest"] = ("spa","attack"),
            ["jolly"] = ("speed","spa"), ["timid"] = ("speed","attack"),
            ["bold"] = ("defense","attack"), ["impish"] = ("defense","spa"),
            ["calm"] = ("spd","attack"), ["careful"] = ("spd","spa"),
            ["naive"] = ("speed","spd"), ["hasty"] = ("speed","def"),
        };
        if (table.TryGetValue(n, out var t))
        {
            if (t.up == stat) return 1.1;
            if (t.down == stat) return 0.9;
        }
        return 1.0;
    }
    static double ItemBoost(string? item, string stat, ref bool crit)
    {
        if (string.IsNullOrEmpty(item)) return 1.0;
        return item switch
        {
            "choice-band" when stat == "attack" => 1.5,
            "choice-specs" when stat == "spa" => 1.5,
            "life-orb" => 1.3,
            "expert-belt" => 1.2,
            "muscle-band" when stat == "attack" => 1.1,
            "wise-glasses" when stat == "spa" => 1.1,
            _ => 1.0
        };
    }
    static double AbilityBoost(string? ab, string moveType, string? weather, string category)
    {
        if (string.IsNullOrEmpty(ab)) return 1.0;
        return ab switch
        {
            "adaptability" => 1.33, // 本系2倍(等效1.33额外)
            "blaze" when moveType == "火" => 1.5,
            "overgrow" when moveType == "草" => 1.5,
            "torrent" when moveType == "水" => 1.5,
            "swarm" when moveType == "虫" => 1.5,
            "solar-power" when weather == "sun" && moveType == "火" => 1.5,
            "guts" when category == "物理" => 1.5,
            "huge-power" or "pure-power" => 2.0,
            "tinted-lens" => 1.5,
            _ => 1.0
        };
    }
    static double WeatherBoost(string? w, string moveType)
    {
        return (w, moveType) switch
        {
            ("sun", "火") => 1.5, ("rain", "水") => 1.5,
            ("sun", "水") => 0.5, ("rain", "火") => 0.5,
            ("hail", "冰") => 1.5, ("sand", "岩石") => 1.5,
            _ => 1.0
        };
    }
    static double TerrainBoost(string? t, string moveType)
    {
        return (t, moveType) switch
        {
            ("electric", "电") => 1.3, ("grassy", "草") => 1.3,
            ("psychic", "超能力") => 1.3, ("misty", "龙") => 0.5,
            _ => 1.0
        };
    }

    internal static PokeRow LoadPoke(SqliteConnection conn, int no)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh, types, hp, attack, defense, sp_attack, sp_defense, speed FROM pokemon WHERE national_no=@no";
        cmd.Parameters.AddWithValue("@no", no);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return new PokeRow("?", "", 0, 0, 0, 0, 0, 0);
        return new PokeRow(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7));
    }

    public static string? ToEn(JsonElement chart, string typeZh)
    {
        foreach (var p in chart.GetProperty("zh").EnumerateObject())
            if (p.Value.GetString() == typeZh) return p.Name;
        return typeZh;
    }
    public static double Effectiveness(JsonElement chart, string atkTypeEn, IEnumerable<string> defTypesEn)
    {
        var rows = chart.GetProperty("chart");
        double m = 1.0;
        foreach (var def in defTypesEn)
            if (rows.TryGetProperty(atkTypeEn, out var row) && row.TryGetProperty(def, out var v)) m *= v.GetDouble();
        return m;
    }
    // ---------- Showdown 配队导入 ----------
    [HttpPost("team/import")]
    public IActionResult ImportTeam([FromBody] TeamRequest req)
    {
        if (string.IsNullOrWhiteSpace(req?.Text)) return Ok(new { team = Array.Empty<object>(), parsed = 0, errors = new List<string>() });
        var errors = new List<string>();
        var team = new List<object>();
        using var conn = PokedexConn.Open();
        var blocks = System.Text.RegularExpressions.Regex.Split(req.Text, @"\n\s*\n");
        foreach (var block in blocks)
        {
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
            if (lines.Length == 0) continue;
            var nameLine = lines[0].TrimEnd();
            string? item = null, ability = null; int level = 100; string? tera = null;
            var moves = new List<string>();
            foreach (var ln in lines.Skip(1))
            {
                if (ln.StartsWith("Item:", StringComparison.OrdinalIgnoreCase)) item = ln[5..].Trim();
                else if (ln.StartsWith("Ability:", StringComparison.OrdinalIgnoreCase)) ability = ln[8..].Trim();
                else if (ln.StartsWith("Level:", StringComparison.OrdinalIgnoreCase)) int.TryParse(ln[6..].Trim(), out level);
                else if (ln.StartsWith("Tera Type:", StringComparison.OrdinalIgnoreCase)) tera = ln[10..].Trim();
                else if (ln.StartsWith("- ")) moves.Add(ln[2..].Trim());
            }
            var pname = nameLine.Split('@')[0].Trim().TrimEnd(')');
            // 按英文名或中文名匹配
            int no = 0; string? zh = null;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT national_no, name_zh FROM pokemon WHERE LOWER(name_en)=LOWER(@n) OR name_zh=@n LIMIT 1";
                cmd.Parameters.AddWithValue("@n", pname);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { no = r.GetInt32(0); zh = r.GetString(1); }
            }
            if (no == 0) { errors.Add($"未识别: {pname}"); continue; }
            team.Add(new { no, nameZh = zh, nameEn = pname, item, ability, tera, level, moves });
        }
        return Ok(new { team, parsed = team.Count, errors });
    }

    public class TeamRequest { public string? Text { get; set; } }
    static HashSet<string>? _scarf;
    HashSet<string> ScarfSet()
    {
        if (_scarf != null) return _scarf;
        _scarf = new HashSet<string>();
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "scarf.json");
            if (System.IO.File.Exists(path))
                foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, double>>(System.IO.File.ReadAllText(path))!)
                    _scarf.Add(kv.Key);
        }
        catch { }
        return _scarf;
    }

    static HashSet<string>? _slow;
    HashSet<string> SlowSet()
    {
        if (_slow != null) return _slow;
        _slow = new HashSet<string>();
        try
        {
            var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "slow.json");
            if (System.IO.File.Exists(path))
                foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, double>>(System.IO.File.ReadAllText(path))!)
                    _slow.Add(kv.Key);
        }
        catch { }
        return _slow;
    }


    static double MultiHitHits(string move)
    {
        var m = move ?? "";
        string[] twoFive = { "飞弹针", "子弹机关枪", "种子机关枪", "岩石爆击", "骨棒乱舞", "尾镖", "连击", "双击", "冰锥", "龙箭", "针刺射击", "pin missile", "bullet seed", "rock blast", "bone rush", "tail slap", "double slap", "fury swipes", "fury attack", "icicle spear", "scale shot", "water shuriken" };
        if (twoFive.Contains(m)) return 3.17;
        string[] twoHit = { "双翼", "二连踢", "二连击", "双重劈", "dual wingbeat", "double kick", "double hit" };
        if (twoHit.Contains(m)) return 2;
        string[] threeHit = { "三旋击", "三连踢", "triple axel", "triple kick" };
        if (threeHit.Contains(m)) return 3;
        if (m == "亿万冲击" || m == "population bomb") return 10;
        return 1;
    }

    // ---------- 特性表 ----------
    [HttpGet("abilities")]
    public IActionResult Abilities()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokemonDex", "data", "ability_list.json");
        if (!System.IO.File.Exists(path)) return Ok(new { items = Array.Empty<object>(), source = path });
        var arr = JsonDocument.Parse(System.IO.File.ReadAllText(path)).RootElement;
        var items = new List<object>();
        foreach (var a in arr.EnumerateArray())
            items.Add(new {
                id = a.TryGetProperty("id", out var i) ? i.GetString() : "",
                nameZh = a.TryGetProperty("name_zh", out var zh) ? zh.GetString() : "",
                nameEn = a.TryGetProperty("name_en", out var en) ? en.GetString() : "",
                nameJa = a.TryGetProperty("name_ja", out var ja) ? ja.GetString() : "",
                description = a.TryGetProperty("description", out var d) ? d.GetString() : "",
                common = a.TryGetProperty("common_count", out var c) ? c.GetInt32() : 0,
                hidden = a.TryGetProperty("hidden_count", out var h) ? h.GetInt32() : 0,
                generation = a.TryGetProperty("generation", out var g) ? g.GetInt32() : 0
            });
        return Ok(new { items });
    }

    // ---------- 速度线（含所有形态） ----------
    [HttpGet("speed")]
    public IActionResult SpeedAll()
    {
        using var conn = PokedexConn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no, name_zh, types, detail_json FROM pokemon";
        using var r = cmd.ExecuteReader();
        var rows = new List<object>();
        var champ = ChampionsNos();
        while (r.Read())
        {
            int no = r.GetInt32(0); string name = r.GetString(1); string types = r.GetString(2); string json = r.GetString(3);
            if (champ.Count > 0 && !champ.Contains(no)) continue;
            try
            {
                var d = JsonDocument.Parse(json).RootElement;
                // 原始形态速度
                int baseSpeed = 0;
                if (d.TryGetProperty("Stats", out var stats) && stats.GetArrayLength() > 0)
                {
                    var s0 = stats[0];
                    if (s0.TryGetProperty("Data", out var data) && data.TryGetProperty("Speed", out var sp))
                        baseSpeed = sp.GetInt32();
                }
                int full = baseSpeed + 68, maxs = (int)Math.Floor((baseSpeed + 68) * 1.1);
                var localImg = $"/img/dex/{no}.png";
                rows.Add(new { no, nameZh = name, form = "满速", speed = full, types, image = localImg });
                rows.Add(new { no, nameZh = name, form = "极速", speed = maxs, types, image = localImg });
                if (SlowSet().Contains(no + "-0"))
                    rows.Add(new { no, nameZh = name, form = "0速", speed = (int)Math.Floor((baseSpeed + 5) * 0.9), types, image = localImg });
                if (ScarfSet().Contains(no + "-0"))
                {
                    rows.Add(new { no, nameZh = name, form = "满速·讲究围巾", speed = (int)(full * 1.5), types, image = localImg });
                    rows.Add(new { no, nameZh = name, form = "极速·讲究围巾", speed = (int)(maxs * 1.5), types, image = localImg });
                }
                // 加速类特性 → 额外翻倍栏位
                string abil = "";
                if (d.TryGetProperty("Forms", out var forms0) && forms0.GetArrayLength() > 0 &&
                    forms0[0].TryGetProperty("Abilities", out var abs))
                    foreach (var a in abs.EnumerateArray())
                        abil += (a.TryGetProperty("Name", out var an) ? an.GetString() : "") + ",";
                if (abil.Contains("加速") || abil.Contains("speed-boost") || abil.Contains("轻装") || abil.Contains("unburden") || abil.Contains("悠游自如") || abil.Contains("swift-swim"))
                {
                    rows.Add(new { no, nameZh = name, form = "满速·特性翻倍", speed = full * 2, types, image = localImg });
                    rows.Add(new { no, nameZh = name, form = "极速·特性翻倍", speed = maxs * 2, types, image = localImg });
                }
                // 形态速度（Forms[1:]）
                string[] hide = { "LOW POWER MODE", "DRIVE MODE", "AQUATIC MODE", "GLIDE MODE", "超极巨化", "TOTEM ALOLA", "TOTEM" };
                if (d.TryGetProperty("Forms", out var forms))
                    foreach (var f in forms.EnumerateArray().Skip(1))
                    {
                        var fname = f.TryGetProperty("Name", out var fn) ? fn.GetString() : "";
                        if (hide.Contains(fname)) continue;
                        int fspeed = baseSpeed;
                        if (d.TryGetProperty("Stats", out var st2))
                            foreach (var s in st2.EnumerateArray())
                                if ((s.TryGetProperty("Form", out var fv) ? fv.GetString() : "") == fname &&
                                    s.TryGetProperty("Data", out var dd) && dd.TryGetProperty("Speed", out var ds))
                                    fspeed = ds.GetInt32();
                        var fimg = "";
                        string fabil = "";
                        if (d.TryGetProperty("Forms", out var fArr))
                            foreach (var ff in fArr.EnumerateArray())
                                if ((ff.TryGetProperty("Name", out var fnn) ? fnn.GetString() : "") == fname)
                                {
                                    fimg = (ff.TryGetProperty("Image", out var fi2) ? fi2.GetString() : "") ?? "";
                                    if (ff.TryGetProperty("Abilities", out var fabs))
                                        foreach (var aa in fabs.EnumerateArray())
                                            fabil += (aa.TryGetProperty("Name", out var an2) ? an2.GetString() : "") + ",";
                                }
                        rows.Add(new { no, nameZh = name, form = fname + " 满速", speed = fspeed + 68, types, image = string.IsNullOrEmpty(fimg) ? $"/api/pokemon/{no}/image" : fimg });
                        rows.Add(new { no, nameZh = name, form = fname + " 极速", speed = (int)Math.Floor((fspeed + 68) * 1.1), types, image = string.IsNullOrEmpty(fimg) ? $"/api/pokemon/{no}/image" : fimg });
                        if (fabil.Contains("加速") || fabil.Contains("speed-boost") || fabil.Contains("轻装") || fabil.Contains("unburden") || fabil.Contains("悠游自如") || fabil.Contains("swift-swim"))
                        {
                            var fmax = (int)Math.Floor((fspeed + 68) * 1.1);
                            rows.Add(new { no, nameZh = name, form = fname + " 满速·特性翻倍", speed = (fspeed + 68) * 2, types, image = string.IsNullOrEmpty(fimg) ? $"/api/pokemon/{no}/image" : fimg });
                            rows.Add(new { no, nameZh = name, form = fname + " 极速·特性翻倍", speed = fmax * 2, types, image = string.IsNullOrEmpty(fimg) ? $"/api/pokemon/{no}/image" : fimg });
                        }
                    }
            }
            catch { }
        }
        return Ok(rows.OrderByDescending(x => (int)x.GetType().GetProperty("speed")!.GetValue(x)!));
    }

    // ---------- Pokémon HOME 排名 ----------
    [HttpGet("home-rank")]
    public IActionResult HomeRank([FromQuery] int season = 41, [FromQuery] int rule = 1)
    {
        var cache = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", season == 0 ? "rank_champions.json" : $"rank_S{season}R{rule}.json");
        if (!System.IO.File.Exists(cache))
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("python3", $"D:\\AgentPrograms\\PokemonData\\tools\\home_rank.py {season} {rule}")
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                System.Diagnostics.Process.Start(psi)!.WaitForExit(120000);
            }
            catch { }
            if (!System.IO.File.Exists(cache)) return Ok(new { items = Array.Empty<object>(), note = "抓取失败" });
        }
        var list = JsonSerializer.Deserialize<List<JsonElement>>(System.IO.File.ReadAllText(cache));
        using var conn = PokedexConn.Open();
        var items = new List<object>();
        foreach (var e in list!)
        {
            int no = e.GetProperty("no").GetInt32();
            int form = e.GetProperty("form").GetInt32();
            string zh = "", types = "", lastJson = "";
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT name_zh, types, detail_json FROM pokemon WHERE national_no=@no";
                cmd.Parameters.AddWithValue("@no", no);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    zh = r.GetString(0); types = r.GetString(1); lastJson = r.GetString(2);
                    try
                    {
                        var d = JsonDocument.Parse(r.GetString(2)).RootElement;
                        if (d.TryGetProperty("Forms", out var forms) && form > 0 && form < forms.GetArrayLength())
                            types = string.Join(",", forms[form].GetProperty("Types").EnumerateArray().Select(x => x.GetString()));
                    }
                    catch { }
                }
            }
            string img = $"/img/dex/{no}.png";
            try { var dj2 = JsonDocument.Parse(lastJson).RootElement; if (dj2.TryGetProperty("Forms", out var fms) && form > 0 && form < fms.GetArrayLength()) img = (fms[form].GetProperty("Image").GetString() ?? "") ?? img; } catch { }
            double? usage = e.TryGetProperty("usage", out var uv) ? uv.GetDouble() : (double?)null;
            double? wr = e.TryGetProperty("wr", out var wv) ? wv.GetDouble() : (double?)null;
            items.Add(new { rank = e.GetProperty("rank").GetInt32(), no, form, nameZh = zh, types, image = img, usage, wr });
        }
        return Ok(new { items });
    }

    static HashSet<int>? _champ;
    static HashSet<int> ChampionsNos()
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

    [HttpGet("usage")]
    public IActionResult Usage([FromQuery] int no, [FromQuery] int form = 0)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "usage_41_1.json");
        if (!System.IO.File.Exists(path)) return Ok(new { found = false });
        var all = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
        if (all!.TryGetValue($"{no}-{form}", out var e))
            return Ok(new { found = true, data = e });
        return Ok(new { found = false });
    }

    /// <summary>
    /// op.gg 单打榜（历史接口，保留兼容）。
    /// 注意：默认值曾是 "double"，但两个分支读的都是不含 ?format= 的默认页（单打 tab），
    /// 导致 format=double 实际返回单打数据。双打榜请用 /api/battle/opgg-double
    /// 或权威的 /api/battle/clab-rank（championslab）。
    /// </summary>
    [HttpGet("opgg-rank")]
    public IActionResult OpggRank([FromQuery] string? format = "single")
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", format == "single" ? "opgg_tier_single.json" : "opgg_tier.json");
        if (!System.IO.File.Exists(path)) return Ok(new { items = Array.Empty<object>(), note = "先运行 build_opgg_tier.py" });
        var arr = JsonSerializer.Deserialize<List<JsonElement>>(System.IO.File.ReadAllText(path));
        using var conn = PokedexConn.Open();
        var items = new List<object>();
        foreach (var e in arr!)
        {
            string name = e.GetProperty("name").GetString() ?? "";
            int no = 0; string img = "";
            using (var c = conn.CreateCommand())
            {
                c.CommandText = "SELECT national_no, types FROM pokemon WHERE name_zh=@n LIMIT 1";
                c.Parameters.AddWithValue("@n", name);
                using var r = c.ExecuteReader();
                if (r.Read()) { no = r.GetInt32(0); img = $"/img/dex/{no}.png"; }
            }
            items.Add(new { rank = e.GetProperty("rank").GetInt32(), no, nameZh = name, types = string.Join(",", e.GetProperty("types").EnumerateArray().Select(x => x.GetString())), delta = e.GetProperty("delta").GetString(), image = img });
        }
        return Ok(new { items });
    }

    [HttpPost("refresh")]
    public IActionResult Refresh()
    {
        var tools = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools");
        var log = new List<string>();
        // python 步骤
        foreach (var s in new[] { "build_opgg_tier.py", "build_opgg_usage.py", "rekey_opgg.py", "translate_items.py", "build_clab.py" })
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("python3", $"\"{Path.Combine(tools, s)}\"")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                var pr = System.Diagnostics.Process.Start(psi)!;
                if (!pr.WaitForExit(600000)) pr.Kill();
                log.Add($"{s}: exit {pr.ExitCode}");
            }
            catch (Exception ex) { log.Add($"{s}: {ex.Message}"); }
        }
        // 双打榜：playwright 有头点击抓取
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("node", $"\"{Path.Combine(tools, "capture3.js")}\"")
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = false, WorkingDirectory = "D:\\AgentPrograms\\PokemonData" };
            var pr = System.Diagnostics.Process.Start(psi)!;
            if (!pr.WaitForExit(300000)) pr.Kill();
            log.Add($"capture3.js(双打): exit {pr.ExitCode}");
        }
        catch (Exception ex) { log.Add($"capture3.js: {ex.Message}"); }
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("python3", $"\"{Path.Combine(tools, "parse_dbl2.py")}\"")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            System.Diagnostics.Process.Start(psi)!.WaitForExit(300000);
            log.Add("parse_dbl2.py: ok");
        }
        catch (Exception ex) { log.Add($"parse_dbl2.py: {ex.Message}"); }
        return Ok(new { ok = true, log });
    }
    [HttpGet("opgg-usage")]
    public IActionResult OpggUsage([FromQuery] int no)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "opgg_usage_by_no.json");
        if (!System.IO.File.Exists(path)) return Ok(new { found = false });
        var all = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
        if (all!.TryGetValue(no.ToString(), out var e))
        {
            var obj = new Dictionary<string, JsonElement>(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(e.ToString())!);
            var home = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "usage_41_1.json");
            if (System.IO.File.Exists(home))
            {
                var ha = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(home));
                if (ha != null && ha.TryGetValue(no + "-0", out var he) && he.TryGetProperty("teamZh", out var tz))
                    obj["teamZh"] = tz;
            }
            return Ok(new { found = true, data = obj });
        }
        return Ok(new { found = false });
    }

    [HttpGet("opgg-double")]
    public IActionResult OpggDouble()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "home", "opgg_double.json");
        if (!System.IO.File.Exists(path)) return Ok(new { items = Array.Empty<object>(), note = "先运行 playwright 抓取双打榜" });
        var arr = JsonSerializer.Deserialize<List<JsonElement>>(System.IO.File.ReadAllText(path));
        return Ok(new { items = arr!.Select(e => new {
            rank = e.GetProperty("rank").GetInt32(),
            no = e.TryGetProperty("no", out var nv) ? nv.GetInt32() : 0,
            nameZh = e.GetProperty("nameZh").GetString(),
            types = e.TryGetProperty("types", out var tv) ? tv.GetString() : "",
            image = (e.TryGetProperty("no", out var iv) && iv.GetInt32() > 0) ? $"/img/dex/{iv.GetInt32()}.png" : ""
        }) });
    }

}