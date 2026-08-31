using PokemonDex.Core.Data;
using PokemonDex.Core.Tests.Helpers;
using Xunit;

namespace PokemonDex.Core.Tests;

public class ImageResolverTests : IDisposable
{
    private readonly TestEnvironment _env;
    private readonly ImageResolver _resolver;

    public ImageResolverTests()
    {
        _env = new TestEnvironment();
        _resolver = new ImageResolver(_env.DataRoot);
    }

    public void Dispose() => _env.Dispose();

    [Fact]
    public void GetThumbnailPath_ReturnsBaseImage()
    {
        var path = _resolver.GetThumbnailPath(1);
        Assert.True(File.Exists(path));
        Assert.EndsWith("0001-妙蛙种子.png", path);
    }

    [Fact]
    public void GetShinyPath_ReturnsShinyImage()
    {
        var path = _resolver.GetShinyPath(1);
        Assert.True(File.Exists(path));
        Assert.EndsWith("0001-妙蛙种子-shiny.png", path);
    }

    [Fact]
    public void GetHomeImages_ReturnsNormalAndShiny()
    {
        var images = _resolver.GetHomeImages(25);
        Assert.NotEmpty(images);
        var item = images[0];
        Assert.True(File.Exists(item.Image));
        Assert.True(File.Exists(item.Shiny));
        Assert.Contains("0025", item.Name);
    }

    [Fact]
    public void Constructor_InvalidDataRoot_Throws()
    {
        var badRoot = Path.Combine(_env.Root, "invalid");
        Directory.CreateDirectory(badRoot);
        Assert.Throws<DataDirectoryNotFoundException>(() => new ImageResolver(badRoot));
    }

    [Fact]
    public void MissingImage_ReturnsPlaceholderPath()
    {
        // 9999 不在 fixture 中 → 返回 missing 占位路径（不抛）
        var path = _resolver.GetThumbnailPath(9999);
        Assert.EndsWith("9999-missing.png", path);
    }
}
