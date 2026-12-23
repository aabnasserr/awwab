import Foundation

public enum Prayer: String, CaseIterable, Codable, Sendable {
    case fajr, dhuhr, asr, maghrib, isha

    public var arabicName: String {
        switch self {
        case .fajr: "الفجر"
        case .dhuhr: "الظهر"
        case .asr: "العصر"
        case .maghrib: "المغرب"
        case .isha: "العشاء"
        }
    }

    /// Friday noon prayer is Jumu'ah.
    public func arabicName(on date: Date, calendar: Calendar = .current) -> String {
        if self == .dhuhr, calendar.component(.weekday, from: date) == 6 { return "الجمعة" }
        return arabicName
    }
}

public struct Coordinates: Codable, Equatable, Sendable {
    public var latitude: Double
    public var longitude: Double
    public init(latitude: Double, longitude: Double) {
        self.latitude = latitude
        self.longitude = longitude
    }
    public static let cairo = Coordinates(latitude: 30.0444, longitude: 31.2357)
}

public struct DayTimes: Sendable {
    public let date: Date
    public let fajr: Date
    public let sunrise: Date
    public let dhuhr: Date
    public let asr: Date
    public let maghrib: Date
    public let isha: Date

    public func time(of prayer: Prayer) -> Date {
        switch prayer {
        case .fajr: fajr
        case .dhuhr: dhuhr
        case .asr: asr
        case .maghrib: maghrib
        case .isha: isha
        }
    }
}

/// Astronomical prayer-time calculation (same model as praytimes.org).
public struct PrayerCalculator: Sendable {
    public var coordinates: Coordinates
    public var method: CalculationMethod
    public var timeZone: TimeZone
    /// Minutes the user adds to (or takes from) each prayer, to match their mosque.
    public var adjustments: [Prayer: Int]

    public init(coordinates: Coordinates, method: CalculationMethod, adjustments: [Prayer: Int] = [:],
                timeZone: TimeZone = .current) {
        self.adjustments = adjustments
        self.coordinates = coordinates
        self.method = method
        self.timeZone = timeZone
    }

    public func times(for date: Date) -> DayTimes {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = timeZone
        let c = cal.dateComponents([.year, .month, .day], from: date)
        let midnight = cal.startOfDay(for: date)
        let jd = julianDate(year: c.year!, month: c.month!, day: c.day!) - coordinates.longitude / (15 * 24)

        // Initial guesses in hours, refined twice.
        var t = (fajr: 5.0, sunrise: 6.0, dhuhr: 12.0, asr: 13.0, sunset: 18.0, isha: 18.0)
        for _ in 0..<2 {
            let p = (fajr: t.fajr / 24, sunrise: t.sunrise / 24, dhuhr: t.dhuhr / 24,
                     asr: t.asr / 24, sunset: t.sunset / 24, isha: t.isha / 24)
            t.fajr = sunAngleTime(jd, method.fajr, p.fajr, ccw: true)
            t.sunrise = sunAngleTime(jd, 0.833, p.sunrise, ccw: true)
            t.dhuhr = midDay(jd, p.dhuhr)
            t.asr = asrTime(jd, factor: 1, p.asr)
            t.sunset = sunAngleTime(jd, 0.833, p.sunset, ccw: false)
            t.isha = sunAngleTime(jd, method.isha, p.isha, ccw: false)
        }
        // Far north in summer the sun never gets that low: Fajr and Isha then take a share of the
        // night in proportion to their angle (the "angle-based" rule).
        let night = t.sunrise + 24 - t.sunset
        t.fajr = max(t.fajr, t.sunrise - night * method.fajr / 60)
        t.isha = min(t.isha < t.sunset ? t.isha + 24 : t.isha, t.sunset + night * method.isha / 60)
        if method.ishaMinutes > 0 { t.isha = t.sunset + Double(ishaMinutes(on: midnight)) / 60 }

        let offset = Double(timeZone.secondsFromGMT(for: midnight.addingTimeInterval(12 * 3600))) / 3600
        let shift = offset - coordinates.longitude / 15
        func at(_ hours: Double, _ prayer: Prayer?, plusMinutes extra: Double = 0) -> Date {
            // Round up to the next whole minute, like printed timetables.
            let secs = ((hours + shift) * 3600 + extra * 60).rounded(.up)
            let minute = (secs / 60).rounded(.up) * 60
            let adjustment = prayer.flatMap { adjustments[$0] } ?? 0
            return midnight.addingTimeInterval(minute + Double(adjustment) * 60)
        }
        return DayTimes(
            date: midnight,
            fajr: at(t.fajr, .fajr),
            sunrise: at(t.sunrise, nil),
            dhuhr: at(t.dhuhr, .dhuhr, plusMinutes: 1),
            asr: at(t.asr, .asr),
            maghrib: at(t.sunset, .maghrib),
            isha: at(t.isha, .isha)
        )
    }

