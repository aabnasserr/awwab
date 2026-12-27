import AwwabCore
import SwiftUI

/// The prayer panel: the moment itself on a rich card, everything else on quiet cards below it. On screens with a notch it hangs
/// from the notch; elsewhere it drops just below the menu bar. Its window sizes to it.
struct OverlayView: View {
    @EnvironmentObject var model: AppModel

    var body: some View {
        VStack(spacing: 0) {
            if let state = model.overlay {
                Panel(state: state)
                    .transition(.asymmetric(
                        insertion: .scale(scale: 0.94, anchor: .top).combined(with: .opacity),
                        removal: .scale(scale: 0.97, anchor: .top).combined(with: .opacity)))
            }
        }
        // Room for the shadow inside the transparent window.
        .padding(.horizontal, 30)
        .padding(.bottom, 40)
        .environment(\.layoutDirection, .rightToLeft)
    }
}

/// True on MacBooks with a camera notch.
@MainActor var screenHasNotch: Bool { (NSScreen.main?.safeAreaInsets.top ?? 0) > 0 }

private struct Panel: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.colorScheme) private var scheme
    let state: OverlayState

    var body: some View {
        let shape = screenHasNotch
            ? AnyShape(UnevenRoundedRectangle(bottomLeadingRadius: DS.panelRadius, bottomTrailingRadius: DS.panelRadius, style: .continuous))
            : AnyShape(RoundedRectangle(cornerRadius: DS.panelRadius, style: .continuous))
        VStack(spacing: 8) { content }
            .padding(10)
            .frame(width: 440)
            .foregroundStyle(DS.text, DS.secondary)
            .background(PanelBackground())
            .clipShape(shape)
            .overlay(shape.stroke(DS.panelBorder, lineWidth: 1))
            .shadow(color: .black.opacity(scheme == .dark ? 0.45 : 0.18), radius: 18, y: 8)
            .contextMenu { Button("إخفاء") { model.dismissOverlay() } }
    }

    @ViewBuilder private var content: some View {
        switch state {
        case .peek:
            PeekContent()
        case let .adhan(p, adhan, iqama):
            AdhanModule(prayer: p, adhan: adhan, iqama: iqama)
                .contentShape(Rectangle())
                .onTapGesture { model.stopAdhan() }
        case let .iqama(p, adhan, iqama):
            IqamaModule(prayer: p, adhan: adhan, iqama: iqama)
        case let .adhkar(set, _, after):
            AdhkarModule(adhkar: set, after: after).id(set.title)
        case let .reminder(prayer, until, ends):
            ReminderModule(prayer: prayer, until: until, ends: ends)
        case let .upcoming(p, adhan):
            UpcomingModule(prayer: p, adhan: adhan)
        }
    }
}

// MARK: - Shared pieces

/// "الأحد، ٢٦ جمادى الآخرة ١٤٤٨ هـ"
@MainActor func hijriLine(_ date: Date, _ model: AppModel) -> String {
    "\u{200F}\(ArabicDates.weekday(date))، \(ArabicDates.hijri(date, dayOffset: model.hijriOffset))"
}

/// Big light clock with a small period, like the Lock Screen time.
private struct Clock: View {
    let date: Date
    var body: some View {
        let t = ArabicDates.timeParts(date)
        HStack(alignment: .firstTextBaseline, spacing: 3) {
            Text(t.clock).font(.system(size: 32, weight: .light)).monospacedDigit()
            Text(t.period).font(.system(size: 12, weight: .medium)).foregroundStyle(.secondary)
        }
        .lineLimit(1)
        .fixedSize()
    }
}

/// Minutes and seconds left.
private struct Countdown: View {
    let seconds: Int
    var body: some View {
        Text("\(ArabicDates.digits(seconds / 60, pad: 2)):\(ArabicDates.digits(seconds % 60, pad: 2))")
            .font(.system(size: 32, weight: .light)).monospacedDigit()
            .environment(\.layoutDirection, .leftToRight)
            .fixedSize()
    }
}

/// Live Activity style ring: fills up as the moment gets closer.
struct ProgressRing: View {
    let progress: Double
    let symbol: String
    var hero = false

