using System.Windows;
using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace PokemonDex.App.Converters;

public class TypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string type || string.IsNullOrEmpty(type))
            return Brushes.Gray;

        return Application.Current.TryFindResource($"Type.{type}") is Brush brush
            ? brush
            : Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
