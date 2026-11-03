using System.Text.Json;

namespace PokemonDex.Web.Combat;

public static class TypeChart
{
    private static readonly Lazy<JsonElement> Root = new(Load);

    public static string? ToEn(string typeZh)
    {
        foreach (var p in Root.Value.GetProperty("zh").EnumerateObject())
            if (p.Value.GetString() == typeZh) return p.Name;
        return null;
    }

    public static string? ToZh(string type)
    {
        if (string.IsNullOrWhiteSpace(type)) return null;
        var zh = Root.Value.GetProperty("zh");
        if (zh.TryGetProperty(type, out var direct)) return direct.GetString();
        foreach (var p in zh.EnumerateObject())
            if (string.Equals(p.Name, type.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Value.GetString(), type.Trim(), StringComparison.OrdinalIgnoreCase))
                return p.Value.GetString();
        return null;
    }

    public static double Effectiveness(string attackTypeZh, IEnumerable<string> defenseTypesZh)
    {
        var attack = ToEn(attackTypeZh) ?? attackTypeZh;
        var rows = Root.Value.GetProperty("chart");
        if (!rows.TryGetProperty(attack, out var row)) return 1;
        double multiplier = 1;
        foreach (var zh in defenseTypesZh.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var en = ToEn(zh.Trim()) ?? zh.Trim();
            if (row.TryGetProperty(en, out var cell)) multiplier *= cell.GetDouble();
        }
        return multiplier;
    }

    private static JsonElement Load()
    {
        var path = RuntimePaths.TypeChartPath();
        if (path == null) throw new FileNotFoundException("typechart.json 未找到");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();
    }
}