    var body: some View {
        ZStack {
            Circle().stroke(hero ? DS.heroTrack : DS.accent.opacity(0.18), lineWidth: 3.5)
            Circle()
                .trim(from: 0, to: max(0.02, min(1, progress)))
                .stroke(hero ? DS.heroRing : DS.accent, style: StrokeStyle(lineWidth: 3.5, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .animation(.linear(duration: 0.8), value: progress)
            Image(systemName: symbol)
                .font(.system(size: hero ? 16 : 14, weight: .semibold))
                .foregroundStyle(hero ? DS.heroText : DS.accent)
        }
        .frame(width: hero ? 46 : 40, height: hero ? 46 : 40)
        .environment(\.layoutDirection, .leftToRight)
    }
}

/// Title, a secondary line, and something on the far side.
private struct Row<Leading: View, Trailing: View>: View {
    let caption: String
    let title: String
    let detail: String
    @ViewBuilder let leading: Leading
    @ViewBuilder let trailing: Trailing

    var body: some View {
        HStack(spacing: 12) {
            leading
            VStack(alignment: .leading, spacing: 1) {
                Text(caption).font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1)
                Text(title).font(.system(size: 19, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.8)
                Text(detail).font(.system(size: 12)).foregroundStyle(.secondary).monospacedDigit().lineLimit(1)
            }
            Spacer(minLength: 8)
            trailing
        }
    }
}

// MARK: - Peek

private struct PeekContent: View {
    @EnvironmentObject var model: AppModel

    var body: some View {
        TimelineView(.everyMinute) { ctx in
            let now = ctx.date
            let next = model.schedule.nextAdhan(after: now)
            VStack(spacing: 8) {
                PeekHeader(now: now)
                // Between an adhan and its iqama, the countdown to the iqama comes first.
                if let w = model.schedule.iqamaWindow(at: now) {
                    IqamaModule(prayer: w.prayer, adhan: w.adhan, iqama: w.iqama)
                } else if let (p, date) = next {
                    UpcomingModule(prayer: p, adhan: date, caption: "الصلاة الجاية")
                }
                TimesModule(times: model.schedule.calculator.times(for: now), now: now, highlight: next.flatMap { (p, d) in
                    Calendar.current.isDate(d, inSameDayAs: now) ? p : nil
                })
                HStack(spacing: 8) {
                    AdhkarTile()
                    TodayTile(now: now)
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}

/// The app's name in gold with its star, and today's date and place.
private struct PeekHeader: View {
    @EnvironmentObject var model: AppModel
    let now: Date

    var body: some View {
        HStack(spacing: 6) {
            EightPointedStar().stroke(DS.gold, lineWidth: 1.3).frame(width: 12, height: 12)
            Text("أوّاب").font(.system(size: 13, weight: .bold)).foregroundStyle(DS.gold)
            Spacer()
            Text("\(hijriLine(now, model)) · \(model.placeName)").font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1)
        }
        .padding(.horizontal, 6).padding(.top, 2)
    }
}

/// The next prayer: the ring fills from the previous adhan to this one.
private struct UpcomingModule: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    let adhan: Date
    var caption: String?

    var body: some View {
        TimelineView(.everyMinute) { ctx in
            let minutes = max(0, Int((adhan.timeIntervalSince(ctx.date) / 60).rounded(.up)))
            Row(caption: caption ?? "\(hijriLine(ctx.date, model)) · \(model.placeName)",
                title: "صلاة \(prayer.arabicName(on: adhan))",
                detail: "بعد \(ArabicDates.duration(minutes: minutes))",
                leading: { ProgressRing(progress: progress(at: ctx.date), symbol: prayer.symbol, hero: true) },
                trailing: { Clock(date: adhan) })
                .hero()
        }
    }

    private func progress(at now: Date) -> Double {
        let calculator = model.schedule.calculator
        let previous = [now.addingTimeInterval(-86400), now]
            .flatMap { day in Prayer.allCases.map { calculator.times(for: day).time(of: $0) } }
            .last { $0 <= now } ?? now
        return now.timeIntervalSince(previous) / max(1, adhan.timeIntervalSince(previous))
    }
}

/// The day's six times; the next prayer is outlined.
/// Clicking a prayer whose time has come marks it as prayed.
private struct TimesModule: View {
    @EnvironmentObject var log: DailyLog
    let times: DayTimes
    let now: Date
    let highlight: Prayer?

    var body: some View {
        let items: [(String, Date, Prayer?)] = [
            ("الفجر", times.fajr, .fajr), ("الشروق", times.sunrise, nil), (Prayer.dhuhr.arabicName(on: times.dhuhr), times.dhuhr, .dhuhr),
            ("العصر", times.asr, .asr), ("المغرب", times.maghrib, .maghrib), ("العشاء", times.isha, .isha),
        ]
        HStack(spacing: 4) {
            ForEach(items, id: \.0) { label, date, prayer in
                let active = prayer != nil && prayer == highlight
                let prayed = prayer.map(log.prayed) ?? false
                VStack(spacing: 4) {
                    Image(systemName: prayed ? "checkmark.circle.fill" : prayer?.symbol ?? "sunrise.fill")
                        .font(.system(size: 13)).frame(height: 16)
                        .foregroundStyle(active || prayed ? AnyShapeStyle(DS.accent) : AnyShapeStyle(.secondary))
                        .contentTransition(.symbolEffect(.replace))
                    Text(label).font(.system(size: 10, weight: active ? .semibold : .regular))
                        .foregroundStyle(active ? AnyShapeStyle(DS.accent) : AnyShapeStyle(.secondary))
                    Text(ArabicDates.timeParts(date).clock).font(.system(size: 13, weight: active ? .semibold : .medium))
                        .monospacedDigit()
                        .foregroundStyle(active ? AnyShapeStyle(DS.accent) : AnyShapeStyle(.primary))
                }
                .lineLimit(1)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .background {
                    if active {
                        let shape = RoundedRectangle(cornerRadius: 9, style: .continuous)
                        shape.fill(DS.accent.opacity(0.13)).overlay(shape.strokeBorder(DS.accent, lineWidth: 1))
                    }
                }
                .contentShape(Rectangle())
                .onTapGesture {
                    guard let prayer, date <= now else { return }
                    withAnimation(DS.spring) { log.togglePrayed(prayer) }
                }
                .help(prayer != nil && date <= now ? (prayed ? "صلّيتها" : "علّم إنك صلّيتها") : "")
            }
        }
        .padding(.vertical, -4).padding(.horizontal, -6)
        .module()
    }
}

/// Opens the adhkar panel; shows how far today's set has got.
private struct AdhkarTile: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var log: DailyLog

    var body: some View {
        let set = model.currentAdhkarSet
        let items = model.adhkar(in: set)
        let done = items.filter { log.remaining($0, in: set) == 0 }.count
        Button { model.openAdhkar(set) } label: {
            Tile(symbol: set.symbol, filled: true, title: set.title,
                 detail: done == items.count ? "خلصت" : "\u{200F}\(ArabicDates.digits(done)) من \(ArabicDates.digits(items.count))")
        }
        .buttonStyle(.plain)
    }
}

/// Prayers done today, or what today is (a fast, Friday, days to Ramadan), and the qibla.
private struct TodayTile: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var log: DailyLog
    let now: Date

    var body: some View {
        Tile(symbol: "location.north.fill", filled: false,
             title: Occasions.note(on: now, hijriDayOffset: model.hijriOffset) ?? "صلّيت \(ArabicDates.digits(log.prayedCount)) من ٥",
             detail: "القبلة \(Qibla.text(from: model.coordinates))",
             rotation: Qibla.bearing(from: model.coordinates))
    }
}

private struct Tile: View {
    let symbol: String
    let filled: Bool
    let title: String
    let detail: String
    var rotation = 0.0

    var body: some View {
        HStack(spacing: 9) {
            Image(systemName: symbol)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(filled ? DS.heroText : DS.accent)
                .rotationEffect(.degrees(rotation))
                .environment(\.layoutDirection, .leftToRight)
                .frame(width: 30, height: 30)
                .background(filled ? AnyShapeStyle(DS.hero) : AnyShapeStyle(DS.accent.opacity(0.14)), in: Circle())
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(.system(size: 12, weight: .semibold)).lineLimit(2).minimumScaleFactor(0.85)
                Text(detail).font(.system(size: 11)).foregroundStyle(.secondary).monospacedDigit().lineLimit(1)
            }
            Spacer(minLength: 0)
        }
        .frame(maxHeight: .infinity)
        .module()
        .contentShape(Rectangle())
    }
}

extension Prayer {
    var symbol: String {
        switch self {
        case .fajr: "sun.horizon.fill"
        case .dhuhr: "sun.max.fill"
        case .asr: "sun.min.fill"
        case .maghrib: "sunset.fill"
        case .isha: "moon.stars.fill"
        }
    }
}

extension AdhkarSet {
    var symbol: String {
        switch self {
        case .afterPrayer: "hands.sparkles.fill"
        case .morning: "sun.horizon.fill"
        case .evening: "moon.fill"
        case .sleep: "bed.double.fill"
        }
    }
}

// MARK: - Adhan

private struct AdhanModule: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    let adhan: Date
    let iqama: Date

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { ctx in
            let total = max(1, iqama.timeIntervalSince(adhan))
            let progress = ctx.date.timeIntervalSince(adhan) / total
            let minutes = max(0, Int((iqama.timeIntervalSince(ctx.date) / 60).rounded(.up)))
            VStack(alignment: .leading, spacing: 11) {
                Row(caption: hijriLine(adhan, model),
                    title: "أذان \(prayer.arabicName(on: adhan))",
                    detail: "الإقامة \(ArabicDates.time(iqama)) · بعد \(ArabicDates.duration(minutes: minutes))",
                    leading: { ProgressRing(progress: progress, symbol: "speaker.wave.2.fill", hero: true) },
                    trailing: { Clock(date: adhan) })
                Button { model.stopAdhan() } label: { Label("إيقاف الأذان", systemImage: "stop.fill") }
                    .buttonStyle(HeroButtonStyle())
            }
            .hero()
        }
    }
}

