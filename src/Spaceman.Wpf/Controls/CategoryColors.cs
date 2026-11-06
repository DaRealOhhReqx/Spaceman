using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public static class CategoryColors
{
    public static readonly Brush Folder = Frozen("#262C4A");
    public static readonly Brush Container = Frozen("#11152A");

    private static readonly Dictionary<FileCategory, Brush> Brushes = new()
    {
        [FileCategory.Images] = Frozen("#4FA88F"),
        [FileCategory.Video] = Frozen("#C2607A"),
        [FileCategory.Audio] = Frozen("#8B7BE0"),
        [FileCategory.Archives] = Frozen("#D29A4E"),
        [FileCategory.Documents] = Frozen("#5B8DEB"),
        [FileCategory.Code] = Frozen("#4AB3C9"),
        [FileCategory.Programs] = Frozen("#B26BC9"),
        [FileCategory.Other] = Frozen("#687089"),
    };

    private static readonly Dictionary<AgeBucket, Brush> AgeBrushes = new()
    {
        [AgeBucket.Under1Month] = Frozen("#4FA88F"),
        [AgeBucket.Under6Months] = Frozen("#86B868"),
        [AgeBucket.Under1Year] = Frozen("#D9B45A"),
        [AgeBucket.Years1To3] = Frozen("#D88A4E"),
        [AgeBucket.Over3Years] = Frozen("#C2607A"),
        [AgeBucket.Unknown] = Frozen("#687089"),
    };

    /// <summary>Colors for the largest owners (distinct hues, dark enough for white labels).</summary>
    public static readonly IReadOnlyList<Brush> OwnerPalette = new[]
    {
        Frozen("#5B8DEB"), Frozen("#D88A4E"), Frozen("#4FA88F"), Frozen("#C2607A"),
        Frozen("#8B7BE0"), Frozen("#4AB3C9"), Frozen("#C9A85A"), Frozen("#B26BC9"),
    };

    /// <summary>Everyone who did not get a color of their own, and files with an unknown owner.</summary>
    public static readonly Brush OwnerOther = Frozen("#687089");

    public static Brush For(FileCategory category) => Brushes[category];

    public static Brush ForAge(AgeBucket bucket) => AgeBrushes[bucket];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
