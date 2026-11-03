using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using PokemonDex.Core.Reference;
using PokemonDex.Web.Combat;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/battle")]
public class BattleController : ControllerBase
{
    private readonly string _connStr;
    private readonly CombatDataService _combat;
    private readonly ReferenceCatalog _reference;

    public BattleController(CombatDataService combat, ReferenceCatalog reference)
    {
        _connStr = PokedexConn.String;
        _combat = combat;
        _reference = reference;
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
        public int AttackerForm { get; set; }
        public int DefenderForm { get; set; }
        public string? AttackerFormKey { get; set; }
        public string? DefenderFormKey { get; set; }
        public int Level { get; set; } = 50;
        public int DefenderLevel { get; set; } = 50;
        public bool Crit { get; set; }
        public bool AttackerBurned { get; set; }
        public int AtkBoost { get; set; }
        public int DefBoost { get; set; }
        public int SpaBoost { get; set; }
        public int SpdBoost { get; set; }
        public string? Weather { get; set; }
        public string? Terrain { get; set; }
        public string? Item { get; set; }
        public string? Ability { get; set; }
        public string? Nature { get; set; }
        public string? DefenderItem { get; set; }
        public string? DefenderAbility { get; set; }
        public string? DefenderNature { get; set; }
        public int AttackerHpPercent { get; set; } = 100;
        public int DefenderHpPercent { get; set; } = 100;
        public Dictionary<string, int>? AtkSp { get; set; }
        public Dictionary<string, int>? DefSp { get; set; }
    }

    [HttpPost("damage")]
    public IActionResult Damage([FromBody] DamageRequest req)
    {
        var validation = ValidateDamage(req);
        if (validation != null) return BadRequest(new { message = validation });
        var attacker = _combat.Build(
            req.AttackerNo, req.AttackerForm, req.AttackerFormKey, req.Level, req.AtkSp,
            req.Nature, req.Ability, req.Item, req.AtkBoost, req.SpaBoost, req.DefBoost, req.SpdBoost,
            req.AttackerBurned, req.AttackerHpPercent);
        var defender = _combat.Build(
            req.DefenderNo, req.DefenderForm, req.DefenderFormKey, req.DefenderLevel, req.DefSp,
            req.DefenderNature, req.DefenderAbility, req.DefenderItem, 0, 0, req.DefBoost, req.SpdBoost, false, req.DefenderHpPercent);
        var move = _combat.Move(req.MoveNo);
        if (attacker == null || defender == null) return NotFound(new { message = "宝可梦不存在" });
        if (move == null) return NotFound(new { message = "招式不存在" });
        var result = DamageEngine.Calculate(attacker, defender, move, new BattleContext
        {
            Weather = req.Weather,
            Terrain = req.Terrain,
            Crit = req.Crit
        });
        return Ok(result);
    }

    private static string? ValidateDamage(DamageRequest req)
    {
        if (req.Level is < 1 or > 100 || req.DefenderLevel is < 1 or > 100)
            return "等级必须在 1–100 之间。";
        if (CombatDataService.NormalizeSp(req.AtkSp).Values.Sum() > StatMath.SpBudget)
            return $"攻击方 SP 超过 {StatMath.SpBudget} 点预算。";
        if (CombatDataService.NormalizeSp(req.DefSp).Values.Sum() > StatMath.SpBudget)
            return $"防守方 SP 超过 {StatMath.SpBudget} 点预算。";
        return null;
    }

    public static object? DamageCore(SqliteConnection conn, DamageRequest req)
    {
        var move = LoadMove(conn, req.MoveNo);
        if (move == null) return null;
        var attacker = LoadPoke(conn, req.AttackerNo);
        var defender = LoadPoke(conn, req.DefenderNo);
        return DamageCore(req, move.Value, attacker, defender);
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

