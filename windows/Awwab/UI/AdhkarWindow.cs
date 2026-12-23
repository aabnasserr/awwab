using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Awwab.Core;

namespace Awwab.UI;

/// The full adhkar at the right side of the screen, opened on request: tabs, a card per dhikr,
/// and today's progress. Space counts, Escape closes.
public sealed class AdhkarWindow : Window
{
    private const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
    private const double Shadow = 28;

    private readonly Settings _settings;
    private readonly DailyLog _log;
    private readonly TranslateTransform _slide = new();
    private readonly StackPanel _list = new() { Margin = new Thickness(12, 2, 12, 12) };
    private readonly ScrollViewer _scroll;
    private readonly ContentControl _header = new();
    private readonly Border _footer = new();
    private readonly Border _panel;
    private Palette _p;
    private AdhkarSet _set;
    private string? _current;
    private bool _closing;

    public AdhkarWindow(Settings settings, DailyLog log, AdhkarSet set)
    {
        _settings = settings;
        _log = log;
        _set = set;
        _p = new Palette(settings.Theme);

        Title = "الأذكار";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = new FontFamily("Segoe UI");
        Opacity = 0;

        var area = SystemParameters.WorkArea;
        Width = 410 + 2 * Shadow;
        Height = area.Height - 20 + 2 * Shadow;
        Left = area.Right - 10 + Shadow - Width;
        Top = area.Top + 10 - Shadow;

        // The scroll bar stays hidden, as on the Mac; the wheel and the keyboard scroll.
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        var layout = new DockPanel();
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_footer, Dock.Bottom);
        layout.Children.Add(_header);
        layout.Children.Add(_footer);
        layout.Children.Add(_scroll);
        _panel = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Child = layout,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.3 },
            RenderTransform = _slide,
        };
        Content = new Grid { Margin = new Thickness(Shadow), Children = { _panel } };

        PreviewKeyDown += OnKey;
        Loaded += (_, _) => { Activate(); Animate(show: true); ScrollToCurrent(); };
        Render();
    }

    public void Switch(AdhkarSet set)
    {
        _set = set;
        _scroll.ScrollToTop();
        Render();
        ScrollToCurrent();
    }

    public void CloseAnimated()
    {
        if (_closing) return;
        _closing = true;
        Animate(show: false, Close);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) CloseAnimated();
        else if (e.Key is Key.Space or Key.Enter)
        {
            if (_set.Items(_settings.HideDisputed).FirstOrDefault(d => _log.Remaining(d, _set) > 0) is { } d)
                Change(() => _log.Say(d, _set));
        }
        else return;
        e.Handled = true;
    }

    /// Applies a count, redraws, and brings the next unfinished dhikr into view when it moved on.
    private void Change(Action edit)
    {
        var before = _current;
        edit();
        Render();
        if (_current != before) ScrollToCurrent();
    }

    private void ScrollToCurrent() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (_list.Children.OfType<Border>().FirstOrDefault(b => (string?)b.Tag == _current) is not { } card || !card.IsVisible) return;
        double y = card.TranslatePoint(new Point(0, 0), _list).Y;
        // Centered when it fits, otherwise from its first line.
        _scroll.ScrollToVerticalOffset(Math.Max(0, y - Math.Max(8, (_scroll.ViewportHeight - card.ActualHeight) / 2)));
    });

    // MARK: - Content

    private void Render()
    {
        _p = new Palette(_settings.Theme);
        _panel.Background = _p.Panel;
        _panel.BorderBrush = _p.PanelBorder;
        var items = _set.Items(_settings.HideDisputed);
        _current = items.FirstOrDefault(d => _log.Remaining(d, _set) > 0)?.Id;
        _header.Content = Header(items.Count, items.Count(d => _log.Remaining(d, _set) == 0));
        _list.Children.Clear();
        foreach (var d in items) _list.Children.Add(Card(d));
        _footer.BorderBrush = _p.PanelBorder;
        _footer.BorderThickness = new Thickness(0, 1, 0, 0);
        _footer.Padding = new Thickness(14, 8, 14, 8);
        _footer.Child = Footer();
    }

    private UIElement Header(int total, int done)
    {
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Label(_set.Title(), 18, _p.Text, FontWeights.SemiBold));
        titles.Children.Add(Label(done == total
            ? "خلّصتها النهارده، تقبّل الله"
            : $"{ArabicText.Rlm}{ArabicText.Digits(done)} من {ArabicText.Digits(total)} · {ArabicText.DayLine(DateTime.Now, _settings.HijriOffset)}",
            12, _p.Secondary));
        var close = IconButton("\uE711", "قفل", CloseAnimated);
        DockPanel.SetDock(close, Dock.Right);  // the left side, in right-to-left
        var top = new DockPanel { Children = { close, titles } };

        var bar = new ProgressBar
        {
            Maximum = Math.Max(1, total), Value = done, Height = 4, Margin = new Thickness(0, 10, 0, 10),
            Foreground = _p.Accent, Background = _p.AccentSoft, BorderThickness = new Thickness(0),
        };

        var tabs = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var set in Adhkar.AllSets)
        {
            bool on = set == _set;
            var tab = Click(new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = on ? _p.Accent : Brushes.Transparent,
                Padding = new Thickness(0, 5, 0, 6),
                Child = Label(set.ShortTitle(), 12.5, on ? _p.OnAccent : _p.Text, on ? FontWeights.SemiBold : FontWeights.Normal, center: true),
            }, () => Switch(set));
            tabs.Children.Add(tab);
        }
        return new StackPanel
        {
            Margin = new Thickness(14, 14, 14, 10),
            Children = { top, bar, new Border { Background = _p.Card, BorderBrush = _p.CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = tabs } },
        };
    }

    private Border Card(Dhikr d)
    {
        int left = _log.Remaining(d, _set);
        bool done = left == 0, current = d.Id == _current;
        var body = new StackPanel();
        if (done)
        {
            var line = new DockPanel();
            var check = Glyph("\uE73E", 13, _p.Accent);
            check.Margin = new Thickness(0, 0, 0, 0);
            line.Children.Add(check);
            var name = Label(d.Title != "" ? d.Title : d.Text, 13, _p.Secondary);
            name.Margin = new Thickness(9, 0, 0, 0);
            line.Children.Add(name);
            body.Children.Add(line);
        }
        else
        {
            if (d.Title != "") body.Children.Add(Label(d.Title, 12, _p.Accent, FontWeights.SemiBold));
            var text = Label(d.Text, _settings.AdhkarTextSize, _p.Text);
            text.TextWrapping = TextWrapping.Wrap;
            text.LineHeight = _settings.AdhkarTextSize * 1.85;
            text.Margin = new Thickness(0, 2, 0, 6);
            body.Children.Add(text);
            foreach (var extra in new[] { d.Note, d.Virtue }.Where(s => s != ""))
            {
                var small = Label(extra, 12.5, _p.Secondary);
                small.TextWrapping = TextWrapping.Wrap;
                small.Margin = new Thickness(0, 0, 0, 6);
                body.Children.Add(small);
            }

            var count = new Border
            {
                CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 4, 13, 5), VerticalAlignment = VerticalAlignment.Bottom,
                Background = current ? _p.Accent : _p.AccentSoft,
                Child = Label($"{ArabicText.Rlm}×{ArabicText.Digits(left)}", 14, current ? _p.OnAccent : _p.Accent, FontWeights.SemiBold),
            };
            DockPanel.SetDock(count, Dock.Right);
            var source = Label(d.Source, 11.5, _p.Secondary);
            source.TextWrapping = TextWrapping.Wrap;
            source.ToolTip = "افتح الحديث على sunnah.com";
            var about = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            about.Children.Add(Click(source, () => Open(d.Link)));
            if (d.Disputed) about.Children.Add(Label("في إسناده خلاف", 11.5, new SolidColorBrush(_p.Dark ? Color.FromRgb(0xFF, 0xB3, 0x40) : Color.FromRgb(0xB3, 0x5C, 0x00))));
            body.Children.Add(new DockPanel { Children = { count, about } });
        }

        var card = new Border
        {
            Tag = d.Id,
            Background = _p.Card,
            BorderBrush = current ? _p.Accent : _p.CardBorder,
            BorderThickness = new Thickness(current ? 1.5 : 1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 9, 14, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = body,
        };
        Click(card, () => Change(() => { if (done) _log.Restart(d, _set); else _log.Say(d, _set); }));

        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft };
        AddItem(menu, done ? "عدّها من الأول" : "خلّصتها", () => Change(() => { if (done) _log.Restart(d, _set); else _log.Finish(d, _set); }));
        AddItem(menu, "نسخ", () => { try { Clipboard.SetText(d.Text); } catch (System.Runtime.InteropServices.COMException) { } });
        card.ContextMenu = menu;
        return card;
    }

    private UIElement Footer()
    {
        var bar = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(IconButton("\uE8E7", "تصغير الخط", () => Resize(-2)));
        buttons.Children.Add(IconButton("\uE8E8", "تكبير الخط", () => Resize(2)));
        buttons.Children.Add(IconButton("\uE72C", "ابدأ من الأول", () => Change(() => _log.Restart(_set))));
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);
        var source = Label("المصدر: حصن المسلم", 12, _p.Secondary);
        source.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(Click(source, () => Open("https://www.hisnmuslim.com")));
        return bar;
    }

    private void Resize(double by)
    {
        _settings.AdhkarTextSize = Math.Clamp(_settings.AdhkarTextSize + by, 15, 29);
        _settings.Save();
        Render();
    }

    // MARK: - Pieces

    private static TextBlock Label(string text, double size, Brush color, FontWeight? weight = null, bool center = false) => new()
    {
        Text = text, FontSize = size, Foreground = color, FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
    };

    private static TextBlock Glyph(string glyph, double size, Brush color) => new()
    {
        Text = glyph, FontFamily = new FontFamily(IconFont), FontSize = size, Foreground = color,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private Border IconButton(string glyph, string name, Action action)
    {
        var b = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, ToolTip = name,
            Child = Glyph(glyph, 13, _p.Text),
        };
        b.MouseEnter += (_, _) => b.Background = _p.AccentSoft;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        return Click(b, action);
    }

    private static T Click<T>(T element, Action action) where T : FrameworkElement
    {
        element.Cursor = Cursors.Hand;
        element.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        return element;
    }

    private static void AddItem(ContextMenu menu, string text, Action action)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { /* no browser */ }
    }

    private void Animate(bool show, Action? done = null)
    {
        var ease = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn };
        var duration = TimeSpan.FromMilliseconds(!SystemParameters.ClientAreaAnimation ? 1 : show ? 280 : 200);
        var fade = new DoubleAnimation(show ? 0 : Opacity, show ? 1 : 0, duration) { EasingFunction = ease };
        if (done != null) fade.Completed += (_, _) => done();
        BeginAnimation(OpacityProperty, fade);
        // Right-to-left mirrors X, so a negative offset starts from the screen's edge.
        _slide.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(show ? -20 : 0, show ? 0 : -20, duration) { EasingFunction = ease });
    }
}
