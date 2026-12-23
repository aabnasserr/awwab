import Foundation

/// A recording the app downloads from archive.org; the repository and the app carry none of them.
public struct Recording: Decodable, Sendable, Identifiable, Hashable {
    public let id: String
    public let name: String
    public let place: String
    public let url: URL
    public let sha256: String
    /// Seconds until the second "أشهد أن محمدًا رسول الله" ends, where a shortened adhan stops.
    public let shahadaEnd: Double
}

public enum Muezzins {
    private struct File: Decodable { let muezzins: [Recording]; let fajr: Recording; let iqama: Recording }
    private static let file = AppData.load("muezzins", as: File.self)

    public static var all: [Recording] { file.muezzins }
    /// Has "الصلاة خير من النوم"; used at Fajr when the adhan plays in full.
    public static var fajr: Recording { file.fajr }
    public static var iqama: Recording { file.iqama }
}
