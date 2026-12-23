using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Awwab.Core;

/// What was counted and prayed today, in %AppData%\Awwab\today.json. It starts empty every day.
public sealed class DailyLog
{
    private sealed class Day
    {
        public string Date { get; set; } = "";
        /// "Morning/75" → how many times it was said.
        public Dictionary<string, int> Said { get; set; } = new();
        public HashSet<string> Prayed { get; set; } = new();
    }

    private readonly string? _path;
    private Day _day = new();

    /// A null path keeps the log in memory only (tests).
    public DailyLog(string? path)
    {
        _path = path;
        try
        {
            if (path != null && File.Exists(path))
                _day = JsonSerializer.Deserialize<Day>(File.ReadAllText(path)) ?? new Day();
        }
        catch (Exception) { /* a broken file starts the day again */ }
    }

    private static string Stamp => DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private Day Today
    {
        get
        {
            if (_day.Date != Stamp) _day = new Day { Date = Stamp };
            return _day;
        }
    }

    private void Save()
    {
        try { if (_path != null) File.WriteAllText(_path, JsonSerializer.Serialize(_day)); }
        catch (Exception) { /* the count stays in memory */ }
    }

    private static string Key(Dhikr d, AdhkarSet set) => $"{set}/{d.Id}";

    public int Remaining(Dhikr d, AdhkarSet set) => Math.Max(0, d.Count - Today.Said.GetValueOrDefault(Key(d, set)));

    public void Say(Dhikr d, AdhkarSet set)
    {
        if (Remaining(d, set) == 0) return;
        Today.Said[Key(d, set)] = Today.Said.GetValueOrDefault(Key(d, set)) + 1;
        Save();
    }

    public void Finish(Dhikr d, AdhkarSet set) { Today.Said[Key(d, set)] = d.Count; Save(); }

    public void Restart(Dhikr d, AdhkarSet set) { Today.Said.Remove(Key(d, set)); Save(); }

    public void Restart(AdhkarSet set)
    {
        foreach (var key in Today.Said.Keys.Where(k => k.StartsWith($"{set}/")).ToList()) Today.Said.Remove(key);
        Save();
    }

    public bool Prayed(Prayer p) => Today.Prayed.Contains(p.ToString());
    public int PrayedCount => Today.Prayed.Count;

    public void TogglePrayed(Prayer p)
    {
        if (!Today.Prayed.Remove(p.ToString())) Today.Prayed.Add(p.ToString());
        Save();
    }
}
