using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PokemonDex.Core.Reference;

public sealed class ItemCatalog
{
    private readonly List<ItemReference> _all = new();
    private readonly Dictionary<string, ItemReference> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ItemReference> _byName = new(StringComparer.OrdinalIgnoreCase);
    public string? Note { get; }
    public bool Available => _all.Count > 0;

    public ItemCatalog(string dataRoot, string? connectionString)
    {
        try
        {
            var raw = Path.Combine(dataRoot, "item_list.json");
            if (File.Exists(raw)) LoadFromFile(raw, Path.Combine(dataRoot, "images", "items"));
            else if (!string.IsNullOrWhiteSpace(connectionString)) LoadFromDatabase(connectionString);
            BuildIndexes();
            if (_all.Count == 0) Note = "未找到道具数据，请先导入数据集。";
        }
        catch (Exception ex)
        {
            Note = "读取道具资料失败：" + ex.Message;
        }
    }

    public IReadOnlyList<ItemReference> All => _all;
    public ItemReference? Get(string key) => _byKey.TryGetValue(key, out var item) ? item : null;
    public ItemReference? Resolve(string name) => _byName.TryGetValue(name.Trim(), out var item) ? item : null;

    public ReferencePage<ItemReference> Search(ItemQuery query)
    {
        IEnumerable<ItemReference> rows = _all;
        if (!string.IsNullOrWhiteSpace(query.Category))
            rows = rows.Where(i => i.CategoryPath.Any(p => p.Equals(query.Category, StringComparison.OrdinalIgnoreCase)));
        var q = TextNormalizer.SearchKey(query.Q);
        if (q.Length > 0)
            rows = rows.Where(i => i.SearchText.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase)));
        var filtered = rows.ToList();
        int NameRank(ItemReference i)
        {
            if (q.Length == 0) return 0;
            var zh = TextNormalizer.SearchKey(i.NameZh);
            var en = TextNormalizer.SearchKey(i.NameEn);
            var ja = TextNormalizer.SearchKey(i.NameJa);
            if (zh == q || en == q || ja == q) return 0;
            if (zh.StartsWith(q) || en.StartsWith(q) || ja.StartsWith(q)) return 1;
            if (zh.Contains(q) || en.Contains(q) || ja.Contains(q)) return 2;
            return 3;
        }
        var ordered = filtered.OrderBy(NameRank);
        ordered = query.Sort == "category"
            ? ordered.ThenBy(i => i.CategoryPath.FirstOrDefault()).ThenBy(i => i.NameZh, StringComparer.CurrentCulture)
            : ordered.ThenBy(i => i.NameZh, StringComparer.CurrentCulture);
        filtered = ordered.ToList();
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 200);
        return new ReferencePage<ItemReference>
        {
            Total = filtered.Count,
            Page = page,
            PageSize = size,
            Available = Available,
            Note = Note,
            Items = filtered.Skip((page - 1) * size).Take(size).ToList(),
            Facets = new ReferenceFacets
            {
                Categories = _all.GroupBy(i => i.Category).Where(g => !string.IsNullOrWhiteSpace(g.Key))
                    .OrderByDescending(g => g.Count()).Select(g => new FacetValue { Value = g.Key, Count = g.Count() }).ToList()
            }
        };
    }

    private void LoadFromFile(string path, string iconDir)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return;
        foreach (var category in doc.RootElement.EnumerateArray())
            Walk(category, new List<string>(), iconDir);
    }

    private void Walk(JsonElement node, List<string> path, string iconDir)
    {
        var type = Str(node, "type");
        var name = Str(node, "name");
        if (type == "item")
        {
            var nameZh = Str(node, "name_zh");
            if (string.IsNullOrWhiteSpace(nameZh)) nameZh = name;
            var descriptions = TextList(node, "description");
            var icons = TextList(node, "icon");
            var icon = icons.FirstOrDefault();
            var iconExists = !string.IsNullOrWhiteSpace(icon) &&
                             File.Exists(Path.Combine(iconDir, icon));
            var key = (_all.Count + 1).ToString();
            _all.Add(new ItemReference
            {
                Key = key,
                NameZh = nameZh,
                NameEn = Str(node, "name_en"),
                NameJa = Str(node, "name_ja"),
                Category = path.LastOrDefault() ?? "道具",
                CategoryPath = path.ToList(),
                Descriptions = descriptions,
                Icon = icon,
                IconUrl = iconExists ? "/assets/images/items/" + Uri.EscapeDataString(icon!) : null,
                SearchText = new[] { nameZh, Str(node, "name_en"), Str(node, "name_ja") }
                    .Concat(descriptions).Concat(path).Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
            });
            if (string.IsNullOrWhiteSpace(nameZh)) _all.RemoveAt(_all.Count - 1);
            return;
        }
        if (!string.IsNullOrWhiteSpace(name)) path.Add(name);
        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray()) Walk(child, path, iconDir);
        if (!string.IsNullOrWhiteSpace(name)) path.RemoveAt(path.Count - 1);
    }

    private void LoadFromDatabase(string connectionString)
    {
        using var conn = new SqliteConnection(connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT category, name_zh, name_ja, name_en, description, icon FROM items ORDER BY rowid";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var key = (_all.Count + 1).ToString();
            var desc = reader.IsDBNull(4) ? null : reader.GetString(4);
            var icon = reader.IsDBNull(5) ? null : reader.GetString(5);
            _all.Add(new ItemReference
            {
                Key = key,
                Category = reader.IsDBNull(0) ? "道具" : reader.GetString(0),
                CategoryPath = new List<string> { reader.IsDBNull(0) ? "道具" : reader.GetString(0) },
                NameZh = reader.GetString(1),
                NameJa = reader.IsDBNull(2) ? "" : reader.GetString(2),
                NameEn = reader.IsDBNull(3) ? "" : reader.GetString(3),
                Descriptions = DecodeLegacy(desc),
                Icon = DecodeLegacy(icon).FirstOrDefault(),
                IconUrl = icon == null ? null : "/assets/images/items/" + Uri.EscapeDataString(DecodeLegacy(icon).FirstOrDefault() ?? "")
            });
        }
    }

    private void BuildIndexes()
    {
        foreach (var item in _all)
        {
            _byKey[item.Key] = item;
            if (!string.IsNullOrWhiteSpace(item.NameEn)) _byName.TryAdd(item.NameEn.Trim(), item);
            if (!string.IsNullOrWhiteSpace(item.NameZh)) _byName.TryAdd(item.NameZh.Trim(), item);
        }
    }

    private static List<string> DecodeLegacy(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            using var doc = JsonDocument.Parse(json);
            return TextList(doc.RootElement, "");
        }
        catch
        {
            return new List<string> { json };
        }
    }

    private static List<string> TextList(JsonElement parent, string name)
    {
        var node = parent;
        if (name.Length > 0)
        {
            if (!parent.TryGetProperty(name, out var child)) return new();
            node = child;
        }
        if (node.ValueKind == JsonValueKind.String) return new List<string> { node.GetString() ?? "" };
        if (node.ValueKind == JsonValueKind.Array)
            return node.EnumerateArray().SelectMany(x => TextList(x, "")).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        return new();
    }

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
}
