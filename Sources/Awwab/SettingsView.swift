import AppKit
import AwwabCore
import ServiceManagement
import SwiftUI
import UniformTypeIdentifiers

struct SettingsView: View {
    var body: some View {
        TabView {
            TimesSettings().tabItem { Label("المواعيد", systemImage: "clock") }
            AdhanSettings().tabItem { Label("الأذان", systemImage: "speaker.wave.2") }
            AdhkarSettings().tabItem { Label("الأذكار", systemImage: "book") }
            GeneralSettings().tabItem { Label("عام", systemImage: "gearshape") }
        }
        .formStyle(.grouped)
        .frame(width: 480, height: 600)
        .environment(\.layoutDirection, .rightToLeft)
    }
}

// MARK: - Times

private struct TimesSettings: View {
    @EnvironmentObject var model: AppModel
    @AppStorage("manualPlace") private var manualPlace = false
    @AppStorage("city") private var city = Places.cities[0].name
    @AppStorage("method") private var method = "auto"
    @AppStorage("adjustTimes") private var adjustTimes = false
    @AppStorage("hijriOffset") private var hijriOffset = 0

    var body: some View {
        Form {
            Section("المكان") {
                Picker("المكان", selection: $manualPlace) {
                    Text("تلقائي").tag(false)
                    Text("أختاره بنفسي").tag(true)
                }
                .pickerStyle(.segmented)
                .onChange(of: manualPlace) { _, manual in if !manual { model.refreshLocation() } }
                if manualPlace {
                    Picker("المدينة", selection: $city) {
                        ForEach(Places.cities) { Text($0.name).tag($0.name) }
                    }
                } else {
                    LabeledContent("مكانك دلوقتي") {
                        Text(model.placeName)
                        Button("تحديث") { model.refreshLocation() }
                    }
                    if model.locationDenied {
                        Text("الماك مش سامح للتطبيق يعرف مكانك. اسمح له من إعدادات الخصوصية ← خدمات الموقع، أو اختار مدينتك بنفسك.")
                            .font(.footnote).foregroundStyle(.orange)
                    }
                }
                Picker("طريقة الحساب", selection: $method) {
                    Text("تلقائي (\(Places.method("auto", at: model.coordinates).name))").tag("auto")
                    ForEach(Places.methods) { Text($0.name).tag($0.id) }
                }
            }
            Section("أوقات الصلاة") {
                Picker("الأوقات", selection: $adjustTimes) {
                    Text("تلقائي").tag(false)
                    Text("أعدّلها بنفسي").tag(true)
                }
                .pickerStyle(.segmented)
                ForEach(Prayer.allCases, id: \.self) { AdhanRow(prayer: $0, editable: adjustTimes) }
                if adjustTimes {
                    Text("قدّم أو أخّر كل صلاة بالدقايق عشان تطابق مسجدك. الفرق بيفضل ثابت والوقت بيتغير لوحده كل يوم.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
            }
            Section("الإقامة بعد الأذان") {
                ForEach(Prayer.allCases, id: \.self) { IqamaRow(prayer: $0) }
                HStack {
                    Text("صوت الإقامة والعدّاد بيظهروا قبلها بـ ٥ دقايق.").font(.footnote).foregroundStyle(.secondary)
                    Spacer()
                    Button("رجّع الافتراضي") {
                        for p in Prayer.allCases { UserDefaults.standard.removeObject(forKey: "iqama.\(p.rawValue)") }
                    }
                }
            }
            Section("التاريخ الهجري") {
                Stepper("تعديل: \(ArabicDates.signed(hijriOffset)) يوم", value: $hijriOffset, in: -2...2)
            }
        }
    }
}

private struct AdhanRow: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    let editable: Bool
    @AppStorage private var minutes: Int

    init(prayer: Prayer, editable: Bool) {
        self.prayer = prayer
        self.editable = editable
        _minutes = AppStorage(wrappedValue: 0, "adjust.\(prayer.rawValue)")
    }

    var body: some View {
        LabeledContent(prayer.arabicName) {
            Text(ArabicDates.time(model.todayTimes.time(of: prayer))).monospacedDigit()
            if editable {
                Stepper(value: $minutes, in: -30...30) {
                    Text("\(ArabicDates.signed(minutes)) د").frame(width: 48)
                }
                .accessibilityLabel("تعديل \(prayer.arabicName)")
            }
        }
    }
}

private struct IqamaRow: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    @AppStorage private var minutes: Int

    init(prayer: Prayer) {
        self.prayer = prayer
        _minutes = AppStorage(wrappedValue: ScheduleSettings.defaultIqamaDelay[prayer] ?? 10, "iqama.\(prayer.rawValue)")
    }

    var body: some View {
        LabeledContent(prayer.arabicName) {
            Text(ArabicDates.time(model.iqamaTime(for: prayer, adhan: model.todayTimes.time(of: prayer)))).monospacedDigit()
            Stepper(value: $minutes, in: 3...45) {
                Text("\(ArabicDates.digits(minutes)) د").frame(width: 48)
            }
            .accessibilityLabel("إقامة \(prayer.arabicName)")
        }
    }
}

// MARK: - Adhan

