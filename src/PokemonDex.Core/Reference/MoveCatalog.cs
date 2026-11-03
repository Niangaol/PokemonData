using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PokemonDex.Core.Reference;

public sealed class MoveCatalog
{
    private readonly List<MoveReference> _all = new();
    private readonly Dictionary<int, MoveReference> _byNo = new();
    private readonly Dictionary<string, MoveReference> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _aliasNames = new(StringComparer.OrdinalIgnoreCase);
    public string? Note { get; }
    public bool Available => _all.Count > 0;

    public MoveCatalog(string dataRoot, string? connectionString)
    {
        try
        {
            LoadFromFile(Path.Combine(dataRoot, "move_list.json"));
            if (_all.Count == 0 && !string.IsNullOrWhiteSpace(connectionString))
                LoadFromDatabase(connectionString);
            LoadDetails(Path.Combine(dataRoot, "moves"));
            BuildIndexes();
            if (_all.Count == 0) Note = "未找到招式数据，请先导入数据集。";
            else if (_all.All(m => !m.HasDetail)) Note = "当前仅有招式基础资料；数据集缺少 moves/ 详情目录。";
        }
        catch (Exception ex)
        {
            Note = "读取招式资料失败：" + ex.Message;
        }
    }

    public IReadOnlyList<MoveReference> All => _all;
    public MoveReference? Get(int no) => _byNo.TryGetValue(no, out var move) ? move : null;

    public MoveReference? Resolve(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return null;
        if (_byName.TryGetValue(rawName.Trim(), out var exact)) return exact;
        var normalized = TextNormalizer.NormalizeMoveName(rawName);
        if (_byName.TryGetValue(normalized, out var hit)) return hit;
        // 某些学习集在名称后附加来源说明，用最长已知名前缀回退。
        var best = _byName.Keys
            .Where(k => k.Length > 1 && normalized.StartsWith(k, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(k => k.Length)
            .FirstOrDefault();
        return best != null ? _byName[best] : null;
    }

    public ReferencePage<MoveReference> Search(MoveQuery query)
    {
        IEnumerable<MoveReference> rows = _all;
        var types = Split(query.Type);
        var categories = Split(query.Category);
        if (types.Count > 0) rows = rows.Where(m => types.Contains(m.Type));
        if (categories.Count > 0) rows = rows.Where(m => categories.Contains(m.Category));
        if (query.Generation is > 0) rows = rows.Where(m => m.Generation == query.Generation);
        if (query.PowerMin is not null) rows = rows.Where(m => m.Power >= query.PowerMin);
        if (query.PowerMax is not null) rows = rows.Where(m => m.Power <= query.PowerMax);
        if (query.HasDetail) rows = rows.Where(m => m.HasDetail);
        if (query.DamagingOnly) rows = rows.Where(m => m.IsDamaging);
        if (!string.IsNullOrWhiteSpace(query.Flag))
            rows = rows.Where(m => m.EffectFlags.Contains(query.Flag, StringComparer.Ordinal));
        var q = TextNormalizer.SearchKey(query.Q);
        if (q.Length > 0)
            rows = rows.Where(m => m.SearchText.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));

        var filtered = rows.ToList();
        int NameRank(MoveReference m)
        {
            if (q.Length == 0) return 0;
            var zh = TextNormalizer.SearchKey(m.NameZh);
            var en = TextNormalizer.SearchKey(m.NameEn);
            var ja = TextNormalizer.SearchKey(m.NameJa);
            if (zh == q || en == q || ja == q) return 0;
            if (zh.StartsWith(q) || en.StartsWith(q) || ja.StartsWith(q)) return 1;
            if (zh.Contains(q) || en.Contains(q) || ja.Contains(q)) return 2;
            return 3;
        }
        var ordered = filtered.OrderBy(NameRank);
        ordered = query.Sort switch
        {
            "name" => ordered.ThenBy(m => m.NameZh, StringComparer.CurrentCulture),
            "power" => ordered.ThenByDescending(m => m.Power).ThenBy(m => m.NameZh),
            "accuracy" => ordered.ThenByDescending(m => m.Accuracy).ThenBy(m => m.NameZh),
            "pp" => ordered.ThenByDescending(m => m.Pp).ThenBy(m => m.NameZh),
            _ => ordered.ThenBy(m => m.No)
        };
        filtered = ordered.ToList();

        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 200);
        return new ReferencePage<MoveReference>
        {
            Total = filtered.Count,
            Page = page,
            PageSize = size,
            Available = Available,
            Note = Note,
            Items = filtered.Skip((page - 1) * size).Take(size).ToList(),
            Facets = BuildFacets(_all)
        };
    }

