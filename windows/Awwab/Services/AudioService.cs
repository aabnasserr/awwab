using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Awwab.Core;

namespace Awwab.Services;

/// Plays the adhan, the iqama and the reminder chime, stopping the adhan after the shahadatayn
/// unless set to play in full.
///
/// The sound goes to the output Windows is using right now (or the one picked in the settings).
/// Earlier versions looked for a device called "Speakers", which on PCs with virtual outputs
/// (AMD streaming audio, AudioRelay, …) picked one nobody hears, so the adhan played in silence.
public sealed class AudioService
{
    private IWavePlayer? _output;
    private WaveStream? _reader;
    private VolumeSampleProvider? _volume;
    private DispatcherTimer? _stopTimer;
    private DispatcherTimer? _fadeTimer;
    private Action? _onFinish;
    private int _generation;

    private List<double>? _phraseEnds;
    private DateTime _analyzedStamp;

    /// adhan: null when no recording has been downloaded yet; a system sound marks the time instead.
    public void PlayAdhan((string File, double? StopAt)? adhan, Settings s, Action onFinish)
    {
        double? stopAt = s.FullAdhan || adhan == null ? null
            : adhan.Value.StopAt ?? AdhanAnalyzer.ShahadaEnd(PhraseEnds(adhan.Value.File), s.ShahadaPhrases);
        PlayFile(adhan?.File, s, stopAt, onFinish);
    }

    /// Up to the shahadatayn, whatever the settings say (to compare muezzins).
    public void Preview(Recording r, Settings s, Action onFinish) => PlayFile(AdhanLibrary.FilePath(r.Id), s, r.ShahadaEnd, onFinish);

    public void PlayIqama(Settings s, Action onFinish) => PlayFile(AdhanLibrary.FilePath(Muezzins.Iqama.Id), s, null, onFinish);

    /// A soft two-note bell, made here so it needs no download.
    public void PlayChime(Settings s, Action? onFinish = null) =>
        Play(null, new Chime(), s, null, onFinish ?? (() => { }));

    public void Stop()
    {
        _generation++;
        _stopTimer?.Stop();
        _fadeTimer?.Stop();
        _stopTimer = _fadeTimer = null;
        try { _output?.Stop(); } catch (Exception) { }
        try { _output?.Dispose(); } catch (Exception) { }
        _reader?.Dispose();
        _output = null;
        _reader = null;
        _volume = null;
        _onFinish = null;
    }

    private void PlayFile(string? file, Settings s, double? stopAt, Action onFinish)
    {
        WaveStream? reader = null;
        try { reader = Open(file); }
        catch (Exception) { }
        if (reader == null)
        {
            Stop();
            System.Media.SystemSounds.Asterisk.Play();
            onFinish();
            return;
        }
        Play(reader, reader.ToSampleProvider(), s, stopAt, onFinish);
    }

    /// The MP3 decoder in Windows, or Media Foundation when that one refuses the file.
    private static WaveStream Open(string? file)
    {
        if (file == null || !File.Exists(file)) throw new FileNotFoundException();
        try { return new Mp3FileReader(file); }
        catch (Exception) { return new MediaFoundationReader(file); }
    }

