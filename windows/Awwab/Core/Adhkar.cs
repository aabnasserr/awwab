using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Awwab.Core;

public enum AdhkarSet { Morning, Evening, AfterPrayer, Sleep }

/// One dhikr from adhkar.json, the file shared with the Mac app (built and checked by data/build_adhkar.py).
public sealed record Dhikr(
    string Id,
    int Hisn,
    [property: JsonConverter(typeof(SetListConverter))] AdhkarSet[] Sets,
    string Title,
    string Text,
    int Count,
    bool Quran,
    string Virtue,
    string Note,
    string Source,
    bool Disputed)
{
    /// The same number in Hisn al-Muslim on sunnah.com, to read the hadith itself.
    public string Link => $"https://sunnah.com/hisn:{Hisn}";
}

public sealed class SetListConverter : JsonConverter<AdhkarSet[]>
{
    public override AdhkarSet[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<string[]>(ref reader, options)!.Select(s => Enum.Parse<AdhkarSet>(s, ignoreCase: true)).ToArray();

    public override void Write(Utf8JsonWriter writer, AdhkarSet[] value, JsonSerializerOptions options) => throw new NotSupportedException();
}

public static class Adhkar
{
    private sealed record File(Dhikr[] Items);

    public static readonly AdhkarSet[] AllSets = { AdhkarSet.Morning, AdhkarSet.Evening, AdhkarSet.AfterPrayer, AdhkarSet.Sleep };

    private static readonly Dhikr[] Library = AppData.Load<File>("adhkar.json").Items;

    public static List<Dhikr> Items(this AdhkarSet set, bool hideDisputed = false) =>
        Library.Where(d => d.Sets.Contains(set) && !(hideDisputed && d.Disputed)).ToList();

    public static string Title(this AdhkarSet set) => set switch
    {
        AdhkarSet.Morning => "أذكار الصباح",
        AdhkarSet.Evening => "أذكار المساء",
        AdhkarSet.AfterPrayer => "أذكار بعد الصلاة",
        _ => "أذكار النوم",
    };

    public static string ShortTitle(this AdhkarSet set) => set switch
    {
        AdhkarSet.Morning => "الصباح",
        AdhkarSet.Evening => "المساء",
        AdhkarSet.AfterPrayer => "بعد الصلاة",
        _ => "النوم",
    };

    /// One short dhikr for the reminder (it reminds; it does not list the whole set).
    public static Dhikr Reminder(this AdhkarSet set)
    {
        var pool = set.Items().Where(d => d.Text.Length <= 80 && !d.Quran && !d.Disputed).ToList();
        return pool[Random.Shared.Next(pool.Count)];
    }
}
