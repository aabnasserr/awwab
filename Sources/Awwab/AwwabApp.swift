import AppKit
import AwwabCore
import SwiftUI

@main
struct AwwabApp: App {
    @NSApplicationDelegateAdaptor private var delegate: AppDelegate

    var body: some Scene {
        MenuBarExtra {
            MenuContent().environmentObject(delegate.model).environmentObject(delegate.model.log)
        } label: {
            MenuLabel().environmentObject(delegate.model)
        }
        Settings {
            SettingsView().environmentObject(delegate.model).environmentObject(delegate.model.library)
        }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let model = AppModel()
    private var overlay: OverlayWindowController?
    private var sidePanel: SidePanelController?
    private var hotKey: HotKey?

    func applicationDidFinishLaunching(_ notification: Notification) {
        overlay = OverlayWindowController(model: model)
        sidePanel = SidePanelController(model: model)
        hotKey = HotKey { [weak self] in self?.model.toggleAdhkar() }
        model.start()
        // `--demo peek|adhan|iqama|adhkar` shows a pill right away (silent), for checking the window.
        if let i = CommandLine.arguments.firstIndex(of: "--demo"), i + 1 < CommandLine.arguments.count {
            let name = CommandLine.arguments[i + 1]
            if name.hasPrefix("panel-") {
                model.openAdhkar(AdhkarSet(rawValue: String(name.dropFirst(6))))
                for _ in 0..<5 { model.sayCurrentDhikr() }
            } else {
                model.preview(previewStates()[name] ?? .peek)
            }
        }
    }
}

extension AppDelegate {
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        model.showFromOutside()
        return false
    }
}

private struct MenuLabel: View {
    @EnvironmentObject var model: AppModel
    @AppStorage("menuBarStyle") private var style = MenuBarStyle.time.rawValue

    var body: some View {
        Image(nsImage: AppMark.menuBar)
        if let (p, date) = model.nextAdhan {
            switch MenuBarStyle(rawValue: style) ?? .time {
            case .time:
                Text("\(p.arabicName(on: date)) \(ArabicDates.time(date))")
            case .countdown:
                Text("\(p.arabicName(on: date)) بعد \(ArabicDates.duration(minutes: Int((date.timeIntervalSince(model.now) / 60).rounded(.up))))")
            case .icon:
                EmptyView()
            }
        }
    }
}

/// What the menu bar shows next to the icon (Settings → المظهر).
enum MenuBarStyle: String, CaseIterable {
    case time, countdown, icon

    var title: String {
        switch self {
        case .time: "وقت الصلاة الجاية"
        case .countdown: "باقي قد إيه"
        case .icon: "الأيقونة بس"
        }
    }
}

/// Native menu: today's times and test actions.
private struct MenuContent: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var log: DailyLog

    var body: some View {
        let now = model.now
        let t = model.todayTimes
        Text("\(ArabicDates.weekday(now)) — \(ArabicDates.hijri(now, dayOffset: model.hijriOffset))")
        Text(model.placeName)
        if let note = Occasions.note(on: now, hijriDayOffset: model.hijriOffset) { Text(note) }
        Divider()
        Menu("الأذكار") {
            ForEach(AdhkarSet.allCases, id: \.self) { set in
                Button(set.title) { model.openAdhkar(set) }
            }
        }
        let due = Prayer.allCases.filter { t.time(of: $0) <= now }
        if !due.isEmpty {
            Menu("\u{200F}صلّيت (\(ArabicDates.digits(due.filter(log.prayed).count)) من \(ArabicDates.digits(due.count)))") {
                ForEach(due, id: \.self) { p in
                    Toggle(p.arabicName(on: now), isOn: Binding(get: { log.prayed(p) }, set: { done in
                        if done { model.markPrayed(PrayerTime(prayer: p, adhan: t.time(of: p))) } else { log.togglePrayed(p) }
                    }))
                }
            }
        }
        Divider()
        ForEach(Prayer.allCases, id: \.self) { p in
            Text("\(p.arabicName(on: now))  \(ArabicDates.time(t.time(of: p)))")
        }
        Text("الشروق  \(ArabicDates.time(t.sunrise))")
        Divider()
        Menu("تجربة") {
            ForEach(Prayer.allCases, id: \.self) { p in
                Button("أذان \(p.arabicName)") { model.fire(.adhan(p)) }
            }
            Button("الإقامة") { model.fire(.iqama(.dhuhr)) }
            Button("تذكير «لسه ما صلّيتش»") { model.tryReminder() }
            Button("أذكار بعد الصلاة") { model.fire(.afterPrayerAdhkar(.dhuhr)) }
            Button("أذكار الصباح") { model.fire(.morningAdhkar) }
            Button("أذكار المساء") { model.fire(.eveningAdhkar) }
        }
        SettingsLink { Text("الإعدادات…") }
        Button("خروج") { NSApp.terminate(nil) }
    }
}

extension AppDelegate {
    /// One sample of each state, built around the next prayer.
    func previewStates() -> [String: OverlayState] {
        let now = Date()
        let (p, adhan) = model.nextAdhan ?? (.asr, now)
        let iqama = model.iqamaTime(for: p, adhan: adhan)
        return [
            "peek": .peek,
            "upcoming": .upcoming(p, adhan: adhan),
            "adhan": .adhan(p, adhan: adhan, iqama: iqama),
            "iqama": .iqama(p, adhan: adhan, iqama: now.addingTimeInterval(118)),
            "reminder": .reminder(PrayerTime(prayer: .dhuhr, adhan: model.todayTimes.dhuhr), until: now.addingTimeInterval(472), ends: "أذان العصر"),
            "adhkar-after": .adhkar(.afterPrayer, shownAt: now, after: PrayerTime(prayer: .dhuhr, adhan: model.todayTimes.dhuhr)),
            "adhkar-morning": .adhkar(.morning, shownAt: now),
            "adhkar-evening": .adhkar(.evening, shownAt: now),
        ]
    }

}
