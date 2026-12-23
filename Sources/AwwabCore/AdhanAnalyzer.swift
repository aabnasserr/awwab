import AVFoundation

/// Finds where each sung phrase of an adhan recording ends, by looking for the
/// pauses between phrases. Used to stop the adhan right after the shahadatayn.
public enum AdhanAnalyzer {
    /// End times (seconds) of each phrase, in order.
    public static func phraseEnds(of url: URL, minimumGap: Double = 1.0) throws -> [Double] {
        let file = try AVAudioFile(forReading: url)
        let format = file.processingFormat
        let rate = format.sampleRate
        let step = 0.25
        let window = AVAudioFrameCount(rate * step)
        guard let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: window) else { return [] }

        var levels: [Float] = []
        while file.framePosition < file.length {
            try file.read(into: buffer, frameCount: window)
            guard let ch = buffer.floatChannelData?[0], buffer.frameLength > 0 else { break }
            var sum: Float = 0
            for i in 0..<Int(buffer.frameLength) { sum += ch[i] * ch[i] }
            levels.append((sum / Float(buffer.frameLength)).squareRoot())
        }
        guard !levels.isEmpty else { return [] }

        // Mosque recordings carry long reverb tails, so a phrase is only the clearly loud part.
        let loud = levels.sorted()[Int(Double(levels.count - 1) * 0.98)]
        let threshold = loud * 0.45
        let minQuiet = Int(minimumGap / step)

        var ends: [Double] = []
        var inPhrase = false
        var quietRun = 0
        var lastLoud = 0
        var start = 0
        // A short burst (an echo bouncing back) is not a phrase of its own.
        func close() {
            if Double(lastLoud + 1 - start) * step >= 2 { ends.append(Double(lastLoud + 1) * step) }
            inPhrase = false
        }
        for (i, level) in levels.enumerated() {
            if level > threshold {
                if !inPhrase { start = i }
                inPhrase = true
                quietRun = 0
                lastLoud = i
            } else if inPhrase {
                quietRun += 1
                if quietRun >= minQuiet { close() }
            }
        }
        if inPhrase { close() }
        return ends
    }
}
