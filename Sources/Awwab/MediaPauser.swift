import AppKit
import CoreAudio

/// Pauses whatever else is playing (Spotify, Music, a browser tab) while the adhan
/// plays, then resumes it.
@MainActor
final class MediaPauser {
    private var pausedApps: [String] = []
    private var sentMediaKey = false

    func pauseOthers() async {
        pausedApps = []
        sentMediaKey = false
        for app in ["Spotify", "Music"] where isRunning(app) {
            let wasPlaying = runScript("tell application \"\(app)\" to get player state as string") == "playing"
            if wasPlaying, runScript("tell application \"\(app)\" to pause") != nil {
                pausedApps.append(app)
            }
        }
        guard pausedApps.isEmpty else { return }
        // Give a just-paused stream time to release the device before checking it.
        try? await Task.sleep(for: .milliseconds(400))
        // Anything else still producing sound (YouTube in a browser, etc.) gets the play/pause key.
        if Self.isOutputRunning() {
            Self.postPlayPauseKey()
            sentMediaKey = true
        }
    }

    func resumeOthers() {
        for app in pausedApps { _ = runScript("tell application \"\(app)\" to play") }
        if sentMediaKey { Self.postPlayPauseKey() }
        pausedApps = []
        sentMediaKey = false
    }

    private func isRunning(_ name: String) -> Bool {
        NSWorkspace.shared.runningApplications.contains { $0.localizedName == name }
    }

    @discardableResult
    private func runScript(_ source: String) -> String? {
        var error: NSDictionary?
        let result = NSAppleScript(source: source)?.executeAndReturnError(&error)
        return error == nil ? (result?.stringValue ?? "") : nil
    }

    /// True when some process is currently sending audio to the default output device.
    nonisolated static func isOutputRunning() -> Bool {
        var device = AudioObjectID(0)
        var size = UInt32(MemoryLayout<AudioObjectID>.size)
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &device) == noErr
        else { return false }

        var running: UInt32 = 0
        size = UInt32(MemoryLayout<UInt32>.size)
        address.mSelector = kAudioDevicePropertyDeviceIsRunningSomewhere
        guard AudioObjectGetPropertyData(device, &address, 0, nil, &size, &running) == noErr else { return false }
        return running != 0
    }

    /// Simulates the keyboard's play/pause media key (needs Accessibility permission).
    static func postPlayPauseKey() {
        let playKey = 16 // NX_KEYTYPE_PLAY
        for down in [true, false] {
            let flags = NSEvent.ModifierFlags(rawValue: down ? 0xA00 : 0xB00)
            let data1 = (playKey << 16) | ((down ? 0xA : 0xB) << 8)
            let event = NSEvent.otherEvent(
                with: .systemDefined, location: .zero, modifierFlags: flags,
                timestamp: 0, windowNumber: 0, context: nil,
                subtype: 8, data1: data1, data2: -1)
            event?.cgEvent?.post(tap: .cghidEventTap)
        }
    }
}
