using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using PokemonDex.Core.Data;
using PokemonDex.Core.Models;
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
            var path = Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache", "champions.json");
            var j = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(System.IO.File.ReadAllText(path));
            foreach (var n in j.GetProperty("nos").EnumerateArray()) _champ.Add(n.GetInt32());
        }
        catch { }
        return _champ;
    }

    private readonly PokedexRepository _repo;
    private readonly IUserStore _userStore;

    public PokemonController(PokedexRepository repo, IUserStore userStore)
    {
        _repo = repo;
        _userStore = userStore;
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

        var result = _repo.Query(query);
        var champ = ChampionsNos();
        if (champ.Count > 0)
        {
            var items2 = (result.Items ?? new List<PokedexEntry>()).Where(e => champ.Contains(e.NationalNo)).ToList();
            result = new PagedResult<PokedexEntry> { Items = items2, Total = items2.Count, Page = 1, PageSize = items2.Count };
        }
        return Ok(result);
    }

    [HttpGet("{nationalNo:int}")]
    public ActionResult<PokemonDetail> GetDetail(int nationalNo)
    {
        var detail = _repo.GetDetail(nationalNo);
        if (detail == null)
            return NotFound(new { message = "未找到该宝可梦" });
        // 库内学习集可能被历史脚本写残（少招式），从原始数据集 JSON 补全
        EnrichMovesFromRaw(detail, nationalNo);
        return Ok(detail);
    }

    // ---- 学习集补全 ----
    private static readonly ConcurrentDictionary<int, RawLearnset?> _rawLearnsetCache = new();
    private static Lazy<Dictionary<string, (int No, string Type, string Category)>>? _moveTable;

    internal sealed record RawMove(string Form, string Name, string? Level, string? Machine,
        string? Power, string? Accuracy, string? Pp, List<string>? Parents);
    internal sealed record RawLearnset(List<RawMove> Learn, List<RawMove> Machine, List<RawMove> Egg);

    private static int PoweredCount(IEnumerable<MoveEntry> list)
        => list.Count(m => int.TryParse(m.Power, out var p) && p > 0);

    /// <summary>
    /// 库内学习集带威力的招式数少于原始数据集时，从原始 JSON 重建学习集
    /// （招式名经 moves 表回查编号/属性/分类）。补全结果按宝可梦缓存。
    /// </summary>
    internal void EnrichMovesFromRaw(PokemonDetail detail, int no)
    {
        try
        {
            var dbCount = PoweredCount(detail.LearnableMoves) + PoweredCount(detail.MachineMoves) + PoweredCount(detail.EggMoves);
            var raw = _rawLearnsetCache.GetOrAdd(no, _ => LoadRawLearnset(no, detail.Summary.NameZh));
            if (raw == null) return;
            var rawCount = raw.Learn.Count(m => int.TryParse(m.Power, out var p) && p > 0)
                         + raw.Machine.Count(m => int.TryParse(m.Power, out var p) && p > 0)
                         + raw.Egg.Count(m => int.TryParse(m.Power, out var p) && p > 0);
            if (rawCount <= dbCount) return;

            var table = MoveTable();
            List<MoveEntry> Map(List<RawMove> list) => list
                .Where(m => int.TryParse(m.Power, out var p) && p > 0 && table.ContainsKey(m.Name))
                .Select(m =>
                {
                    var (tno, ttype, tcat) = table[m.Name];
                    return new MoveEntry
                    {
                        Form = m.Form, Level = m.Level, Machine = m.Machine,
                        Name = m.Name, MoveNo = tno, Type = ttype, Category = tcat,
                        Power = m.Power, Accuracy = m.Accuracy, Pp = m.Pp,
                        Parents = m.Parents ?? new List<string>(),
                    };
                }).ToList();

            if (raw.Learn.Count > 0) detail.LearnableMoves = Map(raw.Learn);
            if (raw.Machine.Count > 0) detail.MachineMoves = Map(raw.Machine);
            if (raw.Egg.Count > 0) detail.EggMoves = Map(raw.Egg);
        }
        catch { }
    }

    private static RawLearnset? LoadRawLearnset(int no, string zh)
    {
        var root = PokedexPaths.GetDataRoot();
        var dir = Path.Combine(root, "pokemon");
        var file = Path.Combine(dir, $"{no:D4}-{zh}.json");
        if (!System.IO.File.Exists(file))
            file = Directory.GetFiles(dir, $"{no:D4}-*.json").FirstOrDefault() ?? "";
        if (file == "" || !System.IO.File.Exists(file)) return null;

        using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(file));
        var rootEl = doc.RootElement;
        List<RawMove> Parse(string key)
        {
            var list = new List<RawMove>();
            if (!rootEl.TryGetProperty(key, out var groups) || groups.ValueKind != JsonValueKind.Array) return list;
            foreach (var g in groups.EnumerateArray())
            {
                var form = g.TryGetProperty("form", out var fv) ? fv.GetString() ?? "" : "";
                if (!g.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) continue;
                foreach (var m in data.EnumerateArray())
                {
                    var name = m.TryGetProperty("name", out var nm) ? nm.GetString() : null;
                    if (string.IsNullOrEmpty(name)) continue;
                    List<string>? parents = null;
                    if (m.TryGetProperty("parents", out var ps) && ps.ValueKind == JsonValueKind.Array)
                        parents = ps.EnumerateArray()
                            .Select(p => p.TryGetProperty("name", out var pn) ? pn.GetString() ?? "" : "")
                            .Where(x => x != "").ToList();
                    list.Add(new RawMove(
                        form, name,
                        m.TryGetProperty("level", out var lv) ? lv.GetString() : null,
                        m.TryGetProperty("machine", out var mc) ? mc.GetString() : null,
                        m.TryGetProperty("power", out var pw) ? pw.GetString() : null,
                        m.TryGetProperty("accuracy", out var ac) ? ac.GetString() : null,
                        m.TryGetProperty("pp", out var pp) ? pp.GetString() : null,
                        parents));
                }
            }
            return list;
        }
        return new RawLearnset(Parse("learnable_moves"), Parse("machine_moves"), Parse("egg_moves"));
    }

    private static Dictionary<string, (int No, string Type, string Category)> MoveTable()
    {
        if (_moveTable != null) return _moveTable.Value;
        var dict = new Dictionary<string, (int, string, string)>();
        using var conn = new SqliteConnection(PokedexConn.String);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name_zh, move_no, type, category, power FROM moves WHERE move_no > 0";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var name = r.GetString(0);
            if (!dict.ContainsKey(name))
                dict[name] = (r.GetInt32(1), r.GetString(2), r.GetString(3));
        }
        _moveTable = new Lazy<Dictionary<string, (int No, string Type, string Category)>>(dict);
        return dict;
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
