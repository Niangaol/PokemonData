using System.Text.Json;

namespace PokemonDex.Core.Data;

public sealed record RawLearnsetMove(
    string Form,
    string Name,
    string? Level,
    string? Machine,
    string? Power,
    string? Accuracy,
    string? Pp,
    List<string> Parents);

public sealed record RawLearnsetBundle(
    List<RawLearnsetMove> Learnable,
    List<RawLearnsetMove> Machine,
    List<RawLearnsetMove> Egg);

/// <summary>按需读取单只宝可梦的原始学习集；缺失或损坏时返回 null，不依赖导入缓存。</summary>
public static class RawLearnsetReader
{
    public static RawLearnsetBundle? Read(int nationalNo, string nameZh)
    {
        try
        {
            var dataRoot = PokedexPaths.GetDataRoot();
            var dir = Path.Combine(dataRoot, "pokemon");
            if (!Directory.Exists(dir)) return null;
            var file = Path.Combine(dir, $"{nationalNo:D4}-{nameZh}.json");
            if (!File.Exists(file))
                file = Directory.EnumerateFiles(dir, $"{nationalNo:D4}-*.json").FirstOrDefault() ?? "";
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            return new RawLearnsetBundle(
                Parse(root, "learnable_moves"),
                Parse(root, "machine_moves"),
                Parse(root, "egg_moves"));
        }
        catch
        {
            return null;
        }
    }

    private static List<RawLearnsetMove> Parse(JsonElement root, string key)
    {
        var list = new List<RawLearnsetMove>();
        if (!root.TryGetProperty(key, out var groups) || groups.ValueKind != JsonValueKind.Array) return list;
        foreach (var group in groups.EnumerateArray())
        {
            var form = Str(group, "form");
            if (!group.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) continue;
            foreach (var move in data.EnumerateArray())
            {
                var name = Str(move, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                var parents = new List<string>();
                if (move.TryGetProperty("parents", out var ps) && ps.ValueKind == JsonValueKind.Array)
                    parents = ps.EnumerateArray().Select(p => Str(p, "name"))
                        .Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                list.Add(new RawLearnsetMove(
                    form, name, StrOrNull(move, "level"), StrOrNull(move, "machine"),
                    StrOrNull(move, "power"), StrOrNull(move, "accuracy"), StrOrNull(move, "pp"), parents));
            }
        }
        return list;
    }

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private static string? StrOrNull(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
}
