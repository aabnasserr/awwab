import Foundation

/// Arabic date strings shown on the overlay: day name, Hijri date, Gregorian date, times.
public enum ArabicDates {
    private static let arabic = Locale(identifier: "ar_EG")

    /// e.g. "١٥ جمادى الآخرة ١٤٤٨ هـ". `dayOffset` corrects for local moon sighting.
    public static func hijri(_ date: Date, dayOffset: Int = 0) -> String {
        let shifted = date.addingTimeInterval(Double(dayOffset) * 86400)
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .islamicUmmAlQura)
        f.locale = arabic
        f.dateFormat = "d MMMM y"
        return f.string(from: shifted) + " هـ"
    }

    public static func hijriYear(_ date: Date, dayOffset: Int = 0) -> String {
        let shifted = date.addingTimeInterval(Double(dayOffset) * 86400)
        let f = DateFormatter()
        f.calendar = Calendar(identifier: .islamicUmmAlQura)
        f.locale = arabic
        f.dateFormat = "y"
        return f.string(from: shifted)
    }

    /// e.g. "الأحد"
    public static func weekday(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = arabic
        f.dateFormat = "EEEE"
        return f.string(from: date)
    }

    /// e.g. "٦ ديسمبر ٢٠٢٦"
    public static func gregorian(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = arabic
        f.dateFormat = "d MMMM y"
        return f.string(from: date)
    }

    /// e.g. "٥:١٢ م"
    public static func time(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = arabic
        f.dateFormat = "h:mm a"
        return f.string(from: date)
    }

    /// e.g. ("٥:١٢", "م"), for showing the period smaller than the clock.
    public static func timeParts(_ date: Date) -> (clock: String, period: String) {
        let f = DateFormatter()
        f.locale = arabic
        f.dateFormat = "h:mm"
        let clock = f.string(from: date)
        f.dateFormat = "a"
        return (clock, f.string(from: date))
    }

    /// "+٣" / "−٣" / "٠", kept in that order inside right-to-left text.
    public static func signed(_ n: Int) -> String {
        n == 0 ? digits(0) : "\u{2066}\(n > 0 ? "+" : "−")\(digits(abs(n)))\u{2069}"
    }

    public static func digits(_ n: Int, pad: Int = 0) -> String {
        let s = String(n)
        let padded = String(repeating: "0", count: max(0, pad - s.count)) + s
        return String(padded.map { c in c.wholeNumberValue.map { Character("٠١٢٣٤٥٦٧٨٩".map(String.init)[$0]) } ?? c })
    }

    /// e.g. "ساعة و ٢ دقيقة" / "ساعتين" / "١٥ دقيقة".
    public static func duration(minutes total: Int) -> String {
        let h = total / 60, m = total % 60
        func hours(_ n: Int) -> String {
            switch n {
            case 1: "ساعة"
            case 2: "ساعتين"
            case 3...10: "\(digits(n)) ساعات"
            default: "\(digits(n)) ساعة"
            }
        }
        func minutes(_ n: Int) -> String {
            switch n {
            case 1: "دقيقة"
            case 2: "دقيقتين"
            case 3...10: "\(digits(n)) دقائق"
            default: "\(digits(n)) دقيقة"
            }
        }
        if h == 0 { return minutes(max(m, 1)) }
        if m == 0 { return hours(h) }
        return "\(hours(h)) و \(minutes(m))"
    }
}