    private void LoadFromFile(string path)
    {
        if (!File.Exists(path)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            var no = ParseNo(Str(row, "id"));
            var name = Str(row, "name_zh");
            if (no <= 0 || string.IsNullOrWhiteSpace(name)) continue;
            var powerText = Str(row, "power");
            var accText = Str(row, "accuracy");
            var ppText = Str(row, "pp");
            var power = TextNormalizer.IntValue(powerText) ?? 0;
            var accuracy = TextNormalizer.IntValue(accText) ?? 0;
            var (pp, ppMax) = TextNormalizer.PpValue(ppText);
            var category = Str(row, "category");
            var isZ = !string.IsNullOrWhiteSpace(Str(row, "is_z")) && Str(row, "is_z") != "null";
            _all.Add(new MoveReference
            {
                No = no,
                NameZh = name,
                NameEn = Str(row, "name_en"),
                NameJa = Str(row, "name_jp"),
                Type = Str(row, "type"),
                Category = category,
                Power = power,
                Accuracy = accuracy,
                Pp = pp,
                PpMax = ppMax,
                PowerText = string.IsNullOrWhiteSpace(powerText) ? "—" : powerText,
                AccuracyText = string.IsNullOrWhiteSpace(accText) ? "—" : accText,
                PpText = string.IsNullOrWhiteSpace(ppText) ? "—" : ppText,
                Generation = TextNormalizer.IntValue(Str(row, "generation")),
                IsZ = isZ,
                IsDamaging = power > 0 && category != "变化",
                ShortEffect = Str(row, "description")
            });
        }
    }

    private void LoadFromDatabase(string connectionString)
    {
        using var conn = new SqliteConnection(connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT move_no, name_zh, name_ja, name_en, type, category, power, accuracy, pp, description, generation FROM moves";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var powerText = reader.IsDBNull(6) ? "" : reader.GetString(6);
            var accText = reader.IsDBNull(7) ? "" : reader.GetString(7);
            var ppText = reader.IsDBNull(8) ? "" : reader.GetString(8);
            var power = TextNormalizer.IntValue(powerText) ?? 0;
            var (pp, ppMax) = TextNormalizer.PpValue(ppText);
            var category = reader.IsDBNull(5) ? "" : reader.GetString(5);
            _all.Add(new MoveReference
            {
                No = reader.GetInt32(0),
                NameZh = reader.GetString(1),
                NameJa = reader.IsDBNull(2) ? "" : reader.GetString(2),
                NameEn = reader.IsDBNull(3) ? "" : reader.GetString(3),
                Type = reader.IsDBNull(4) ? "" : reader.GetString(4),
                Category = category,
                Power = power,
                Accuracy = TextNormalizer.IntValue(accText) ?? 0,
                Pp = pp,
                PpMax = ppMax,
                PowerText = string.IsNullOrWhiteSpace(powerText) ? "—" : powerText,
                AccuracyText = string.IsNullOrWhiteSpace(accText) ? "—" : accText,
                PpText = string.IsNullOrWhiteSpace(ppText) ? "—" : ppText,
                Generation = reader.IsDBNull(10) ? null : reader.GetInt32(10),
                IsDamaging = power > 0 && category != "变化",
                ShortEffect = reader.IsDBNull(9) ? null : reader.GetString(9)
            });
        }
    }

