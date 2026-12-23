import AwwabCore
import CryptoKit
import Foundation

/// The adhan and iqama files on this Mac: downloads what is missing, checks it, and says what to play.
@MainActor
final class AdhanLibrary: ObservableObject {
    /// The `muezzin` setting when the user picked their own file.
    static let custom = "custom"

    @Published private(set) var downloading: Set<String> = []
    @Published private(set) var failed: Set<String> = []
    private var lastTry = Date.distantPast

    static let folder: URL = {
        let url = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("Awwab/adhan", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }()

    var selected: String {
        get { UserDefaults.standard.string(forKey: "muezzin") ?? Muezzins.all[0].id }
        set { objectWillChange.send(); UserDefaults.standard.set(newValue, forKey: "muezzin") }
    }

    private var playsInFull: Bool { UserDefaults.standard.bool(forKey: "fullAdhan") }

    static func file(_ id: String) -> URL { folder.appendingPathComponent("\(id).mp3") }
    func has(_ id: String) -> Bool { FileManager.default.fileExists(atPath: Self.file(id).path) }

    /// Downloads whatever the current settings need; tries again every ten minutes while something is missing.
    func prepare(now: Bool = false) {
        guard now || lastTry.timeIntervalSinceNow < -600 else { return }
        lastTry = Date()
        var needed = Muezzins.all.filter { $0.id == selected } + [Muezzins.iqama]
        if playsInFull { needed.append(Muezzins.fajr) }
        for r in needed where !has(r.id) { Task { await download(r) } }
    }

    /// True when the file is ready.
    @discardableResult
    func download(_ r: Recording) async -> Bool {
        if has(r.id) { return true }
        guard !downloading.contains(r.id) else { return false }
        downloading.insert(r.id)
        failed.remove(r.id)
        defer { downloading.remove(r.id) }
        do {
            let (temp, _) = try await URLSession.shared.download(from: r.url)
            let hash = SHA256.hash(data: try Data(contentsOf: temp)).map { String(format: "%02x", $0) }.joined()
            guard hash == r.sha256 else { throw URLError(.cannotDecodeContentData) }
            try FileManager.default.moveItem(at: temp, to: Self.file(r.id))
            return true
        } catch {
            failed.insert(r.id)
            return false
        }
    }

    func useOwnFile(_ url: URL) throws {
        let data = try Data(contentsOf: url)
        try data.write(to: Self.file(Self.custom), options: .atomic)
        selected = Self.custom
    }

    /// The chosen adhan, or any other one that is already here, so a prayer never passes in silence.
    /// `stopAt` is nil for a file of the user's own, which has to be analyzed.
    func adhan(for prayer: Prayer) -> (file: URL, stopAt: Double?)? {
        if prayer == .fajr, playsInFull, selected != Self.custom, has(Muezzins.fajr.id) {
            return (Self.file(Muezzins.fajr.id), Muezzins.fajr.shahadaEnd)
        }
        if selected == Self.custom, has(Self.custom) { return (Self.file(Self.custom), nil) }
        let ready = Muezzins.all.filter { has($0.id) }
        guard let r = ready.first(where: { $0.id == selected }) ?? ready.first else { return nil }
        return (Self.file(r.id), r.shahadaEnd)
    }
}
