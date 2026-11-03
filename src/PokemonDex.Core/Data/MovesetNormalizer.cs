using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;

namespace PokemonDex.Core.Data;

/// <summary>
/// 学习集统一归一化：补全招式编号与资料、保留变化招式、合并原始数据中缺失的条目，
/// 并把每招关联到可用形态。所有读取宝可梦详情的调用方共用这一份规则。
/// </summary>
public static class MovesetNormalizer
{
    public static void Normalize(PokemonDetail detail, MoveCatalog catalog, RawLearnsetBundle? raw)
    {
        if (raw != null)
        {
            MergeRaw(detail.LearnableMoves, raw.Learnable, "level-up", catalog);
            MergeRaw(detail.MachineMoves, raw.Machine, "machine", catalog);
            MergeRaw(detail.EggMoves, raw.Egg, "egg", catalog);
        }
        var forms = detail.Forms.Select(f => string.IsNullOrWhiteSpace(f.Key) ? f.Name : f.Key)
            .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        NormalizeList(detail.LearnableMoves, "level-up", catalog, forms);
        NormalizeList(detail.MachineMoves, "machine", catalog, forms);
        NormalizeList(detail.EggMoves, "egg", catalog, forms);
    }

    private static void MergeRaw(List<MoveEntry> target, List<RawLearnsetMove> raw, string source, MoveCatalog catalog)
    {
        if (raw.Count == 0) return;
        var seen = new HashSet<string>(target.Select(EntryKey), StringComparer.OrdinalIgnoreCase);
        foreach (var rawMove in raw)
        {
            var hit = catalog.Resolve(rawMove.Name);
            var key = entryKey(hit?.NameZh ?? rawMove.Name, rawMove.Form);
            if (!seen.Add(key)) continue;
            target.Add(new MoveEntry
            {
                Form = rawMove.Form,
                Name = hit?.NameZh ?? rawMove.Name,
                RawName = rawMove.Name,
                MoveNo = hit?.No ?? 0,
                Level = rawMove.Level,
                Machine = rawMove.Machine,
                Power = rawMove.Power,
                Accuracy = rawMove.Accuracy,
                Pp = rawMove.Pp,
                Parents = rawMove.Parents,
                Sources = new List<string> { source }
            });
        }
    }

    private static void NormalizeList(List<MoveEntry> list, string source, MoveCatalog catalog, List<string> forms)
    {
        foreach (var move in list)
        {
            move.Sources = move.Sources.Count == 0
                ? new List<string> { source }
                : move.Sources.Append(source).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            move.RawName ??= move.Name;
            var hit = catalog.Resolve(move.Name) ?? catalog.Resolve(move.RawName);
            if (hit != null)
            {
                move.MoveNo = hit.No;
                move.Name = hit.NameZh;
                move.Type = hit.Type;
                move.Category = hit.Category;
                move.Power = hit.PowerText;
                move.Accuracy = hit.AccuracyText;
                move.Pp = hit.PpText;
                move.PowerValue = hit.Power;
                move.AccuracyValue = hit.Accuracy;
                move.PpValue = hit.Pp;
                move.PpMax = hit.PpMax;
                move.Description = hit.ShortEffect ?? move.Description;
                move.Range = hit.Range;
                move.AdditionalEffect = hit.AdditionalEffect;
                move.Details = hit.Details;
                move.MoveChanges = hit.MoveChanges;
                move.Flags = hit.EffectFlags.ToList();
                move.HasDetail = hit.HasDetail;
                if (move.EffectTags.Count == 0) move.EffectTags = hit.EffectFlags.ToList();
            }
            else
            {
                move.PowerValue = TextNormalizer.IntValue(move.Power) ?? 0;
                move.AccuracyValue = TextNormalizer.IntValue(move.Accuracy) ?? 0;
                move.PpValue = TextNormalizer.PpValue(move.Pp).value;
            }
            move.IsDamaging = move.PowerValue > 0 && move.Category != "变化";
            move.FormKeys = ResolveFormKeys(move.Form, forms);
        }
        // 同一形态下同名招式只保留一条，来源与遗传父代合并。
        var deduped = list.GroupBy(m => entryKey(m.Name, m.Form), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First();
                first.Sources = g.SelectMany(x => x.Sources).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                first.Parents = g.SelectMany(x => x.Parents).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                return first;
            })
            .ToList();
        list.Clear();
        list.AddRange(deduped);
    }

    private static List<string> ResolveFormKeys(string? form, List<string> forms)
    {
        if (forms.Count == 0) return new List<string>();
        var value = TextNormalizer.NormalizeMoveName(form);
        if (string.IsNullOrWhiteSpace(value) || value is "一般" or "普通" or "通常" or "全部")
            return forms.ToList();
        var matched = forms.Where(f => f.Contains(value, StringComparison.OrdinalIgnoreCase)
                                    || value.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matched.Count > 0) return matched;
        return forms.ToList();
    }

    private static string EntryKey(MoveEntry entry) => entryKey(entry.Name, entry.Form);

    private static string entryKey(string name, string? form)
        => TextNormalizer.NormalizeMoveName(name) + "|" + TextNormalizer.NormalizeMoveName(form);
}
