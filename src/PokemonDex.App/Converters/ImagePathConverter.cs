using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PokemonDex.App.Converters;

public class ImagePathConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string;
        if (string.IsNullOrEmpty(path))
            return null;

        // If it's already a full path or URI
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            try { return new BitmapImage(new Uri(path)); }
            catch { return null; }
        }

        // Resolve relative to data directory or app directory
        var rel = path.Replace('/', Path.DirectorySeparatorChar);
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PokemonDex", "data"),
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data")
        };

        foreach (var root in roots)
        {
            var candidates = new[]
            {
                Path.Combine(root, "images", "official", rel),
                Path.Combine(root, "images", "home", rel),
                Path.Combine(root, "images", rel),
                Path.Combine(root, rel)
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

        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