// MARK: - Iqama

private struct IqamaModule: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    let adhan: Date
    let iqama: Date

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { ctx in
            let total = max(1, iqama.timeIntervalSince(adhan))
            let left = max(0, Int(iqama.timeIntervalSince(ctx.date).rounded(.up)))
            Row(caption: hijriLine(adhan, model),
                title: "إقامة صلاة \(prayer.arabicName(on: adhan))",
                detail: "الموعد \(ArabicDates.time(iqama)) · استووا واعتدلوا",
                leading: { ProgressRing(progress: 1 - Double(left) / total, symbol: "figure.stand", hero: true) },
                trailing: { Countdown(seconds: left) })
                .hero()
        }
    }
}

// MARK: - Reminder

/// "لسه ما صلّيتش؟": the prayer's time is about to run out and it isn't marked as prayed.
private struct ReminderModule: View {
    @EnvironmentObject var model: AppModel
    let prayer: PrayerTime
    let until: Date
    let ends: String

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { ctx in
            let left = max(0, Int(until.timeIntervalSince(ctx.date).rounded(.up)))
            let window = Double(max(1, model.reminderMinutes) * 60)
            VStack(alignment: .leading, spacing: 11) {
                Row(caption: "تذكير بالصلاة",
                    title: "لسه ما صلّيتش \(prayer.name)؟",
                    detail: "فاضل \(ArabicDates.duration(minutes: max(1, (left + 59) / 60))) على \(ends)",
                    leading: { ProgressRing(progress: 1 - Double(left) / window, symbol: "clock.fill", hero: true) },
                    trailing: { Countdown(seconds: left) })
                Text("«الصلاةُ على وقتِها» أحبُّ الأعمال إلى الله · متفق عليه")
                    .font(.system(size: 12)).foregroundStyle(.secondary)
                HStack(spacing: 8) {
                    Button { model.markPrayed(prayer) } label: { Label("صلّيت \(prayer.name)", systemImage: "checkmark") }
                        .buttonStyle(HeroButtonStyle(primary: true))
                    Button("هقوم أصلّي دلوقتي") { model.dismissOverlay() }
                        .buttonStyle(HeroButtonStyle())
                }
            }
            .hero()
        }
    }
}

