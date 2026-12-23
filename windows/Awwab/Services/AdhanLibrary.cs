using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Awwab.Core;

namespace Awwab.Services;

/// The adhan and iqama files on this PC: downloads what is missing, checks it, and says what to play.
/// Used from the UI thread only.
public sealed class AdhanLibrary
{
    /// Settings.Muezzin when the user picked their own file.
    public const string Custom = "custom";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };
    private readonly Settings _settings;
    private readonly HashSet<string> _downloading = new();
    private readonly HashSet<string> _failed = new();
    private DateTime _lastTry = DateTime.MinValue;

    public event Action? Changed;

    public AdhanLibrary(Settings settings) => _settings = settings;

    private static string Folder => Directory.CreateDirectory(Path.Combine(Settings.Folder, "adhan")).FullName;
    public static string FilePath(string id) => Path.Combine(Folder, id + ".mp3");
    public static bool Has(string id) => File.Exists(FilePath(id));
    public bool IsDownloading(string id) => _downloading.Contains(id);
    public bool HasFailed(string id) => _failed.Contains(id);

    /// Downloads whatever the current settings need; tries again every ten minutes while something is missing.
    public void Prepare(bool now = false)
    {
        if (!now && DateTime.Now - _lastTry < TimeSpan.FromMinutes(10)) return;
        _lastTry = DateTime.Now;
        var needed = Muezzins.All.Where(r => r.Id == _settings.Muezzin).Append(Muezzins.Iqama).ToList();
        if (_settings.FullAdhan) needed.Add(Muezzins.Fajr);
        foreach (var r in needed.Where(r => !Has(r.Id))) _ = DownloadAsync(r);
    }

    /// True when the file is ready.
    public async Task<bool> DownloadAsync(Recording r)
    {
        if (Has(r.Id)) return true;
        if (!_downloading.Add(r.Id)) return false;
        _failed.Remove(r.Id);
        Changed?.Invoke();
        try
        {
            var data = await Http.GetByteArrayAsync(r.Url);
            if (!Convert.ToHexString(SHA256.HashData(data)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(r.Id);
            var part = FilePath(r.Id) + ".part";
            await File.WriteAllBytesAsync(part, data);
            File.Move(part, FilePath(r.Id), overwrite: true);
            return true;
        }
        catch (Exception)
        {
            _failed.Add(r.Id);
            return false;
        }
        finally
        {
            _downloading.Remove(r.Id);
            Changed?.Invoke();
        }
    }

    public void UseOwnFile(string path)
    {
        File.Copy(path, FilePath(Custom), overwrite: true);
        _settings.Muezzin = Custom;
    }

    /// The chosen adhan, or any other one that is already here, so a prayer never passes in silence.
    /// StopAt is null for a file of the user's own, which has to be analyzed.
    public (string File, double? StopAt)? Adhan(Prayer prayer)
    {
        if (prayer == Prayer.Fajr && _settings.FullAdhan && _settings.Muezzin != Custom && Has(Muezzins.Fajr.Id))
            return (FilePath(Muezzins.Fajr.Id), Muezzins.Fajr.ShahadaEnd);
        if (_settings.Muezzin == Custom && Has(Custom)) return (FilePath(Custom), null);
        var ready = Muezzins.All.Where(r => Has(r.Id)).ToList();
        var chosen = ready.FirstOrDefault(r => r.Id == _settings.Muezzin) ?? ready.FirstOrDefault();
        return chosen == null ? null : (FilePath(chosen.Id), chosen.ShahadaEnd);
    }
}
