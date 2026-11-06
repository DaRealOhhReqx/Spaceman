using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spaceman.Core.Analysis;
using Spaceman.Core.Model;

namespace Spaceman.Wpf.Controls;

/// <summary>Draws a treemap off-screen into a PNG picture (used by the report). Must be called on the UI thread.</summary>
public static class TreemapImage
{
    public static byte[] RenderPng(
        Node root,
        int width,
        int height,
        TreemapColorMode mode,
        AgeBasis ageBasis,
        IReadOnlyDictionary<int, Brush>? ownerBrushes)
    {
        var control = new TreemapControl
        {
            Root = root,
            ColorMode = mode,
            AgeBasis = ageBasis,
            OwnerBrushes = ownerBrushes,
            Width = width,
            Height = height,
        };
        control.Measure(new Size(width, height));
        control.Arrange(new Rect(0, 0, width, height));
        control.UpdateLayout();

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(control);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
