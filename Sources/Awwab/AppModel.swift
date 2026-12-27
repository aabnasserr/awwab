import AppKit
import AwwabCore
import SwiftUI

/// What the top-of-screen overlay is showing; nil means it is hidden.
enum OverlayState: Equatable {
    case adhan(Prayer, adhan: Date, iqama: Date)
    case iqama(Prayer, adhan: Date, iqama: Date)
    /// `after` is the prayer they follow, so it can be marked as prayed.
    case adhkar(AdhkarSet, shownAt: Date, after: PrayerTime? = nil)
    /// The prayer's time ends at `until` and it isn't marked as prayed.
    case reminder(PrayerTime, until: Date, ends: String)
    /// The optional heads-up some minutes before the adhan.
    case upcoming(Prayer, adhan: Date)
    /// Mouse pushed to the top edge: next prayer and today's times.
    case peek
}

/// A prayer on a certain day.
struct PrayerTime: Equatable {
    let prayer: Prayer
    let adhan: Date
    var name: String { prayer.arabicName(on: adhan) }
}

@MainActor
final class AppModel: ObservableObject {
    /// Where the Mac says it is.
    @Published private var located: (Coordinates, String)?
    @Published private(set) var overlay: OverlayState?
    @Published private(set) var now = Date()
    @Published private(set) var listeningTo: String?
    /// The adhkar panel on the side of the screen; nil while it is closed.
    @Published var sidePanel: AdhkarSet? {
        didSet { if let sidePanel { lastAdhkarSet = sidePanel } }
    }
    /// Keeps the panel's content while it slides away.
    private(set) var lastAdhkarSet = AdhkarSet.morning
    let log = DailyLog()
    let library = AdhanLibrary()

    @AppStorage("fullAdhan") var fullAdhan = false
    /// Phrases from the first takbir through the second "أشهد أن محمدًا رسول الله".
    @AppStorage("shahadaPhrases") var shahadaPhrases = 6
    @AppStorage("adhanVolume") var adhanVolume = 0.9
    @AppStorage("hijriOffset") var hijriOffset = 0
    /// Adhan and iqama always come out of the Mac's own speakers, not headphones.
    @AppStorage("builtInSpeakers") var builtInSpeakers = true
    @AppStorage("reminderMinutes") var reminderMinutes = ScheduleSettings.defaultReminderMinutes
    /// A peek opened by starting the app again stays at least until then.
    private(set) var holdPeekUntil = Date.distantPast

    private let adhanPlayer = AdhanPlayer()
    private let pauser = MediaPauser()
    private let location = LocationProvider()
    private var tick: Timer?
    private var hideWork: DispatchWorkItem?
    /// Events up to this date have been handled.
    private var handledThrough = Date()

    init() {
        located = LocationProvider.cached
        // Settings write straight to UserDefaults; redraw the times when they change.
        NotificationCenter.default.addObserver(forName: UserDefaults.didChangeNotification, object: nil, queue: .main) { [weak self] _ in
            Task { @MainActor in self?.objectWillChange.send() }
        }
    }

    /// The city picked in Settings; nil while the place comes from the Mac.
    private var pickedCity: City? {
        guard UserDefaults.standard.bool(forKey: "manualPlace") else { return nil }
        let name = UserDefaults.standard.string(forKey: "city")
        return Places.cities.first { $0.name == name } ?? Places.cities[0]
    }

    var coordinates: Coordinates { pickedCity?.coordinates ?? located?.0 ?? .cairo }
    var placeName: String { pickedCity?.name ?? located?.1 ?? "القاهرة" }
    var locationDenied: Bool { location.denied }

    var method: CalculationMethod {
        Places.method(UserDefaults.standard.string(forKey: "method") ?? "auto", at: coordinates)
    }

    /// Minutes added to each prayer, when the user chose to adjust the times.
    private var adjustments: [Prayer: Int] {
        guard UserDefaults.standard.bool(forKey: "adjustTimes") else { return [:] }
        return Dictionary(uniqueKeysWithValues: Prayer.allCases.map {
            ($0, UserDefaults.standard.integer(forKey: "adjust.\($0.rawValue)"))
        })
    }

    /// Iqama delays come from Settings (keys "iqama.fajr" …), falling back to the defaults.
    private var settings: ScheduleSettings {
        var s = ScheduleSettings()
        for p in Prayer.allCases {
            if let minutes = UserDefaults.standard.object(forKey: "iqama.\(p.rawValue)") as? Int { s.iqamaDelay[p] = minutes }
        }
        s.minutesBeforeAdhan = UserDefaults.standard.integer(forKey: "minutesBeforeAdhan")
        s.reminderMinutes = reminderMinutes
        return s
    }