    private void Play(WaveStream? reader, ISampleProvider source, Settings s, double? stopAt, Action onFinish)
    {
        Stop();
        _onFinish = onFinish;
        int gen = _generation;
        _reader = reader;
        _volume = new VolumeSampleProvider(source) { Volume = (float)Math.Clamp(s.Volume, 0, 1) };

        _output = StartOutput(_volume, s.OutputDevice, gen);
        if (_output == null)
        {
            System.Media.SystemSounds.Asterisk.Play();
            Finish(gen);
            return;
        }

        double length = reader?.TotalTime.TotalSeconds ?? double.MaxValue;
        if (stopAt is double at && at > 0 && at < length)
        {
            _stopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(at) };
            _stopTimer.Tick += (_, _) => { _stopTimer?.Stop(); FadeOut(gen); };
            _stopTimer.Start();
        }
    }

    /// The chosen device, else the default one through WASAPI, else the old waveOut API.
    private IWavePlayer? StartOutput(ISampleProvider source, string deviceId, int gen)
    {
        foreach (var make in new Func<IWavePlayer?>[]
                 {
                     () => Device(deviceId) is { } d ? new WasapiOut(d, AudioClientShareMode.Shared, true, 200) : null,
                     () => new WasapiOut(new MMDeviceEnumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia),
                                         AudioClientShareMode.Shared, true, 200),
                     () => new WaveOutEvent(),
                 })
        {
            IWavePlayer? output = null;
            try
            {
                output = make();
                if (output == null) continue;
                output.Init(source);
                output.PlaybackStopped += (_, _) => Finish(gen);
                output.Play();
                return output;
            }
            catch (Exception)
            {
                try { output?.Dispose(); } catch (Exception) { }
            }
        }
        return null;
    }

    private void FadeOut(int gen)
    {
        if (gen != _generation || _volume == null) return;
        float start = _volume.Volume;
        int step = 0;
        _fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _fadeTimer.Tick += (_, _) =>
        {
            step++;
            if (_volume != null) _volume.Volume = start * Math.Max(0, 1 - step / 24f);
            if (step >= 24) { _fadeTimer?.Stop(); Finish(gen); }
        };
        _fadeTimer.Start();
    }

    private void Finish(int gen)
    {
        if (gen != _generation) return;
        var done = _onFinish;
        Stop();
        done?.Invoke();
    }

    /// The device picked in the settings, while it is plugged in and enabled.
    private static MMDevice? Device(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try
        {
            var d = new MMDeviceEnumerator().GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch (Exception) { return null; }
    }

    /// The outputs that can play right now, for the settings: id and the name Windows shows.
    public static List<(string Id, string Name)> OutputDevices()
    {
        var list = new List<(string, string)>();
        try
        {
            foreach (var d in new MMDeviceEnumerator().EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try { list.Add((d.ID, d.FriendlyName)); } catch (Exception) { }
            }
        }
        catch (Exception) { }
        return list;
    }

    /// The output Windows uses now, by name.
    public static string DefaultDeviceName()
    {
        try { return new MMDeviceEnumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).FriendlyName; }
        catch (Exception) { return ""; }
    }

    private List<double> PhraseEnds(string file)
    {
        var stamp = File.GetLastWriteTimeUtc(file);
        if (_phraseEnds == null || stamp != _analyzedStamp)
        {
            try { _phraseEnds = AdhanAnalyzer.PhraseEnds(() => File.OpenRead(file)); }
            catch (Exception) { _phraseEnds = new List<double>(); }
            _analyzedStamp = stamp;
        }
        return _phraseEnds;
    }

    /// Two bell strokes (E5 then A5, each with a few soft overtones) that ring out over two seconds.
    private sealed class Chime : ISampleProvider
    {
        private const int Rate = 44100;
        private static readonly (double Start, double Freq)[] Notes = { (0, 659.25), (0.38, 880.0) };
        private static readonly (double Ratio, double Gain, double Decay)[] Partials =
            { (1, 1, 2.2), (2, 0.35, 3.5), (3, 0.12, 5), (4.2, 0.05, 7) };
        private const double Length = 2.6;
        private long _pos;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            long total = (long)(Length * Rate);
            int frames = (int)Math.Min(count / 2, total - _pos);
            for (int i = 0; i < frames; i++, _pos++)
            {
                double t = _pos / (double)Rate, v = 0;
                foreach (var (start, freq) in Notes)
                {
                    double nt = t - start;
                    if (nt < 0) continue;
                    double attack = Math.Min(1, nt / 0.004);
                    foreach (var (ratio, gain, decay) in Partials)
                        v += attack * gain * Math.Exp(-decay * nt) * Math.Sin(2 * Math.PI * freq * ratio * nt);
                }
                float sample = (float)(v * 0.22);
                buffer[offset + 2 * i] = buffer[offset + 2 * i + 1] = sample;
            }
            return frames * 2;
        }
    }
}
