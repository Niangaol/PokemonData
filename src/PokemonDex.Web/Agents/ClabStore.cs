using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;

namespace PokemonDex.Web.Agents;

/// <summary>
/// championslab.xyz 数据的统一读取与翻译层。
///
/// 站点是纯英文站，而本项目要求全中文界面，所以这里用本地图鉴库把
/// 招式 / 道具 / 特性 / 性格 翻译成中文；查不到的保留原文。
/// API（ChampionsController）与 Agent 工具（PokemonToolset）共用，避免两处实现漂移。
///
/// 数据文件由 tools/clab_crawl.cjs + clab_meta.py / clab_pokedex.py 生成到 tools/cache/clab/。
/// 站点口径：Doubles（Champions VGC）· Bring 6 Pick 4 · 50 级 · Stat Points 上限 32 · 无太晶。
/// </summary>
public static class ClabStore
{
    private static readonly Lazy<Dictionary<string, string>> Abilities = new(LoadAbilities);

    /// <summary>Champions 的 25 种性格（英 → 中）。</summary>
    private static readonly Dictionary<string, string> Natures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hardy"] = "勤勉", ["Lonely"] = "怕寂寞", ["Adamant"] = "固执", ["Naughty"] = "顽皮",
        ["Bold"] = "大胆", ["Docile"] = "坦率", ["Impish"] = "淘气", ["Lax"] = "乐天",
        ["Timid"] = "胆小", ["Hasty"] = "急躁", ["Serious"] = "认真", ["Jolly"] = "爽朗", ["Naive"] = "天真",
        ["Modest"] = "内敛", ["Mild"] = "慢吞吞", ["Quiet"] = "冷静", ["Bashful"] = "害羞",
        ["Calm"] = "温和", ["Gentle"] = "温顺", ["Sassy"] = "狂妄", ["Careful"] = "慎重",
        ["Quirky"] = "浮躁", ["Rash"] = "马虎", ["Relaxed"] = "悠闲", ["Sassy2"] = "自大",
    };

    /// <summary>Stat Points 字段名 → 中文。</summary>
    private static readonly Dictionary<string, string> SpLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hp"] = "HP", ["attack"] = "攻", ["defense"] = "防",
        ["spAttack"] = "特攻", ["spDefense"] = "特防", ["speed"] = "速",
    };

    public static JsonElement? ReadFile(string fileName)
    {
        var roots = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "..", ".."),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."),
        };
        foreach (var root in roots)
        {
            try
            {
                var path = Path.GetFullPath(Path.Combine(root, "tools", "cache", "clab", fileName));
                if (!System.IO.File.Exists(path)) continue;
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
                return doc.RootElement.Clone();
            }
            catch { /* 试下一个根目录 */ }
        }
        return null;
    }

    /// <summary>按图鉴编号取 roster 条目（含 tier / usageRate / forms / sets）。</summary>
    public static JsonElement? FindRoster(int no)
    {
        var dex = ReadFile("pokedex.json");
        if (dex is null || !dex.Value.TryGetProperty("roster", out var roster) || roster.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var r in roster.EnumerateArray())
            if (r.TryGetProperty("no", out var nv) && nv.TryGetInt32(out var n) && n == no)
                return r.Clone();
        return null;
    }

    /// <summary>站点给的英文名 → moves 表的 kebab-case 键（"Dragon Claw" → "dragon-claw"）。</summary>
    private static string MoveKey(string en)
        => en.Trim().ToLowerInvariant().Replace(" ", "-");

    public static string TranslateMove(SqliteConnection conn, string en)
    {
        if (string.IsNullOrWhiteSpace(en)) return en;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh FROM moves WHERE LOWER(name_en)=@e ORDER BY move_no LIMIT 1";
        cmd.Parameters.AddWithValue("@e", MoveKey(en));
        return cmd.ExecuteScalar()?.ToString() ?? en;
    }

    private static readonly Lazy<Dictionary<string, string>> Items = new(LoadItems);

    /// <summary>道具翻译来自数据集 item_list.json（嵌套分类树，需递归展平；items 表是空的）。</summary>
    private static Dictionary<string, string> LoadItems()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = Path.Combine(PokedexPaths.GetDataRoot(), "item_list.json");
            if (!System.IO.File.Exists(path)) return dict;
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            void Walk(JsonElement node)
            {
                if (node.ValueKind == JsonValueKind.Object)
                {
                    if (node.TryGetProperty("type", out var t) && t.GetString() == "item" &&
                        node.TryGetProperty("name_en", out var en) && en.ValueKind == JsonValueKind.String &&
                        node.TryGetProperty("name_zh", out var zh) && zh.ValueKind == JsonValueKind.String)
                        dict[en.GetString()!] = zh.GetString()!;
                    if (node.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array)
                        foreach (var c in ch.EnumerateArray()) Walk(c);
                }
                else if (node.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in node.EnumerateArray()) Walk(c);
                }
            }
            Walk(doc.RootElement.Clone());
        }
        catch { /* 翻译缺失时保留原文 */ }
        return dict;
    }

    public static string TranslateItem(SqliteConnection conn, string en)
    {
        if (string.IsNullOrWhiteSpace(en)) return en;
        return Items.Value.TryGetValue(en.Trim(), out var zh) ? zh : en;
    }

    public static string TranslateAbility(string en)
    {
        if (string.IsNullOrWhiteSpace(en)) return en;
        return Abilities.Value.TryGetValue(en.Trim(), out var zh) ? zh : en;
    }

    public static string TranslateNature(string en)
        => string.IsNullOrWhiteSpace(en) ? en : (Natures.TryGetValue(en.Trim(), out var zh) ? zh : en);

    private static Dictionary<string, string> LoadAbilities()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PokemonDex", "data", "ability_list.json");
        if (!System.IO.File.Exists(path))
        {
            try { path = Path.Combine(PokedexPaths.GetDataRoot(), "ability_list.json"); }
            catch { return dict; }
        }
        if (!System.IO.File.Exists(path)) return dict;
        try
        {
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            foreach (var a in doc.RootElement.EnumerateArray())
            {
                var en = a.TryGetProperty("name_en", out var e) ? e.GetString() : null;
                var zh = a.TryGetProperty("name_zh", out var z) ? z.GetString() : null;
                if (!string.IsNullOrEmpty(en) && !string.IsNullOrEmpty(zh)) dict[en] = zh;
            }
        }
        catch { /* 翻译缺失时保留原文 */ }
        return dict;
    }

    /// <summary>SP 对象 → 「攻32 速32」形式的中文串。</summary>
    public static string FormatSp(JsonElement sp)
    {
        if (sp.ValueKind != JsonValueKind.Object) return "";
        var parts = new List<string>();
        foreach (var p in sp.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Number || p.Value.GetInt32() <= 0) continue;
            parts.Add((SpLabels.TryGetValue(p.Name, out var lab) ? lab : p.Name) + p.Value.GetInt32());
        }
        return string.Join(" ", parts);
    }

    /// <summary>一套推荐配置 → 文本行（Agent 用）。</summary>
    public static string FormatSetText(SqliteConnection conn, JsonElement set)
    {
        string S(string k) => set.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var parts = new List<string>();
        var name = S("name");
        if (name != "") parts.Add("【" + name + "】");
        if (S("nature") != "") parts.Add("性格 " + TranslateNature(S("nature")));
        if (S2Ability(set) != "") parts.Add("特性 " + S2Ability(set));
        if (S("item") != "") parts.Add("道具 " + TranslateItem(conn, S("item")));
        var line = string.Join(" | ", parts);
        if (set.TryGetProperty("moves", out var mv) && mv.ValueKind == JsonValueKind.Array)
        {
            var ms = mv.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => TranslateMove(conn, x.GetString() ?? ""))
                .ToList();
            if (ms.Count > 0) line += "\n      招式: " + string.Join(" / ", ms);
        }
        var sp = FormatSp(S2Sp(set));
        if (sp != "") line += "\n      SP: " + sp;
        return line;
    }

    // JSON 取值小助手（与调用处解耦，避免重复写 TryGetProperty）
    private static string S2Ability(JsonElement set)
    {
        var raw = set.TryGetProperty("ability", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        return raw == "" ? "" : TranslateAbility(raw);
    }
    private static JsonElement S2Sp(JsonElement set)
        => set.TryGetProperty("sp", out var v) ? v : default;
}
