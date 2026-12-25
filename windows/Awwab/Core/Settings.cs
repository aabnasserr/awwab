using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Awwab.Core;

/// User settings, saved as JSON in %AppData%\Awwab\settings.json.
public sealed class Settings
{
    public double Latitude { get; set; } = 30.0444;
    public double Longitude { get; set; } = 31.2357;
    public string CityName { get; set; } = "القاهرة";
    /// Pick the location from Windows' location service when it allows it.
    public bool AutoLocation { get; set; } = true;
    /// An id from places.json, or "auto" for the one used where the user is.
    public string Method { get; set; } = "auto";
    public CalculationMethod MethodOrAuto(string id) => Places.Method(id, Latitude, Longitude);
    [JsonIgnore] public CalculationMethod ResolvedMethod => MethodOrAuto(Method);

    /// Minutes added to each prayer; they only count while AdjustTimes is on.
    public bool AdjustTimes { get; set; }
    public Dictionary<string, int> Adjustments { get; set; } = new();
    public int HijriOffset { get; set; }

    /// An id from muezzins.json, or "custom" for the user's own file.
    public string Muezzin { get; set; } = "khoja";
    public bool FullAdhan { get; set; }
    /// Phrases from the first takbir through the second "أشهد أن محمدًا رسول الله" (6 of 12).
    public int ShahadaPhrases { get; set; } = 6;
    public double Volume { get; set; } = 0.9;
    /// The output the adhan plays on: a Windows audio endpoint id, or "" for whatever Windows uses
    /// right now (the one the user actually hears).
    public string OutputDevice { get; set; } = "";
    public bool PauseOtherMedia { get; set; } = true;
    /// "system", "light" or "dark".
    public string Theme { get; set; } = "system";
    public bool StartWithWindows { get; set; } = true;

    /// A silent heads-up this long before each adhan; 0 turns it off.
    public int MinutesBeforeAdhan { get; set; }
    /// A reminder this long before a prayer's time runs out (the next adhan, or sunrise for Fajr)
    /// while it is not marked as prayed; 0 turns it off.
    public int ReminderMinutes { get; set; } = 8;
    /// Leaves out the adhkar whose chain scholars disagree about.
    public bool HideDisputed { get; set; }
    public double AdhkarTextSize { get; set; } = 19;

    public static Dictionary<string, int> DefaultIqama => new()
    {
        ["Fajr"] = 15, ["Dhuhr"] = 10, ["Asr"] = 10, ["Maghrib"] = 7, ["Isha"] = 10,
    };
    public Dictionary<string, int> IqamaMinutes { get; set; } = DefaultIqama;

    public int IqamaDelay(Prayer p) => IqamaMinutes.TryGetValue(p.ToString(), out var m) ? m : 10;

    public static string Folder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Awwab");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception) { /* a broken file falls back to defaults */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { /* settings stay in memory */ }
    }
}
