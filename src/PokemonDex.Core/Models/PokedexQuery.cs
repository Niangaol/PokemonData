namespace PokemonDex.Core.Models;

/// <summary>
/// 查询/排序/筛选条件。SortBy 取值：
/// no | name_en | name_zh | stat_total | hp | attack | defense | sp_attack | sp_defense | speed | height | weight | catch_rate | favorite_time
/// </summary>
public class PokedexQuery
{
    public string? Text { get; set; }
    public string[] Types { get; set; } = Array.Empty<string>();
    public int[] Gens { get; set; } = Array.Empty<int>();
    public bool FavoritesOnly { get; set; }
    public string? Tag { get; set; }
    public string SortBy { get; set; } = "no";
    public bool Descending { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;

    public static readonly string[] ValidSortKeys =
    {
        "no", "name_en", "name_zh", "name_ja", "stat_total", "hp", "attack", "defense",
        "sp_attack", "sp_defense", "speed", "height", "weight", "catch_rate", "favorite_time"
    };
}
