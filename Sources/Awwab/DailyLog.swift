import Foundation
import AwwabCore

/// What was counted and prayed today. It starts empty every day.
@MainActor
final class DailyLog: ObservableObject {
    private struct Day: Codable {
        var day = ""
        /// "morning/75" → how many times it was said.
        var said: [String: Int] = [:]
        var prayed: Set<String> = []
    }

    private static let key = "dailyLog"
    @Published private var today: Day

    init() {
        let saved = UserDefaults.standard.data(forKey: Self.key).flatMap { try? JSONDecoder().decode(Day.self, from: $0) }
        today = saved ?? Day()
    }

    private static func stamp() -> String {
        let c = Calendar(identifier: .gregorian).dateComponents([.year, .month, .day], from: Date())
        return "\(c.year!)-\(c.month!)-\(c.day!)"
    }

    /// Reads ignore yesterday's record; the first write of the day replaces it.
    private var current: Day { today.day == Self.stamp() ? today : Day(day: Self.stamp()) }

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

    func togglePrayed(_ p: Prayer) {
        change { if $0.prayed.remove(p.rawValue) == nil { $0.prayed.insert(p.rawValue) } }
    }
}
