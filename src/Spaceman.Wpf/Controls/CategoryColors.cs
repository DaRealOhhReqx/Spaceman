using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public static class CategoryColors
{
    public static readonly Brush Folder = Frozen("#2B3446");
    public static readonly Brush Container = Frozen("#141A25");

    private static readonly Dictionary<FileCategory, Brush> Brushes = new()
    {
        [FileCategory.Images] = Frozen("#3E9B7A"),
        [FileCategory.Video] = Frozen("#C25B63"),
        [FileCategory.Audio] = Frozen("#7E6CC4"),
        [FileCategory.Archives] = Frozen("#C98A3B"),
        [FileCategory.Documents] = Frozen("#4A7FC8"),
        [FileCategory.Code] = Frozen("#3FA0B0"),
        [FileCategory.Programs] = Frozen("#B8588F"),
        [FileCategory.Other] = Frozen("#6B7587"),
    };

    private static readonly Dictionary<AgeBucket, Brush> AgeBrushes = new()
    {
        [AgeBucket.Under1Month] = Frozen("#3E9B7A"),
        [AgeBucket.Under6Months] = Frozen("#7BA650"),
        [AgeBucket.Under1Year] = Frozen("#C9A23F"),
        [AgeBucket.Years1To3] = Frozen("#C9783B"),
        [AgeBucket.Over3Years] = Frozen("#C25B63"),
        [AgeBucket.Unknown] = Frozen("#6B7587"),
    };

    /// <summary>Colors for the largest owners (distinct hues, dark enough for white labels).</summary>
    public static readonly IReadOnlyList<Brush> OwnerPalette = new[]
    {
        Frozen("#4A7FC8"), Frozen("#C9783B"), Frozen("#3E9B7A"), Frozen("#C25B63"),
        Frozen("#7E6CC4"), Frozen("#3FA0B0"), Frozen("#B89A3A"), Frozen("#B8588F"),
    };

    /// <summary>Everyone who did not get a color of their own, and files with an unknown owner.</summary>
    public static readonly Brush OwnerOther = Frozen("#6B7587");

    public static Brush For(FileCategory category) => Brushes[category];

    public static Brush ForAge(AgeBucket bucket) => AgeBrushes[bucket];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
