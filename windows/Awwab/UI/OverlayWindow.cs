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

public enum OverlayKind { Peek, Upcoming, Adhan, Iqama, Adhkar, Reminder }

/// What the panel shows: the kind, the prayer it is about and its times. A reminder also says
/// until when the prayer's time lasts and what ends it.
public sealed record OverlayState(OverlayKind Kind, Prayer Prayer = Prayer.Fajr, DateTime Adhan = default,
                                  DateTime Iqama = default, AdhkarSet Adhkar = AdhkarSet.AfterPrayer,
                                  DateTime Until = default, string Ends = "");

/// The prayer panel: drops in at the top-center of the screen and never takes focus. An ivory (or
/// night-green) panel with a faint eight-pointed star in its corner; the moment itself sits on a
/// rich "hero" card, everything else on quiet cards below it.
public sealed class OverlayWindow : Window
{
    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
    private const double Radius = 20;
    private readonly Func<Settings> _settings;
    private readonly Func<Schedule> _schedule;
    private readonly DailyLog _log;
    private readonly Border _panel;
    private readonly Grid _surface;
    private readonly StackPanel _stack;
    private readonly Path _ornament;
    private readonly TranslateTransform _slide = new();
    private readonly ScaleTransform _scale = new(1, 1);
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
    /// "صلّيت": the prayer and the adhan it belongs to.
    public event Action<Prayer, DateTime>? PrayedRequested;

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
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Opacity = 0;

