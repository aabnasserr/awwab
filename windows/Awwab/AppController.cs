using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Awwab.Core;
using Awwab.Services;
using Awwab.UI;
using Forms = System.Windows.Forms;

namespace Awwab;

/// Runs the app: fires adhan / iqama / adhkar on time, shows the panel, plays the sound, keeps the
/// tray icon, and shows the panel when the pointer is pushed to the top-center of the screen.
public sealed class AppController
{
    private Settings _settings = Settings.Load();
    private Schedule _schedule;
    private readonly AudioService _audio = new();
    private readonly AdhanLibrary _library;
    private readonly MediaControl _media = new();
    private readonly OverlayWindow _overlay;
    private readonly Forms.NotifyIcon _tray = new();
    private readonly DispatcherTimer _eventTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer _hideTimer = new();
    private readonly bool _justInstalled;
    private DateTime _handledThrough = DateTime.Now;
    private DateTime? _reachedEdge;
    private DateTime _lastInside;
    private SettingsWindow? _settingsWindow;
    private readonly DailyLog _log = new(System.IO.Path.Combine(Settings.Folder, "today.json"));
    private AdhkarWindow? _adhkarWindow;
    private HotKey? _hotKey;
    private string _trayKey = "";

    public AppController(bool justInstalled)
    {
        _justInstalled = justInstalled;
        _schedule = new Schedule(_settings);
        _library = new AdhanLibrary(_settings);
        _overlay = new OverlayWindow(() => _settings, () => _schedule, _log);
        _overlay.AdhkarRequested += OpenAdhkar;
        _overlay.DismissRequested += Dismiss;
        _overlay.AdhanClicked += StopSound;
        _overlay.PrayedRequested += (prayer, adhan) =>
        {
            _log.MarkPrayed(prayer, adhan);
            if (_overlay.State?.Kind == OverlayKind.Reminder) { _audio.Stop(); Dismiss(); }
            UpdateTray(force: true);
        };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Dismiss(); };
    }

    public void Start()
    {
        SetUpTray();
        // Keeps the "start with Windows" entry right even if something removed it.
        if (Installer.IsInstalledCopy && _settings.StartWithWindows) Installer.SetStartWithWindows(true);
        _hotKey = new HotKey(ToggleAdhkar);
        _eventTimer.Tick += (_, _) => CheckEvents();
        _eventTimer.Start();
        _hoverTimer.Tick += (_, _) => TrackPointer();
        _hoverTimer.Start();
        // After sleep, still fire anything that came due in the last two minutes.
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode != PowerModes.Resume) return;
            Application.Current.Dispatcher.Invoke(() =>
            {
                var floor = DateTime.Now.AddMinutes(-2);
                if (_handledThrough < floor) _handledThrough = floor;
                CheckEvents();
            });
        };
        _ = RefreshLocationAsync();
        _library.Prepare(now: true);
        if (_justInstalled)
        {
            _tray.ShowBalloonTip(6000, "اتثبّت «أوّاب» ✓",
                "هيفكّرك بالأذان والإقامة والأذكار. ودّي الماوس لأعلى نص الشاشة عشان تشوف المواعيد.", Forms.ToolTipIcon.Info);
            ShowPeek(seconds: 6);
        }
    }

    // MARK: - Schedule

    /// Launching the app again while it runs (Start menu, desktop) shows the panel.
    public void ShowFromOutside() => ShowPeek(seconds: 8);

    private void Reschedule()
    {
        _schedule = new Schedule(_settings);
        UpdateTray();
    }

    private void CheckEvents()
    {
        var now = DateTime.Now;
        _library.Prepare();
        while (_schedule.NextEvent(_handledThrough) is { } next && next.Date <= now)
        {
            _handledThrough = next.Date;
            Fire(next);
        }
        UpdateTray();
    }

    private void Fire(SalahEvent e)
    {
        var times = _schedule.Calculator.Times(DateTime.Now);
        switch (e.Kind)
        {
            case EventKind.BeforeAdhan:
                // The reminder already counts down to this adhan.
                if (_overlay.State?.Kind == OverlayKind.Reminder) break;
                Show(new OverlayState(OverlayKind.Upcoming, e.Prayer, times.Of(e.Prayer)), 30);
                break;
            case EventKind.Adhan:
            {
                var adhan = times.Of(e.Prayer);
                Show(new OverlayState(OverlayKind.Adhan, e.Prayer, adhan, _schedule.Iqama(e.Prayer, adhan)), null);
                _ = PlayAsync(e.Prayer, after: () => { if (_overlay.State?.Kind == OverlayKind.Adhan) HideAfter(20); });
                break;
            }
            case EventKind.Iqama:
            {
                // Five minutes before the iqama: the iqama sounds and the panel counts down to it.
                var adhan = times.Of(e.Prayer);
                var iqama = _schedule.Iqama(e.Prayer, adhan);
                Show(new OverlayState(OverlayKind.Iqama, e.Prayer, adhan, iqama), Math.Max(0, (iqama - DateTime.Now).TotalSeconds) + 30);
                _ = PlayAsync(null, after: null);
                break;
            }
            case EventKind.AfterPrayerAdhkar:
                // Each prayer gets its own count, unless the adhkar are open right now.
                if (_adhkarWindow == null) _log.Restart(AdhkarSet.AfterPrayer);
                Show(new OverlayState(OverlayKind.Adhkar, e.Prayer, times.Of(e.Prayer), Adhkar: AdhkarSet.AfterPrayer), 60);
                break;
            case EventKind.PrayerReminder:
            {
                var (adhan, deadline, ends) = _schedule.ReminderTarget(e);
                if (_log.Prayed(e.Prayer, adhan)) break;
                // Nothing louder than the adhan or the iqama gets interrupted.
                if (_overlay.State?.Kind is OverlayKind.Adhan or OverlayKind.Iqama) break;
                Show(new OverlayState(OverlayKind.Reminder, e.Prayer, adhan, Until: deadline, Ends: ends),
                    Math.Max(30, (deadline - DateTime.Now).TotalSeconds));
                _audio.PlayChime(_settings);
                break;
            }
            case EventKind.MorningAdhkar:
                Show(new OverlayState(OverlayKind.Adhkar, Adhkar: AdhkarSet.Morning), 60);
                break;
            case EventKind.EveningAdhkar:
                Show(new OverlayState(OverlayKind.Adhkar, Adhkar: AdhkarSet.Evening), 60);
                break;
        }
    }

    /// The adhan of the prayer, or the iqama when it is null.
    private async Task PlayAsync(Prayer? adhan, Action? after)
    {
        if (_settings.PauseOtherMedia) await _media.PauseAllAsync();
        void Done()
        {
            if (_settings.PauseOtherMedia) _ = _media.ResumeAsync();
            after?.Invoke();
        }
        if (adhan is { } prayer) _audio.PlayAdhan(_library.Adhan(prayer), _settings, Done);
        else _audio.PlayIqama(_settings, Done);
    }

    private void StopSound()
    {
        _audio.Stop();
        _ = _media.ResumeAsync();
        Dismiss();
    }

    // MARK: - Adhkar at the side

    private void OpenAdhkar(AdhkarSet set)
    {
        if (_adhkarWindow != null) { _adhkarWindow.Switch(set); _adhkarWindow.Activate(); return; }
        _adhkarWindow = new AdhkarWindow(_settings, _log, set);
        _adhkarWindow.Closed += (_, _) => _adhkarWindow = null;
        _adhkarWindow.Show();
    }

    private void ToggleAdhkar()
    {
        if (_adhkarWindow != null) _adhkarWindow.CloseAnimated();
        else OpenAdhkar(_schedule.CurrentAdhkar(DateTime.Now));
    }

    // MARK: - Panel

    private void Show(OverlayState state, double? seconds)
    {
        _hideTimer.Stop();
        _overlay.ShowState(state);
        if (seconds is double s) HideAfter(s);
    }

    private void HideAfter(double seconds)
    {
        _hideTimer.Stop();
        _hideTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.1, seconds));
        _hideTimer.Start();
    }

    private void Dismiss()
    {
        _hideTimer.Stop();
        _overlay.HideAnimated();
    }

    private void ShowPeek(double? seconds = null)
    {
        if (_overlay.State is { Kind: not OverlayKind.Peek }) return;
        _lastInside = DateTime.Now;
        Show(new OverlayState(OverlayKind.Peek), seconds);
    }

    /// Pushing the pointer to the top edge near the center opens the panel after a short pause;
    /// one second away from it closes it.
    private void TrackPointer()
    {
        if (!GetCursorPos(out var p)) return;
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y));
        var b = screen.Bounds;
        double scale = Forms.Screen.PrimaryScreen == screen ? DpiScale() : 1;
        bool atTopEdge = p.Y <= b.Top + 1 && Math.Abs(p.X - (b.Left + b.Width / 2)) <= 200 * scale && screen.Primary;

        switch (_overlay.State?.Kind)
        {
            case null:
                if (!atTopEdge) { _reachedEdge = null; return; }
                _reachedEdge ??= DateTime.Now;
                if ((DateTime.Now - _reachedEdge.Value).TotalSeconds >= 0.15)
                {
                    _reachedEdge = null;
                    ShowPeek();
                }
                break;
            case OverlayKind.Peek when !_hideTimer.IsEnabled:
                if (atTopEdge || _overlay.ContainsScreenPoint(p.X, p.Y)) _lastInside = DateTime.Now;
                else if ((DateTime.Now - _lastInside).TotalSeconds > 1) Dismiss();
                break;
        }
    }

    private double DpiScale()
    {
        var source = PresentationSource.FromVisual(_overlay);
        return source?.CompositionTarget?.TransformToDevice.M11 ?? 1;
    }

    // MARK: - Location

    private async Task RefreshLocationAsync()
    {
        if (!_settings.AutoLocation) return;
        if (await LocationService.TryGetAsync() is not { } loc) return;
        if (!_settings.AutoLocation) return;  // a city was picked while waiting
        var (city, km) = Places.Nearest(loc.Lat, loc.Lng);
        _settings.Latitude = loc.Lat;
        _settings.Longitude = loc.Lng;
        _settings.CityName = km < 60 ? city.Name : "مكانك";
        _settings.Save();
        Reschedule();
    }

    // MARK: - Tray

    private void SetUpTray()
    {
        var iconStream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
        _tray.Icon = iconStream != null ? new Icon(iconStream) : SystemIcons.Application;
        _tray.Visible = true;
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowPeek(seconds: 6); };
        UpdateTray();
    }

    private void UpdateTray(bool force = false)
    {
        var now = DateTime.Now;
        var t = _schedule.Calculator.Times(now);
        var next = _schedule.NextAdhan(now);
        string tip = next is { } n ? $"أوّاب — {n.Prayer.Arabic(n.Time)} {ArabicText.Time(n.Time)}" : "أوّاب";
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;

        // Rebuild the menu only when its contents change, so an open menu isn't yanked away.
        var due = PrayerNames.All.Where(p => t.Of(p) <= now).ToList();
        var key = $"{now.Date:d}|{tip}|{_settings.CityName}|{_settings.HijriOffset}|{t}|{string.Join(",", due.Select(p => _log.Prayed(p)))}";
        if (force) _trayKey = "";
        if (key == _trayKey && _tray.ContextMenuStrip != null) return;
        _trayKey = key;

        var menu = new Forms.ContextMenuStrip { RightToLeft = Forms.RightToLeft.Yes, ShowImageMargin = false };
        menu.Items.Add(new Forms.ToolStripLabel($"{ArabicText.DayLine(now, _settings.HijriOffset)} · {_settings.CityName}"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        foreach (var p in PrayerNames.All)
            menu.Items.Add(new Forms.ToolStripLabel($"{p.Arabic(now)}   {ArabicText.Time(t.Of(p))}"));
        menu.Items.Add(new Forms.ToolStripLabel($"الشروق   {ArabicText.Time(t.Sunrise)}"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        if (Occasions.Note(now, _settings.HijriOffset) is { } note) menu.Items.Insert(1, new Forms.ToolStripLabel(note));
        menu.Items.Add("اعرض المواعيد", null, (_, _) => ShowPeek(seconds: 8));
        var adhkar = new Forms.ToolStripMenuItem("الأذكار");
        foreach (var set in Adhkar.AllSets) adhkar.DropDownItems.Add(set.Title(), null, (_, _) => OpenAdhkar(set));
        menu.Items.Add(adhkar);
        if (due.Count > 0)
        {
            var prayed = new Forms.ToolStripMenuItem($"صلّيت ({ArabicText.Digits(due.Count(p => _log.Prayed(p)))} من {ArabicText.Digits(due.Count)})");
            foreach (var p in due)
            {
                var item = new Forms.ToolStripMenuItem(p.Arabic(now)) { Checked = _log.Prayed(p), CheckOnClick = false };
                item.Click += (_, _) => { _log.TogglePrayed(p); UpdateTray(force: true); };
                prayed.DropDownItems.Add(item);
            }
            menu.Items.Add(prayed);
        }

        var test = new Forms.ToolStripMenuItem("تجربة");
        var prayer = next?.Prayer ?? Prayer.Dhuhr;
        test.DropDownItems.Add("الأذان", null, (_, _) => Fire(new SalahEvent(EventKind.Adhan, prayer, DateTime.Now)));
        test.DropDownItems.Add("الإقامة", null, (_, _) => Fire(new SalahEvent(EventKind.Iqama, prayer, DateTime.Now)));
        test.DropDownItems.Add("تذكير «لسه ما صلّيتش»", null, (_, _) =>
        {
            var today = _schedule.Calculator.Times(DateTime.Now);
            var last = PrayerNames.All.LastOrDefault(p => today.Of(p) <= DateTime.Now, Prayer.Isha);
            var at = DateTime.Now;
            var e = new SalahEvent(EventKind.PrayerReminder, last, at);
            var (adhan, _, ends) = _schedule.ReminderTarget(e);
            Show(new OverlayState(OverlayKind.Reminder, last, adhan, Until: at.AddMinutes(Math.Max(1, _settings.ReminderMinutes)), Ends: ends), 40);
            _audio.PlayChime(_settings);
        });
        test.DropDownItems.Add("أذكار بعد الصلاة", null, (_, _) => Fire(new SalahEvent(EventKind.AfterPrayerAdhkar, prayer, DateTime.Now)));
        test.DropDownItems.Add("أذكار الصباح", null, (_, _) => Fire(new SalahEvent(EventKind.MorningAdhkar, Prayer.Fajr, DateTime.Now)));
        test.DropDownItems.Add("أذكار المساء", null, (_, _) => Fire(new SalahEvent(EventKind.EveningAdhkar, Prayer.Maghrib, DateTime.Now)));
        menu.Items.Add(test);
        menu.Items.Add("إيقاف الصوت", null, (_, _) => StopSound());
        menu.Items.Add("الإعدادات…", null, (_, _) => OpenSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("خروج", null, (_, _) => Quit());

        var old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    private void OpenSettings()
    {
        if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
        _settingsWindow = new SettingsWindow(_settings, () => _schedule, _library, _audio, () =>
        {
            Reschedule();
            _library.Prepare(now: true);
        }, RefreshLocationAsync);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// `--demo <state>`: one window with nothing running behind it.
    public void Demo(string state)
    {
        var (prayer, adhan) = _schedule.NextAdhan(DateTime.Now) ?? (Prayer.Asr, DateTime.Now);
        var iqama = _schedule.Iqama(prayer, adhan);
        if (state.StartsWith("panel-") && Enum.TryParse<AdhkarSet>(state[6..], ignoreCase: true, out var set)) OpenAdhkar(set);
        else if (state.StartsWith("settings-")) { OpenSettings(); _settingsWindow!.SelectTab(int.Parse(state[9..])); }
        else
            _overlay.ShowState(state switch
            {
                "adhan" => new OverlayState(OverlayKind.Adhan, prayer, adhan, iqama),
                "iqama" => new OverlayState(OverlayKind.Iqama, prayer, DateTime.Now.AddMinutes(-7), DateTime.Now.AddSeconds(178)),
                "adhkar" => new OverlayState(OverlayKind.Adhkar, Adhkar: AdhkarSet.Evening),
                "reminder" => new OverlayState(OverlayKind.Reminder, Prayer.Dhuhr, DateTime.Today.AddHours(12),
                                               Until: DateTime.Now.AddMinutes(8), Ends: "أذان العصر"),
                _ => new OverlayState(OverlayKind.Peek),
            });
    }

    private void Quit()
    {
        _audio.Stop();
        _hotKey?.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        Application.Current.Shutdown();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
}
