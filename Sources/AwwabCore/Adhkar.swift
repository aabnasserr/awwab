import Foundation

/// One dhikr from adhkar.json (built and checked by data/build_adhkar.py).
public struct Dhikr: Identifiable, Decodable, Sendable, Equatable {
    public let id: String
    /// Its number in Hisn al-Muslim.
    public let hisn: Int
    public let sets: [AdhkarSet]
    /// "آية الكرسي", "سيد الاستغفار"… or empty.
    public let title: String
    public let text: String
    public let count: Int
    public let quran: Bool
    /// What the hadith says about saying it, or empty.
    public let virtue: String
    public let note: String
    public let source: String
    /// Hadith scholars disagree about its chain, although it is in Hisn al-Muslim.
    public let disputed: Bool

    /// The same number in Hisn al-Muslim on sunnah.com, to read the hadith itself.
    public var link: URL { URL(string: "https://sunnah.com/hisn:\(hisn)")! }
}

public enum AdhkarSet: String, CaseIterable, Decodable, Sendable {
    case morning, evening, afterPrayer, sleep

    public var title: String {
        switch self {
        case .morning: "أذكار الصباح"
        case .evening: "أذكار المساء"
        case .afterPrayer: "أذكار بعد الصلاة"
        case .sleep: "أذكار النوم"
        }
    }

    public var shortTitle: String {
        switch self {
        case .morning: "الصباح"
        case .evening: "المساء"
        case .afterPrayer: "بعد الصلاة"
        case .sleep: "النوم"
        }
    }

    public var items: [Dhikr] { AdhkarLibrary.items.filter { $0.sets.contains(self) } }

    /// One short dhikr for the reminder pill (it shows a reminder, not the whole set).
    public func reminderDhikr(seed: Int = Int(Date().timeIntervalSince1970 / 60)) -> Dhikr {
        let pool = items.filter { $0.text.count <= 80 && !$0.quran && !$0.disputed }
        return pool[abs(seed) % pool.count]
    }
}

public enum AdhkarLibrary {
    private struct File: Decodable { let items: [Dhikr] }

    /// adhkar.json ships inside the app, so the adhkar work offline.
    public static let items = AppData.load("adhkar", as: File.self).items
}
