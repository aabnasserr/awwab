using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Awwab.Core;

namespace Awwab.Services;

/// Plays the adhan and iqama on the PC's speakers (not headphones, unless turned off), stopping
/// the adhan after the shahadatayn unless set to play in full.
public sealed class AudioService
{
    private WasapiOut? _output;
    private Mp3FileReader? _reader;
    private Stream? _stream;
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
        Play(adhan?.File, s, stopAt, onFinish);
    }

    /// Up to the shahadatayn, whatever the settings say (to compare muezzins).
    public void Preview(Recording r, Settings s, Action onFinish) => Play(AdhanLibrary.FilePath(r.Id), s, r.ShahadaEnd, onFinish);

    public void PlayIqama(Settings s, Action onFinish) => Play(AdhanLibrary.FilePath(Muezzins.Iqama.Id), s, null, onFinish);

    public void Stop()
    {
        _generation++;
        _stopTimer?.Stop();
        _fadeTimer?.Stop();
        _stopTimer = _fadeTimer = null;
        try { _output?.Stop(); } catch (Exception) { }
        _output?.Dispose();
        _reader?.Dispose();
        _stream?.Dispose();
        _output = null;
        _reader = null;
        _stream = null;
        _volume = null;
        _onFinish = null;
    }

    private void Play(string? file, Settings s, double? stopAt, Action onFinish)
    {
        Stop();
        _onFinish = onFinish;
        int gen = _generation;
        try
        {
            _stream = File.OpenRead(file ?? throw new FileNotFoundException());
            _reader = new Mp3FileReader(_stream);
            _volume = new VolumeSampleProvider(_reader.ToSampleProvider()) { Volume = (float)s.Volume };
            var device = s.Speakers ? Speakers() : null;
            _output = device != null ? new WasapiOut(device, AudioClientShareMode.Shared, true, 200) : new WasapiOut();
            _output.Init(_volume);
            _output.PlaybackStopped += (_, _) => Finish(gen);
            _output.Play();
        }
        catch (Exception)
        {
            System.Media.SystemSounds.Asterisk.Play();
            Finish(gen);
            return;
        }

        if (stopAt is double at && at < _reader.TotalTime.TotalSeconds)
        {
            _stopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(at) };
            _stopTimer.Tick += (_, _) => { _stopTimer?.Stop(); FadeOut(gen); };
            _stopTimer.Start();
        }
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

    /// The PC's own speakers: an active output whose form factor is "Speakers", preferring the
    /// default one. Null when there are none (the default device is used then).
    private static MMDevice? Speakers()
    {
        var formFactor = new PropertyKey(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);
        const uint SpeakersFormFactor = 1;
        try
        {
            var enumerator = new MMDeviceEnumerator();
            bool IsSpeakers(MMDevice d)
            {
                try
                {
                    return d.Properties.Contains(formFactor) && Convert.ToUInt32(d.Properties[formFactor].Value) == SpeakersFormFactor;
                }
                catch (Exception) { return false; }
            }
            var fallback = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (IsSpeakers(fallback)) return fallback;
            foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                if (IsSpeakers(d)) return d;
        }
        catch (Exception) { }
        return null;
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
}
