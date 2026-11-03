using System.Text;
using System.Text.RegularExpressions;

namespace PokemonDex.Core.Reference;

public static class TextNormalizer
{
    private static readonly Regex MarkSuffix = new(@"[*＊‡※?？]+\s*$", RegexOptions.Compiled);
    private static readonly Regex VersionSuffix = new(@"\s*(?:USUM|ORAS|BW2|B2W2|HGSS|Pt|SV)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Parenthesized = new(@"[（(][^）)]*[）)]\s*$", RegexOptions.Compiled);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>规范化招式名，用于处理数据集里带版本/来源后缀或全角符号的名称。</summary>
    public static string NormalizeMoveName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var value = name.Normalize(NormalizationForm.FormKC).Trim();
        for (var i = 0; i < 4; i++)
        {
            var before = value;
            value = MarkSuffix.Replace(value, "").Trim();
            value = VersionSuffix.Replace(value, "").Trim();
            value = Parenthesized.Replace(value, "").Trim();
            if (value == before) break;
        }
        return Whitespace.Replace(value, "");
    }

    public static string SearchKey(string? value)
        => Whitespace.Replace((value ?? "").Normalize(NormalizationForm.FormKC).Trim(), "").ToLowerInvariant();

    public static int? IntValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var match = Regex.Match(value, @"\d+");
        return match.Success && int.TryParse(match.Value, out var n) ? n : null;
    }

    public static (int value, int? max) PpValue(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return (0, null);
        var numbers = Regex.Matches(text, @"\d+").Select(m => int.TryParse(m.Value, out var n) ? n : 0).ToArray();
        return numbers.Length == 0 ? (0, null) : (numbers[0], numbers.Length > 1 ? numbers[1] : null);
    }
}
