import AVFoundation
import AppKit
import CoreAudio
import AwwabCore

/// Plays the adhan and the iqama from the user's files, and the reminder's bell, on the Mac's own speakers even when
/// headphones are connected (unless that is turned off). The adhan stops after the shahadatayn
/// unless set to play in full.
@MainActor
final class AdhanPlayer {
    private var engine: AVAudioEngine?
    private var stopTimer: Timer?
    private var fadeTimer: Timer?
    private var onFinish: (() -> Void)?
    /// Bumped on every play/stop so a stale completion callback is ignored.
    private var generation = 0

    /// Phrase-end times of the current adhan file, cached per file.
    private var phraseEnds: [Double] = []
    private var analyzedModified: Date?

    /// - Parameters:
    ///   - file: nil when no recording has been downloaded yet; a system sound marks the time instead.
    ///   - stopAt: where to fade out; nil plays the whole adhan.
    func playAdhan(_ file: URL?, stopAt: Double?, volume: Float, builtInSpeakers: Bool, onFinish: @escaping () -> Void) {
        play(file, fallback: "Submarine", volume: volume, stopAt: stopAt, builtInSpeakers: builtInSpeakers, onFinish: onFinish)
    }

    func playIqama(_ file: URL, volume: Float, builtInSpeakers: Bool, onFinish: @escaping () -> Void) {
        play(file, fallback: "Glass", volume: volume, stopAt: nil, builtInSpeakers: builtInSpeakers, onFinish: onFinish)
    }

    /// A soft two-note bell, made here so it needs no download.
    func playChime(volume: Float, builtInSpeakers: Bool, onFinish: @escaping () -> Void = {}) {
        stop()
        self.onFinish = onFinish
        let gen = generation
        guard let bell = Self.chime(), let node = start(format: bell.format, volume: volume, builtInSpeakers: builtInSpeakers) else {
            NSSound(named: "Glass")?.play()
            finish(gen)
            return
        }
        node.scheduleBuffer(bell, at: nil, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            Task { @MainActor in self?.finish(gen) }
        }
        node.play()
    }

