import Foundation
import AwwabCore

// Prints today's timetable and schedule: `salah-cli [lat lng]`
// or the phrase boundaries of an adhan file: `salah-cli phrases <file>`
let args = CommandLine.arguments
if args.count >= 3, args[1] == "phrases" {
    let ends = try AdhanAnalyzer.phraseEnds(of: URL(fileURLWithPath: args[2]))
    for (i, e) in ends.enumerated() { print(i + 1, String(format: "%.2fs", e)) }
    exit(0)
}
let coords = args.count >= 3
    ? Coordinates(latitude: Double(args[1]) ?? 30.0444, longitude: Double(args[2]) ?? 31.2357)
    : .cairo
let calc = PrayerCalculator(coordinates: coords, method: Places.method(args.count > 3 ? args[3] : "auto", at: coords))
let now = Date()
let t = calc.times(for: now)

print("\(ArabicDates.weekday(now)) — \(ArabicDates.hijri(now)) — \(ArabicDates.gregorian(now))")
for p in Prayer.allCases {
    print(p.arabicName(on: now).padding(toLength: 8, withPad: " ", startingAt: 0), ArabicDates.time(t.time(of: p)))
}
print("الشروق  ", ArabicDates.time(t.sunrise))
print("---")
for e in SalahSchedule(calculator: calc, settings: ScheduleSettings()).events(on: now) {
    print(ArabicDates.time(e.date), e.kind)
}
