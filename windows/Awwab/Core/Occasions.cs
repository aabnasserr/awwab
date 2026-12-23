using System;
using System.Globalization;
using System.Linq;

namespace Awwab.Core;

/// The one line worth knowing today: a fast, an Eid, Friday, or how far Ramadan is.
public static class Occasions
{
    private static readonly UmAlQuraCalendar Calendar = new();

    public static string? Note(DateTime date, int hijriOffset = 0)
    {
        var today = Hijri(date, hijriOffset);
        var tomorrow = Hijri(date.AddDays(1), hijriOffset);
        var weekday = date.DayOfWeek;

        if (Feast(today) is { } feast) return feast;
        if (today.Month == 9) return $"اليوم {ArabicText.Digits(today.Day)} من رمضان";
        if (Feast(tomorrow) is { } next) return $"بكرة {next}";
        if (tomorrow == (9, 1)) return "بكرة أول رمضان";
        if (NotableFast(today) is { } fast) return $"النهارده {fast}";
        if (NotableFast(tomorrow) is { } nextFast) return $"بكرة {nextFast}";
        if (weekday == DayOfWeek.Friday) return "الجمعة: سورة الكهف والصلاة على النبي ﷺ";
        if (CanFast(today))
        {
            if (today.Day is >= 13 and <= 15) return "صيام الأيام البيض";
            if (weekday == DayOfWeek.Monday) return "الاثنين: صيام سنّة";
            if (weekday == DayOfWeek.Thursday) return "الخميس: صيام سنّة";
        }
        if (CanFast(tomorrow))
        {
            if (tomorrow.Day == 13) return "بكرة أول الأيام البيض";
            if (weekday == DayOfWeek.Sunday) return "بكرة الاثنين: صيام سنّة";
            if (weekday == DayOfWeek.Wednesday) return "بكرة الخميس: صيام سنّة";
        }
        int days = Enumerable.Range(1, 90).FirstOrDefault(n => Hijri(date.AddDays(n), hijriOffset) == (9, 1));
        return days switch
        {
            0 => null,
            2 => "باقي يومين على رمضان",
            <= 10 => $"باقي {ArabicText.Digits(days)} أيام على رمضان",
            _ => $"باقي {ArabicText.Digits(days)} يوم على رمضان",
        };
    }

    private static (int Month, int Day) Hijri(DateTime d, int offset)
    {
        var shifted = d.AddDays(offset);
        try { return (Calendar.GetMonth(shifted), Calendar.GetDayOfMonth(shifted)); }
        catch (ArgumentOutOfRangeException) { return (0, 0); }
    }

    private static string? Feast((int, int) h) => h switch { (10, 1) => "عيد الفطر", (12, 10) => "عيد الأضحى", _ => null };

    private static string? NotableFast((int, int) h) => h switch
    {
        (12, 9) => "يوم عرفة", (1, 9) => "تاسوعاء", (1, 10) => "عاشوراء", _ => null,
    };

    /// No fasting on the two Eids and the days of Tashreeq; Ramadan is not a voluntary fast.
    private static bool CanFast((int Month, int Day) h) =>
        !(h.Month is 0 or 9 || h == (10, 1) || (h.Month == 12 && h.Day is >= 10 and <= 13));
}

public static class Qibla
{
    /// Degrees clockwise from true north to the Kaaba.
    public static double Bearing(double latitude, double longitude)
    {
        const double rad = Math.PI / 180;
        double lat = latitude * rad, kaaba = 21.4225 * rad, dLng = (39.8262 - longitude) * rad;
        double y = Math.Sin(dLng), x = Math.Cos(lat) * Math.Tan(kaaba) - Math.Sin(lat) * Math.Cos(dLng);
        return (Math.Atan2(y, x) / rad + 360) % 360;
    }

    /// "١٣٦° جنوب شرق"
    public static string Text(double latitude, double longitude)
    {
        double b = Bearing(latitude, longitude);
        string[] names = { "شمال", "شمال شرق", "شرق", "جنوب شرق", "جنوب", "جنوب غرب", "غرب", "شمال غرب" };
        return $"{ArabicText.Digits((int)Math.Round(b))}° {names[(int)Math.Round(b / 45) % 8]}";
    }
}
