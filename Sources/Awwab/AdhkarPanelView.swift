import AwwabCore
import SwiftUI

/// The full adhkar, opened on request: tabs, a card per dhikr, and today's progress.
struct AdhkarPanelView: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var log: DailyLog
    @Environment(\.colorScheme) private var scheme
    @AppStorage("adhkarTextSize") private var textSize = 19.0
    @AppStorage("hideDisputed") private var hideDisputed = false

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: DS.panelRadius, style: .continuous)
        let set = model.sidePanel ?? model.lastAdhkarSet
        let items = model.adhkar(in: set)
        VStack(spacing: 0) {
            header(set, items)
            list(set, items)
            footer(set)
        }
        // Thicker than the small pill: this one is for reading, whatever is behind it.
        .background(Color(nsColor: .windowBackgroundColor).opacity(0.6))
        .background(SystemGlass())
        .clipShape(shape)
        .overlay(shape.stroke(Color.white.opacity(scheme == .dark ? 0.16 : 0.45), lineWidth: 0.5))
        .shadow(color: .black.opacity(scheme == .dark ? 0.45 : 0.18), radius: 18, y: 8)
        .padding(SidePanelController.margin)
        .environment(\.layoutDirection, .rightToLeft)
    }

    // MARK: Header

    private func header(_ set: AdhkarSet, _ items: [Dhikr]) -> some View {
        let done = items.filter { log.remaining($0, in: set) == 0 }.count
        return VStack(spacing: 12) {
            HStack(spacing: 12) {
                ProgressRing(progress: Double(done) / Double(max(1, items.count)),
                             symbol: done == items.count ? "checkmark" : set.symbol)
                VStack(alignment: .leading, spacing: 1) {
                    Text(set.title).font(.system(size: 17, weight: .semibold))
                    Text(done == items.count
                         ? "خلّصتها النهارده، تقبّل الله"
                         : "\u{200F}\(ArabicDates.digits(done)) من \(ArabicDates.digits(items.count)) · \(hijriLine(model.now, model))")
                        .font(.system(size: 12)).foregroundStyle(.secondary).lineLimit(1)
                }
                Spacer(minLength: 8)
                Button { model.sidePanel = nil } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 11, weight: .bold)).foregroundStyle(.secondary)
                        .frame(width: 26, height: 26)
                        .background(.primary.opacity(0.08), in: Circle())
                        .contentShape(Circle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("قفل")
            }
            SetPicker(selected: set) { model.openAdhkar($0) }
        }
        .padding(.horizontal, 16).padding(.top, 16).padding(.bottom, 12)
    }

    // MARK: List

    private func list(_ set: AdhkarSet, _ items: [Dhikr]) -> some View {
        let current = items.first { log.remaining($0, in: set) > 0 }?.id
        return ScrollViewReader { scroll in
            ScrollView {
                VStack(spacing: 8) {
                    ForEach(items) { d in
                        DhikrCard(dhikr: d, remaining: log.remaining(d, in: set), isCurrent: d.id == current, textSize: textSize) {
                            withAnimation(DS.spring) { log.say(d, in: set) }
                        } finish: {
                            withAnimation(DS.spring) { log.finish(d, in: set) }
                        } restart: {
                            withAnimation(DS.spring) { log.restart(d, in: set) }
                        }
                        .id(d.id)
                    }
                }
                .padding(.horizontal, 12).padding(.top, 2).padding(.bottom, 12)
            }
            .scrollIndicators(.never)
            .onChange(of: current) { _, id in
                guard let id else { return }
                withAnimation(DS.spring) { scroll.scrollTo(id, anchor: .center) }
            }
            .onAppear { if let current { scroll.scrollTo(current, anchor: .top) } }
        }
        .id(set)
    }

    // MARK: Footer

    private func footer(_ set: AdhkarSet) -> some View {
        HStack(spacing: 14) {
            Link(destination: URL(string: "https://www.hisnmuslim.com")!) {
                Label("المصدر: حصن المسلم", systemImage: "book.closed.fill")
            }
            .foregroundStyle(.secondary)
            Spacer()
            Button { textSize = max(15, textSize - 2) } label: { Image(systemName: "textformat.size.smaller") }
                .accessibilityLabel("تصغير الخط")
            Button { textSize = min(29, textSize + 2) } label: { Image(systemName: "textformat.size.larger") }
                .accessibilityLabel("تكبير الخط")
            Menu {
                Toggle("إخفاء اللي في إسناده خلاف", isOn: $hideDisputed)
                Button("ابدأ من الأول") { withAnimation(DS.spring) { log.restart(set) } }
            } label: { Image(systemName: "ellipsis.circle") }
                .menuStyle(.button).menuIndicator(.hidden).fixedSize()
                .accessibilityLabel("خيارات")
        }
        .buttonStyle(.plain)
        .font(.system(size: 12))
        .padding(.horizontal, 16).padding(.vertical, 11)
        .overlay(alignment: .top) { Divider() }
    }
}