        _stack = new StackPanel { Margin = new Thickness(12) };
        _ornament = Ornament();
        _surface = new Grid { Children = { _ornament, _stack } };
        _surface.SizeChanged += (_, e) =>
            _surface.Clip = new RectangleGeometry(new Rect(e.NewSize), Radius - 1, Radius - 1);
        _panel = new Border
        {
            Width = 460,
            CornerRadius = new CornerRadius(Radius),
            BorderThickness = new Thickness(1),
            Child = _surface,
            Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 10, Direction = 270, Opacity = 0.28 },
            RenderTransformOrigin = new Point(0.5, 0),
            RenderTransform = new TransformGroup { Children = { _scale, _slide } },
        };
        // Margins leave room for the shadow; the panel sits 10px below the top of the work area.
        Content = new Grid { Margin = new Thickness(30, 10, 30, 40), Children = { _panel } };

        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft };
        var hide = new MenuItem { Header = "إخفاء" };
        hide.Click += (_, _) => DismissRequested?.Invoke();
        menu.Items.Add(hide);
        _panel.ContextMenu = menu;

        _tick.Tick += (_, _) =>
        {
            // Rebuilding under a pressed mouse would swallow the click.
            if (Mouse.LeftButton == MouseButtonState.Pressed && IsMouseOver) return;
            if (State is { Kind: not OverlayKind.Adhkar }) Render();
        };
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
        _ornament.Stroke = _p.Ornament;
        _stack.Children.Clear();
        var s = _settings();
        var schedule = _schedule();
        var now = DateTime.Now;

        switch (State.Kind)
        {
            case OverlayKind.Peek:
                _stack.Children.Add(Header(s));
                if (schedule.IqamaWindow(now) is { } w)
                    _stack.Children.Add(IqamaCard(w.Prayer, w.Adhan, w.Iqama, s));
                else if (schedule.NextAdhan(now) is { } next)
                    _stack.Children.Add(UpcomingCard(next.Prayer, next.Time, schedule, s, caption: "الصلاة الجاية"));
                var highlight = schedule.NextAdhan(now) is { } n && n.Time.Date == now.Date ? n.Prayer : (Prayer?)null;
                _stack.Children.Add(Spaced(TimesCard(schedule.Calculator.Times(now), highlight)));
                _stack.Children.Add(Spaced(Tiles(schedule, s)));
                break;

            case OverlayKind.Upcoming:
                _stack.Children.Add(UpcomingCard(State.Prayer, State.Adhan, schedule, s,
                    caption: $"{ArabicText.DayLine(now, s.HijriOffset)} · {s.CityName}"));
                break;

            case OverlayKind.Adhan:
                _stack.Children.Add(AdhanCard(State, s));
                break;

            case OverlayKind.Iqama:
                _stack.Children.Add(IqamaCard(State.Prayer, State.Adhan, State.Iqama, s));
                break;

            case OverlayKind.Adhkar:
                _stack.Children.Add(AdhkarCard(State, s));
                break;

            case OverlayKind.Reminder:
                _stack.Children.Add(ReminderCard(State));
                break;
        }
    }

    /// The app's name in gold with the star, and today's date and place.
    private UIElement Header(Settings s)
    {
        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Path
        {
            Data = StarGeometry(11), Stroke = _p.Gold, StrokeThickness = 1.3, Width = 12, Height = 12,
            Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 6, 0),
        });
        brand.Children.Add(Text("أوّاب", 13, _p.Gold, FontWeights.Bold));
        var date = Text($"{ArabicText.DayLine(DateTime.Now, s.HijriOffset)} · {s.CityName}", 11.5, _p.Secondary);
        date.VerticalAlignment = VerticalAlignment.Center;
        date.HorizontalAlignment = HorizontalAlignment.Right;
        return new Grid { Margin = new Thickness(6, 2, 6, 10), Children = { brand, date } };
    }

    /// The next prayer: the ring fills from the previous adhan to this one.
    private Border UpcomingCard(Prayer prayer, DateTime adhan, Schedule schedule, Settings s, string caption)
    {
        var now = DateTime.Now;
        int minutes = Math.Max(0, (int)Math.Ceiling((adhan - now).TotalMinutes));
        var previous = new[] { now.AddDays(-1), now }
            .SelectMany(day => PrayerNames.All.Select(p => schedule.Calculator.Times(day).Of(p)))
            .LastOrDefault(t => t <= now, now);
        return HeroCard(HeroRow(
            caption: caption,
            title: $"صلاة {prayer.Arabic(adhan)}",
            detail: $"بعد {ArabicText.Duration(minutes)}",
            leading: Ring((now - previous).TotalSeconds / Math.Max(1, (adhan - previous).TotalSeconds), PrayerGlyph(prayer), hero: true),
            trailing: Clock(adhan, hero: true)));
    }

    private Border AdhanCard(OverlayState st, Settings s)
    {
        var now = DateTime.Now;
        double total = Math.Max(1, (st.Iqama - st.Adhan).TotalSeconds);
        int minutes = Math.Max(0, (int)Math.Ceiling((st.Iqama - now).TotalMinutes));
        var body = new StackPanel();
        body.Children.Add(HeroRow(
            caption: ArabicText.DayLine(st.Adhan, s.HijriOffset),
            title: $"أذان {st.Prayer.Arabic(st.Adhan)}",
            detail: $"الإقامة {ArabicText.Time(st.Iqama)} · بعد {ArabicText.Duration(minutes)}",
            leading: Ring((now - st.Adhan).TotalSeconds / total, "\uE767", hero: true),
            trailing: Clock(st.Adhan, hero: true)));
        var stop = Pill("إيقاف الأذان", primary: false, "\uE71A");
        stop.Click += (_, _) => AdhanClicked?.Invoke();
        body.Children.Add(Actions(stop));
        var card = HeroCard(body);
        card.Cursor = Cursors.Hand;
        card.ToolTip = "اضغط لإيقاف الأذان";
        card.MouseLeftButtonUp += (_, _) => AdhanClicked?.Invoke();
        return card;
    }

    private Border IqamaCard(Prayer prayer, DateTime adhan, DateTime iqama, Settings s)
    {
        var now = DateTime.Now;
        double total = Math.Max(1, (iqama - adhan).TotalSeconds);
        int left = Math.Max(0, (int)Math.Ceiling((iqama - now).TotalSeconds));
        return HeroCard(HeroRow(
            caption: ArabicText.DayLine(adhan, s.HijriOffset),
            title: $"إقامة صلاة {prayer.Arabic(adhan)}",
            detail: $"الموعد {ArabicText.Time(iqama)} · استووا واعتدلوا",
            leading: Ring(1 - left / total, "\uE7C1", hero: true),
            trailing: Countdown(left, hero: true)));
    }

    /// "لسه ما صلّيتش؟": the prayer's time is about to run out and it isn't marked as prayed.
    private Border ReminderCard(OverlayState st)
    {
        var now = DateTime.Now;
        int left = Math.Max(0, (int)Math.Ceiling((st.Until - now).TotalSeconds));
        double window = Math.Max(60, _settings().ReminderMinutes * 60);
        var body = new StackPanel();
        body.Children.Add(HeroRow(
            caption: "تذكير بالصلاة",
            title: $"لسه ما صلّيتش {st.Prayer.Arabic(st.Adhan)}؟",
            detail: $"فاضل {ArabicText.Duration(Math.Max(1, (int)Math.Ceiling(left / 60.0)))} على {st.Ends}",
            leading: Ring(1 - left / window, "\uE823", hero: true),
            trailing: Countdown(left, hero: true)));

        var quote = Text("«الصلاةُ على وقتِها» أحبُّ الأعمال إلى الله · متفق عليه", 11.5, _p.HeroSecondary);
        quote.Margin = new Thickness(0, 10, 0, 0);
        quote.FontStyle = FontStyles.Italic;
        body.Children.Add(quote);

        var prayed = Pill($"صلّيت {st.Prayer.Arabic(st.Adhan)}", primary: true, "\uE73E");
        prayed.Click += (_, _) => PrayedRequested?.Invoke(st.Prayer, st.Adhan);
        var later = Pill("هقوم أصلّي دلوقتي", primary: false);
        later.Click += (_, _) => DismissRequested?.Invoke();
        body.Children.Add(Actions(prayed, later));
        return HeroCard(body);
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
            done == items.Count ? "خلصت ✓" : $"{ArabicText.Rlm}{ArabicText.Digits(done)} من {ArabicText.Digits(items.Count)}");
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
        var icon = Glyph(glyph, 14, filled ? _p.HeroText : _p.Accent);
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        icon.RenderTransform = new RotateTransform(rotation);
        var circle = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Center,
            Background = filled ? _p.Hero : _p.AccentSoft, Child = icon,
            FlowDirection = FlowDirection.LeftToRight,  // keeps the qibla arrow from being mirrored
        };
        var name = Text(title, 12.5, _p.Text, FontWeights.SemiBold);
        name.TextWrapping = TextWrapping.Wrap;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        texts.Children.Add(name);
        texts.Children.Add(Text(detail, 11.5, _p.Secondary));
        var card = Card(new DockPanel { Children = { circle, texts } });
        card.Padding = new Thickness(10, 9, 10, 9);
        return card;
    }

    private Border AdhkarCard(OverlayState st, Settings s)
    {
        var set = st.Adhkar;
        var dhikr = _dhikr ?? set.Reminder();
        var icon = new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = _p.Hero,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0),
            Child = Glyph(set switch { AdhkarSet.Morning => "\uE706", AdhkarSet.Evening => "\uE708", _ => "\uE734" }, 15, _p.HeroText),
        };
        var texts = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text($"{ArabicText.Rlm}{set.Title()} · {ArabicText.DayLine(DateTime.Now, s.HijriOffset)}", 11, _p.Secondary));
        var body = Text(dhikr.Text, 15.5, _p.Text, FontWeights.SemiBold);
        body.TextWrapping = TextWrapping.Wrap;
        body.LineHeight = 26;
        body.MaxWidth = 300;
        texts.Children.Add(body);

        // After a prayer: one tap to mark it as prayed, if it isn't yet.
        if (set == AdhkarSet.AfterPrayer && st.Adhan != default && !_log.Prayed(st.Prayer, st.Adhan))
        {
            var mark = new Button
            {
                Content = Text($"صلّيت {st.Prayer.Arabic(st.Adhan)} ✓", 12, _p.Accent, FontWeights.SemiBold),
                Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 6, 0, 0), Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left, Template = PillTemplate(_p.AccentSoft, null),
            };
            mark.Click += (_, _) => { PrayedRequested?.Invoke(st.Prayer, st.Adhan); Render(); };
            texts.Children.Add(mark);
        }

        var count = new Button
        {
            Content = Text($"{ArabicText.Rlm}×{ArabicText.Digits(_remaining)}", 13, _p.Accent, FontWeights.SemiBold),
            Padding = new Thickness(12, 4, 12, 4),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Template = PillTemplate(_p.AccentSoft, null),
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
        card.Padding = new Thickness(14, 12, 14, 12);
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject o && FindParent<Button>(o) != null) return;
            DismissRequested?.Invoke();
            AdhkarRequested?.Invoke(set);
        };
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
            bool passed = time <= DateTime.Now;
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var l = Text(label, 11, active ? _p.Accent : _p.Secondary, active ? FontWeights.SemiBold : FontWeights.Normal);
            var v = Text(ArabicText.TimeParts(time).Clock, 14.5, active ? _p.Accent : _p.Text, FontWeights.SemiBold);
            if (passed && !active && !prayed) v.Opacity = 0.7;
            l.HorizontalAlignment = v.HorizontalAlignment = HorizontalAlignment.Center;
            var icon = Glyph(prayed ? "\uE73E" : prayer is { } g ? PrayerGlyph(g) : "\uE706", 13,
                active || prayed ? _p.Accent : _p.Secondary);
            icon.Margin = new Thickness(0, 0, 0, 3);
            col.Children.Add(icon);
            col.Children.Add(l);
            col.Children.Add(v);
            var cell = new Border
            {
                Margin = new Thickness(2),
                Padding = new Thickness(0, 7, 0, 7),
                CornerRadius = new CornerRadius(10),
                Background = active ? _p.AccentSoft : Brushes.Transparent,
                BorderBrush = active ? _p.Accent : Brushes.Transparent,
                BorderThickness = new Thickness(active ? 1 : 0),
                Child = col,
            };
            // Clicking a prayer whose time has come marks it as prayed.
            if (prayer is { } mark && passed)
            {
                cell.Cursor = Cursors.Hand;
                cell.ToolTip = prayed ? "صلّيتها ✓ (اضغط تاني للإلغاء)" : "اضغط لو صلّيتها";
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
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(14, 10, 14, 10),
        Child = child,
    };

    /// The rich card for the moment itself, with a soft glow and a star watermark of its own.
    private Border HeroCard(UIElement child)
    {
        var star = new Path
        {
            Data = StarGeometry(120), Stroke = _p.HeroTrack, StrokeThickness = 1.2, Width = 120, Height = 120,
            Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, -30, -34, -30), IsHitTestVisible = false,
        };
        var inner = new Grid { Children = { star, child } };
        inner.SizeChanged += (_, e) => inner.Clip = new RectangleGeometry(new Rect(-16, -14, e.NewSize.Width + 32, e.NewSize.Height + 28), 14, 14);
        return new Border
        {
            Background = _p.Hero,
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(16, 14, 16, 14),
            Child = inner,
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = _p.Dark ? 0.35 : 0.22 },
        };
    }

    private static UIElement Spaced(FrameworkElement e)
    {
        e.Margin = new Thickness(0, 8, 0, 0);
        return e;
    }

    /// Leading element, caption / title / detail, and a trailing element on the far side.
    private Grid HeroRow(string caption, string title, string detail, UIElement? leading, UIElement trailing)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(leading == null ? 0 : 14, 0, 8, 0) };
        texts.Children.Add(Text(caption, 11, _p.HeroSecondary));
        texts.Children.Add(Text(title, 20, _p.HeroText, FontWeights.SemiBold));
        texts.Children.Add(Text(detail, 12.5, _p.HeroSecondary));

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

    private static StackPanel Actions(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var b in buttons)
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(b);
        }
        return row;
    }

    /// A rounded button on the hero card: solid for the main action, see-through for the other.
    private Button Pill(string text, bool primary, string? glyph = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var color = primary ? _p.HeroButtonText : _p.HeroText;
        if (glyph != null)
        {
            var g = Glyph(glyph, 12, color);
            g.Margin = new Thickness(0, 1, 7, 0);
            content.Children.Add(g);
        }
        content.Children.Add(Text(text, 13, color, FontWeights.SemiBold));
        return new Button
        {
            Content = content,
            Padding = new Thickness(16, 7, 16, 8),
            Cursor = Cursors.Hand,
            Template = PillTemplate(primary ? _p.HeroButton : _p.HeroGhost, primary ? null : _p.HeroTrack),
        };
    }

    /// Big light clock with a small period.
    private UIElement Clock(DateTime time, bool hero)
    {
        var (clock, period) = ArabicText.TimeParts(time);
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var big = Text(clock, 34, hero ? _p.HeroText : _p.Text, FontWeights.Light);
        var small = Text(period, 13, hero ? _p.HeroSecondary : _p.Secondary, FontWeights.SemiBold);
        small.VerticalAlignment = VerticalAlignment.Bottom;
        small.Margin = new Thickness(5, 0, 0, 7);
        panel.Children.Add(big);
        panel.Children.Add(small);
        return panel;
    }

    private TextBlock Countdown(int seconds, bool hero)
    {
        var t = Text($"{ArabicText.Digits(seconds / 60, 2)}:{ArabicText.Digits(seconds % 60, 2)}", 32,
            hero ? _p.HeroText : _p.Text, FontWeights.Light);
        t.FlowDirection = FlowDirection.LeftToRight;
        t.VerticalAlignment = VerticalAlignment.Center;
        return t;
    }

    /// A ring that fills as the moment gets closer, with a glyph inside.
    private UIElement Ring(double progress, string glyph, bool hero)
    {
        const double size = 48, stroke = 3.5, r = (size - stroke) / 2;
        Brush track = hero ? _p.HeroTrack : _p.AccentSoft, fill = hero ? _p.HeroRing : _p.Accent;
        progress = Math.Clamp(progress, 0.02, 1);
        var canvas = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        canvas.Children.Add(new Ellipse { Stroke = track, StrokeThickness = stroke });
        Shape arc;
        if (progress >= 0.999)
        {
            arc = new Ellipse { Stroke = fill, StrokeThickness = stroke };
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
                Stroke = fill,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
        }
        canvas.Children.Add(arc);
        canvas.Children.Add(Glyph(glyph, 16, hero ? _p.HeroText : _p.Accent));
        return canvas;
    }

    /// The faint eight-pointed star in the panel's corner.
    private Path Ornament() => new()
    {
        Data = new GeometryGroup { Children = { StarGeometry(200), StarGeometry(200, inset: 34) } },
        StrokeThickness = 1.1,
        Width = 200, Height = 200,
        Stretch = Stretch.None,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        // Negative margins on every side: it decorates the corner without making the panel taller.
        Margin = new Thickness(-130, -70, -70, -130),
        IsHitTestVisible = false,
    };

    /// Two squares, one turned 45°: the eight-pointed star (Rub el Hizb).
    private static Geometry StarGeometry(double size, double inset = 0)
    {
        double side = (size - 2 * inset) / Math.Sqrt(2), c = size / 2;
        var square = new RectangleGeometry(new Rect(c - side / 2, c - side / 2, side, side));
        var turned = square.Clone();
        turned.Transform = new RotateTransform(45, c, c);
        var star = new CombinedGeometry(GeometryCombineMode.Union, square, turned);
        star.Freeze();
        return star;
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

    /// A pill that brightens a little under the pointer and dips when pressed.
    private static ControlTemplate PillTemplate(Brush background, Brush? border)
    {
        var b = new FrameworkElementFactory(typeof(Border), "pill");
        b.SetValue(Border.BackgroundProperty, background);
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
        b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        if (border != null)
        {
            b.SetValue(Border.BorderBrushProperty, border);
            b.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        }
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        b.AppendChild(content);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = b };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(OpacityProperty, 0.86, "pill"));
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(OpacityProperty, 0.7, "pill"));
        template.Triggers.Add(hover);
        template.Triggers.Add(pressed);
        return template;
    }

    private static T? FindParent<T>(DependencyObject o) where T : DependencyObject
    {
        for (var cur = o; cur != null; cur = cur is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (cur is T t) return t;
        return null;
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
        var duration = TimeSpan.FromMilliseconds(show ? 420 : 200);
        if (SystemParameters.ClientAreaAnimation == false) duration = TimeSpan.FromMilliseconds(1);
        IEasingFunction ease = show ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } : new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(show ? 0 : Opacity, show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 260 : 200));
        if (done != null) fade.Completed += (_, _) => done();
        BeginAnimation(OpacityProperty, fade);
        _slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(show ? -18 : 0, show ? 0 : -10, duration) { EasingFunction = ease });
        var scale = new DoubleAnimation(show ? 0.96 : 1, show ? 1 : 0.98, duration) { EasingFunction = ease };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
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
