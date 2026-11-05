using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Spaceman.Wpf.Services;

/// <summary>
/// Colors the Windows title bar like the window (dark navy, light text). Windows versions that cannot do this
/// ignore the call; nothing here may ever make a window fail to open.
/// </summary>
internal static class DarkTitleBar
{
    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    public static void Apply(Window window)
    {
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            Set(window);
        }
        else
        {
            window.SourceInitialized += (_, _) => Set(window);
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static void Set(Window window)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            var on = 1;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref on, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore20H1, ref on, sizeof(int));
            }

            // Windows 11 only: exact colors for caption, text and the thin window border.
            var caption = Rgb(0x07, 0x0B, 0x22);
            var text = Rgb(0xE8, 0xEC, 0xFF);
            var border = Rgb(0x2E, 0x3A, 0x78);
            DwmSetWindowAttribute(handle, CaptionColor, ref caption, sizeof(int));
            DwmSetWindowAttribute(handle, TextColor, ref text, sizeof(int));
            DwmSetWindowAttribute(handle, BorderColor, ref border, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Not available on this system: keep the normal title bar.
        }
    }

    /// <summary>COLORREF: 0x00BBGGRR.</summary>
    private static int Rgb(byte red, byte green, byte blue) => red | (green << 8) | (blue << 16);
}