    var schedule: SalahSchedule {
        SalahSchedule(calculator: PrayerCalculator(coordinates: coordinates, method: method, adjustments: adjustments), settings: settings)
    }

    var todayTimes: DayTimes { schedule.calculator.times(for: now) }

    func iqamaTime(for prayer: Prayer, adhan: Date) -> Date {
        adhan.addingTimeInterval(Double(settings.iqamaDelay[prayer] ?? 10) * 60)
    }

    func start() {
        // `--demo` is for looking only, so it asks for nothing.
        if !CommandLine.arguments.contains("--demo") {
            refreshLocation()
            library.prepare(now: true)
        }
        tick = Timer.scheduledTimer(withTimeInterval: 10, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkEvents() }
        }
        // After sleep, still fire anything that came due in the last two minutes.
        NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.didWakeNotification, object: nil, queue: .main
        ) { [weak self] _ in
            Task { @MainActor in
                guard let self else { return }
                self.handledThrough = max(self.handledThrough, Date().addingTimeInterval(-120))
                self.checkEvents()
            }
        }
    }

    func refreshLocation() {
        guard pickedCity == nil else { return }
        location.request { [weak self] coords, place in
            self?.located = (coords, place ?? Places.nearest(to: coords).city.name)
        }
    }

    private func checkEvents() {
        now = Date()
        if !CommandLine.arguments.contains("--demo") { library.prepare() }
        while let next = schedule.nextEvent(after: handledThrough), next.date <= now {
            handledThrough = next.date
            fire(next.kind, at: next.date)
        }
    }

    func fire(_ kind: SalahEventKind, at date: Date = Date()) {
        switch kind {
        case .adhan(let p):
            let adhan = todayTimes.time(of: p)
            show(.adhan(p, adhan: adhan, iqama: iqamaTime(for: p, adhan: adhan)), for: nil)
            playAdhan(for: p)
        case .iqama(let p):
            // Fires five minutes before the iqama: the iqama sounds and the pill counts down to it.
            let adhan = todayTimes.time(of: p)
            let iqama = iqamaTime(for: p, adhan: adhan)
            show(.iqama(p, adhan: adhan, iqama: iqama), for: max(0, iqama.timeIntervalSinceNow) + 30)
            playIqama()
        case .beforeAdhan(let p):
            // The reminder already counts down to this adhan.
            if case .reminder = overlay { break }
            show(.upcoming(p, adhan: schedule.nextAdhan(after: now)?.1 ?? todayTimes.time(of: p)), for: 30)
        // Adhkar are a short reminder, not the whole set.
        case .afterPrayerAdhkar(let p):
            // Each prayer gets its own count, unless they are being read right now.
            if sidePanel != .afterPrayer { log.restart(.afterPrayer) }
            show(.adhkar(.afterPrayer, shownAt: Date(), after: PrayerTime(prayer: p, adhan: todayTimes.time(of: p))), for: 60)
        case .prayerReminder(let p):
            // Nothing gets in the way of the adhan or the iqama.
            switch overlay {
            case .adhan, .iqama: return
            default: break
            }
            let target = schedule.reminderTarget(p, at: date)
            if !log.prayed(p, adhan: target.adhan) { remind(p, target) }
        case .morningAdhkar:
            show(.adhkar(.morning, shownAt: Date()), for: 60)
        case .eveningAdhkar:
            show(.adhkar(.evening, shownAt: Date()), for: 60)
        }
    }

    private func remind(_ p: Prayer, _ target: (adhan: Date, until: Date, ends: String)) {
        show(.reminder(PrayerTime(prayer: p, adhan: target.adhan), until: target.until, ends: target.ends),
             for: max(30, target.until.timeIntervalSinceNow))
        playChime()
    }

    /// Menu → تجربة: the reminder for the last prayer, prayed or not.
    func tryReminder() {
        let p = Prayer.allCases.last { todayTimes.time(of: $0) <= now } ?? .isha
        remind(p, schedule.reminderTarget(p, at: Date()))
        scheduleHide(after: 40)
    }

    func playChime() {
        listeningTo = nil
        adhanPlayer.playChime(volume: Float(adhanVolume), builtInSpeakers: builtInSpeakers)
    }

    func markPrayed(_ t: PrayerTime) {
        withAnimation(DS.spring) { log.markPrayed(t.prayer, adhan: t.adhan) }
        if case .reminder(t, _, _) = overlay { dismissOverlay() }
    }

    private func playAdhan(for prayer: Prayer) {
        listeningTo = nil
        Task {
            await pauser.pauseOthers()
            let adhan = library.adhan(for: prayer)
            let stopAt = fullAdhan ? nil : adhan.flatMap { $0.stopAt ?? adhanPlayer.shahadaEnd(of: $0.file, phrases: shahadaPhrases) }
            adhanPlayer.playAdhan(adhan?.file, stopAt: stopAt, volume: Float(adhanVolume), builtInSpeakers: builtInSpeakers) { [weak self] in
                guard let self else { return }
                self.pauser.resumeOthers()
                if case .adhan(prayer, _, _) = self.overlay { self.scheduleHide(after: 20) }
            }
        }
    }

    private func playIqama() {
        listeningTo = nil
        Task {
            await pauser.pauseOthers()
            adhanPlayer.playIqama(AdhanLibrary.file(Muezzins.iqama.id), volume: Float(adhanVolume), builtInSpeakers: builtInSpeakers) { [weak self] in
                self?.pauser.resumeOthers()
            }
        }
    }

    /// Settings → الأذان: hear a muezzin before choosing. Downloads the recording first if needed.
    func listen(to r: Recording) {
        stopListening()
        listeningTo = r.id
        Task {
            guard await library.download(r), listeningTo == r.id else {
                if listeningTo == r.id { listeningTo = nil }
                return
            }
            adhanPlayer.playAdhan(AdhanLibrary.file(r.id), stopAt: r.shahadaEnd, volume: Float(adhanVolume),
                                  builtInSpeakers: builtInSpeakers) { [weak self] in self?.listeningTo = nil }
        }
    }

    func stopListening() {
        guard listeningTo != nil else { return }
        listeningTo = nil
        adhanPlayer.stop()
    }

    func stopAdhan() {
        adhanPlayer.stop()
        pauser.resumeOthers()
        dismissOverlay()
    }

    private func show(_ state: OverlayState, for seconds: TimeInterval?) {
        hideWork?.cancel()
        withAnimation(DS.spring) { overlay = state }
        if let seconds { scheduleHide(after: seconds) }
    }

    private func scheduleHide(after seconds: TimeInterval) {
        hideWork?.cancel()
        let work = DispatchWorkItem { [weak self] in self?.dismissOverlay() }
        hideWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds, execute: work)
    }

    /// Hover peek never replaces a prayer-time overlay.
    func beginPeek() {
        guard overlay == nil else { return }
        now = Date()
        withAnimation(DS.spring) { overlay = .peek }
    }

    /// Opening the app while it runs shows the panel for a while.
    func showFromOutside() {
        holdPeekUntil = Date().addingTimeInterval(8)
        beginPeek()
    }

    func endPeek() {
        guard overlay == .peek else { return }
        withAnimation(DS.spring) { overlay = nil }
    }

    // MARK: Adhkar panel

    /// Morning adhkar from Fajr, evening adhkar from Asr.
    var currentAdhkarSet: AdhkarSet {
        let t = todayTimes
        return now >= t.fajr && now < t.asr ? .morning : .evening
    }

    func adhkar(in set: AdhkarSet) -> [Dhikr] {
        let hideDisputed = UserDefaults.standard.bool(forKey: "hideDisputed")
        return set.items.filter { !hideDisputed || !$0.disputed }
    }

    func openAdhkar(_ set: AdhkarSet? = nil) {
        now = Date()
        sidePanel = set ?? currentAdhkarSet
    }

    func toggleAdhkar() {
        if sidePanel == nil { openAdhkar() } else { sidePanel = nil }
    }

    /// Space in the panel: counts the first dhikr that isn't finished.
    func sayCurrentDhikr() {
        guard let set = sidePanel, let d = adhkar(in: set).first(where: { log.remaining($0, in: set) > 0 }) else { return }
        withAnimation(DS.spring) { log.say(d, in: set) }
    }

    /// Sets the overlay without sound or timers (for `--render-previews`).
    func preview(_ state: OverlayState) { overlay = state }

    func dismissOverlay() {
        hideWork?.cancel()
        withAnimation(DS.spring) { overlay = nil }
    }

    /// Next adhan, for the menu-bar title.
    var nextAdhan: (Prayer, Date)? { schedule.nextAdhan(after: now) }
}