    /// <summary>预载攻防双方与招式后的纯计算版本：供 AI 工具与单测复用共享引擎。</summary>
    internal static object? DamageCore(DamageRequest req, in MoveRow move, in PokeRow attackerRow, in PokeRow defenderRow)
    {
        if (move.Category == "变化") return null;
        if (attackerRow.Name == "?" || defenderRow.Name == "?") return null;
        var attacker = FromRow(attackerRow, req.AttackerNo, req.Level, req.AtkSp, req.Nature, req.Ability, req.Item,
            req.AtkBoost, req.SpaBoost, req.AttackerBurned, req.AttackerHpPercent);
        var defender = FromRow(defenderRow, req.DefenderNo, req.DefenderLevel, req.DefSp, req.DefenderNature,
            req.DefenderAbility, req.DefenderItem, 0, 0, false, req.DefenderHpPercent);
        defender.DefBoost = req.DefBoost;
        defender.SpdBoost = req.SpdBoost;
        var category = move.Category switch
        {
            "物理" => MoveCategory.Physical,
            "特殊" => MoveCategory.Special,
            _ => MoveCategory.Status
        };
        if (category == MoveCategory.Status) return null;
        var spec = new MoveSpec
        {
            No = req.MoveNo,
            Name = move.Name,
            Type = move.TypeZh,
            CategoryText = move.Category,
            Category = category,
            Power = move.Power,
            Accuracy = move.Accuracy
        };
        return DamageEngine.Calculate(attacker, defender, spec, new BattleContext
        {
            Weather = req.Weather,
            Terrain = req.Terrain,
            Crit = req.Crit
        });
    }