/// Segmented control in the panel's own style; the system one can't stretch right-to-left on glass.
private struct SetPicker: View {
    let selected: AdhkarSet
    let choose: (AdhkarSet) -> Void
    @Namespace private var pill

    var body: some View {
        HStack(spacing: 2) {
            ForEach(AdhkarSet.allCases, id: \.self) { s in
                Button { withAnimation(DS.spring) { choose(s) } } label: {
                    Text(s.shortTitle)
                        .font(.system(size: 12, weight: s == selected ? .semibold : .regular))
                        .foregroundStyle(s == selected ? AnyShapeStyle(.white) : AnyShapeStyle(.primary))
                        .frame(maxWidth: .infinity).padding(.vertical, 6)
                        .background {
                            if s == selected {
                                Capsule().fill(Color.accentColor).matchedGeometryEffect(id: "pill", in: pill)
                            }
                        }
                        .contentShape(Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(s == selected ? .isSelected : [])
            }
        }
        .padding(3)
        .background(.primary.opacity(0.07), in: Capsule())
    }
}

/// One dhikr. A click anywhere on it counts once; when it's done it folds to one line.
private struct DhikrCard: View {
    let dhikr: Dhikr
    let remaining: Int
    let isCurrent: Bool
    let textSize: Double
    let say: () -> Void
    let finish: () -> Void
    let restart: () -> Void

    private var done: Bool { remaining == 0 }

    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            if done {
                HStack(spacing: 9) {
                    Image(systemName: "checkmark.circle.fill").foregroundStyle(Color.accentColor)
                    Text(dhikr.title.isEmpty ? dhikr.text : dhikr.title)
                        .font(dhikr.title.isEmpty ? DS.dhikrFont(13) : .system(size: 13))
                        .foregroundStyle(.secondary).lineLimit(1)
                }
            } else {
                if !dhikr.title.isEmpty {
                    Text(dhikr.title).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.accentColor)
                }
                Text(dhikr.text)
                    .font(DS.dhikrFont(textSize)).lineSpacing(textSize * 0.38)
                    .fixedSize(horizontal: false, vertical: true)
                if !dhikr.note.isEmpty { small(dhikr.note) }
                if !dhikr.virtue.isEmpty { small(dhikr.virtue) }
                HStack(alignment: .center, spacing: 8) {
                    VStack(alignment: .leading, spacing: 2) {
                        Link(destination: dhikr.link) { Text(dhikr.source).multilineTextAlignment(.leading) }
                            .foregroundStyle(.secondary)
                            .help("افتح الحديث على sunnah.com")
                        if dhikr.disputed { Text("في إسناده خلاف").foregroundStyle(.orange) }
                    }
                    .font(.system(size: 11))
                    Spacer(minLength: 8)
                    counter
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .module()
        .overlay {
            if isCurrent {
                RoundedRectangle(cornerRadius: DS.moduleRadius, style: .continuous)
                    .strokeBorder(Color.accentColor.opacity(0.7), lineWidth: 1.5)
            }
        }
        .contentShape(Rectangle())
        .onTapGesture { done ? restart() : say() }
        .contextMenu {
            Button(done ? "عدّها من الأول" : "خلّصتها") { done ? restart() : finish() }
            Button("نسخ") {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(dhikr.text, forType: .string)
            }
        }
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isButton)
    }

    private func small(_ s: String) -> some View {
        Text(s).font(.system(size: 12)).foregroundStyle(.secondary).lineSpacing(3)
            .fixedSize(horizontal: false, vertical: true)
    }

    private var counter: some View {
        Text("\u{200F}×\(ArabicDates.digits(remaining))")
            .font(.system(size: 14, weight: .semibold)).monospacedDigit()
            .foregroundStyle(isCurrent ? AnyShapeStyle(.white) : AnyShapeStyle(Color.accentColor))
            .contentTransition(.numericText())
            .frame(minWidth: 26)
            .padding(.vertical, 6).padding(.horizontal, 12)
            .background(Color.accentColor.opacity(isCurrent ? 1 : 0.15), in: Capsule())
    }
}
