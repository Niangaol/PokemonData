using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Store;
using PokemonDex.Web.Combat;

namespace PokemonDex.Web.Controllers;

/// <summary>
/// 打击面与两回合模拟。目标枚举、最佳招式、伤害与剩余 HP 全部走共享 DamageEngine，
/// 不再维护第二套伤害公式。
/// </summary>
[ApiController]
[Route("api/battle")]
public class CoverageController : ControllerBase
{
    private static HashSet<int>? _champ;
    private static DateTime _champMtime = DateTime.MinValue;
    private static string _champStamp = "none";
    private readonly DerivedStore _derived;
    private readonly CombatDataService _combat;

    public CoverageController(DerivedStore derived, CombatDataService combat)
    {
        _derived = derived;
        _combat = combat;
    }

    private static readonly JsonSerializerOptions CamelJson = new(JsonSerializerDefaults.Web);

    public class CoverageRequest
    {
        public int AttackerNo { get; set; }
        public int AttackerForm { get; set; }
        public string? AttackerFormKey { get; set; }
        public List<int?> MoveNos { get; set; } = new();
        public int Level { get; set; } = 50;
        public string AtkPreset { get; set; } = "max";
        public string DefPreset { get; set; } = "bulky";
        public string? Weather { get; set; }
        public string? Terrain { get; set; }
        public int AtkBoost { get; set; }
        public int SpaBoost { get; set; }
        public int DefBoost { get; set; }
        public int SpdBoost { get; set; }
        public bool Crit { get; set; }
        public int HpPercent { get; set; } = 100;
        public string? AttackerAbility { get; set; }
        public string? AttackerItem { get; set; }
        public string? DefenderAbility { get; set; }
        public string? DefenderItem { get; set; }
        public Dictionary<string, int>? AtkSp { get; set; }
        public string? AtkNature { get; set; }
        public Dictionary<string, int>? AtkBase { get; set; }
    }

    public class DuelRequest : CoverageRequest { }

    private sealed record TargetBuild(int FormIdx, string FormKey, string NameZh, string Types);

    private sealed record CoverageTarget(
        int No, int FormIdx, string FormKey, string NameZh, string Types, int Hp,
        string BestMove, int BestMoveNo, double MinPct, double MaxPct, int Hits, bool Ko, double Effectiveness);

    private sealed record DuelTarget(
        int No, int FormIdx, string FormKey, string NameZh, string Types,
        bool Win, int Turns, double MyHpPct, double OppHpPct, string BestMove, int BestMoveNo);

    private static HashSet<int> Champions()
    {
        var path = RuntimePaths.CacheFile("champions.json");
        var mtime = path == null ? DateTime.MinValue : System.IO.File.GetLastWriteTimeUtc(path);
        if (_champ != null && mtime == _champMtime) return _champ;

        _champ = new HashSet<int>();
        _champMtime = mtime;
        try
        {
            if (path != null)
            {
                var root = JsonSerializer.Deserialize<JsonElement>(System.IO.File.ReadAllText(path));
                if (root.TryGetProperty("nos", out var nos))
                    foreach (var no in nos.EnumerateArray())
                        if (no.TryGetInt32(out var value)) _champ.Add(value);
            }
        }
        catch
        {
            // 缓存文件缺失时按全图鉴计算
        }
        _champStamp = $"{mtime.Ticks}:{_champ.Count}";
        return _champ;
    }

    [HttpGet("roster")]
    public IActionResult Roster()
    {
        var champ = Champions();
        var items = new List<object>();
        foreach (var detail in _combat.LoadAll())
        {
            var no = detail.Summary.NationalNo;
            if (champ.Count > 0 && !champ.Contains(no)) continue;
            if (detail.Forms.Count == 0)
            {
                items.Add(new { no, formIdx = 0, formKey = "", name = detail.Summary.NameZh, types = string.Join(",", detail.Summary.Types) });
                continue;
            }
            for (var i = 0; i < detail.Forms.Count; i++)
            {
                var form = detail.Forms[i];
                if (i > 0 && !form.BattleEligible) continue;
                items.Add(new
                {
                    no,
                    formIdx = i,
                    formKey = form.Key,
                    name = i == 0 ? detail.Summary.NameZh : $"{detail.Summary.NameZh} {form.Name}",
                    types = string.Join(",", form.Types)
                });
            }
        }
        return Ok(new { items, engineVersion = DamageEngine.Version });
    }

