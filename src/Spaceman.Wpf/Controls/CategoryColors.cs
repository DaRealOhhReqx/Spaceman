using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public static class CategoryColors
{
    public static readonly Brush Folder = Frozen("#2D3366");
    public static readonly Brush Container = Frozen("#10142E");

    private static readonly Dictionary<FileCategory, Brush> Brushes = new()
    {
        [FileCategory.Images] = Frozen("#2FC79A"),
        [FileCategory.Video] = Frozen("#F0507A"),
        [FileCategory.Audio] = Frozen("#9B7BFF"),
        [FileCategory.Archives] = Frozen("#FFAA3C"),
        [FileCategory.Documents] = Frozen("#4C8DFF"),
        [FileCategory.Code] = Frozen("#2EC8F0"),
        [FileCategory.Programs] = Frozen("#E05CD0"),
        [FileCategory.Other] = Frozen("#6E78A8"),
    };

    private static readonly Dictionary<AgeBucket, Brush> AgeBrushes = new()
    {
        [AgeBucket.Under1Month] = Frozen("#2FC79A"),
        [AgeBucket.Under6Months] = Frozen("#8BD45A"),
        [AgeBucket.Under1Year] = Frozen("#FFD24C"),
        [AgeBucket.Years1To3] = Frozen("#FF8A3C"),
        [AgeBucket.Over3Years] = Frozen("#F0507A"),
        [AgeBucket.Unknown] = Frozen("#6E78A8"),
    };

    /// <summary>Colors for the largest owners (distinct hues, dark enough for white labels).</summary>
    public static readonly IReadOnlyList<Brush> OwnerPalette = new[]
    {
        Frozen("#4C8DFF"), Frozen("#FF8A3C"), Frozen("#2FC79A"), Frozen("#F0507A"),
        Frozen("#9B7BFF"), Frozen("#2EC8F0"), Frozen("#E8C24C"), Frozen("#E05CD0"),
    };

    /// <summary>Everyone who did not get a color of their own, and files with an unknown owner.</summary>
    public static readonly Brush OwnerOther = Frozen("#6E78A8");

    public static Brush For(FileCategory category) => Brushes[category];

    public static Brush ForAge(AgeBucket bucket) => AgeBrushes[bucket];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