// MARK: - Adhkar

/// A short reminder: one small dhikr with the Hijri date. The count button ticks it down.
private struct AdhkarModule: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var log: DailyLog
    let adhkar: AdhkarSet
    let after: PrayerTime?
    @State private var dhikr: Dhikr
    @State private var remaining: Int

    init(adhkar: AdhkarSet, after: PrayerTime?) {
        self.adhkar = adhkar
        self.after = after
        let d = adhkar.reminderDhikr()
        _dhikr = State(initialValue: d)
        _remaining = State(initialValue: d.count)
    }

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: adhkar.symbol)
                .font(.system(size: 15, weight: .semibold))
                .foregroundStyle(DS.heroText)
                .frame(width: 36, height: 36)
                .background(DS.hero, in: Circle())
            VStack(alignment: .leading, spacing: 2) {
                Text("\u{200F}\(adhkar.title) · \(hijriLine(model.now, model))")
                    .font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1)
                Text(dhikr.text).font(DS.dhikrFont(15)).lineSpacing(4).lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                // After a prayer: one click to mark it, if it isn't yet.
                if let after, !log.prayed(after.prayer, adhan: after.adhan) {
                    Button { model.markPrayed(after) } label: {
                        Label("صلّيت \(after.name)", systemImage: "checkmark")
                            .font(.system(size: 12, weight: .semibold)).foregroundStyle(DS.accent)
                            .padding(.vertical, 4).padding(.horizontal, 10)
                            .background(DS.accent.opacity(0.14), in: Capsule())
                            .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .padding(.top, 4)
                }
            }
            Spacer(minLength: 8)
            Button {
                withAnimation(DS.spring) {
                    if remaining > 1 { remaining -= 1 } else { model.dismissOverlay() }
                }
            } label: {
                Text("\u{200F}×\(ArabicDates.digits(remaining))")
                    .font(.system(size: 13, weight: .semibold)).monospacedDigit()
                    .foregroundStyle(DS.accent)
                    .padding(.vertical, 5).padding(.horizontal, 12)
                    .background(DS.accent.opacity(0.14), in: Capsule())
                    .contentShape(Capsule())
                    .contentTransition(.numericText())
            }
            .buttonStyle(.plain)
        }
        .module()
        // The rest of the pill opens the whole set at the side.
        .contentShape(Rectangle())
        .onTapGesture {
            model.dismissOverlay()
            model.openAdhkar(adhkar)
        }
    }
}
