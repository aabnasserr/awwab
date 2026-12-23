using System;

namespace Awwab.Core;

public enum Prayer { Fajr, Dhuhr, Asr, Maghrib, Isha }

public static class PrayerNames
{
    public static readonly Prayer[] All = { Prayer.Fajr, Prayer.Dhuhr, Prayer.Asr, Prayer.Maghrib, Prayer.Isha };

    public static string Arabic(this Prayer p) => p switch
    {
        Prayer.Fajr => "الفجر",
        Prayer.Dhuhr => "الظهر",
        Prayer.Asr => "العصر",
        Prayer.Maghrib => "المغرب",
        _ => "العشاء",
    };

    /// Friday noon prayer is Jumu'ah.
    public static string Arabic(this Prayer p, DateTime on) =>
        p == Prayer.Dhuhr && on.DayOfWeek == DayOfWeek.Friday ? "الجمعة" : p.Arabic();
}

public sealed record DayTimes(DateTime Date, DateTime Fajr, DateTime Sunrise, DateTime Dhuhr, DateTime Asr, DateTime Maghrib, DateTime Isha)
{
    public DateTime Of(Prayer p) => p switch
    {
        Prayer.Fajr => Fajr,
        Prayer.Dhuhr => Dhuhr,
        Prayer.Asr => Asr,
        Prayer.Maghrib => Maghrib,
        _ => Isha,
    };
}

/// Astronomical prayer-time calculation (same model as praytimes.org); Asr uses the Shafi'i shadow.
public sealed class PrayerCalculator
{
    private readonly double _lat, _lng;
    private readonly CalculationMethod _method;
    private readonly Func<Prayer, int> _adjustment;

    /// adjustment: minutes the user adds to (or takes from) each prayer, to match their mosque.
    public PrayerCalculator(double latitude, double longitude, CalculationMethod method, Func<Prayer, int>? adjustment = null)
    {
        _adjustment = adjustment ?? (_ => 0);
        _lat = latitude;
        _lng = longitude;
        _method = method;
    }

    public DayTimes Times(DateTime day)
    {
        var midnight = day.Date;
        double jd = JulianDate(midnight.Year, midnight.Month, midnight.Day) - _lng / (15 * 24);

        // Initial guesses in hours, refined twice.
        double fajr = 5, sunrise = 6, dhuhr = 12, asr = 13, sunset = 18, isha = 18;
        for (int i = 0; i < 2; i++)
        {
            double pf = fajr / 24, pr = sunrise / 24, pd = dhuhr / 24, pa = asr / 24, ps = sunset / 24, pi = isha / 24;
            fajr = SunAngleTime(jd, _method.Fajr, pf, ccw: true);
            sunrise = SunAngleTime(jd, 0.833, pr, ccw: true);
            dhuhr = MidDay(jd, pd);
            asr = AsrTime(jd, 1, pa);
            sunset = SunAngleTime(jd, 0.833, ps, ccw: false);
            isha = SunAngleTime(jd, _method.Isha, pi, ccw: false);
        }
        // Far north in summer the sun never gets that low: Fajr and Isha then take a share of the
        // night in proportion to their angle (the "angle-based" rule).
        double night = sunrise + 24 - sunset;
        fajr = Math.Max(fajr, sunrise - night * _method.Fajr / 60);
        isha = Math.Min(isha < sunset ? isha + 24 : isha, sunset + night * _method.Isha / 60);
        if (_method.IshaMinutes > 0) isha = sunset + IshaMinutes(midnight) / 60.0;

        double offset = TimeZoneInfo.Local.GetUtcOffset(midnight.AddHours(12)).TotalHours;
        double shift = offset - _lng / 15;
        DateTime At(double hours, Prayer? prayer, double extraMinutes = 0)
        {
            // Round up to the next whole minute, like printed timetables.
            double minutes = Math.Ceiling(((hours + shift) * 60) + extraMinutes);
            return midnight.AddMinutes(minutes + (prayer is { } p ? _adjustment(p) : 0));
        }

        return new DayTimes(midnight, At(fajr, Prayer.Fajr), At(sunrise, null), At(dhuhr, Prayer.Dhuhr, 1),
            At(asr, Prayer.Asr), At(sunset, Prayer.Maghrib), At(isha, Prayer.Isha));
    }

    /// Umm al-Qura moves Isha from 90 to 120 minutes after Maghrib in Ramadan.
    private int IshaMinutes(DateTime day)
    {
        if (_method.Id != "makkah") return _method.IshaMinutes;
        try { return new System.Globalization.UmAlQuraCalendar().GetMonth(day) == 9 ? 120 : _method.IshaMinutes; }
        catch (ArgumentOutOfRangeException) { return _method.IshaMinutes; }
    }

    private static double JulianDate(int year, int month, int day)
    {
        double y = year, m = month;
        if (m <= 2) { y -= 1; m += 12; }
        double a = Math.Floor(y / 100);
        double b = 2 - a + Math.Floor(a / 4);
        return Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + day + b - 1524.5;
    }

    private static (double Declination, double Equation) SunPosition(double jd)
    {
        double d = jd - 2451545.0;
        double g = FixAngle(357.529 + 0.98560028 * d);
        double q = FixAngle(280.459 + 0.98564736 * d);
        double l = FixAngle(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g));
        double e = 23.439 - 0.00000036 * d;
        double ra = Deg(Math.Atan2(Cos(e) * Sin(l), Cos(l))) / 15;
        double eqt = q / 15 - FixHour(ra);
        double decl = Deg(Math.Asin(Sin(e) * Sin(l)));
        return (decl, eqt);
    }

    private static double MidDay(double jd, double portion) => FixHour(12 - SunPosition(jd + portion).Equation);

    private double SunAngleTime(double jd, double angle, double portion, bool ccw)
    {
        double decl = SunPosition(jd + portion).Declination;
        double noon = MidDay(jd, portion);
        double x = (-Sin(angle) - Sin(decl) * Sin(_lat)) / (Cos(decl) * Cos(_lat));
        double t = Deg(Math.Acos(Math.Clamp(x, -1, 1))) / 15;
        return noon + (ccw ? -t : t);
    }

    private double AsrTime(double jd, double factor, double portion)
    {
        double decl = SunPosition(jd + portion).Declination;
        double angle = -Deg(Math.Atan(1 / (factor + Math.Tan(Rad(Math.Abs(_lat - decl))))));
        return SunAngleTime(jd, angle, portion, ccw: false);
    }

    private static double Rad(double d) => d * Math.PI / 180;
    private static double Deg(double r) => r * 180 / Math.PI;
    private static double Sin(double d) => Math.Sin(Rad(d));
    private static double Cos(double d) => Math.Cos(Rad(d));
    private static double FixAngle(double a) { a %= 360; return a < 0 ? a + 360 : a; }
    private static double FixHour(double h) { h %= 24; return h < 0 ? h + 24 : h; }
}
