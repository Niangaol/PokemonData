using PokemonDex.Core.Models;

namespace PokemonDex.Core.Data;

/// <summary>
/// 图片解析：基于数据根目录 images/ 子目录解析缩略图 / Home 图 / 闪光图路径。
/// 数据根目录无效（缺少 data/pokemon 或 data/pokedex/national.json）时构造抛出
/// <see cref="DataDirectoryNotFoundException"/>。
/// </summary>
public class ImageResolver
{
    private readonly string _dataRoot;

    public ImageResolver(string? dataRoot = null)
    {
        _dataRoot = dataRoot ?? PokedexPaths.GetDataRoot();
        if (!PokedexPaths.IsValidDataRoot(_dataRoot))
            throw new DataDirectoryNotFoundException(
                $"数据目录无效：{_dataRoot}（需要包含 pokemon/ 目录与 pokedex/national.json）");
    }

    public string DataRoot => _dataRoot;

    private string OfficialDir => Path.Combine(_dataRoot, "images", "official");
    private string HomeDir => Path.Combine(_dataRoot, "images", "home");

    /// <summary>列表缩略图（官方图 base 形态：取前缀最短文件名）。</summary>
    public string GetThumbnailPath(int no)
    {
        var prefix = $"{no:D4}-";
        if (Directory.Exists(OfficialDir))
        {
            var file = Directory.GetFiles(OfficialDir, prefix + "*.png")
                .OrderBy(f => f.Length)
                .FirstOrDefault();
            if (file != null)
                return file;
        }

        return Path.Combine(OfficialDir, prefix + "missing.png");
    }

    /// <summary>Home 官方图（普通 + 闪光），按文件名排序。</summary>
    public List<HomeImage> GetHomeImages(int no)
    {
        var result = new List<HomeImage>();
        if (!Directory.Exists(HomeDir))
            return result;

        var prefix = $"{no:D4}-";
        foreach (var f in Directory.GetFiles(HomeDir, prefix + "*.png")
                     .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith("-shiny", StringComparison.Ordinal))
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var baseName = Path.GetFileNameWithoutExtension(f);
            var shinyPath = Path.Combine(HomeDir, baseName + "-shiny.png");
            result.Add(new HomeImage
            {
                Name = baseName,
                Image = f,
                Shiny = File.Exists(shinyPath) ? shinyPath : ""
            });
        }

        return result;
    }

    /// <summary>base 形态闪光图路径。</summary>
    public string GetShinyPath(int no)
    {
        var baseName = Path.GetFileNameWithoutExtension(GetThumbnailPath(no));
        return Path.Combine(HomeDir, baseName + "-shiny.png");
    }
}
