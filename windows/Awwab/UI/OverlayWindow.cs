using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Awwab.Core;

namespace Awwab.UI;

public enum OverlayKind { Peek, Upcoming, Adhan, Iqama, Adhkar }

/// What the panel shows: the kind, the prayer it is about and its times.
public sealed record OverlayState(OverlayKind Kind, Prayer Prayer = Prayer.Fajr, DateTime Adhan = default,
                                  DateTime Iqama = default, AdhkarSet Adhkar = AdhkarSet.AfterPrayer);

/// The prayer panel: drops in at the top-center of the screen, never takes focus, and is built
/// like the Mac version (cards on a rounded panel, the next prayer on an accent tile).
public sealed class OverlayWindow : Window
{
    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
    private readonly Func<Settings> _settings;
    private readonly Func<Schedule> _schedule;
    private readonly DailyLog _log;
    private readonly Border _panel;
    private readonly StackPanel _stack;
    private readonly TranslateTransform _slide = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private Palette _p;
    private Dhikr? _dhikr;
    private int _remaining;
    private bool _hiding;

    public OverlayState? State { get; private set; }
    public event Action? DismissRequested;
    public event Action? AdhanClicked;
    /// Opens the adhkar at the side of the screen.
    public event Action<AdhkarSet>? AdhkarRequested;

