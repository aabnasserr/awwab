#pragma warning disable WPF0001 // ThemeMode: the Windows 11 look for standard controls
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Awwab.Core;
using Awwab.Services;
using Microsoft.Win32;

namespace Awwab.UI;

/// Settings in four tabs: times and place, muezzin and sound, adhkar, general.
public sealed class SettingsWindow : Window
{
    private readonly Settings _s;
    private readonly Func<Schedule> _schedule;
    private readonly AdhanLibrary _library;
    private readonly AudioService _audio;
    private readonly Action _changed;
    private readonly Func<Task> _locate;
    private readonly TabControl _tabs = new() { Margin = new Thickness(12) };
    private readonly StackPanel _times = new(), _muezzins = new();
    private string? _listening;

    public SettingsWindow(Settings settings, Func<Schedule> schedule, AdhanLibrary library, AudioService audio,
                          Action changed, Func<Task> locate)
    {
        _s = settings;
        _schedule = schedule;
        _library = library;
        _audio = audio;
        _changed = changed;
        _locate = locate;
        Title = "إعدادات أوّاب";
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico"));
        Width = 540;
        Height = Math.Min(720, SystemParameters.WorkArea.Height - 40);
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        ApplyTheme();

        AddTab("المواعيد", _times);
        AddTab("الأذان", AdhanTab());
        AddTab("الأذكار", AdhkarTab());
        AddTab("عام", GeneralTab());
        Content = _tabs;
        FillTimes();
        FillMuezzins();
        _library.Changed += FillMuezzins;
        Closed += (_, _) =>
        {
            _library.Changed -= FillMuezzins;
            StopListening();
            Apply();
        };
    }

    public void SelectTab(int index) => _tabs.SelectedIndex = index;

    private void ApplyTheme() => ThemeMode = _s.Theme switch { "dark" => ThemeMode.Dark, "light" => ThemeMode.Light, _ => ThemeMode.System };

