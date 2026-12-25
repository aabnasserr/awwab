using System;
using System.Collections.Generic;
using System.Linq;

namespace Awwab.Core;

public enum EventKind { BeforeAdhan, Adhan, Iqama, AfterPrayerAdhkar, MorningAdhkar, EveningAdhkar, PrayerReminder }

public sealed record SalahEvent(EventKind Kind, Prayer Prayer, DateTime Date);

/// When things happen around each prayer: adhan, the iqama alert five minutes before the iqama,
/// adhkar half an hour after the adhan, and morning/evening adhkar.
public sealed class Schedule
{
    public const int IqamaHeadsUp = 5;
    public const int MinutesAfterAdhanBeforeIqamaAlert = 3;
    public const int AdhkarDelay = 30;
    public const int MorningAfterFajr = 45;
    public const int EveningAfterMaghrib = 45;

    public PrayerCalculator Calculator { get; }
    private readonly Settings _settings;

    public Schedule(Settings settings)
    {
        _settings = settings;
        Calculator = new PrayerCalculator(settings.Latitude, settings.Longitude, settings.ResolvedMethod,
            p => settings.AdjustTimes ? settings.Adjustments.GetValueOrDefault(p.ToString()) : 0);
    }

    public DateTime Iqama(Prayer p, DateTime adhan) => adhan.AddMinutes(_settings.IqamaDelay(p));

    public IEnumerable<SalahEvent> Events(DateTime day)
    {
        var t = Calculator.Times(day);
        var list = new List<SalahEvent>();
        foreach (var p in PrayerNames.All)
        {
            var adhan = t.Of(p);
            var iqama = Iqama(p, adhan);
            var alert = Max(iqama.AddMinutes(-IqamaHeadsUp), adhan.AddMinutes(MinutesAfterAdhanBeforeIqamaAlert));
            if (_settings.MinutesBeforeAdhan > 0)
                list.Add(new SalahEvent(EventKind.BeforeAdhan, p, adhan.AddMinutes(-_settings.MinutesBeforeAdhan)));
            list.Add(new SalahEvent(EventKind.Adhan, p, adhan));
            list.Add(new SalahEvent(EventKind.Iqama, p, alert < iqama ? alert : iqama));
            list.Add(new SalahEvent(EventKind.AfterPrayerAdhkar, p, adhan.AddMinutes(AdhkarDelay)));
        }
        if (_settings.ReminderMinutes > 0)
        {
            // Before each prayer's time runs out: Fajr at sunrise, Isha at the next Fajr (so this
            // day's Fajr carries the reminder for last night's Isha), the others at the next adhan.
            int m = _settings.ReminderMinutes;
            list.Add(new SalahEvent(EventKind.PrayerReminder, Prayer.Isha, t.Fajr.AddMinutes(-m)));
            list.Add(new SalahEvent(EventKind.PrayerReminder, Prayer.Fajr, t.Sunrise.AddMinutes(-m)));
            list.Add(new SalahEvent(EventKind.PrayerReminder, Prayer.Dhuhr, t.Asr.AddMinutes(-m)));
            list.Add(new SalahEvent(EventKind.PrayerReminder, Prayer.Asr, t.Maghrib.AddMinutes(-m)));
            list.Add(new SalahEvent(EventKind.PrayerReminder, Prayer.Maghrib, t.Isha.AddMinutes(-m)));
        }
        list.Add(new SalahEvent(EventKind.MorningAdhkar, Prayer.Fajr, t.Fajr.AddMinutes(MorningAfterFajr)));
        list.Add(new SalahEvent(EventKind.EveningAdhkar, Prayer.Maghrib, t.Maghrib.AddMinutes(EveningAfterMaghrib)));
        return list.OrderBy(e => e.Date);
    }

    /// The first event strictly after `after`, looking into tomorrow if needed.
    public SalahEvent? NextEvent(DateTime after) =>
        Events(after).Concat(Events(after.AddDays(1))).FirstOrDefault(e => e.Date > after);

    public (Prayer Prayer, DateTime Time)? NextAdhan(DateTime now)
    {
        foreach (var day in new[] { now, now.AddDays(1) })
        {
            var t = Calculator.Times(day);
            foreach (var p in PrayerNames.All)
                if (t.Of(p) > now) return (p, t.Of(p));
        }
        return null;
    }

    /// Morning adhkar from Fajr, evening adhkar from Asr.
    public AdhkarSet CurrentAdhkar(DateTime now)
    {
        var t = Calculator.Times(now);
        return now >= t.Fajr && now < t.Asr ? AdhkarSet.Morning : AdhkarSet.Evening;
    }

    /// The prayer whose adhan has gone and whose iqama has not, if any.
    public (Prayer Prayer, DateTime Adhan, DateTime Iqama)? IqamaWindow(DateTime now)
    {
        var t = Calculator.Times(now);
        foreach (var p in PrayerNames.All)
        {
            var adhan = t.Of(p);
            var iqama = Iqama(p, adhan);
            if (adhan <= now && now < iqama) return (p, adhan, iqama);
        }
        return null;
    }

    /// What a reminder is about: the adhan of the prayer it nags about, and when that prayer's time
    /// ends and what ends it ("الشروق" or the next prayer's name).
    public (DateTime Adhan, DateTime Deadline, string Ends) ReminderTarget(SalahEvent e)
    {
        var today = Calculator.Times(e.Date);
        var adhan = today.Of(e.Prayer) <= e.Date ? today.Of(e.Prayer) : Calculator.Times(e.Date.AddDays(-1)).Of(e.Prayer);
        var deadline = e.Date.AddMinutes(_settings.ReminderMinutes);
        string ends = e.Prayer switch
        {
            Prayer.Fajr => "الشروق",
            Prayer.Isha => "أذان الفجر",
            _ => "أذان " + PrayerNames.All[Array.IndexOf(PrayerNames.All, e.Prayer) + 1].Arabic(deadline),
        };
        return (adhan, deadline, ends);
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
