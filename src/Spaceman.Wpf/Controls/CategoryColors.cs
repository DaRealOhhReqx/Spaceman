using System.Windows.Media;
using Spaceman.Core.Analysis;
using Spaceman.Core.Util;

namespace Spaceman.Wpf.Controls;

public static class CategoryColors
{
    public static readonly Brush Folder = Frozen("#4A5560");
    public static readonly Brush Container = Frozen("#22272D");

    private static readonly Dictionary<FileCategory, Brush> Brushes = new()
    {
        [FileCategory.Images] = Frozen("#3A9B6F"),
        [FileCategory.Video] = Frozen("#C0504D"),
        [FileCategory.Audio] = Frozen("#8E6BBF"),
        [FileCategory.Archives] = Frozen("#D08A2E"),
        [FileCategory.Documents] = Frozen("#3F7FBF"),
        [FileCategory.Code] = Frozen("#2FA4A9"),
        [FileCategory.Programs] = Frozen("#B5497A"),
        [FileCategory.Other] = Frozen("#7A8794"),
    };

    private static readonly Dictionary<AgeBucket, Brush> AgeBrushes = new()
    {
        [AgeBucket.Under1Month] = Frozen("#3A9B6F"),
        [AgeBucket.Under6Months] = Frozen("#8DAA3C"),
        [AgeBucket.Under1Year] = Frozen("#D0A52E"),
        [AgeBucket.Years1To3] = Frozen("#D0702E"),
        [AgeBucket.Over3Years] = Frozen("#C0504D"),
        [AgeBucket.Unknown] = Frozen("#7A8794"),
    };

    /// <summary>Colors for the largest owners (distinct hues, dark enough for white labels).</summary>
    public static readonly IReadOnlyList<Brush> OwnerPalette = new[]
    {
        Frozen("#4E79A7"), Frozen("#E07B39"), Frozen("#59A14F"), Frozen("#D1504F"),
        Frozen("#9A6FB0"), Frozen("#3E9E9A"), Frozen("#B8942A"), Frozen("#C8648A"),
    };

    /// <summary>Everyone who did not get a color of their own, and files with an unknown owner.</summary>
    public static readonly Brush OwnerOther = Frozen("#7A8794");

    public static Brush For(FileCategory category) => Brushes[category];

    public static Brush ForAge(AgeBucket bucket) => AgeBrushes[bucket];

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
