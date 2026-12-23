namespace Awwab.Core;

/// A recording the app downloads from archive.org; the repository and the app carry none of them.
/// ShahadaEnd: seconds until the second "أشهد أن محمدًا رسول الله" ends, where a shortened adhan stops.
public sealed record Recording(string Id, string Name, string Place, string Url, string Sha256, double ShahadaEnd);

public static class Muezzins
{
    private sealed record File(Recording[] Muezzins, Recording Fajr, Recording Iqama);
    private static readonly File Data = AppData.Load<File>("muezzins.json");

    public static Recording[] All => Data.Muezzins;
    /// Has "الصلاة خير من النوم"; used at Fajr when the adhan plays in full.
    public static Recording Fajr => Data.Fajr;
    public static Recording Iqama => Data.Iqama;
}