    [HttpPost("coverage")]
    public IActionResult Coverage([FromBody] CoverageRequest req)
    {
        var prepared = Prepare(req);
        if (prepared.Error != null) return BadRequest(prepared.Error);
        var cacheKey = CacheKey("cov", req);
        if (TryGetCached(cacheKey) is { } cached) return Content(cached, "application/json");

        var attacker = prepared.Attacker!;
        var moves = prepared.Moves;
        if (moves.Count == 0)
            return Ok(new { attacker = attacker.Name, attackerFormKey = attacker.FormKey, engineVersion = DamageEngine.Version, targets = Array.Empty<object>(), note = "所选招式不存在或全部为变化招式" });

        var champ = Champions();
        var context = prepared.Context!;
        var defSp = PresetSp(req.DefPreset, defender: true);
        var targets = new List<CoverageTarget>();
        var warnings = new HashSet<string>(prepared.Warnings, StringComparer.Ordinal);

        foreach (var detail in _combat.LoadAll())
        {
            var no = detail.Summary.NationalNo;
            if (no == req.AttackerNo) continue;
            if (champ.Count > 0 && !champ.Contains(no)) continue;
            for (var i = 0; i < Math.Max(1, detail.Forms.Count); i++)
            {
                if (i > 0 && !detail.Forms[i].BattleEligible) continue;
                var built = BuildTarget(detail, i);
                if (built == null) continue;
                var defender = _combat.BuildFromDetail(detail, i, built.FormKey, prepared.Level,
                    defSp, null, req.DefenderAbility, req.DefenderItem,
                    0, 0, 0, 0, false, 100);
                if (defender == null) continue;
                var targetHp = StatMath.Hp(defender.BaseHp, defender.Level, StatMath.Sp(defender, "hp"));

                DamageResult? best = null;
                foreach (var move in moves)
                {
                    var result = DamageEngine.Calculate(attacker, defender, move, context);
                    foreach (var warning in result.Warnings) warnings.Add(warning);
                    if (best == null || result.HitsToKoMax < best.HitsToKoMax
                        || (result.HitsToKoMax == best.HitsToKoMax && result.MaxDamage > best.MaxDamage))
                        best = result;
                }

                if (best == null || best.Effectiveness <= 0)
                {
                    targets.Add(new CoverageTarget(no, i, built.FormKey, built.NameZh, built.Types, targetHp,
                        "无效", 0, 0, 0, 999, false, 0));
                    continue;
                }
                targets.Add(new CoverageTarget(no, i, built.FormKey, built.NameZh, built.Types, targetHp,
                    best.Move, best.MoveNo, best.HpPercentMin, best.HpPercentMax,
                    best.HitsToKoMax, best.HitsToKoMax <= 2, best.Effectiveness));
            }
        }

        var sorted = targets.OrderBy(x => x.Ko ? 0 : 1).ThenBy(x => x.Hits).ThenByDescending(x => x.MaxPct).ToList();
        var response = new
        {
            attacker = attacker.Name,
            attackerFormKey = attacker.FormKey,
            engineVersion = DamageEngine.Version,
            moves = moves.Select(m => new { m.No, m.Name, m.Type, m.CategoryText, m.Power, m.Accuracy, IsStatusMove = m.IsStatus }),
            total = sorted.Count,
            koCount = sorted.Count(x => x.Ko),
            warnings = warnings.ToList(),
            targets = sorted.Select(x => new
            {
                x.No, x.FormIdx, x.FormKey, x.NameZh, x.Types, x.Hp,
                x.BestMove, x.BestMoveNo, x.MinPct, x.MaxPct, x.Hits, x.Ko, x.Effectiveness
            })
        };
        var json = JsonSerializer.Serialize(response, CamelJson);
        TrySetCached(cacheKey, json);
        return Content(json, "application/json");
    }