    /// Two bell strokes (E5 then A5, each with a few soft overtones) that ring out; the same bell
    /// as on Windows.
    private static func chime() -> AVAudioPCMBuffer? {
        let rate = 44100.0, length = 2.6
        let notes: [(start: Double, freq: Double)] = [(0, 659.25), (0.38, 880)]
        let partials: [(ratio: Double, gain: Double, decay: Double)] = [(1, 1, 2.2), (2, 0.35, 3.5), (3, 0.12, 5), (4.2, 0.05, 7)]
        guard let format = AVAudioFormat(standardFormatWithSampleRate: rate, channels: 2),
              let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(length * rate)),
              let out = buffer.floatChannelData else { return nil }
        buffer.frameLength = buffer.frameCapacity
        for i in 0..<Int(buffer.frameLength) {
            let t = Double(i) / rate
            var v = 0.0
            for note in notes where t >= note.start {
                let nt = t - note.start, attack = min(1, nt / 0.004)
                for p in partials {
                    let fade: Double = p.gain * exp(-p.decay * nt)
                    let phase: Double = 2 * Double.pi * note.freq * p.ratio * nt
                    v += attack * fade * sin(phase)
                }
            }
            out[0][i] = Float(v * 0.22)
            out[1][i] = Float(v * 0.22)
        }
        return buffer
    }

    func stop() {
        generation += 1
        stopTimer?.invalidate()
        fadeTimer?.invalidate()
        stopTimer = nil
        fadeTimer = nil
        engine?.stop()
        engine = nil
        onFinish = nil
    }

    private func play(_ url: URL?, fallback: String, volume: Float, stopAt: Double?, builtInSpeakers: Bool,
                      onFinish: @escaping () -> Void) {
        stop()
        self.onFinish = onFinish
        let gen = generation

        guard let url, let file = try? AVAudioFile(forReading: url),
              let node = start(format: file.processingFormat, volume: volume, builtInSpeakers: builtInSpeakers) else {
            NSSound(named: fallback)?.play()
            DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in self?.finish(gen) }
            return
        }
        node.scheduleFile(file, at: nil, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            Task { @MainActor in self?.finish(gen) }
        }
        node.play()

        let duration = Double(file.length) / file.processingFormat.sampleRate
        if let stopAt, stopAt < duration {
            stopTimer = Timer.scheduledTimer(withTimeInterval: stopAt, repeats: false) { [weak self] _ in
                Task { @MainActor in self?.fadeOutAndFinish(gen) }
            }
        }
    }

    /// A running engine with a player node on it, or nil when there is no output to play on.
    private func start(format: AVAudioFormat, volume: Float, builtInSpeakers: Bool) -> AVAudioPlayerNode? {
        let engine = AVAudioEngine()
        // Route to the built-in speakers before anything else touches the output node.
        if builtInSpeakers, var device = Self.builtInOutputDevice(), let unit = engine.outputNode.audioUnit {
            AudioUnitSetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0,
                                 &device, UInt32(MemoryLayout<AudioDeviceID>.size))
        }
        let node = AVAudioPlayerNode()
        engine.attach(node)
        engine.connect(node, to: engine.mainMixerNode, format: format)
        engine.mainMixerNode.outputVolume = volume
        do { try engine.start() } catch { return nil }
        self.engine = engine
        return node
    }

    /// The adhan has 12 phrases; counting back from the last one survives a quiet first takbir
    /// that the analyzer misses.
    func shahadaEnd(of url: URL, phrases: Int) -> Double? {
        let modified = (try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate
        if modified != analyzedModified {
            phraseEnds = (try? AdhanAnalyzer.phraseEnds(of: url)) ?? []
            analyzedModified = modified
        }
        let index = phraseEnds.count - 1 - (12 - phrases)
        guard phrases > 0, index >= 0, index < phraseEnds.count else { return nil }
        return phraseEnds[index] + 0.4
    }

    private func fadeOutAndFinish(_ gen: Int) {
        guard gen == generation, let mixer = engine?.mainMixerNode else { return }
        let start = mixer.outputVolume
        var step = 0
        fadeTimer = Timer.scheduledTimer(withTimeInterval: 0.05, repeats: true) { [weak self] t in
            Task { @MainActor in
                step += 1
                mixer.outputVolume = start * max(0, 1 - Float(step) / 24)
                if step >= 24 { t.invalidate(); self?.finish(gen) }
            }
        }
    }

    private func finish(_ gen: Int) {
        guard gen == generation else { return }
        let done = onFinish
        stop()
        done?()
    }

    /// The Mac's own speakers ("Built-in Output" / "MacBook Pro Speakers"), if it has any.
    nonisolated static func builtInOutputDevice() -> AudioDeviceID? {
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDevices,
                                                 mScope: kAudioObjectPropertyScopeGlobal,
                                                 mElement: kAudioObjectPropertyElementMain)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size) == noErr
        else { return nil }
        var devices = [AudioDeviceID](repeating: 0, count: Int(size) / MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &devices) == noErr
        else { return nil }

        for device in devices {
            var transport: UInt32 = 0
            var tSize = UInt32(MemoryLayout<UInt32>.size)
            var tAddress = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyTransportType,
                                                      mScope: kAudioObjectPropertyScopeGlobal,
                                                      mElement: kAudioObjectPropertyElementMain)
            guard AudioObjectGetPropertyData(device, &tAddress, 0, nil, &tSize, &transport) == noErr,
                  transport == kAudioDeviceTransportTypeBuiltIn else { continue }
            var sAddress = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyStreams,
                                                      mScope: kAudioObjectPropertyScopeOutput,
                                                      mElement: kAudioObjectPropertyElementMain)
            var sSize: UInt32 = 0
            if AudioObjectGetPropertyDataSize(device, &sAddress, 0, nil, &sSize) == noErr, sSize > 0 { return device }
        }
        return nil
    }
}
