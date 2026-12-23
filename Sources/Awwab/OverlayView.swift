import AwwabCore
import SwiftUI

/// The prayer panel, built like a Control Center module group. On screens with a notch it hangs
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
            .frame(width: 420)
            .background(SystemGlass())
            .clipShape(shape)
            .overlay(shape.stroke(Color.white.opacity(scheme == .dark ? 0.16 : 0.45), lineWidth: 0.5))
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
        case let .adhkar(set, _):
            AdhkarModule(adhkar: set).id(set.title)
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
            Text(t.clock).font(.system(size: 26, weight: .light)).monospacedDigit()
            Text(t.period).font(.system(size: 12, weight: .medium)).foregroundStyle(.secondary)
        }
        .lineLimit(1)
        .fixedSize()
    }
}

/// Live Activity style ring: fills up as the iqama gets closer.
struct ProgressRing: View {
    let progress: Double
    let symbol: String

    var body: some View {
        ZStack {
            Circle().stroke(Color.accentColor.opacity(0.2), lineWidth: 3.5)
            Circle()
                .trim(from: 0, to: max(0.02, min(1, progress)))
                .stroke(Color.accentColor, style: StrokeStyle(lineWidth: 3.5, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .animation(.linear(duration: 0.8), value: progress)
            Image(systemName: symbol)
                .font(.system(size: 14, weight: .semibold))
                .foregroundStyle(Color.accentColor)
        }
        .frame(width: 40, height: 40)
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
                Text(title).font(.system(size: 17, weight: .semibold)).lineLimit(1)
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
                // Between an adhan and its iqama, the countdown to the iqama comes first.
                if let w = model.schedule.iqamaWindow(at: now) {
                    IqamaModule(prayer: w.prayer, adhan: w.adhan, iqama: w.iqama)
                } else if let (p, date) = next {
                    UpcomingModule(prayer: p, adhan: date)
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

/// The next prayer: the ring fills from the previous adhan to this one.
private struct UpcomingModule: View {
    @EnvironmentObject var model: AppModel
    let prayer: Prayer
    let adhan: Date

    var body: some View {
        TimelineView(.everyMinute) { ctx in
            let minutes = max(0, Int((adhan.timeIntervalSince(ctx.date) / 60).rounded(.up)))
            Row(caption: "\(hijriLine(ctx.date, model)) · \(model.placeName)",
                title: "صلاة \(prayer.arabicName(on: adhan))",
                detail: "بعد \(ArabicDates.duration(minutes: minutes))",
                leading: { ProgressRing(progress: progress(at: ctx.date), symbol: prayer.symbol) },
                trailing: { Clock(date: adhan) })
                .module()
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

/// The day's six times; the next prayer sits on an accent capsule, like Control Center's toggles.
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
                        .foregroundStyle(active ? AnyShapeStyle(.white) : prayed ? AnyShapeStyle(Color.accentColor) : AnyShapeStyle(.secondary))
                        .contentTransition(.symbolEffect(.replace))
                    Text(label).font(.system(size: 10, weight: active ? .semibold : .regular))
                        .foregroundStyle(active ? AnyShapeStyle(.white.opacity(0.85)) : AnyShapeStyle(.secondary))
                    Text(ArabicDates.timeParts(date).clock).font(.system(size: 13, weight: active ? .semibold : .medium))
                        .monospacedDigit()
                        .foregroundStyle(active ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
                }
                .lineLimit(1)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .background {
                    if active { RoundedRectangle(cornerRadius: 9, style: .continuous).fill(Color.accentColor) }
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
                .foregroundStyle(filled ? AnyShapeStyle(.white) : AnyShapeStyle(Color.accentColor))
                .rotationEffect(.degrees(rotation))
                .environment(\.layoutDirection, .leftToRight)
                .frame(width: 30, height: 30)
                .background(Color.accentColor.opacity(filled ? 1 : 0.15), in: Circle())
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
            Row(caption: hijriLine(adhan, model),
                title: "أذان \(prayer.arabicName(on: adhan))",
                detail: "الإقامة \(ArabicDates.time(iqama)) · بعد \(ArabicDates.duration(minutes: minutes))",
                leading: { ProgressRing(progress: progress, symbol: prayer.symbol) },
                trailing: { Clock(date: adhan) })
                .module()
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
                detail: "الموعد \(ArabicDates.time(iqama))",
                leading: { ProgressRing(progress: 1 - Double(left) / total, symbol: "figure.stand") },
                trailing: {
                    Text("\(ArabicDates.digits(left / 60, pad: 2)):\(ArabicDates.digits(left % 60, pad: 2))")
                        .font(.system(size: 26, weight: .light)).monospacedDigit()
                        .environment(\.layoutDirection, .leftToRight)
                        .fixedSize()
                })
                .module()
        }
    }
}

// MARK: - Adhkar

/// A short reminder: one small dhikr with the Hijri date. The count button ticks it down.
private struct AdhkarModule: View {
    @EnvironmentObject var model: AppModel
    let adhkar: AdhkarSet
    @State private var dhikr: Dhikr
    @State private var remaining: Int

    init(adhkar: AdhkarSet) {
        self.adhkar = adhkar
        let d = adhkar.reminderDhikr()
        _dhikr = State(initialValue: d)
        _remaining = State(initialValue: d.count)
    }

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: adhkar.symbol)
                .font(.system(size: 15, weight: .semibold))
                .foregroundStyle(.white)
                .frame(width: 34, height: 34)
                .background(Color.accentColor, in: Circle())
            VStack(alignment: .leading, spacing: 2) {
                Text("\u{200F}\(adhkar.title) · \(hijriLine(model.now, model))")
                    .font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1)
                Text(dhikr.text).font(DS.dhikrFont(15)).lineSpacing(4).lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 8)
            Button {
                withAnimation(DS.spring) {
                    if remaining > 1 { remaining -= 1 } else { model.dismissOverlay() }
                }
            } label: {
                Text("\u{200F}×\(ArabicDates.digits(remaining))")
                    .font(.system(size: 13, weight: .semibold)).monospacedDigit()
                    .foregroundStyle(Color.accentColor)
                    .padding(.vertical, 5).padding(.horizontal, 12)
                    .background(Color.accentColor.opacity(0.15), in: Capsule())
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
