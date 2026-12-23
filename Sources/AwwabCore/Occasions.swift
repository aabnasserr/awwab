import Foundation

/// The one line worth knowing today: a fast, an Eid, Friday, or how far Ramadan is.
public enum Occasions {
    public static func note(on date: Date, hijriDayOffset: Int = 0) -> String? {
        let today = hijri(date, hijriDayOffset), tomorrow = hijri(date.addingTimeInterval(86400), hijriDayOffset)
        let weekday = Calendar(identifier: .gregorian).component(.weekday, from: date)  // 1 = Sunday

        if let feast = feast(today) { return feast }
        if today.month == 9 { return "اليوم \(ArabicDates.digits(today.day)) من رمضان" }
        if let feast = feast(tomorrow) { return "بكرة \(feast)" }
        if tomorrow.month == 9, tomorrow.day == 1 { return "بكرة أول رمضان" }
        if let fast = notableFast(today) { return "النهارده \(fast)" }
        if let fast = notableFast(tomorrow) { return "بكرة \(fast)" }
        if weekday == 6 { return "الجمعة: سورة الكهف والصلاة على النبي ﷺ" }
        if canFast(today) {
            if (13...15).contains(today.day) { return "صيام الأيام البيض" }
            if weekday == 2 { return "الاثنين: صيام سنّة" }
            if weekday == 5 { return "الخميس: صيام سنّة" }
        }
        if canFast(tomorrow) {
            if tomorrow.day == 13 { return "بكرة أول الأيام البيض" }
            if weekday == 1 { return "بكرة الاثنين: صيام سنّة" }
            if weekday == 4 { return "بكرة الخميس: صيام سنّة" }
        }
        if let days = daysToRamadan(from: date, hijriDayOffset), days <= 90 {
            return switch days {
            case 2: "باقي يومين على رمضان"
            case 3...10: "باقي \(ArabicDates.digits(days)) أيام على رمضان"
            default: "باقي \(ArabicDates.digits(days)) يوم على رمضان"
            }
        }
        return nil
    }

    private static func hijri(_ date: Date, _ offset: Int) -> (month: Int, day: Int) {
        let c = Calendar(identifier: .islamicUmmAlQura)
            .dateComponents([.month, .day], from: date.addingTimeInterval(Double(offset) * 86400))
        return (c.month!, c.day!)
    }

    private static func feast(_ h: (month: Int, day: Int)) -> String? {
        switch (h.month, h.day) {
        case (10, 1): "عيد الفطر"
        case (12, 10): "عيد الأضحى"
        default: nil
        }
    }

    private static func notableFast(_ h: (month: Int, day: Int)) -> String? {
        switch (h.month, h.day) {
        case (12, 9): "يوم عرفة"
        case (1, 9): "تاسوعاء"
        case (1, 10): "عاشوراء"
        default: nil
        }
    }

    /// No fasting on the two Eids and the days of Tashreeq; Ramadan is not a voluntary fast.
    private static func canFast(_ h: (month: Int, day: Int)) -> Bool {
        !(h.month == 9 || (h.month == 10 && h.day == 1) || (h.month == 12 && (10...13).contains(h.day)))
    }

    private static func daysToRamadan(from date: Date, _ offset: Int) -> Int? {
        (1...355).first { n in
            let h = hijri(date.addingTimeInterval(Double(n) * 86400), offset)
            return h.month == 9 && h.day == 1
        }
    }
}

public enum Qibla {
    /// Degrees clockwise from true north to the Kaaba.
    public static func bearing(from c: Coordinates) -> Double {
        let rad = Double.pi / 180
        let lat = c.latitude * rad, kaaba = 21.4225 * rad, dLng = (39.8262 - c.longitude) * rad
        let y = sin(dLng), x = cos(lat) * tan(kaaba) - sin(lat) * cos(dLng)
        return (atan2(y, x) / rad + 360).truncatingRemainder(dividingBy: 360)
    }

    /// e.g. "١٣٦° جنوب شرق"
    public static func text(from c: Coordinates) -> String {
        let b = bearing(from: c)
        let names = ["شمال", "شمال شرق", "شرق", "جنوب شرق", "جنوب", "جنوب غرب", "غرب", "شمال غرب"]
        return "\(ArabicDates.digits(Int(b.rounded())))° \(names[Int((b / 45).rounded()) % 8])"
    }
}