    private void AddTab(string title, StackPanel content)
    {
        content.Margin = new Thickness(16, 4, 16, 20);
        _tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content },
        });
    }

    private void Apply()
    {
        _s.Save();
        _changed();
    }

    // MARK: - Times

    /// Rebuilt after every change, so each row shows the resulting time.
    private void FillTimes()
    {
        _times.Children.Clear();
        void Changed()
        {
            // Keep the keyboard on the same control after the rows are rebuilt.
            string focused = Keyboard.FocusedElement is DependencyObject o ? AutomationProperties.GetName(o) : "";
            Apply();
            FillTimes();
            if (focused == "") return;
            UpdateLayout();
            Descendants(_times).OfType<Control>().FirstOrDefault(c => AutomationProperties.GetName(c) == focused)?.Focus();
        }

        _times.Children.Add(Header("المكان"));
        _times.Children.Add(Choice("المكان", new[] { "تلقائي", "أختاره بنفسي" }, _s.AutoLocation ? 0 : 1, i =>
        {
            _s.AutoLocation = i == 0;
            Changed();
            if (i == 0) Locate();
        }));
        if (_s.AutoLocation)
        {
            _times.Children.Add(Labeled("مكانك دلوقتي", Row(Text(_s.CityName), SmallButton("تحديث", Locate))));
            _times.Children.Add(Note("لو المكان مش مظبوط، شغّل Location من إعدادات الويندوز (Privacy & security) أو اختار مدينتك بنفسك."));
        }
        else
        {
            var names = Places.Cities.Select(c => c.Name).ToArray();
            _times.Children.Add(Choice("المدينة", names, Array.IndexOf(names, _s.CityName), i =>
            {
                var c = Places.Cities[i];
                (_s.CityName, _s.Latitude, _s.Longitude) = (c.Name, c.Lat, c.Lng);
                Changed();
            }));
        }
        var ids = Places.Methods.Select(m => m.Id).Prepend("auto").ToArray();
        var methods = Places.Methods.Select(m => m.Name).Prepend($"تلقائي ({_s.MethodOrAuto("auto").Name})").ToArray();
        _times.Children.Add(Choice("طريقة الحساب", methods, Math.Max(0, Array.IndexOf(ids, _s.Method)), i => { _s.Method = ids[i]; Changed(); }));

        var today = _schedule().Calculator.Times(DateTime.Now);
        _times.Children.Add(Header("أوقات الصلاة"));
        _times.Children.Add(Choice("الأوقات", new[] { "تلقائي", "أعدّلها بنفسي" }, _s.AdjustTimes ? 1 : 0, i => { _s.AdjustTimes = i == 1; Changed(); }));
        foreach (var p in PrayerNames.All)
        {
            int minutes = _s.Adjustments.TryGetValue(p.ToString(), out var m) ? m : 0;
            string signed = minutes == 0 ? "٠" : $"\u2066{(minutes > 0 ? "+" : "−")}{ArabicText.Digits(Math.Abs(minutes))}\u2069";
            _times.Children.Add(Labeled(p.Arabic(), _s.AdjustTimes
                ? Row(Clock(today.Of(p)), Stepper(p.Arabic(), signed, minutes, -30, 30, v => { _s.Adjustments[p.ToString()] = v; Changed(); }))
                : Clock(today.Of(p))));
        }
        if (_s.AdjustTimes)
            _times.Children.Add(Note("قدّم أو أخّر كل صلاة بالدقايق عشان تطابق مسجدك. الفرق بيفضل ثابت والوقت بيتغير لوحده كل يوم."));

        _times.Children.Add(Header("الإقامة بعد الأذان"));
        foreach (var p in PrayerNames.All)
        {
            int minutes = _s.IqamaDelay(p);
            _times.Children.Add(Labeled(p.Arabic(), Row(Clock(_schedule().Iqama(p, today.Of(p))),
                Stepper("إقامة " + p.Arabic(), ArabicText.Digits(minutes), minutes, 3, 45, v => { _s.IqamaMinutes[p.ToString()] = v; Changed(); }))));
        }
        _times.Children.Add(Row(SmallButton("رجّع الافتراضي", () => { _s.IqamaMinutes = Settings.DefaultIqama; Changed(); })));
        _times.Children.Add(Note("صوت الإقامة والعدّاد بيظهروا قبلها بـ ٥ دقايق."));

        _times.Children.Add(Header("التاريخ الهجري"));
        _times.Children.Add(Labeled(ArabicText.HijriDate(DateTime.Now, _s.HijriOffset),
            Stepper("التاريخ الهجري", _s.HijriOffset == 0 ? "٠" : $"\u2066{(_s.HijriOffset > 0 ? "+" : "−")}{ArabicText.Digits(Math.Abs(_s.HijriOffset))}\u2069",
                _s.HijriOffset, -2, 2, v => { _s.HijriOffset = v; Changed(); })));
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(c => Descendants(c).Prepend(c));

    private async void Locate()
    {
        await _locate();
        if (IsLoaded) FillTimes();
    }

    // MARK: - Adhan

    private StackPanel AdhanTab()
    {
        var root = new StackPanel();
        root.Children.Add(Header("المؤذن"));
        root.Children.Add(_muezzins);
        root.Children.Add(Note("التسجيلات بتنزل من archive.org أول مرة تختارها، وبعد كده بتشتغل من غير نت."));

        root.Children.Add(Header("التشغيل"));
        root.Children.Add(Check("الأذان كامل (من غير ما يقف بعد الشهادتين)", _s.FullAdhan, v => _s.FullAdhan = v));
        var devices = AudioService.OutputDevices();
        string current = AudioService.DefaultDeviceName();
        var names = devices.Select(d => d.Name).Prepend(current == "" ? "اللي الويندوز شغال عليه" : $"اللي الويندوز شغال عليه ({current})").ToArray();
        int chosen = Math.Max(0, devices.FindIndex(d => d.Id == _s.OutputDevice) + 1);
        root.Children.Add(Choice("الصوت يطلع من", names, chosen, i => { _s.OutputDevice = i == 0 ? "" : devices[i - 1].Id; Apply(); }));
        root.Children.Add(Row(SmallButton("جرّب الصوت", () => _audio.PlayChime(_s))));
        root.Children.Add(Check("وقّف أي حاجة شغالة وقت الأذان والإقامة", _s.PauseOtherMedia, v => _s.PauseOtherMedia = v));
        var volume = new Slider { Minimum = 0.1, Maximum = 1, Value = _s.Volume, VerticalAlignment = VerticalAlignment.Center };
        volume.ValueChanged += (_, _) => _s.Volume = volume.Value;
        root.Children.Add(Labeled("مستوى الصوت", volume));
        var before = new[] { 0, 5, 10, 15, 20 };
        root.Children.Add(Choice("تنبيه صامت قبل الأذان", before.Select(m => m == 0 ? "من غير" : ArabicText.Duration(m)).ToArray(),
            Math.Max(0, Array.IndexOf(before, _s.MinutesBeforeAdhan)), i => { _s.MinutesBeforeAdhan = before[i]; Apply(); }));

        root.Children.Add(Header("لو لسه ما صلّيتش"));
        var remind = new[] { 0, 5, 8, 10, 15, 20 };
        root.Children.Add(Choice("فكّرني قبل ما الوقت يخلص بـ", remind.Select(m => m == 0 ? "من غير تذكير" : ArabicText.Duration(m)).ToArray(),
            Math.Max(0, Array.IndexOf(remind, _s.ReminderMinutes)), i => { _s.ReminderMinutes = remind[i]; Apply(); }));
        root.Children.Add(Note("قبل الأذان اللي بعده (والفجر قبل الشروق)، لو الصلاة لسه مش متعلّم عليها إنك صلّيتها. علّم عليها من التذكير نفسه، أو من مواعيد اليوم فوق، أو من أيقونة أوّاب جنب الساعة."));
        return root;
    }

    private void FillMuezzins()
    {
        _muezzins.Children.Clear();
        foreach (var r in Muezzins.All)
        {
            var action = _library.IsDownloading(r.Id) ? SmallButton("بينزل…", () => { })
                : _listening == r.Id ? SmallButton("إيقاف", StopListening)
                : SmallButton("اسمعه", () => Listen(r));
            action.IsEnabled = !_library.IsDownloading(r.Id);
            string detail = _library.HasFailed(r.Id) ? "ما نزلش، اتأكد من النت وجرّب تاني" : r.Place;
            _muezzins.Children.Add(MuezzinRow(r.Name, detail, _s.Muezzin == r.Id, action, () => { _s.Muezzin = r.Id; Apply(); FillMuezzins(); }));
        }
        _muezzins.Children.Add(MuezzinRow("ملف من عندي", "MP3", _s.Muezzin == AdhanLibrary.Custom, SmallButton("اختيار…", ChooseFile), () =>
        {
            if (AdhanLibrary.Has(AdhanLibrary.Custom)) { _s.Muezzin = AdhanLibrary.Custom; Apply(); FillMuezzins(); }
            else ChooseFile();
        }));
    }

    private static FrameworkElement MuezzinRow(string name, string detail, bool selected, Button action, Action choose)
    {
        var texts = new StackPanel { Children = { Text(name), new TextBlock { Text = detail, FontSize = 12, Opacity = 0.65 } } };
        var radio = new RadioButton { Content = texts, IsChecked = selected, VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, Focusable = true };
        AutomationProperties.SetName(radio, name);
        radio.Click += (_, _) => choose();
        DockPanel.SetDock(action, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { action, radio } };
    }

    private void ChooseFile()
    {
        var dialog = new OpenFileDialog { Filter = "MP3|*.mp3" };
        if (dialog.ShowDialog(this) == true)
        {
            try { _library.UseOwnFile(dialog.FileName); Apply(); }
            catch (IOException e) { MessageBox.Show(this, e.Message, Title); }
        }
        FillMuezzins();
    }

    private async void Listen(Recording r)
    {
        StopListening();
        _listening = r.Id;
        bool ready = await _library.DownloadAsync(r);
        if (_listening != r.Id) return;
        if (ready) _audio.Preview(r, _s, () => { _listening = null; FillMuezzins(); });
        else _listening = null;
        FillMuezzins();
    }

    private void StopListening()
    {
        if (_listening == null) return;
        _listening = null;
        _audio.Stop();
        FillMuezzins();
    }

    // MARK: - Adhkar and general

    private StackPanel AdhkarTab()
    {
        var root = new StackPanel();
        root.Children.Add(Header("لوحة الأذكار"));
        root.Children.Add(Labeled("تفتحها من أي مكان", Text("Ctrl + Alt + A")));
        root.Children.Add(Check("إخفاء الأذكار اللي في إسنادها خلاف", _s.HideDisputed, v => _s.HideDisputed = v));
        root.Children.Add(Note("الأذكار من حصن المسلم. كل ذكر تحته تخريجه، ولو ضغطت عليه بيفتح على sunnah.com."));
        return root;
    }

    private StackPanel GeneralTab()
    {
        var root = new StackPanel();
        root.Children.Add(Header("الشكل والتشغيل"));
        var themes = new[] { "system", "light", "dark" };
        root.Children.Add(Choice("المظهر", new[] { "حسب الويندوز", "فاتح", "غامق" }, Math.Max(0, Array.IndexOf(themes, _s.Theme)),
            i => { _s.Theme = themes[i]; ApplyTheme(); Apply(); }));
        root.Children.Add(Check("يشتغل مع الويندوز", _s.StartWithWindows, v => { _s.StartWithWindows = v; Installer.SetStartWithWindows(v); }));

        root.Children.Add(Header("عن أوّاب"));
        root.Children.Add(Labeled("الإصدار", Text(Installer.Version)));
        root.Children.Add(Row(
            SmallButton("الصفحة على GitHub", () => System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("https://github.com/aabnasserr/awwab") { UseShellExecute = true })),
            SmallButton("شيل «أوّاب» من الجهاز…", () =>
            {
                System.Diagnostics.Process.Start(Environment.ProcessPath ?? Installer.InstalledExe, "--uninstall");
                Application.Current.Shutdown();
            })));
        return root;
    }

    // MARK: - Pieces

    private static TextBlock Header(string text) => new()
    {
        Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 8),
    };

    private static TextBlock Note(string text) => new()
    {
        Text = text, FontSize = 12, Opacity = 0.65, Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap,
    };

    private static TextBlock Text(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Clock(DateTime time) => new()
    {
        Text = ArabicText.Time(time), Width = 84, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button SmallButton(string text, Action action)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        b.Click += (_, _) => action();
        return b;
    }

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 4, 0, 4) };
        box.Click += (_, _) => { set(box.IsChecked == true); Apply(); };
        return box;
    }

    private static FrameworkElement Choice(string label, string[] options, int selected, Action<int> set)
    {
        var box = new ComboBox { ItemsSource = options, SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(box, label);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && box.SelectedIndex != selected) set(box.SelectedIndex); };
        return Labeled(label, box);
    }

    private static FrameworkElement Stepper(string name, string shown, int value, int min, int max, Action<int> set)
    {
        Button Step(string glyph, string what, int next)
        {
            var b = new Button { Content = glyph, Width = 32, Padding = new Thickness(0, 3, 0, 4), IsEnabled = next >= min && next <= max };
            AutomationProperties.SetName(b, $"{what} {name}");
            b.Click += (_, _) => set(next);
            return b;
        }
        return Row(Step("−", "قلّل", value - 1),
            new TextBlock { Text = $"{shown} د", Width = 52, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Step("+", "زوّد", value + 1));
    }

    private static FrameworkElement Labeled(string label, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 4), MinHeight = 30 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(control, 1);
        grid.Children.Add(Text(label));
        grid.Children.Add(control);
        return grid;
    }

    private static StackPanel Row(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in children) row.Children.Add(c);
        return row;
    }
}