    [HttpPost("coverage-duel")]
    public IActionResult CoverageDuel([FromBody] DuelRequest req)
    {
        var prepared = Prepare(req);
        if (prepared.Error != null) return BadRequest(prepared.Error);
        var cacheKey = CacheKey("duel", req);
        if (TryGetCached(cacheKey) is { } cached) return Content(cached, "application/json");

        var attacker = prepared.Attacker!;
        var moves = prepared.Moves;
        if (moves.Count == 0)
            return Ok(new { attacker = attacker.Name, attackerFormKey = attacker.FormKey, engineVersion = DamageEngine.Version, targets = Array.Empty<object>(), note = "所选招式不存在或全部为变化招式" });

        var champ = Champions();
        var context = prepared.Context!;
        var defSp = PresetSp(req.DefPreset, defender: true);
        var targets = new List<DuelTarget>();
        var warnings = new HashSet<string>(prepared.Warnings, StringComparer.Ordinal);

        foreach (var detail in _combat.LoadAll())
        {
            var no = detail.Summary.NationalNo;
            if (no == req.AttackerNo) continue;
            if (champ.Count > 0 && !champ.Contains(no)) continue;
            for (var i = 0; i < Math.Max(1, detail.Forms.Count); i++)
            {
                if (i > 0 && !detail.Forms[i].BattleEligible) continue;
                var built = BuildTarget(detail, i);
                if (built == null) continue;
                var defender = _combat.BuildFromDetail(detail, i, built.FormKey, prepared.Level,
                    defSp, null, req.DefenderAbility, req.DefenderItem,
                    0, 0, 0, 0, false, 100);
                if (defender == null) continue;
                var defenderMoves = DefenderMoves(detail, built.FormKey);
                var outcome = DuelSimulator.Simulate(attacker, defender, moves, defenderMoves, context);
                targets.Add(new DuelTarget(no, i, built.FormKey, built.NameZh, built.Types,
                    outcome.Win, outcome.Turns, outcome.MyHpPct, outcome.OppHpPct, outcome.BestMove, outcome.BestMoveNo));
            }
        }

        var sorted = targets.OrderByDescending(x => x.Win).ThenBy(x => x.Turns).ThenByDescending(x => x.MyHpPct).ToList();
        var response = new
        {
            attacker = attacker.Name,
            attackerFormKey = attacker.FormKey,
            engineVersion = DamageEngine.Version,
            moves = moves.Select(m => new { m.No, m.Name, m.Type, m.CategoryText, m.Power, m.Accuracy, IsStatusMove = m.IsStatus }),
            total = sorted.Count,
            winCount = sorted.Count(x => x.Win),
            warnings = warnings.ToList(),
            targets = sorted.Select(x => new
            {
                x.No, x.FormIdx, x.FormKey, x.NameZh, x.Types,
                x.Win, x.Turns, x.MyHpPct, x.OppHpPct, x.BestMove, x.BestMoveNo
            })
        };
        var json = JsonSerializer.Serialize(response, CamelJson);
        TrySetCached(cacheKey, json);
        return Content(json, "application/json");
    }

    private sealed record Prepared(
        Combatant? Attacker, List<MoveSpec> Moves, BattleContext? Context,
        int Level, List<string> Warnings, object? Error);

    private Prepared Prepare(CoverageRequest req)
    {
        var level = req.Level <= 0 ? 50 : req.Level;
        if (level is < 1 or > 100)
            return Error("等级必须在 1 到 100 之间。", "level");
        if (req.AttackerNo <= 0)
            return Error("缺少攻击方编号。", "attackerNo");

        var presetSp = PresetSp(req.AtkPreset, defender: false);
        if (req.AtkSp != null)
        {
            foreach (var (key, value) in CombatDataService.NormalizeSp(req.AtkSp))
                presetSp[key] = value;
            var total = StatMath.TotalSp(presetSp);
            if (total > StatMath.SpBudget)
                return Error($"SP 超出预算：{total} / {StatMath.SpBudget}。", "atkSp");
        }

        var attacker = _combat.Build(req.AttackerNo, req.AttackerForm, req.AttackerFormKey, level,
            presetSp, req.AtkNature, req.AttackerAbility, req.AttackerItem,
            req.AtkBoost, req.SpaBoost, req.DefBoost, req.SpdBoost, false,
            req.HpPercent <= 0 ? 100 : req.HpPercent,
            baseOverrides: req.AtkBase == null ? null : CombatDataService.NormalizeBaseOverrides(req.AtkBase));
        if (attacker == null)
            return Error("攻击方不存在或形态无效。", "attackerNo", "attackerForm");

        var moves = new List<MoveSpec>();
        foreach (var no in (req.MoveNos ?? new List<int?>()).Where(x => x.HasValue).Select(x => x!.Value).Distinct().Take(4))
        {
            var move = _combat.Move(no);
            if (move == null || move.IsStatus) continue;
            moves.Add(move);
        }

        var warnings = new List<string>();
        var context = new BattleContext
        {
            Weather = NormalizeOption(req.Weather),
            Terrain = NormalizeOption(req.Terrain),
            Crit = req.Crit
        };
        return new Prepared(attacker, moves, context, level, warnings, null);
    }

