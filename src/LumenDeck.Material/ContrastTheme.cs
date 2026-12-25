using System.Windows;
using System.Windows.Media;

namespace LumenDeck.Material;

/// <summary>
/// The four colours a Windows contrast theme gives an app to work with. Windows decides them. Only a rehearsal
/// or a test pretends, so that nobody's own session has to be switched to look at one.
/// </summary>
internal sealed record ContrastTheme(Color Ground, Color Text, Color Mark, Color MarkInk)
{
    internal static ContrastTheme? Pretend { get; set; }
    /// <summary>Whether a contrast theme is in force.</summary>
    internal static bool On => Pretend != null || SystemParameters.HighContrast;
    internal static ContrastTheme Now => Pretend ?? new(SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor);

    /// <summary>Modelled on two of the themes that come with Windows 11: a black one and a light one.</summary>
    internal static readonly ContrastTheme NightSky = new(Ink.Hex("#000000"), Ink.Hex("#FFFFFF"), Ink.Hex("#D6B4FD"), Ink.Hex("#2B2B2B")),
        Desert = new(Ink.Hex("#FFFAEF"), Ink.Hex("#3D3D3D"), Ink.Hex("#903909"), Ink.Hex("#FFF5E3"));
}