    public OverlayWindow(Func<Settings> settings, Func<Schedule> schedule, DailyLog log)
    {
        _log = log;
        _settings = settings;
        _schedule = schedule;
        _p = new Palette(settings().Theme);

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = new FontFamily("Segoe UI");
        Opacity = 0;

        _stack = new StackPanel();
        _panel = new Border
        {
            Width = 440,
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Child = _stack,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.3 },
            RenderTransform = _slide,
        };
        // Margins leave room for the shadow; the panel sits 10px below the top of the work area.
        Content = new Grid { Margin = new Thickness(28, 10, 28, 36), Children = { _panel } };

        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft };
        var hide = new MenuItem { Header = "إخفاء" };
        hide.Click += (_, _) => DismissRequested?.Invoke();
        menu.Items.Add(hide);
        _panel.ContextMenu = menu;

        _tick.Tick += (_, _) => { if (State is { Kind: not OverlayKind.Adhkar }) Render(); };
        SourceInitialized += (_, _) => MakeToolWindow();
        SizeChanged += (_, _) => Position();
    }

    public void ShowState(OverlayState state)
    {
        bool sameAdhkar = State is { Kind: OverlayKind.Adhkar } && state.Kind == OverlayKind.Adhkar && State.Adhkar == state.Adhkar;
        State = state;
        _hiding = false;
        _p = new Palette(_settings().Theme);
        if (state.Kind == OverlayKind.Adhkar && !sameAdhkar)
        {
            _dhikr = state.Adhkar.Reminder();
            _remaining = _dhikr.Count;
        }
        Render();
        if (!IsVisible)
        {
            Show();
            Position();
            Animate(show: true);
        }
        _tick.Start();
    }

    public void HideAnimated()
    {
        if (!IsVisible || _hiding) return;
        _hiding = true;
        _tick.Stop();
        Animate(show: false, () =>
        {
            if (!_hiding) return;
            Hide();
            State = null;
        });
    }

    /// The panel's rectangle on screen in device pixels, for the hover logic.
    public bool ContainsScreenPoint(int x, int y)
    {
        if (!IsVisible) return false;
        var handle = new WindowInteropHelper(this).Handle;
        return GetWindowRect(handle, out var r) && x >= r.Left && x <= r.Right && y >= r.Top && y <= r.Bottom;
    }

    // MARK: - Building the content

    private void Render()
    {
        if (State == null) return;
        _panel.Background = _p.Panel;
        _panel.BorderBrush = _p.PanelBorder;
        _stack.Children.Clear();
        var s = _settings();
        var schedule = _schedule();
        var now = DateTime.Now;

        switch (State.Kind)
        {
            case OverlayKind.Peek:
                if (schedule.IqamaWindow(now) is { } w)
                {
                    _stack.Children.Add(IqamaCard(w.Prayer, w.Adhan, w.Iqama, s));
                }
                else if (schedule.NextAdhan(now) is { } next)
                {
                    _stack.Children.Add(UpcomingCard(next.Prayer, next.Time, schedule, s));
                }
                var highlight = schedule.NextAdhan(now) is { } n && n.Time.Date == now.Date ? n.Prayer : (Prayer?)null;
                _stack.Children.Add(Spaced(TimesCard(schedule.Calculator.Times(now), highlight)));
                _stack.Children.Add(Spaced(Tiles(schedule, s)));
                break;

            case OverlayKind.Upcoming:
                _stack.Children.Add(UpcomingCard(State.Prayer, State.Adhan, schedule, s));
                break;

            case OverlayKind.Adhan:
            {
                var st = State;
                double total = Math.Max(1, (st.Iqama - st.Adhan).TotalSeconds);
                int minutes = Math.Max(0, (int)Math.Ceiling((st.Iqama - now).TotalMinutes));
                var card = Card(Row(
                    caption: ArabicText.DayLine(st.Adhan, s.HijriOffset),
                    title: $"أذان {st.Prayer.Arabic(st.Adhan)}",
                    detail: $"الإقامة {ArabicText.Time(st.Iqama)} · بعد {ArabicText.Duration(minutes)}",
                    leading: Ring((now - st.Adhan).TotalSeconds / total, PrayerGlyph(st.Prayer)),
                    trailing: Clock(st.Adhan)));
                card.Cursor = Cursors.Hand;
                card.ToolTip = "اضغط لإيقاف الأذان";
                card.MouseLeftButtonUp += (_, _) => AdhanClicked?.Invoke();
                _stack.Children.Add(card);
                break;
            }

            case OverlayKind.Iqama:
                _stack.Children.Add(IqamaCard(State.Prayer, State.Adhan, State.Iqama, s));
                break;

            case OverlayKind.Adhkar:
                _stack.Children.Add(AdhkarCard(State.Adhkar, s));
                break;
        }
    }

    /// The next prayer: the ring fills from the previous adhan to this one.
    private Border UpcomingCard(Prayer prayer, DateTime adhan, Schedule schedule, Settings s)
    {
        var now = DateTime.Now;
        int minutes = Math.Max(0, (int)Math.Ceiling((adhan - now).TotalMinutes));
        var previous = new[] { now.AddDays(-1), now }
            .SelectMany(day => PrayerNames.All.Select(p => schedule.Calculator.Times(day).Of(p)))
            .LastOrDefault(t => t <= now, now);
        return Card(Row(
            caption: $"{ArabicText.DayLine(now, s.HijriOffset)} · {s.CityName}",
            title: $"صلاة {prayer.Arabic(adhan)}",
            detail: $"بعد {ArabicText.Duration(minutes)}",
            leading: Ring((now - previous).TotalSeconds / Math.Max(1, (adhan - previous).TotalSeconds), PrayerGlyph(prayer)),
            trailing: Clock(adhan)));
    }

    private static string PrayerGlyph(Prayer p) => p is Prayer.Fajr or Prayer.Isha ? "\uE708" : "\uE706";

    /// Two tiles: today's adhkar (opens them at the side), and what today is, with the qibla.
    private Grid Tiles(Schedule schedule, Settings s)
    {
        var now = DateTime.Now;
        var set = schedule.CurrentAdhkar(now);
        var items = set.Items(s.HideDisputed);
        int done = items.Count(d => _log.Remaining(d, set) == 0);
        var adhkar = Tile(set == AdhkarSet.Morning ? "\uE706" : "\uE708", 0, filled: true, set.Title(),
            done == items.Count ? "خلصت" : $"{ArabicText.Rlm}{ArabicText.Digits(done)} من {ArabicText.Digits(items.Count)}");
        adhkar.Cursor = Cursors.Hand;
        adhkar.MouseLeftButtonUp += (_, _) => AdhkarRequested?.Invoke(set);
        var today = Tile("\uE74A", Qibla.Bearing(s.Latitude, s.Longitude), filled: false,
            Occasions.Note(now, s.HijriOffset) ?? $"صلّيت {ArabicText.Digits(_log.PrayedCount)} من ٥",
            $"القبلة {Qibla.Text(s.Latitude, s.Longitude)}");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(today, 2);
        grid.Children.Add(adhkar);
        grid.Children.Add(today);
        return grid;
    }

    private Border Tile(string glyph, double rotation, bool filled, string title, string detail)
    {
        var icon = Glyph(glyph, 14, filled ? _p.OnAccent : _p.Accent);
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        icon.RenderTransform = new RotateTransform(rotation);
        var circle = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16), VerticalAlignment = VerticalAlignment.Center,
            Background = filled ? _p.Accent : _p.AccentSoft, Child = icon,
            FlowDirection = FlowDirection.LeftToRight,  // keeps the qibla arrow from being mirrored
        };
        var name = Text(title, 12.5, _p.Text, FontWeights.SemiBold);
        name.TextWrapping = TextWrapping.Wrap;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        texts.Children.Add(name);
        texts.Children.Add(Text(detail, 11.5, _p.Secondary));
        var card = Card(new DockPanel { Children = { circle, texts } });
        card.Padding = new Thickness(10, 8, 10, 8);
        return card;
    }

    private Border IqamaCard(Prayer prayer, DateTime adhan, DateTime iqama, Settings s)
    {
        var now = DateTime.Now;
        double total = Math.Max(1, (iqama - adhan).TotalSeconds);
        int left = Math.Max(0, (int)Math.Ceiling((iqama - now).TotalSeconds));
        var countdown = Text($"{ArabicText.Digits(left / 60, 2)}:{ArabicText.Digits(left % 60, 2)}", 28, _p.Text, FontWeights.Light);
        countdown.FlowDirection = FlowDirection.LeftToRight;
        countdown.VerticalAlignment = VerticalAlignment.Center;
        return Card(Row(
            caption: ArabicText.DayLine(adhan, s.HijriOffset),
            title: $"إقامة صلاة {prayer.Arabic(adhan)}",
            detail: $"الموعد {ArabicText.Time(iqama)}",
            leading: Ring(1 - left / total, ""),
            trailing: countdown));
    }

    private Border AdhkarCard(AdhkarSet set, Settings s)
    {
        var dhikr = _dhikr ?? set.Reminder();
        var icon = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = _p.Accent,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Glyph(set switch { AdhkarSet.Morning => "", AdhkarSet.Evening => "", _ => "" }, 15, _p.OnAccent),
        };
        var texts = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text($"{ArabicText.Rlm}{set.Title()} · {ArabicText.DayLine(DateTime.Now, s.HijriOffset)}", 11, _p.Secondary));
        var body = Text(dhikr.Text, 15, _p.Text, FontWeights.SemiBold);
        body.TextWrapping = TextWrapping.Wrap;
        body.MaxWidth = 300;
        texts.Children.Add(body);

        var count = new Button
        {
            Content = Text($"{ArabicText.Rlm}×{ArabicText.Digits(_remaining)}", 13, _p.Accent, FontWeights.SemiBold),
            Padding = new Thickness(12, 4, 12, 4),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Template = PillButtonTemplate(_p.AccentSoft),
        };
        count.Click += (_, _) =>
        {
            if (_remaining > 1) { _remaining--; Render(); }
            else DismissRequested?.Invoke();
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(count, 2);
        grid.Children.Add(icon);
        grid.Children.Add(texts);
        grid.Children.Add(count);
        // The rest of the card opens the whole set at the side.
        var card = Card(grid);
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, _) => { DismissRequested?.Invoke(); AdhkarRequested?.Invoke(set); };
        return card;
    }

    private Border TimesCard(DayTimes t, Prayer? highlight)
    {
        var grid = new UniformGrid { Columns = 6 };
        (string, DateTime, Prayer?)[] items =
        {
            ("الفجر", t.Fajr, Prayer.Fajr), ("الشروق", t.Sunrise, null), (Prayer.Dhuhr.Arabic(t.Dhuhr), t.Dhuhr, Prayer.Dhuhr),
            ("العصر", t.Asr, Prayer.Asr), ("المغرب", t.Maghrib, Prayer.Maghrib), ("العشاء", t.Isha, Prayer.Isha),
        };
        foreach (var (label, time, prayer) in items)
        {
            bool active = prayer != null && prayer == highlight;
            bool prayed = prayer is { } done && _log.Prayed(done);
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var l = Text(label, 11, active ? _p.OnAccent : _p.Secondary, active ? FontWeights.SemiBold : FontWeights.Normal);
            var v = Text(ArabicText.TimeParts(time).Clock, 14, active ? _p.OnAccent : _p.Text, FontWeights.SemiBold);
            l.HorizontalAlignment = v.HorizontalAlignment = HorizontalAlignment.Center;
            var icon = Glyph(prayed ? "\uE73E" : prayer is { } g ? PrayerGlyph(g) : "\uE706", 13, active ? _p.OnAccent : prayed ? _p.Accent : _p.Secondary);
            icon.Margin = new Thickness(0, 0, 0, 3);
            col.Children.Add(icon);
            col.Children.Add(l);
            col.Children.Add(v);
            var cell = new Border
            {
                Margin = new Thickness(2),
                Padding = new Thickness(0, 6, 0, 6),
                CornerRadius = new CornerRadius(8),
                Background = active ? _p.Accent : Brushes.Transparent,
                Child = col,
            };
            // Clicking a prayer whose time has come marks it as prayed.
            if (prayer is { } mark && time <= DateTime.Now)
            {
                cell.Cursor = Cursors.Hand;
                cell.ToolTip = prayed ? "صلّيتها" : "علّم إنك صلّيتها";
                cell.MouseLeftButtonUp += (_, _) => { _log.TogglePrayed(mark); Render(); };
            }
            grid.Children.Add(cell);
        }
        var card = Card(grid);
        card.Padding = new Thickness(4);
        return card;
    }

    // MARK: - Pieces

    private Border Card(UIElement child) => new()
    {
        Background = _p.Card,
        BorderBrush = _p.CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(14, 10, 14, 10),
        Child = child,
    };

    private static UIElement Spaced(FrameworkElement e)
    {
        e.Margin = new Thickness(0, 8, 0, 0);
        return e;
    }

    /// Leading element, caption / title / detail, and a trailing element on the far side.
    private Grid Row(string caption, string title, string detail, UIElement? leading, UIElement trailing)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(leading == null ? 0 : 12, 0, 8, 0) };
        texts.Children.Add(Text(caption, 11, _p.Secondary));
        texts.Children.Add(Text(title, 18, _p.Text, FontWeights.SemiBold));
        texts.Children.Add(Text(detail, 12, _p.Secondary));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (leading != null) grid.Children.Add(leading);
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(trailing, 2);
        grid.Children.Add(texts);
        grid.Children.Add(trailing);
        return grid;
    }

    /// Big light clock with a small period.
    private UIElement Clock(DateTime time)
    {
        var (clock, period) = ArabicText.TimeParts(time);
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var big = Text(clock, 30, _p.Text, FontWeights.Light);
        var small = Text(period, 13, _p.Secondary, FontWeights.SemiBold);
        small.VerticalAlignment = VerticalAlignment.Bottom;
        small.Margin = new Thickness(4, 0, 0, 6);
        panel.Children.Add(big);
        panel.Children.Add(small);
        return panel;
    }

    /// A ring that fills as the iqama gets closer, with a glyph inside.
    private UIElement Ring(double progress, string glyph)
    {
        const double size = 42, stroke = 3.5, r = (size - stroke) / 2;
        progress = Math.Clamp(progress, 0.02, 1);
        var canvas = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        canvas.Children.Add(new Ellipse { Stroke = _p.AccentSoft, StrokeThickness = stroke });
        Shape arc;
        if (progress >= 0.999)
        {
            arc = new Ellipse { Stroke = _p.Accent, StrokeThickness = stroke };
        }
        else
        {
            double angle = progress * 2 * Math.PI, c = size / 2;
            var end = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
            var figure = new PathFigure { StartPoint = new Point(c, c - r) };
            figure.Segments.Add(new ArcSegment(end, new Size(r, r), 0, progress > 0.5, SweepDirection.Clockwise, true));
            arc = new Path
            {
                Data = new PathGeometry { Figures = { figure } },
                Stroke = _p.Accent,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
        }
        canvas.Children.Add(arc);
        canvas.Children.Add(Glyph(glyph, 15, _p.Accent));
        return canvas;
    }

    private static TextBlock Glyph(string glyph, double size, Brush color) => new()
    {
        Text = glyph,
        FontFamily = new FontFamily(IconFont),
        FontSize = size,
        Foreground = color,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static TextBlock Text(string text, double size, Brush color, FontWeight? weight = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = color,
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private static ControlTemplate PillButtonTemplate(Brush background)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, background);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    // MARK: - Window plumbing

    private void Position()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Top;
    }

    private void Animate(bool show, Action? done = null)
    {
        var ease = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(show ? 320 : 200);
        if (SystemParameters.ClientAreaAnimation == false) duration = TimeSpan.FromMilliseconds(1);
        var fade = new DoubleAnimation(show ? 0 : Opacity, show ? 1 : 0, duration) { EasingFunction = ease };
        if (done != null) fade.Completed += (_, _) => done();
        BeginAnimation(OpacityProperty, fade);
        _slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(show ? -14 : 0, show ? 0 : -10, duration) { EasingFunction = ease });
    }

    /// No taskbar button, no Alt-Tab entry, never steals focus.
    private void MakeToolWindow()
    {
        var handle = new WindowInteropHelper(this).Handle;
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(handle, GWL_EXSTYLE, GetWindowLong(handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int index, int value);
}
