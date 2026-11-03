using System.Linq;
using Microsoft.AspNetCore.Mvc;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
using PokemonDex.Core.Reference;
using PokemonDex.Core.Store;

namespace PokemonDex.Web.Controllers;

[ApiController]
[Route("api/pokemon")]
public class PokemonController : ControllerBase
{
    static HashSet<int>? _champ;
    static HashSet<int> ChampionsNos()
    {
        if (_champ != null) return _champ;
        _champ = new HashSet<int>();
        try
        {
            var path = RuntimePaths.CacheFile("champions.json");
            if (path == null) return _champ;
            var j = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(System.IO.File.ReadAllText(path));
            foreach (var n in j.GetProperty("nos").EnumerateArray()) _champ.Add(n.GetInt32());
        }
        catch { }
        return _champ;
    }

    private readonly PokedexRepository _repo;
    private readonly IUserStore _userStore;
    private readonly ReferenceCatalog _reference;

    public PokemonController(PokedexRepository repo, IUserStore userStore, ReferenceCatalog reference)
    {
        _repo = repo;
        _userStore = userStore;
        _reference = reference;
    }

    [HttpGet]
    public ActionResult<PagedResult<PokedexEntry>> GetList(
        [FromQuery] string? search = null,
        [FromQuery] string? type = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool descending = false,
        [FromQuery] bool favorites = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 2000)
    {
        var query = new PokedexQuery
        {
            Text = search,
            SortBy = sortBy ?? "no",
            Descending = descending,
            FavoritesOnly = favorites,
            Page = page,
            PageSize = pageSize
        };

        if (!string.IsNullOrEmpty(type))
            query.Types = type.Split(',');

        var champ = ChampionsNos();
        PagedResult<PokedexEntry> result;
        if (champ.Count > 0)
        {
            var requestedPage = Math.Max(1, page);
            var requestedSize = Math.Clamp(pageSize, 1, 5000);
            query.Page = 1;
            query.PageSize = 5000;
            var filtered = (_repo.Query(query).Items ?? new List<PokedexEntry>())
                .Where(e => champ.Contains(e.NationalNo))
                .ToList();
            result = new PagedResult<PokedexEntry>
            {
                Items = filtered.Skip((requestedPage - 1) * requestedSize).Take(requestedSize).ToList(),
                Total = filtered.Count,
                Page = requestedPage,
                PageSize = requestedSize
            };
        }
        else
        {
            result = _repo.Query(query);
        }
        return Ok(result);
    }

    [HttpGet("{nationalNo:int}")]
    public ActionResult<PokemonDetail> GetDetail(int nationalNo)
    {
        var detail = _repo.GetDetail(nationalNo);
        if (detail == null)
            return NotFound(new { message = "未找到该宝可梦" });
        FormResolver.Resolve(detail);
        var raw = RawLearnsetReader.Read(nationalNo, detail.Summary.NameZh);
        MovesetNormalizer.Normalize(detail, _reference.Moves, raw);
        return Ok(detail);
    }

    [HttpPost("{nationalNo:int}/favorite")]
    public ActionResult ToggleFavorite(int nationalNo)
    {
        var detail = _repo.GetDetail(nationalNo);
        if (detail == null)
            return NotFound(new { message = "未找到该宝可梦" });

        _userStore.ToggleFavorite(nationalNo);
        return Ok(new { isFavorite = _userStore.IsFavorite(nationalNo) });
    }

    [HttpGet("favorites")]
    public ActionResult FavoriteList()
    {
        var query = new PokedexQuery { FavoritesOnly = true, PageSize = 2000 };
        var result = _repo.Query(query);
        var champ = ChampionsNos();
        if (champ.Count > 0)
        {
            var items2 = (result.Items ?? new List<PokedexEntry>()).Where(e => champ.Contains(e.NationalNo)).ToList();
            result = new PagedResult<PokedexEntry> { Items = items2, Total = items2.Count, Page = 1, PageSize = items2.Count };
        }
        return Ok(result);
    }

    /// <summary>返回宝可梦官方图（多数据目录查找，前端直接 <img> 引用）。</summary>
    [HttpGet("{nationalNo:int}/image")]
    public ActionResult GetImage(int nationalNo)
    {
        var path = ImagePathFinder.FindOfficialImage(nationalNo);
        if (path == null)
            return NotFound(new { message = "图片不存在" });

        var ext = Path.GetExtension(path).ToLowerInvariant();
        var contentType = ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => "image/png"
        };
        return PhysicalFile(path, contentType);
    }
}

internal static class ImagePathFinder
{
    /// <summary>候选数据根目录（开发期常见位置）。</summary>
    public static IEnumerable<string> CandidateRoots()
    {
        var list = new List<string>();

        try { list.Add(PokedexPaths.GetDataRoot()); } catch { }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local))
            list.Add(Path.Combine(local, "PokemonDex", "data"));

        // 开发期：WPF App bin 下的 data（从 Web bin 向上找）
        var baseDir = AppContext.BaseDirectory;
        var dev = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "src", "PokemonDex.App", "bin", "Debug", "net8.0-windows", "data"));
        list.Add(dev);
        var devRelease = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "src", "PokemonDex.App", "bin", "Release", "net8.0-windows", "data"));
        list.Add(devRelease);

        return list.Distinct();
    }

    /// <summary>在候选数据目录中查找官方图：优先 images/official/{no:D4}-*.png（最短文件名=基础形态）。</summary>
    public static string? FindOfficialImage(int nationalNo)
    {
        var prefix = $"{nationalNo:D4}-";
        foreach (var root in CandidateRoots())
        {
            var officialDir = Path.Combine(root, "images", "official");
            if (!Directory.Exists(officialDir)) continue;

            var file = Directory.GetFiles(officialDir, prefix + "*.png")
                .OrderBy(f => Path.GetFileName(f).Length)
                .FirstOrDefault();
            if (file != null) return file;
        }

        // 兜底：images 下直接搜
        foreach (var root in CandidateRoots())
        {
            var imagesDir = Path.Combine(root, "images");
            if (!Directory.Exists(imagesDir)) continue;
            var file = Directory.GetFiles(imagesDir, prefix + "*.png", SearchOption.AllDirectories)
                .OrderBy(f => Path.GetFileName(f).Length)
                .FirstOrDefault();
            if (file != null) return file;
        }

        return null;
    }
}
