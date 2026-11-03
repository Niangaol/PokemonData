using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;

namespace PokemonDex.Web.Combat;

/// <summary>把数据库与原始资料装配成共享引擎需要的攻防单位和招式。</summary>
public sealed class CombatDataService
{
    private static readonly JsonSerializerOptions DetailJson = new() { PropertyNameCaseInsensitive = true };

    private readonly PokedexRepository _repository;
    private readonly ReferenceCatalog _reference;
    private readonly Dictionary<int, PokemonDetail?> _detailCache = new();

    public CombatDataService(PokedexRepository repository, ReferenceCatalog reference)
    {
        _repository = repository;
        _reference = reference;
    }

    public PokemonDetail? Load(int no)
    {
        if (_detailCache.TryGetValue(no, out var cached)) return cached;
        var detail = _repository.GetDetail(no);
        if (detail != null)
        {
            FormResolver.Resolve(detail);
            MovesetNormalizer.Normalize(detail, _reference.Moves, RawLearnsetReader.Read(no, detail.Summary.NameZh));
        }
        _detailCache[no] = detail;
        return detail;
    }

    /// <summary>一次性载入全部图鉴，供打击面按单次查询枚举目标（避免逐只重查数据库）。</summary>
    public List<PokemonDetail> LoadAll()
    {
        var list = new List<PokemonDetail>();
        using var conn = new SqliteConnection(_repository.ConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT national_no, detail_json FROM pokemon ORDER BY national_no";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            try
            {
                var detail = JsonSerializer.Deserialize<PokemonDetail>(reader.GetString(1), DetailJson);
                if (detail == null) continue;
                FormResolver.Resolve(detail);
                list.Add(detail);
                _detailCache[detail.Summary.NationalNo] = detail;
            }
            catch
            {
                // 单条详情损坏不应中断整张表
            }
        }
        return list;
    }

    public Combatant? Build(
        int no,
        int formIdx,
        string? formKey,
        int level,
        Dictionary<string, int>? sp,
        string? nature,
        string? ability,
        string? item,
        int atkBoost,
        int spaBoost,
        int defBoost,
        int spdBoost,
        bool burned,
        int hpPercent,
        int? overrideAtk = null,
        int? overrideSpa = null,
        Dictionary<string, int>? baseOverrides = null)
    {
        var detail = Load(no);
        if (detail == null) return null;
        return BuildFromDetail(detail, formIdx, formKey, level, sp, nature, ability, item,
            atkBoost, spaBoost, defBoost, spdBoost, burned, hpPercent,
            MergeOverrides(baseOverrides, overrideAtk, overrideSpa));
    }

    public Combatant? BuildFromDetail(
        PokemonDetail detail,
        int formIdx,
        string? formKey,
        int level,
        Dictionary<string, int>? sp,
        string? nature,
        string? ability,
        string? item,
        int atkBoost,
        int spaBoost,
        int defBoost,
        int spdBoost,
        bool burned,
        int hpPercent,
        Dictionary<string, int>? baseOverrides = null)
    {
        var form = FormResolver.ResolveForm(detail, formIdx, formKey);
        if (form == null && detail.Forms.Count > 0) return null;
        var summary = detail.Summary;
        int Base(string key, int fallback)
        {
            if (baseOverrides != null && baseOverrides.TryGetValue(key, out var value) && value > 0)
                return Math.Clamp(value, 1, 999);
            return fallback;
        }
        return new Combatant
        {
            No = summary.NationalNo,
            Name = formIdx == 0 || form == null ? summary.NameZh : form.Name,
            FormKey = form?.Key ?? "",
            Types = form?.Types ?? summary.Types,
            Level = Math.Clamp(level, 1, 100),
            BaseHp = Base("hp", form?.Hp ?? summary.Hp),
            BaseAtk = Base("atk", form?.Attack ?? summary.Attack),
            BaseDef = Base("def", form?.Defense ?? summary.Defense),
            BaseSpa = Base("spa", form?.SpAttack ?? summary.SpAttack),
            BaseSpd = Base("spd", form?.SpDefense ?? summary.SpDefense),
            BaseSpe = Base("spe", form?.Speed ?? summary.Speed),
            Sp = NormalizeSp(sp),
            Nature = nature,
            Ability = ability,
            Item = item,
            AtkBoost = Math.Clamp(atkBoost, -6, 6),
            SpaBoost = Math.Clamp(spaBoost, -6, 6),
            DefBoost = Math.Clamp(defBoost, -6, 6),
            SpdBoost = Math.Clamp(spdBoost, -6, 6),
            Burned = burned,
            HpPercent = Math.Clamp(hpPercent, 1, 100)
        };
    }

