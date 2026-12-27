import Foundation
import AwwabCore

/// What was counted and prayed today. It starts empty every day, except that yesterday's prayers
/// are kept so last night's Isha still counts before Fajr.
@MainActor
final class DailyLog: ObservableObject {
    private struct Day: Codable {
        var day = ""
        /// "morning/75" → how many times it was said.
        var said: [String: Int] = [:]
        var prayed: Set<String> = []
        /// Optional, so a record from before 3.1 can still be read.
        var yesterdayPrayed: Set<String>?
    }

    private static let key = "dailyLog"
    @Published private var today: Day

    init() {
        let saved = UserDefaults.standard.data(forKey: Self.key).flatMap { try? JSONDecoder().decode(Day.self, from: $0) }
        today = saved ?? Day()
    }

    private static func stamp(_ date: Date = Date()) -> String {
        let c = Calendar(identifier: .gregorian).dateComponents([.year, .month, .day], from: date)
        return "\(c.year!)-\(c.month!)-\(c.day!)"
    }

    /// Reads ignore yesterday's record; the first write of the day replaces it.
    private var current: Day {
        if today.day == Self.stamp() { return today }
        return Day(day: Self.stamp(), yesterdayPrayed: today.day == Self.yesterday ? today.prayed : nil)
    }

    private static var yesterday: String {
        stamp(Calendar.current.date(byAdding: .day, value: -1, to: Date()) ?? Date())
    }

    private func change(_ edit: (inout Day) -> Void) {
        var d = current
        edit(&d)
        today = d
        // `--demo` is for looking only: it never touches the real record.
        guard !CommandLine.arguments.contains("--demo") else { return }
        UserDefaults.standard.set(try? JSONEncoder().encode(d), forKey: Self.key)
    }

    // MARK: Adhkar

    func remaining(_ d: Dhikr, in set: AdhkarSet) -> Int {
        max(0, d.count - (current.said["\(set.rawValue)/\(d.id)"] ?? 0))
    }

    func say(_ d: Dhikr, in set: AdhkarSet) {
        guard remaining(d, in: set) > 0 else { return }
        change { $0.said["\(set.rawValue)/\(d.id)", default: 0] += 1 }
    }

    func finish(_ d: Dhikr, in set: AdhkarSet) {
        change { $0.said["\(set.rawValue)/\(d.id)"] = d.count }
    }

    func restart(_ d: Dhikr, in set: AdhkarSet) {
        change { $0.said["\(set.rawValue)/\(d.id)"] = nil }
    }

    func restart(_ set: AdhkarSet) {
        change { $0.said = $0.said.filter { !$0.key.hasPrefix(set.rawValue + "/") } }
    }

    // MARK: Prayers

    func prayed(_ p: Prayer) -> Bool { current.prayed.contains(p.rawValue) }
    var prayedCount: Int { current.prayed.count }

    /// The prayer whose adhan was at `adhan`, today's or yesterday's.
    func prayed(_ p: Prayer, adhan: Date) -> Bool {
        switch Self.stamp(adhan) {
        case Self.stamp(): prayed(p)
        case Self.yesterday: current.yesterdayPrayed?.contains(p.rawValue) ?? false
        default: false
        }
    }

    func markPrayed(_ p: Prayer, adhan: Date) {
        switch Self.stamp(adhan) {
        case Self.stamp(): change { $0.prayed.insert(p.rawValue) }
        case Self.yesterday: change { $0.yesterdayPrayed = ($0.yesterdayPrayed ?? []).union([p.rawValue]) }
        default: break
        }
    }

    func togglePrayed(_ p: Prayer) {
        change { if $0.prayed.remove(p.rawValue) == nil { $0.prayed.insert(p.rawValue) } }
    }
}
