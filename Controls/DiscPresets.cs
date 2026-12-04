using System.Windows.Media;

namespace Unison.Controls;

/// <summary>The eight disc colourways. Each device is given one at random and keeps it.</summary>
public static class DiscPresets
{
    public sealed record Preset(string Name, Color Inner, Color Outer, Color Bar);

    public static readonly Preset[] All =
    [
        new("Ember",   Color.FromRgb(0xFF, 0x8A, 0x1E), Color.FromRgb(0xFF, 0x1F, 0x6B), Color.FromRgb(0xFF, 0x5A, 0x45)),
        new("Mint",    Color.FromRgb(0x05, 0x6B, 0x5C), Color.FromRgb(0x2B, 0xF5, 0xC4), Color.FromRgb(0x2B, 0xE8, 0xB8)),
        new("Frost",   Color.FromRgb(0x8E, 0xA4, 0xB5), Color.FromRgb(0xE6, 0xEF, 0xF5), Color.FromRgb(0xD8, 0xE6, 0xF0)),
        new("Violet",  Color.FromRgb(0x5B, 0x21, 0xD6), Color.FromRgb(0xE0, 0x4C, 0xFF), Color.FromRgb(0xB0, 0x5C, 0xFF)),
        new("Sunset",  Color.FromRgb(0xFF, 0x4E, 0x50), Color.FromRgb(0xFF, 0xD2, 0x6F), Color.FromRgb(0xFF, 0xA9, 0x5C)),
        new("Ocean",   Color.FromRgb(0x0B, 0x3D, 0xD9), Color.FromRgb(0x4F, 0xD1, 0xFF), Color.FromRgb(0x4A, 0xA8, 0xFF)),
        new("Acid",    Color.FromRgb(0x1C, 0x8F, 0x2E), Color.FromRgb(0xD4, 0xFF, 0x5A), Color.FromRgb(0xB5, 0xF5, 0x4A)),
        new("Brass",   Color.FromRgb(0x8A, 0x5A, 0x14), Color.FromRgb(0xF6, 0xD9, 0x8C), Color.FromRgb(0xE9, 0xC2, 0x6B)),
    ];

    /// <summary>A neutral grey colourway, used by the logo (not handed out to devices).</summary>
    public static readonly Preset Graphite =
        new("Graphite", Color.FromRgb(0x4A, 0x4C, 0x52), Color.FromRgb(0xB8, 0xBB, 0xC2), Color.FromRgb(0xA0, 0xA3, 0xAA));

    public static Preset Get(int index) => All[((index % All.Length) + All.Length) % All.Length];
}
