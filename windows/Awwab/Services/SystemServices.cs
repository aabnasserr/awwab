using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Devices.Geolocation;
using Windows.Media.Control;
using Windows.UI.ViewManagement;

namespace Awwab.Services;

/// Pauses whatever is playing (YouTube in a browser, Spotify, …) through Windows' media sessions
/// while the adhan plays, then resumes it.
public sealed class MediaControl
{
    private readonly List<GlobalSystemMediaTransportControlsSession> _paused = new();

    public async Task PauseAllAsync()
    {
        _paused.Clear();
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            foreach (var session in manager.GetSessions())
            {
                if (session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                    && await session.TryPauseAsync())
                    _paused.Add(session);
            }
        }
        catch (Exception) { /* no media sessions available */ }
    }

    public async Task ResumeAsync()
    {
        foreach (var session in _paused)
        {
            try { await session.TryPlayAsync(); } catch (Exception) { }
        }
        _paused.Clear();
    }
}

public static class LocationService
{
    /// The PC's location from Windows, when location access is on for desktop apps.
    public static async Task<(double Lat, double Lng)?> TryGetAsync()
    {
        try
        {
            if (await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed) return null;
            var locator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
            var pos = await locator.GetGeopositionAsync(TimeSpan.FromHours(1), TimeSpan.FromSeconds(15));
            var p = pos.Coordinate.Point.Position;
            return (p.Latitude, p.Longitude);
        }
        catch (Exception)
        {
            return null;
        }
    }
}

public static class ThemeService
{
    public static bool IsDark(string setting)
    {
        if (setting == "dark") return true;
        if (setting == "light") return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception) { return false; }
    }

    /// The user's Windows accent color.
    public static System.Windows.Media.Color Accent()
    {
        try
        {
            var c = new UISettings().GetColorValue(UIColorType.Accent);
            return System.Windows.Media.Color.FromArgb(c.A, c.R, c.G, c.B);
        }
        catch (Exception)
        {
            return System.Windows.Media.Color.FromRgb(0x00, 0x78, 0xD4);
        }
    }
}
