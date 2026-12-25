using System.Windows;
using System.Windows.Media;
using Awwab.Services;

namespace Awwab.UI;

/// Awwab's own colors: emerald and ivory with a gold thread by day, deep green-black with gold by
/// night. The "hero" colors are for the one card that carries the moment (the next prayer, the
/// adhan, the iqama, the reminder).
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
    public Brush OnAccent { get; }
    public Brush Gold { get; }

    /// The hero card's fill and what sits on it.
    public Brush Hero { get; }
    public Brush HeroText { get; }
    public Brush HeroSecondary { get; }
    public Brush HeroRing { get; }
    public Brush HeroTrack { get; }
    public Brush HeroButton { get; }
    public Brush HeroButtonText { get; }
    public Brush HeroGhost { get; }
    public Brush Ornament { get; }
    public bool Dark { get; }

    public Palette(string themeSetting)
    {
        Dark = ThemeService.IsDark(themeSetting);
        if (Dark)
        {
            Panel = Gradient(0xFA13261F, 0xFA0A1411);
            PanelBorder = Solid(0x47D9B36A);
            Card = Solid(0x12FFFFFF);
            CardBorder = Solid(0x14FFFFFF);
            Text = Solid(0xFFF4EFE3);
            Secondary = Solid(0xFFA3B2AB);
            Accent = Solid(0xFFD9B36A);
            AccentSoft = Solid(0x2BD9B36A);
            OnAccent = Solid(0xFF1B1608);
            Gold = Solid(0xFFD9B36A);
            Hero = Gradient(0xFFE9C985, 0xFFC4954A, diagonal: true);
            HeroText = Solid(0xFF1B1608);
            HeroSecondary = Solid(0xB31B1608);
            HeroRing = Solid(0xFF1B1608);
            HeroTrack = Solid(0x331B1608);
            HeroButton = Solid(0xFF1B1608);
            HeroButtonText = Solid(0xFFE9C985);
            HeroGhost = Solid(0x261B1608);
            Ornament = Solid(0x33D9B36A);
        }
        else
        {
            Panel = Gradient(0xFAFFFDF8, 0xFAF4EEDF);
            PanelBorder = Solid(0x40B8893B);
            Card = Solid(0xD9FFFFFF);
            CardBorder = Solid(0x1A0E5C4A);
            Text = Solid(0xFF16302A);
            Secondary = Solid(0xFF6B7C75);
            Accent = Solid(0xFF0E6B55);
            AccentSoft = Solid(0x1F0E6B55);
            OnAccent = Brushes.White;
            Gold = Solid(0xFFB8893B);
            Hero = Gradient(0xFF15876B, 0xFF0A4E3F, diagonal: true);
            HeroText = Brushes.White;
            HeroSecondary = Solid(0xC7FFFFFF);
            HeroRing = Solid(0xFFEACB85);
            HeroTrack = Solid(0x33FFFFFF);
            HeroButton = Solid(0xFFFFFDF6);
            HeroButtonText = Solid(0xFF0B5745);
            HeroGhost = Solid(0x26FFFFFF);
            Ornament = Solid(0x38B8893B);
        }
    }

    private static Color C(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static Brush Solid(uint argb) => Freeze(new SolidColorBrush(C(argb)));

    private static Brush Gradient(uint from, uint to, bool diagonal = false) =>
        Freeze(new LinearGradientBrush(C(from), C(to), diagonal ? new Point(1, 0) : new Point(0.5, 0), diagonal ? new Point(0, 1) : new Point(0.5, 1)));

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
