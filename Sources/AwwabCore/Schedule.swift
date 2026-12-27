import Foundation

/// Something the overlay should show (and maybe play) at a given moment.
public enum SalahEventKind: Equatable, Sendable {
    case beforeAdhan(Prayer)
    case adhan(Prayer)
    case iqama(Prayer)
    case afterPrayerAdhkar(Prayer)
    case morningAdhkar
    case eveningAdhkar
    /// The prayer's time is about to run out.
    case prayerReminder(Prayer)
}

public struct SalahEvent: Equatable, Sendable {
    public let kind: SalahEventKind
    public let date: Date
}

public struct ScheduleSettings: Codable, Equatable, Sendable {
    /// Minutes between adhan and iqama, per prayer; Maghrib is the shortest.
    public static let defaultIqamaDelay: [Prayer: Int] = [.fajr: 15, .dhuhr: 10, .asr: 10, .maghrib: 7, .isha: 10]
    public var iqamaDelay = ScheduleSettings.defaultIqamaDelay
    /// The iqama sounds and its countdown appears this many minutes before the iqama, so there is
    /// time to get up; never before the adhan has had a few minutes.
    public var iqamaHeadsUp = 5
    public var minutesAfterAdhanBeforeIqamaAlert = 3
    /// Post-prayer adhkar appear this long after the adhan.
    public var adhkarDelay = 30
    /// Morning adhkar follow Fajr's post-prayer adhkar; evening adhkar follow Maghrib's.
    public var morningAfterFajr = 45
    public var eveningAfterMaghrib = 45
    /// A silent heads-up this long before each adhan; 0 turns it off.
    public var minutesBeforeAdhan = 0
    /// A reminder this long before a prayer's time runs out, for a prayer not marked as prayed;
    /// 0 turns it off.
    public static let defaultReminderMinutes = 8
    public var reminderMinutes = ScheduleSettings.defaultReminderMinutes

    public init() {}
}

public struct SalahSchedule: Sendable {
    public let calculator: PrayerCalculator
    public let settings: ScheduleSettings

    public init(calculator: PrayerCalculator, settings: ScheduleSettings) {
        self.calculator = calculator
        self.settings = settings
    }

    public func events(on date: Date) -> [SalahEvent] {
        let t = calculator.times(for: date)
        func plus(_ d: Date, _ minutes: Int) -> Date { d.addingTimeInterval(Double(minutes) * 60) }

        var events: [SalahEvent] = []
        for p in Prayer.allCases {
            let adhan = t.time(of: p)
            if settings.minutesBeforeAdhan > 0 {
                events.append(SalahEvent(kind: .beforeAdhan(p), date: plus(adhan, -settings.minutesBeforeAdhan)))
            }
            events.append(SalahEvent(kind: .adhan(p), date: adhan))
            let iqama = plus(adhan, settings.iqamaDelay[p] ?? 10)
            let alert = max(plus(iqama, -settings.iqamaHeadsUp), plus(adhan, settings.minutesAfterAdhanBeforeIqamaAlert))
            events.append(SalahEvent(kind: .iqama(p), date: min(alert, iqama)))
            events.append(SalahEvent(kind: .afterPrayerAdhkar(p), date: plus(adhan, settings.adhkarDelay)))
        }
        if settings.reminderMinutes > 0 {
            // Fajr ends at sunrise and Isha at the next Fajr (so this day's Fajr carries the reminder
            // for last night's Isha); the others end at the next adhan.
            let ends: [(Prayer, Date)] = [(.isha, t.fajr), (.fajr, t.sunrise), (.dhuhr, t.asr), (.asr, t.maghrib), (.maghrib, t.isha)]
            for (p, end) in ends {
                events.append(SalahEvent(kind: .prayerReminder(p), date: plus(end, -settings.reminderMinutes)))
            }
        }
        events.append(SalahEvent(kind: .morningAdhkar, date: plus(t.fajr, settings.morningAfterFajr)))
        events.append(SalahEvent(kind: .eveningAdhkar, date: plus(t.maghrib, settings.eveningAfterMaghrib)))
        return events.sorted { $0.date < $1.date }
    }

    /// The first event strictly after `now`, looking into tomorrow if needed.
    public func nextEvent(after now: Date) -> SalahEvent? {
        let tomorrow = now.addingTimeInterval(86400)
        return (events(on: now) + events(on: tomorrow)).first { $0.date > now }
    }

    /// The prayer whose adhan has gone and whose iqama has not, if any.
    public func iqamaWindow(at now: Date) -> (prayer: Prayer, adhan: Date, iqama: Date)? {
        let t = calculator.times(for: now)
        for p in Prayer.allCases {
            let adhan = t.time(of: p)
            let iqama = adhan.addingTimeInterval(Double(settings.iqamaDelay[p] ?? 10) * 60)
            if adhan <= now, now < iqama { return (p, adhan, iqama) }
        }
        return nil
    }

    /// What a reminder at `date` is about: the adhan it belongs to, when that prayer's time ends and
    /// what ends it ("الشروق" or the next adhan).
    public func reminderTarget(_ p: Prayer, at date: Date) -> (adhan: Date, until: Date, ends: String) {
        let today = calculator.times(for: date).time(of: p)
        let adhan = today <= date ? today : calculator.times(for: date.addingTimeInterval(-86400)).time(of: p)
        let until = date.addingTimeInterval(Double(settings.reminderMinutes) * 60)
        let ends = switch p {
        case .fajr: "الشروق"
        case .dhuhr: "أذان العصر"
        case .asr: "أذان المغرب"
        case .maghrib: "أذان العشاء"
        case .isha: "أذان الفجر"
        }
        return (adhan, until, ends)
    }

    /// Next adhan after `now` (for the menu-bar countdown).
    public func nextAdhan(after now: Date) -> (Prayer, Date)? {
        let tomorrow = now.addingTimeInterval(86400)
        for day in [now, tomorrow] {
            let t = calculator.times(for: day)
            if let p = Prayer.allCases.first(where: { t.time(of: $0) > now }) { return (p, t.time(of: p)) }
        }
        return nil
    }
}
