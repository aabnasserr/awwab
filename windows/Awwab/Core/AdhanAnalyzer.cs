using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NAudio.Wave;

namespace Awwab.Core;

/// Finds where each sung phrase of an adhan recording ends, by looking for the pauses between
/// phrases. Used to stop the adhan right after the shahadatayn.
public static class AdhanAnalyzer
{
    /// End times (seconds) of each phrase, in order.
    public static List<double> PhraseEnds(Func<Stream> open, double minimumGap = 1.0)
    {
        using var stream = open();
        using var mp3 = new Mp3FileReader(stream);
        var samples = mp3.ToSampleProvider();
        int channels = samples.WaveFormat.Channels;
        const double step = 0.25;
        int window = (int)(samples.WaveFormat.SampleRate * step) * channels;
        var buffer = new float[window];

        var levels = new List<float>();
        int read;
        while ((read = samples.Read(buffer, 0, window)) > 0)
        {
            double sum = 0;
            for (int i = 0; i < read; i += channels) sum += buffer[i] * buffer[i];
            levels.Add((float)Math.Sqrt(sum / Math.Max(1, read / channels)));
        }
        var ends = new List<double>();
        if (levels.Count == 0) return ends;

        // Mosque recordings carry long reverb tails, so a phrase is only the clearly loud part.
        var sorted = levels.OrderBy(x => x).ToList();
        float threshold = sorted[(int)((sorted.Count - 1) * 0.98)] * 0.45f;
        int minQuiet = (int)(minimumGap / step);

        bool inPhrase = false;
        int quietRun = 0, lastLoud = 0, start = 0;
        void Close()
        {
            // A short burst (an echo bouncing back) is not a phrase of its own.
            if ((lastLoud + 1 - start) * step >= 2) ends.Add((lastLoud + 1) * step);
            inPhrase = false;
        }
        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i] > threshold)
            {
                if (!inPhrase) start = i;
                inPhrase = true;
                quietRun = 0;
                lastLoud = i;
            }
            else if (inPhrase && ++quietRun >= minQuiet)
            {
                Close();
            }
        }
        if (inPhrase) Close();
        return ends;
    }

    /// The adhan has 12 phrases; counting back from the last one survives a quiet first takbir.
    public static double? ShahadaEnd(List<double> ends, int phrases)
    {
        int index = ends.Count - 1 - (12 - phrases);
        if (phrases <= 0 || index < 0 || index >= ends.Count) return null;
        return ends[index] + 0.4;
    }
}