    private static string? NormalizeOption(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static Prepared Error(string message, params string[] fields)
        => new(null, new List<MoveSpec>(), null, 50, new List<string>(), new { message, errors = fields.Select(f => new { field = f, message }) });

    private TargetBuild? BuildTarget(PokemonDetail detail, int formIdx)
    {
        if (detail.Forms.Count == 0)
        {
            var summary = detail.Summary;
            return new TargetBuild(0, "", summary.NameZh, string.Join(",", summary.Types));
        }
        var form = FormResolver.ResolveForm(detail, formIdx, null);
        if (form == null) return null;
        var name = formIdx == 0 ? detail.Summary.NameZh : $"{detail.Summary.NameZh} {form.Name}";
        return new TargetBuild(formIdx, form.Key, name, string.Join(",", form.Types));
    }

    private List<MoveSpec> DefenderMoves(PokemonDetail detail, string formKey)
    {
        var result = new List<MoveSpec>();
        var seen = new HashSet<int>();
        try
        {
            var path = RuntimePaths.CacheFile("home", "opgg_usage_by_no.json");
            if (path != null)
            {
                var all = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(System.IO.File.ReadAllText(path));
                if (all != null && all.TryGetValue(detail.Summary.NationalNo.ToString(), out var entry)
                    && entry.TryGetProperty("moves", out var moveArray))
                {
                    foreach (var item in moveArray.EnumerateArray().Take(4))
                    {
                        if (!item.TryGetProperty("name", out var nameElement)) continue;
                        var move = _combat.MoveByName(nameElement.GetString() ?? "");
                        if (move == null || move.IsStatus || !seen.Add(move.No)) continue;
                        result.Add(move);
                    }
                }
            }
        }
        catch
        {
            // 使用率缓存损坏时退回学习集
        }
        if (result.Count > 0) return result;

        foreach (var move in detail.LearnableMoves.Concat(detail.MachineMoves).Concat(detail.EggMoves)
                     .OrderByDescending(m => m.PowerValue))
        {
            var spec = _combat.MoveByName(move.Name);
            if (spec == null || spec.IsStatus || !seen.Add(spec.No)) continue;
            result.Add(spec);
            if (result.Count >= 4) break;
        }
        if (result.Count == 0 && _combat.MoveByName("撞击") is { } tackle)
            result.Add(tackle);
        return result;
    }

    private static Dictionary<string, int> PresetSp(string? preset, bool defender)
    {
        var key = (preset ?? "").Trim().ToLowerInvariant();
        var sp = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Set(string stat, int value) => sp[stat] = value;
        if (defender)
        {
            switch (key)
            {
                case "bulky":
                    Set("hp", 32); Set("def", 17); Set("spd", 17);
                    break;
                case "hp32":
                    Set("hp", 32);
                    break;
                case "physwall":
                    Set("hp", 32); Set("def", 32);
                    break;
                case "spcwall":
                    Set("hp", 32); Set("spd", 32);
                    break;
                case "physical":
                    Set("hp", 32); Set("atk", 32);
                    break;
                case "special":
                    Set("hp", 32); Set("spa", 32);
                    break;
                case "speedy":
                    Set("hp", 32); Set("spe", 32);
                    break;
            }
            return sp;
        }
        switch (key)
        {
            case "max":
                Set("hp", 2); Set("atk", 32); Set("spa", 32);
                break;
            case "physical":
                Set("hp", 2); Set("atk", 32); Set("spe", 32);
                break;
            case "special":
                Set("hp", 2); Set("spa", 32); Set("spe", 32);
                break;
            case "speedy":
                Set("hp", 32); Set("spe", 32);
                break;
            case "bulky":
                Set("hp", 32); Set("def", 17); Set("spd", 17);
                break;
        }
        return sp;
    }

    private string CacheKey(string prefix, CoverageRequest req)
    {
        Champions();
        var payload = JsonSerializer.Serialize(new
        {
            engine = DamageEngine.Version,
            champ = _champStamp,
            level = req.Level <= 0 ? 50 : req.Level,
            req.AttackerNo,
            req.AttackerForm,
            req.AttackerFormKey,
            req.MoveNos,
            req.AtkPreset,
            req.DefPreset,
            weather = NormalizeOption(req.Weather),
            terrain = NormalizeOption(req.Terrain),
            req.AtkBoost,
            req.SpaBoost,
            req.DefBoost,
            req.SpdBoost,
            req.Crit,
            req.HpPercent,
            req.AttackerAbility,
            req.AttackerItem,
            req.DefenderAbility,
            req.DefenderItem,
            req.AtkSp,
            req.AtkNature,
            req.AtkBase
        }, CamelJson);
        return DerivedStore.CoverageKey($"web-{prefix}", payload);
    }

    private string? TryGetCached(string key)
    {
        try { return _derived.GetCoverage(key); }
        catch { return null; }
    }

    private void TrySetCached(string key, string json)
    {
        try { _derived.SetCoverage(key, json); }
        catch { }
    }
}
