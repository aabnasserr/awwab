using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace Awwab.Core;

/// Reads one of the JSON files in data/, which are inside the exe and shared with the Mac app.
public static class AppData
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static T Load<T>(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"{name} is missing");
        return JsonSerializer.Deserialize<T>(stream, Options)!;
    }
}

/// How a country's authority sets Fajr and Isha (the sun's angle below the horizon). When
/// IshaMinutes is above zero, Isha is that long after Maghrib instead.
public sealed record CalculationMethod(string Id, string Name, double Fajr, double Isha, int IshaMinutes);

/// Cities to pick from in Settings, and to name a detected location.
public sealed record City(string Name, double Lat, double Lng, string Method);

public static class Places
{
    private sealed record File(CalculationMethod[] Methods, City[] Cities);
    private static readonly File Data = AppData.Load<File>("places.json");

    public static CalculationMethod[] Methods => Data.Methods;
    public static City[] Cities => Data.Cities;

    /// The chosen method, or for "auto" the one used where the nearest listed city is.
    public static CalculationMethod Method(string id, double lat, double lng)
    {
        if (Methods.FirstOrDefault(m => m.Id == id) is { } chosen) return chosen;
        var (city, km) = Nearest(lat, lng);
        return Methods.First(m => m.Id == (km < 1000 ? city.Method : "mwl"));
    }

    /// The closest listed city, and how far it is in km.
    public static (City City, double Km) Nearest(double lat, double lng) =>
        Cities.Select(c => (c, Distance(lat, lng, c.Lat, c.Lng))).MinBy(x => x.Item2);

    private static double Distance(double lat1, double lng1, double lat2, double lng2)
    {
        double R = 6371, dLat = (lat2 - lat1) * Math.PI / 180, dLng = (lng2 - lng1) * Math.PI / 180;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
