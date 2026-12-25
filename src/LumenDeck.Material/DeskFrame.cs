using System.Runtime.InteropServices;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>
/// The standard Windows frame, painted as part of the wall. Moving, snapping and the system menu
/// stay Windows' own; where the colour is not supported the ordinary title bar simply remains.
/// </summary>
internal static class DeskFrame
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll")] private static extern int SetWindowThemeAttribute(IntPtr window, int kind, ref Options options, int size);
    [StructLayout(LayoutKind.Sequential)] private struct Options { public int Flags, Mask; }
    private const int DarkMode = 20, Border = 34, Caption = 35, Text = 36, System = -1;

    /// <summary>The name is already on the wall, so the caption does not repeat it. It stays in the taskbar.</summary>
    internal static void Quiet(IntPtr window)
    {
        var options = new Options { Flags = 3, Mask = 3 }; // no caption text, no icon
        _ = SetWindowThemeAttribute(window, 1, ref options, Marshal.SizeOf<Options>());
    }
    internal static void Colour(IntPtr window, Color? wall, Color ink)
    {
        static int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
        int caption = wall is { } w ? Ref(w) : System, text = wall == null ? System : Ref(wall.Value), dark = wall != null && Ink.Lightness(ink) > 0.6 ? 1 : 0;
        _ = DwmSetWindowAttribute(window, DarkMode, ref dark, 4);
        _ = DwmSetWindowAttribute(window, Caption, ref caption, 4); _ = DwmSetWindowAttribute(window, Text, ref text, 4); _ = DwmSetWindowAttribute(window, Border, ref caption, 4);
    }
}