    private static Combatant FromRow(
        PokeRow row, int no, int level, Dictionary<string, int>? sp, string? nature,
        string? ability, string? item, int atkBoost, int spaBoost, bool burned, int hpPercent)
    {
        return new Combatant
        {
            No = no,
            Name = row.Name,
            Types = row.Types.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Level = Math.Clamp(level, 1, 100),
            BaseHp = row.Hp,
            BaseAtk = row.Atk,
            BaseDef = row.Def,
            BaseSpa = row.Spa,
            BaseSpd = row.Spd,
            BaseSpe = row.Spe,
            Sp = CombatDataService.NormalizeSp(sp),
            Nature = nature,
            Ability = ability,
            Item = item,
            AtkBoost = atkBoost,
            SpaBoost = spaBoost,
            Burned = burned,
            HpPercent = Math.Clamp(hpPercent, 1, 100)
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
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().Replace("\r", "")).ToArray();
            if (lines.Length == 0) continue;
            var nameLine = lines[0].TrimEnd();
            string? item = null, ability = null; int level = 50; string? tera = null;
            var moves = new List<string>();
            var atIndex = nameLine.IndexOf('@');
            if (atIndex >= 0)
            {
                item = nameLine[(atIndex + 1)..].Trim();
                nameLine = nameLine[..atIndex].Trim();
            }
            foreach (var ln in lines.Skip(1))
            {
                if (ln.StartsWith("Item:", StringComparison.OrdinalIgnoreCase)) item = ln[5..].Trim();
                else if (ln.StartsWith("Ability:", StringComparison.OrdinalIgnoreCase)) ability = ln[8..].Trim();
                else if (ln.StartsWith("Level:", StringComparison.OrdinalIgnoreCase) && int.TryParse(ln[6..].Trim(), out var parsedLevel))
                    level = Math.Clamp(parsedLevel, 1, 100);
                else if (ln.StartsWith("Tera Type:", StringComparison.OrdinalIgnoreCase)) tera = ln[10..].Trim();
                else if (ln.StartsWith("- ")) moves.Add(ln[2..].Trim());
            }
            var pname = nameLine.Trim().TrimEnd(')');
            // 按英文名或中文名匹配
            int no = 0; string? zh = null;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT national_no, name_zh FROM pokemon WHERE LOWER(name_en)=LOWER(@n) OR name_zh=@n LIMIT 1";
                cmd.Parameters.AddWithValue("@n", pname);
                using var r = cmd.ExecuteReader();
                if (r.Read()) { no = r.GetInt32(0); zh = r.GetString(1); }
            }
            if (no == 0) { errors.Add($"未识别宝可梦: {pname}"); continue; }
            var moveItems = new List<object>();
            foreach (var moveName in moves)
            {
                var resolved = _reference.Moves.Resolve(moveName);
                if (resolved != null)
                    moveItems.Add(new { no = resolved.No, name = resolved.NameZh });
                else
                    errors.Add($"未识别招式: {moveName}");
            }
            var itemRef = string.IsNullOrWhiteSpace(item) ? null : _reference.Items.Resolve(item);
            var abilityRef = string.IsNullOrWhiteSpace(ability) ? null : _reference.Abilities.Get(ability);
            team.Add(new
            {
                no,
                nameZh = zh,
                nameEn = pname,
                item = itemRef?.NameZh ?? item,
                itemEn = itemRef == null ? null : item,
                ability = abilityRef?.NameZh ?? ability,
                abilityEn = abilityRef == null ? null : ability,
                tera = TypeChart.ToZh(tera ?? "") ?? tera,
                teraEn = TypeChart.ToZh(tera ?? "") == null ? null : tera,
                level,
                moves,
                moveItems
            });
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
            var path = RuntimePaths.CacheFile("home", "scarf.json");
            if (path != null)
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
            var path = RuntimePaths.CacheFile("home", "slow.json");
            if (path != null)
                foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, double>>(System.IO.File.ReadAllText(path))!)
                    _slow.Add(kv.Key);
        }
        catch { }
        return _slow;
    }


    // ---------- 特性表 ----------
    [HttpGet("abilities")]
    public IActionResult Abilities()
    {
        var path = Path.Combine(RuntimePaths.DataRoot(), "ability_list.json");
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
        var cacheName = season == 0 ? "rank_champions.json" : $"rank_S{season}R{rule}.json";
        var cache = RuntimePaths.CacheFile("home", cacheName);
        if (cache == null)
        {
            try
            {
                var script = RuntimePaths.RepoFile("tools", "home_rank.py");
                if (script != null)
                {
                    var psi = new System.Diagnostics.ProcessStartInfo("python", $"\"{script}\" {season} {rule}")
                    { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                    System.Diagnostics.Process.Start(psi)!.WaitForExit(120000);
                    cache = RuntimePaths.CacheFile("home", cacheName);
                }
            }
            catch { }
            if (cache == null) return Ok(new { items = Array.Empty<object>(), note = "抓取失败" });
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
            var path = RuntimePaths.CacheFile("champions.json");
            if (path == null) return _champ;
            var j = JsonSerializer.Deserialize<JsonElement>(System.IO.File.ReadAllText(path));
            foreach (var n in j.GetProperty("nos").EnumerateArray()) _champ.Add(n.GetInt32());
        }
        catch { }
        return _champ;
    }

    [HttpGet("usage")]
    public IActionResult Usage([FromQuery] int no, [FromQuery] int form = 0)
    {
        var path = RuntimePaths.CacheFile("home", "usage_41_1.json");
        if (path == null) return Ok(new { found = false });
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
        var path = RuntimePaths.CacheFile("home", format == "single" ? "opgg_tier_single.json" : "opgg_tier.json");
        if (path == null) return Ok(new { items = Array.Empty<object>(), note = "先运行 build_opgg_tier.py" });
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
        var tools = RuntimePaths.RepoDir("tools");
        var log = new List<string>();
        if (tools == null)
        {
            log.Add("tools 目录不存在：刷新需要仓库内的抓取脚本");
            return Ok(new { ok = false, log });
        }
        var workingDir = Path.GetDirectoryName(tools) ?? tools;
        // python 步骤
        foreach (var s in new[] { "build_opgg_tier.py", "build_opgg_usage.py", "rekey_opgg.py", "translate_items.py", "build_clab.py" })
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("python", $"\"{Path.Combine(tools, s)}\"")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDir };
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
            { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = false, WorkingDirectory = workingDir };
            var pr = System.Diagnostics.Process.Start(psi)!;
            if (!pr.WaitForExit(300000)) pr.Kill();
            log.Add($"capture3.js(双打): exit {pr.ExitCode}");
        }
        catch (Exception ex) { log.Add($"capture3.js: {ex.Message}"); }
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("python", $"\"{Path.Combine(tools, "parse_dbl2.py")}\"")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDir };
            System.Diagnostics.Process.Start(psi)!.WaitForExit(300000);
            log.Add("parse_dbl2.py: ok");
        }
        catch (Exception ex) { log.Add($"parse_dbl2.py: {ex.Message}"); }
        return Ok(new { ok = true, log });
    }
    [HttpGet("opgg-usage")]
    public IActionResult OpggUsage([FromQuery] int no)
    {
        var path = RuntimePaths.CacheFile("home", "opgg_usage_by_no.json");
        if (path == null) return Ok(new { found = false });
        var all = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
        if (all!.TryGetValue(no.ToString(), out var e))
        {
            var obj = new Dictionary<string, JsonElement>(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(e.ToString())!);
            var home = RuntimePaths.CacheFile("home", "usage_41_1.json");
            if (home != null)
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
        var path = RuntimePaths.CacheFile("home", "opgg_double.json");
        if (path == null) return Ok(new { items = Array.Empty<object>(), note = "先运行 playwright 抓取双打榜" });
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