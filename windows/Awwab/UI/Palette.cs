using System.Windows.Media;
using Awwab.Services;

namespace Awwab.UI;

/// Windows 11 flyout colors for light and dark, plus the user's accent color.
public sealed class Palette
{
    public Brush Panel { get; }
    public Brush PanelBorder { get; }
    public Brush Card { get; }
    public Brush CardBorder { get; }
    public Brush Text { get; }
    public Brush Secondary { get; }
    public Brush Accent { get; }
    public Brush AccentSoft { get; }
    public Brush OnAccent { get; } = Brushes.White;
    public bool Dark { get; }

    public Palette(string themeSetting)
    {
        Dark = ThemeService.IsDark(themeSetting);
        var accent = ThemeService.Accent();
        Panel = Solid(Dark ? 0xF5202020u : 0xF7F9F9F9u);
        PanelBorder = Solid(Dark ? 0x33FFFFFFu : 0x1A000000u);
        Card = Solid(Dark ? 0x14FFFFFFu : 0xCCFFFFFFu);
        CardBorder = Solid(Dark ? 0x0FFFFFFFu : 0x0F000000u);
        Text = Solid(Dark ? 0xFFFFFFFFu : 0xE6000000u);
        Secondary = Solid(Dark ? 0xB3FFFFFFu : 0x9A000000u);
        Accent = Freeze(new SolidColorBrush(accent));
        AccentSoft = Freeze(new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B)));
    }

    private static Brush Solid(uint argb) =>
        Freeze(new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb)));

    private static Brush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }
}