    /// Umm al-Qura moves Isha from 90 to 120 minutes after Maghrib in Ramadan.
    private func ishaMinutes(on day: Date) -> Int {
        var hijri = Calendar(identifier: .islamicUmmAlQura)
        hijri.timeZone = timeZone
        return method.id == "makkah" && hijri.component(.month, from: day) == 9 ? 120 : method.ishaMinutes
    }

    // MARK: - Astronomy

    private func julianDate(year: Int, month: Int, day: Int) -> Double {
        var y = Double(year), m = Double(month)
        if m <= 2 { y -= 1; m += 12 }
        let a = floor(y / 100)
        let b = 2 - a + floor(a / 4)
        return floor(365.25 * (y + 4716)) + floor(30.6001 * (m + 1)) + Double(day) + b - 1524.5
    }

    private func sunPosition(_ jd: Double) -> (declination: Double, equation: Double) {
        let d = jd - 2451545.0
        let g = fixAngle(357.529 + 0.98560028 * d)
        let q = fixAngle(280.459 + 0.98564736 * d)
        let l = fixAngle(q + 1.915 * sin(rad(g)) + 0.020 * sin(rad(2 * g)))
        let e = 23.439 - 0.00000036 * d
        let ra = deg(atan2(cos(rad(e)) * sin(rad(l)), cos(rad(l)))) / 15
        let eqt = q / 15 - fixHour(ra)
        let decl = deg(asin(sin(rad(e)) * sin(rad(l))))
        return (decl, eqt)
    }

    private func midDay(_ jd: Double, _ portion: Double) -> Double {
        fixHour(12 - sunPosition(jd + portion).equation)
    }

    private func sunAngleTime(_ jd: Double, _ angle: Double, _ portion: Double, ccw: Bool) -> Double {
        let decl = sunPosition(jd + portion).declination
        let noon = midDay(jd, portion)
        let lat = coordinates.latitude
        let x = (-sin(rad(angle)) - sin(rad(decl)) * sin(rad(lat))) / (cos(rad(decl)) * cos(rad(lat)))
        let t = deg(acos(min(1, max(-1, x)))) / 15
        return noon + (ccw ? -t : t)
    }

    private func asrTime(_ jd: Double, factor: Double, _ portion: Double) -> Double {
        let decl = sunPosition(jd + portion).declination
        let angle = -deg(atan(1 / (factor + tan(rad(abs(coordinates.latitude - decl))))))
        return sunAngleTime(jd, angle, portion, ccw: false)
    }

    private func rad(_ d: Double) -> Double { d * .pi / 180 }
    private func deg(_ r: Double) -> Double { r * 180 / .pi }
    private func fixAngle(_ a: Double) -> Double { let r = a.truncatingRemainder(dividingBy: 360); return r < 0 ? r + 360 : r }
    private func fixHour(_ h: Double) -> Double { let r = h.truncatingRemainder(dividingBy: 24); return r < 0 ? r + 24 : r }
}