private struct AdhanSettings: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var library: AdhanLibrary
    @AppStorage("fullAdhan") private var fullAdhan = false
    @AppStorage("shahadaPhrases") private var shahadaPhrases = 6
    @AppStorage("adhanVolume") private var adhanVolume = 0.9
    @AppStorage("builtInSpeakers") private var builtInSpeakers = true
    @AppStorage("minutesBeforeAdhan") private var minutesBeforeAdhan = 0
    @AppStorage("reminderMinutes") private var reminderMinutes = ScheduleSettings.defaultReminderMinutes

    var body: some View {
        Form {
            Section("المؤذن") {
                ForEach(Muezzins.all) { MuezzinRow(recording: $0) }
                HStack {
                    Image(systemName: library.selected == AdhanLibrary.custom ? "checkmark.circle.fill" : "circle")
                        .foregroundStyle(library.selected == AdhanLibrary.custom ? Color.accentColor : .secondary)
                    Text("ملف من عندي")
                    Spacer()
                    Button("اختيار…", action: chooseFile)
                }
                Text("التسجيلات بتنزل من archive.org أول مرة تختارها، وبعد كده بتشتغل من غير نت.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            Section("التشغيل") {
                Toggle("الأذان كامل", isOn: $fullAdhan)
                    .onChange(of: fullAdhan) { library.prepare(now: true) }
                if !fullAdhan, library.selected == AdhanLibrary.custom {
                    Stepper("يقف بعد \(ArabicDates.digits(shahadaPhrases)) مقاطع (لحد الشهادتين)", value: $shahadaPhrases, in: 2...12)
                }
                Slider(value: $adhanVolume, in: 0.1...1) { Text("الصوت") }
                Toggle("على سماعات الجهاز دايمًا (حتى لو الهيدفون متوصّل)", isOn: $builtInSpeakers)
                LabeledContent("تتأكد إن الصوت واصل") { Button("جرّب الصوت") { model.playChime() } }
                Picker("تنبيه صامت قبل الأذان", selection: $minutesBeforeAdhan) {
                    Text("من غير").tag(0)
                    ForEach([5, 10, 15, 20], id: \.self) { Text(ArabicDates.duration(minutes: $0)).tag($0) }
                }
            }
            Section("لو لسه ما صلّيتش") {
                Picker("فكّرني قبل ما الوقت يخلص بـ", selection: $reminderMinutes) {
                    Text("من غير تذكير").tag(0)
                    ForEach([5, 8, 10, 15, 20], id: \.self) { Text(ArabicDates.duration(minutes: $0)).tag($0) }
                }
                Text("قبل الأذان اللي بعده (والفجر قبل الشروق)، لو الصلاة لسه مش متعلّم عليها. علّم عليها من التذكير نفسه، أو من مواعيد اليوم فوق، أو من أيقونة أوّاب في شريط القوائم.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
        }
        .onDisappear { model.stopListening() }
    }

    private func chooseFile() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.mp3]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do { try library.useOwnFile(url) } catch { NSAlert(error: error).runModal() }
    }
}

/// Click to choose; the button plays it up to the shahadatayn.
private struct MuezzinRow: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var library: AdhanLibrary
    let recording: Recording

    var body: some View {
        let selected = library.selected == recording.id
        HStack {
            Button {
                library.selected = recording.id
                library.prepare(now: true)
            } label: {
                HStack {
                    Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                        .foregroundStyle(selected ? Color.accentColor : .secondary)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(recording.name)
                        Text(library.failed.contains(recording.id) ? "ما نزلش، اتأكد من النت وجرّب تاني" : recording.place)
                            .font(.footnote)
                            .foregroundStyle(library.failed.contains(recording.id) ? .orange : .secondary)
                    }
                    Spacer()
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityAddTraits(selected ? .isSelected : [])
            if library.downloading.contains(recording.id) {
                ProgressView().controlSize(.small).help("بينزل…")
            } else if model.listeningTo == recording.id {
                Button { model.stopListening() } label: { Image(systemName: "stop.fill") }.help("إيقاف")
            } else {
                Button { model.listen(to: recording) } label: { Image(systemName: "play.fill") }.help("اسمعه")
            }
        }
    }
}

// MARK: - Adhkar and general

private struct AdhkarSettings: View {
    @AppStorage("hideDisputed") private var hideDisputed = false

    var body: some View {
        Form {
            Section("لوحة الأذكار") {
                LabeledContent("تفتحها من أي مكان") { Text("⌃⌥A") }
                Toggle("إخفاء الأذكار اللي في إسنادها خلاف", isOn: $hideDisputed)
            }
            Section("المصدر") {
                Link("حصن المسلم", destination: URL(string: "https://www.hisnmuslim.com")!)
                Text("كل ذكر تحته تخريجه، ولو ضغطت عليه بيفتح على sunnah.com.").font(.footnote).foregroundStyle(.secondary)
            }
        }
    }
}

private struct GeneralSettings: View {
    @AppStorage("appearance") private var appearance = DS.Appearance.system.rawValue
    @AppStorage("menuBarStyle") private var menuBarStyle = MenuBarStyle.time.rawValue
    @State private var opensAtLogin = SMAppService.mainApp.status == .enabled

    var body: some View {
        Form {
            Section("التشغيل") {
                Toggle("يفتح لوحده مع الماك", isOn: $opensAtLogin)
                    .onChange(of: opensAtLogin) { _, on in
                        try? on ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister()
                        opensAtLogin = SMAppService.mainApp.status == .enabled
                    }
            }
            Section("المظهر") {
                Picker("الشكل", selection: $appearance) {
                    ForEach(DS.Appearance.allCases, id: \.rawValue) { Text($0.title).tag($0.rawValue) }
                }
                .pickerStyle(.segmented)
                Picker("في شريط القوائم", selection: $menuBarStyle) {
                    ForEach(MenuBarStyle.allCases, id: \.rawValue) { Text($0.title).tag($0.rawValue) }
                }
            }
            Section("عن أوّاب") {
                LabeledContent("الإصدار", value: Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "")
                Link("الصفحة على GitHub", destination: URL(string: "https://github.com/aabnasserr/awwab")!)
            }
        }
    }
}