    private void LoadDetails(string dir)
    {
        if (!Directory.Exists(dir)) return;
        var byName = _all.GroupBy(m => TextNormalizer.NormalizeMoveName(m.NameZh))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            MoveReference? move = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var detailName = Str(root, "name_zh");
                if (string.IsNullOrWhiteSpace(detailName)) detailName = Path.GetFileNameWithoutExtension(file);
                if (!byName.TryGetValue(TextNormalizer.NormalizeMoveName(detailName), out move))
                    move = Resolve(detailName);
                if (move == null) continue;
                ApplyDetail(move, root);
            }
            catch
            {
                // 单个损坏文件不应影响整个资料库
            }
        }
    }

    private static void ApplyDetail(MoveReference move, JsonElement root)
    {
        move.HasDetail = true;
        move.Range = Str(root, "range");
        move.Intro = Str(root, "intro");
        move.AdditionalEffect = Str(root, "additional_effect");
        move.Details = Str(root, "details");
        move.MoveChanges = Str(root, "move_changes");
        move.EffectFlags = Strings(root, "effect").Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var ppText = Str(root, "pp");
        if (!string.IsNullOrWhiteSpace(ppText))
        {
            var (pp, ppMax) = TextNormalizer.PpValue(ppText);
            if (pp > 0) move.Pp = pp;
            move.PpMax = ppMax ?? move.PpMax;
            move.PpText = ppText;
        }
        var power = TextNormalizer.IntValue(Str(root, "power"));
        if (move.Power == 0 && power is > 0)
        {
            move.Power = power.Value;
            move.IsDamaging = move.Category != "变化";
        }
        var accuracy = TextNormalizer.IntValue(Str(root, "accuracy"));
        if (move.Accuracy == 0 && accuracy is > 0)
            move.Accuracy = accuracy.Value;
        move.Holders = new MoveHolders
        {
            LevelUp = Holders(root, "learn_by_level_up"),
            Tm = Holders(root, "learn_by_tm"),
            Breeding = Holders(root, "learn_by_breeding"),
            Tutor = Holders(root, "learn_by_tutor")
        };
        var detailDescription = Str(root, "description");
        if (!string.IsNullOrWhiteSpace(detailDescription)) move.ShortEffect = detailDescription;
    }

    private static List<MoveHolder> Holders(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array) return new();
        return arr.EnumerateArray().Select(h => new MoveHolder
        {
            No = ParseNo(Str(h, "id")),
            Name = Str(h, "name"),
            Types = Strings(h, "types")
        }).Where(h => h.No > 0).ToList();
    }

    private void BuildIndexes()
    {
        foreach (var move in _all.OrderBy(m => m.No))
        {
            _byNo.TryAdd(move.No, move);
            _byName.TryAdd(move.NameZh, move);
            _byName.TryAdd(TextNormalizer.NormalizeMoveName(move.NameZh), move);
            foreach (var alias in new[] { move.NameEn, move.NameJa })
                if (!string.IsNullOrWhiteSpace(alias)) _byName.TryAdd(alias, move);
            move.Aliases = _aliasNames.Where(a => TextNormalizer.NormalizeMoveName(a) == TextNormalizer.NormalizeMoveName(move.NameZh)).ToList();
            move.SearchText = new[]
            {
                move.NameZh, move.NameEn, move.NameJa, move.Type, move.Category,
                move.ShortEffect, move.AdditionalEffect, move.Details, move.MoveChanges
            }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList();
        }
    }

    private static ReferenceFacets BuildFacets(IEnumerable<MoveReference> rows)
    {
        var list = rows.ToList();
        return new ReferenceFacets
        {
            Types = list.GroupBy(m => m.Type).Where(g => !string.IsNullOrWhiteSpace(g.Key))
                .OrderByDescending(g => g.Count()).Select(g => new FacetValue { Value = g.Key, Count = g.Count() }).ToList(),
            Categories = list.GroupBy(m => m.Category).Where(g => !string.IsNullOrWhiteSpace(g.Key))
                .OrderByDescending(g => g.Count()).Select(g => new FacetValue { Value = g.Key, Count = g.Count() }).ToList(),
            Generations = list.Where(m => m.Generation != null).GroupBy(m => m.Generation!.Value)
                .OrderBy(g => g.Key).Select(g => new FacetValue { Value = g.Key.ToString(), Count = g.Count() }).ToList(),
            Flags = list.SelectMany(m => m.EffectFlags).Where(x => !string.IsNullOrWhiteSpace(x))
                .GroupBy(x => x).OrderByDescending(g => g.Count()).Take(30)
                .Select(g => new FacetValue { Value = g.Key, Count = g.Count() }).ToList()
        };
    }

    private static int ParseNo(string? value)
        => int.TryParse((value ?? "").TrimStart('0'), out var n) ? n : TextNormalizer.IntValue(value) ?? 0;

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? "",
                JsonValueKind.Number => value.GetRawText(),
                _ => ""
            }
            : "";

    private static List<string> Strings(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToList()
            : new List<string>();

    private static HashSet<string> Split(string? value)
        => new((value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);
}
