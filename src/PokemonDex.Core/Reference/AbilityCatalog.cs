using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PokemonDex.Core.Reference;

public sealed class AbilityCatalog
{
    private readonly List<AbilityReference> _all = new();
    private readonly Dictionary<string, AbilityReference> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AbilityReference> _byName = new(StringComparer.OrdinalIgnoreCase);
    public string? Note { get; }
    public bool Available => _all.Count > 0;

    public AbilityCatalog(string dataRoot, string? connectionString)
    {
        try
        {
            LoadFromFile(Path.Combine(dataRoot, "ability_list.json"));
            if (_all.Count == 0 && !string.IsNullOrWhiteSpace(connectionString))
                LoadFromDatabase(connectionString);
            LoadDetails(Path.Combine(dataRoot, "abilities"));
            BuildIndexes();
            if (_all.Count == 0) Note = "未找到特性数据，请先导入数据集。";
            else if (_all.All(a => !a.HasDetail)) Note = "当前仅有特性短描述；数据集缺少 abilities/ 详情目录。";
        }
        catch (Exception ex)
        {
            Note = "读取特性资料失败：" + ex.Message;
        }
    }

    public IReadOnlyList<AbilityReference> All => _all;
    public AbilityReference? Get(string idOrName)
        => _byId.TryGetValue(idOrName, out var byId) ? byId
            : _byName.TryGetValue(idOrName, out var byName) ? byName : null;

    public ReferencePage<AbilityReference> Search(AbilityQuery query)
    {
        IEnumerable<AbilityReference> rows = _all;
        if (query.Generation is > 0) rows = rows.Where(a => a.Generation == query.Generation);
        if (query.HasDetail) rows = rows.Where(a => a.HasDetail);
        var q = TextNormalizer.SearchKey(query.Q);
        if (q.Length > 0)
            rows = rows.Where(a => a.SearchText.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
        var filtered = rows.ToList();
        int NameRank(AbilityReference a)
        {
            if (q.Length == 0) return 0;
            var zh = TextNormalizer.SearchKey(a.NameZh);
            var en = TextNormalizer.SearchKey(a.NameEn);
            var ja = TextNormalizer.SearchKey(a.NameJa);
            if (zh == q || en == q || ja == q) return 0;
            if (zh.StartsWith(q) || en.StartsWith(q) || ja.StartsWith(q)) return 1;
            if (zh.Contains(q) || en.Contains(q) || ja.Contains(q)) return 2;
            return 3;
        }
        var ordered = filtered.OrderBy(NameRank);
        ordered = query.Sort == "name"
            ? ordered.ThenBy(a => a.NameZh, StringComparer.CurrentCulture)
            : ordered.ThenBy(a => a.Id);
        filtered = ordered.ToList();
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 200);
        return new ReferencePage<AbilityReference>
        {
            Total = filtered.Count,
            Page = page,
            PageSize = size,
            Available = Available,
            Note = Note,
            Items = filtered.Skip((page - 1) * size).Take(size).ToList(),
            Facets = new ReferenceFacets
            {
                Generations = _all.Where(a => a.Generation != null).GroupBy(a => a.Generation!.Value)
                    .OrderBy(g => g.Key).Select(g => new FacetValue { Value = g.Key.ToString(), Count = g.Count() }).ToList()
            }
        };
    }

    private void LoadFromFile(string path)
    {
        if (!File.Exists(path)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            var id = Str(row, "id");
            var name = Str(row, "name_zh");
            if (string.IsNullOrWhiteSpace(name)) continue;
            _all.Add(new AbilityReference
            {
                Id = id,
                NameZh = name,
                NameEn = Str(row, "name_en"),
                NameJa = Str(row, "name_ja"),
                Description = Str(row, "description"),
                CommonCount = IntValue(row, "common_count"),
                HiddenCount = IntValue(row, "hidden_count"),
                Generation = NullableInt(row, "generation"),
                Caption = Str(row, "caption")
            });
        }
    }

    private void LoadFromDatabase(string connectionString)
    {
        using var conn = new SqliteConnection(connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT ability_no, name_zh, name_ja, name_en, description, common_count, hidden_count, generation, caption FROM abilities";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            _all.Add(new AbilityReference
            {
                Id = reader.IsDBNull(0) ? "" : reader.GetString(0),
                NameZh = reader.GetString(1),
                NameJa = reader.IsDBNull(2) ? "" : reader.GetString(2),
                NameEn = reader.IsDBNull(3) ? "" : reader.GetString(3),
                Description = reader.IsDBNull(4) ? null : reader.GetString(4),
                CommonCount = reader.IsDBNull(5) ? 0 : reader.GetInt32(5),
                HiddenCount = reader.IsDBNull(6) ? 0 : reader.GetInt32(6),
                Generation = reader.IsDBNull(7) ? null : reader.GetInt32(7),
                Caption = reader.IsDBNull(8) ? null : reader.GetString(8)
            });
        }
    }

    private void LoadDetails(string dir)
    {
        if (!Directory.Exists(dir)) return;
        var byName = _all.GroupBy(a => TextNormalizer.SearchKey(a.NameZh))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var name = Str(root, "name_zh");
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(file);
                if (!byName.TryGetValue(TextNormalizer.SearchKey(name), out var ability)) continue;
                ability.HasDetail = true;
                ability.BasicInfo = Strings(root, "basic_info");
                ability.Introduction = Str(root, "introduction");
                ability.Effect = Str(root, "effect");
                if (!root.TryGetProperty("pokemon_list", out var mons) || mons.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var mon in mons.EnumerateArray())
                {
                    var no = TextNormalizer.IntValue(Str(mon, "id")) ?? 0;
                    if (no <= 0) continue;
                    ability.Pokemon.Add(new AbilityHolder
                    {
                        No = no,
                        Name = Str(mon, "name"),
                        Form = Str(mon, "form"),
                        Types = Strings(mon, "types"),
                        FirstAbility = Str(mon, "first_ability"),
                        SecondAbility = Str(mon, "second_ability"),
                        HiddenAbility = Str(mon, "hidden_ability")
                    });
                }
            }
            catch
            {
                // 单个损坏文件忽略
            }
        }
    }

    private void BuildIndexes()
    {
        foreach (var ability in _all)
        {
            if (!string.IsNullOrWhiteSpace(ability.Id)) _byId.TryAdd(ability.Id, ability);
            _byName.TryAdd(ability.NameZh, ability);
            if (!string.IsNullOrWhiteSpace(ability.NameEn)) _byName.TryAdd(ability.NameEn, ability);
            ability.SearchText = new[]
            {
                ability.NameZh, ability.NameEn, ability.NameJa, ability.Description,
                ability.Introduction, ability.Effect
            }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList();
        }
    }

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static int IntValue(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32() : 0;

    private static int? NullableInt(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32() : null;

    private static List<string> Strings(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToList()
            : new List<string>();
}
