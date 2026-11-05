using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public static class CategoryColors
{
    public static readonly Brush Folder = Frozen("#3A4380");
    public static readonly Brush Container = Frozen("#10153A");

    private static readonly Dictionary<FileCategory, Brush> Brushes = new()
    {
        [FileCategory.Images] = Frozen("#1FA27B"),
        [FileCategory.Video] = Frozen("#D6455D"),
        [FileCategory.Audio] = Frozen("#8F6BF2"),
        [FileCategory.Archives] = Frozen("#E8912D"),
        [FileCategory.Documents] = Frozen("#3F7DF0"),
        [FileCategory.Code] = Frozen("#1FB5D6"),
        [FileCategory.Programs] = Frozen("#D9519C"),
        [FileCategory.Other] = Frozen("#6B76A6"),
    };

    private static readonly Dictionary<AgeBucket, Brush> AgeBrushes = new()
    {
        [AgeBucket.Under1Month] = Frozen("#1FA27B"),
        [AgeBucket.Under6Months] = Frozen("#7CB342"),
        [AgeBucket.Under1Year] = Frozen("#E0B13A"),
        [AgeBucket.Years1To3] = Frozen("#E8832F"),
        [AgeBucket.Over3Years] = Frozen("#D6455D"),
        [AgeBucket.Unknown] = Frozen("#6B76A6"),
    };

    /// <summary>Colors for the largest owners (distinct hues, dark enough for white labels).</summary>
    public static readonly IReadOnlyList<Brush> OwnerPalette = new[]
    {
        Frozen("#3F7DF0"), Frozen("#E8832F"), Frozen("#1FA27B"), Frozen("#D6455D"),
        Frozen("#8F6BF2"), Frozen("#1FB5D6"), Frozen("#C9A227"), Frozen("#D9519C"),
    };

    /// <summary>Everyone who did not get a color of their own, and files with an unknown owner.</summary>
    public static readonly Brush OwnerOther = Frozen("#6B76A6");

    public static Brush For(FileCategory category) => Brushes[category];

    public static Brush ForAge(AgeBucket bucket) => AgeBrushes[bucket];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
