using Microsoft.Win32;

namespace LumenDeck.Material;

/// <summary>
/// The size a person chose under Settings, Accessibility, Text size: 100 to 225 %. WPF follows display
/// scaling but not this, so the window reads the value itself and lays itself out for it.
/// </summary>
internal static class TextSize
{
    /// <summary>Only a rehearsal pretends, to look at large text without changing this computer.</summary>
    internal static double? Pretend { get; set; }

    internal static double Read()
    {
        if (Pretend is double wanted) return wanted;
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent
                ? Math.Clamp(percent, 100, 225) / 100.0 : 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or System.IO.IOException or UnauthorizedAccessException) { return 1; }
    }

    /// <summary>Reading sizes grow by the whole factor. Headings already are large, so they grow by the same amount instead, as in Windows.</summary>
    internal static double Of(double size, double text) => size <= 18 ? size * text : size + 18 * (text - 1);
}
