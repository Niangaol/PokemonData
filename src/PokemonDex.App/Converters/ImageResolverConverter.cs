using System;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using PokemonDex.Core.Data;

namespace PokemonDex.App.Converters;

/// <summary>
/// 将 PokedexEntry.Image 相对路径解析为 BitmapImage。
/// 优先通过 ImageResolver 从数据目录解析，失败则回退到相对路径查找。
/// </summary>
public class ImageResolverConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string;
        if (string.IsNullOrEmpty(path))
            return null;

        // If it's already a full path / URI
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try { return new BitmapImage(new Uri(path)); }
            catch { return null; }
        }

        try
        {
            var dataRoot = PokedexPaths.GetDataRoot();
            var rel = path.Replace('/', Path.DirectorySeparatorChar);
            var candidates = new[]
            {
                Path.Combine(dataRoot, "images", "official", rel),
                Path.Combine(dataRoot, "images", "home", rel),
                Path.Combine(dataRoot, "images", rel),
                Path.Combine(dataRoot, rel),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "images", "official", rel),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "images", "home", rel),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "images", rel),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", rel)
            };

            foreach (var full in candidates)
            {
                if (File.Exists(full))
                {
                    try { return new BitmapImage(new Uri(full)); }
                    catch { }
                }
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
