using PokemonDex.Core.Data;

namespace PokemonDex.Web;

/// <summary>
/// 运行时文件定位：仓库开发布局与发布布局共用。
/// 优先级：显式环境变量 → 仓库根 tools/cache → 程序目录 cache → 旧版相对路径。
/// </summary>
public static class RuntimePaths
{
    private static readonly Lazy<string?> RepoRootLazy = new(FindRepoRoot);
    private static readonly Lazy<string?> CacheRootLazy = new(FindCacheRoot);

    public static string? RepoRoot => RepoRootLazy.Value;
    public static string? CacheRoot => CacheRootLazy.Value;

    /// <summary>typechart.json 同时兼容开发（项目目录）与发布（程序目录）。</summary>
    public static string? TypeChartPath()
    {
        var candidates = new List<string?>
        {
            Path.Combine(AppContext.BaseDirectory, "typechart.json"),
            RepoRoot == null ? null : Path.Combine(RepoRoot, "src", "PokemonDex.Web", "typechart.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "typechart.json"),
        };
        foreach (var c in candidates)
        {
            if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
        }
        return null;
    }

    public static string? CacheFile(params string[] parts)
    {
        var root = CacheRoot;
        if (root == null) return null;
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        return File.Exists(path) ? path : null;
    }

    public static string? CacheDir(params string[] parts)
    {
        var root = CacheRoot;
        if (root == null) return null;
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        return Directory.Exists(path) ? path : null;
    }

    public static string? RepoDir(params string[] parts)
    {
        var root = RepoRoot;
        if (root == null) return null;
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        return Directory.Exists(path) ? path : null;
    }

    public static string? RepoFile(params string[] parts)
    {
        var root = RepoRoot;
        if (root == null) return null;
        var path = Path.Combine(new[] { root }.Concat(parts).ToArray());
        return File.Exists(path) ? path : null;
    }

    /// <summary>数据集根目录：环境变量优先，其次仓库内的本地数据副本。</summary>
    public static string DataRoot()
    {
        var env = Environment.GetEnvironmentVariable("POKEMON_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(env))
        {
            var full = Path.GetFullPath(env);
            // 兼容“数据集根目录（含 data/）”与“直接指向 data 目录”两种设置
            return Directory.Exists(Path.Combine(full, "data", "pokemon"))
                ? Path.Combine(full, "data")
                : full;
        }
        var repoData = RepoDir("pokemon-dataset-zh-main", "pokemon-dataset-zh-main", "data");
        return repoData ?? PokedexPaths.GetDataRoot();
    }

    private static string? FindRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            try
            {
                var dir = new DirectoryInfo(start);
                for (var depth = 0; dir != null && depth < 8; depth++, dir = dir.Parent)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "PokemonDex.sln"))) return dir.FullName;
                }
            }
            catch { /* try next root */ }
        }
        return null;
    }

    private static string? FindCacheRoot()
    {
        var env = Environment.GetEnvironmentVariable("POKEMON_CACHE_DIR");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) return Path.GetFullPath(env);

        var repo = RepoRoot;
        var dataRoot = DataRoot();
        var envData = Environment.GetEnvironmentVariable("POKEMON_DATA_DIR");

        // 测试/自定义数据根与仓库分离时，不要误用仓库里的冠军缓存，
        // 否则临时夹具会被真实 champions.json 过滤成空列表。
        var externalData = false;
        if (!string.IsNullOrWhiteSpace(envData) && repo != null)
        {
            try
            {
                var rel = Path.GetRelativePath(repo, Path.GetFullPath(envData));
                externalData = rel.StartsWith("..") || Path.IsPathRooted(rel);
            }
            catch { externalData = true; }
        }

        var candidates = new List<string>();
        if (repo != null && !externalData) candidates.Add(Path.Combine(repo, "tools", "cache"));
        candidates.Add(Path.Combine(dataRoot, "cache"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "cache"));
        if (!externalData)
        {
            candidates.Add(Path.Combine(Directory.GetCurrentDirectory(), "tools", "cache"));
            candidates.Add(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "tools", "cache"));
        }

        foreach (var candidate in candidates)
        {
            try
            {
                var full = Path.GetFullPath(candidate);
                if (Directory.Exists(full)) return full;
            }
            catch { /* try next candidate */ }
        }
        return null;
    }
}