    private static Dictionary<string, int>? MergeOverrides(Dictionary<string, int>? baseOverrides, int? atk, int? spa)
    {
        if (atk == null && spa == null) return baseOverrides == null ? null : NormalizeBaseOverrides(baseOverrides);
        var merged = NormalizeBaseOverrides(baseOverrides) ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (atk != null) merged["atk"] = atk.Value;
        if (spa != null) merged["spa"] = spa.Value;
        return merged;
    }

    public static Dictionary<string, int>? NormalizeBaseOverrides(IReadOnlyDictionary<string, int>? values)
    {
        if (values == null) return null;
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in values)
        {
            var normalized = key.ToLowerInvariant() switch
            {
                "speed" => "spe",
                "sp_attack" or "spatk" => "spa",
                "sp_defense" or "spdef" => "spd",
                "attack" => "atk",
                "defense" => "def",
                _ => key.ToLowerInvariant()
            };
            if (normalized is "hp" or "atk" or "def" or "spa" or "spd" or "spe" && value > 0)
                result[normalized] = value;
        }
        return result.Count > 0 ? result : null;
    }

    public MoveSpec? Move(int no)
    {
        var move = _reference.Moves.Get(no);
        if (move == null) return null;
        var category = move.Category switch
        {
            "物理" => MoveCategory.Physical,
            "特殊" => MoveCategory.Special,
            _ => MoveCategory.Status
        };
        return new MoveSpec
        {
            No = move.No,
            Name = move.NameZh,
            Type = move.Type,
            CategoryText = move.Category,
            Category = category,
            Power = move.Power,
            Accuracy = move.Accuracy,
            EffectFlags = move.EffectFlags.ToList()
        };
    }

    public MoveSpec? MoveByName(string name)
    {
        var move = _reference.Moves.Resolve(name);
        return move == null ? null : Move(move.No);
    }

    public List<MoveSpec> DamagingMoves(PokemonDetail detail, string? formKey, int limit = 200)
    {
        var rows = detail.LearnableMoves.Concat(detail.MachineMoves).Concat(detail.EggMoves)
            .Where(m => m.IsDamaging)
            .Where(m => formKey == null || m.FormKeys.Count == 0 || m.FormKeys.Contains(formKey))
            .GroupBy(m => m.MoveNo)
            .Select(g => g.First())
            .Where(m => m.MoveNo > 0)
            .OrderByDescending(m => m.PowerValue)
            .ThenBy(m => m.Name, StringComparer.CurrentCulture)
            .Take(limit);
        return rows.Select(m => Move(m.MoveNo)).Where(m => m != null).Cast<MoveSpec>().ToList();
    }

    public static Dictionary<string, int> NormalizeSp(IReadOnlyDictionary<string, int>? sp)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (sp == null) return result;
        foreach (var (key, value) in sp)
        {
            var normalized = key.ToLowerInvariant() switch
            {
                "speed" => "spe",
                "sp_attack" or "spatk" => "spa",
                "sp_defense" or "spdef" => "spd",
                "attack" => "atk",
                "defense" => "def",
                _ => key.ToLowerInvariant()
            };
            if (normalized is "hp" or "atk" or "def" or "spa" or "spd" or "spe")
                result[normalized] = Math.Clamp(value, 0, StatMath.SpMax);
        }
        return result;
    }
}
