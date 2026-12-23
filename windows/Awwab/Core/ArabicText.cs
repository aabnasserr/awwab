using System;
using System.Globalization;
using System.Linq;

namespace Awwab.Core;

/// Arabic strings for the overlay: weekday, Hijri date, times and durations, with Arabic-Indic digits.
public static class ArabicText
{
    private static readonly string[] Weekdays = { "الأحد", "الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت" };
    private static readonly string[] HijriMonths =
    {
        "محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة",
        "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة",
    };
    private static readonly UmAlQuraCalendar Hijri = new();

    /// Right-to-left mark: keeps a line that starts with a digit or symbol in Arabic order.
    public const string Rlm = "‏";

    public static string Digits(string s) =>
        new(s.Select(c => c is >= '0' and <= '9' ? (char)('٠' + (c - '0')) : c).ToArray());

    public static string Digits(int n, int pad = 0) => Digits(n.ToString().PadLeft(pad, '0'));

    public static string Weekday(DateTime d) => Weekdays[(int)d.DayOfWeek];

    /// e.g. "٢٦ جمادى الآخرة ١٤٤٨ هـ". `dayOffset` corrects for local moon sighting.
    public static string HijriDate(DateTime d, int dayOffset = 0)
    {
        var shifted = d.AddDays(dayOffset);
        try
        {
            return Digits($"{Hijri.GetDayOfMonth(shifted)} {HijriMonths[Hijri.GetMonth(shifted) - 1]} {Hijri.GetYear(shifted)}") + " هـ";
        }
        catch (ArgumentOutOfRangeException)
        {
            return "";
        }
    }

    /// "الأحد، ٢٦ جمادى الآخرة ١٤٤٨ هـ"
    public static string DayLine(DateTime d, int hijriOffset) => $"{Rlm}{Weekday(d)}، {HijriDate(d, hijriOffset)}";

    /// ("٥:١٢", "م")
    public static (string Clock, string Period) TimeParts(DateTime d)
    {
        int h = d.Hour % 12 == 0 ? 12 : d.Hour % 12;
        return (Digits($"{h}:{d.Minute:00}"), d.Hour < 12 ? "ص" : "م");
    }

    /// "٥:١٢ م"
    public static string Time(DateTime d)
    {
        var (clock, period) = TimeParts(d);
        return $"{clock} {period}";
    }

    /// "ساعة و ٢ دقيقة" / "ساعتين" / "١٥ دقيقة"
    public static string Duration(int totalMinutes)
    {
        int h = totalMinutes / 60, m = totalMinutes % 60;
        static string Hours(int n) => n switch
        {
            1 => "ساعة",
            2 => "ساعتين",
            >= 3 and <= 10 => $"{Digits(n)} ساعات",
            _ => $"{Digits(n)} ساعة",
        };
        static string Minutes(int n) => n switch
        {
            1 => "دقيقة",
            2 => "دقيقتين",
            >= 3 and <= 10 => $"{Digits(n)} دقائق",
            _ => $"{Digits(n)} دقيقة",
        };
        if (h == 0) return Minutes(Math.Max(m, 1));
        if (m == 0) return Hours(h);
        return $"{Hours(h)} و {Minutes(m)}";
    }
}
