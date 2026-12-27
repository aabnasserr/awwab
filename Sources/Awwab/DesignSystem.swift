import AppKit
import SwiftUI

/// Control Center's shape, motion and glass in Awwab's own colors: emerald and ivory with a gold
/// thread by day, deep green with gold by night. The same colors are in windows/Awwab/UI/Palette.cs.
enum DS {
    static let accent = color(0x0E6B55, dark: 0xD9B36A)
    static let onAccent = color(0xFFFFFF, dark: 0x1B1608)
    static let gold = color(0xB8893B, dark: 0xD9B36A)
    static let text = color(0x16302A, dark: 0xF4EFE3)
    static let secondary = color(0x5F7069, dark: 0xA3B2AB)
    static let panelBorder = color(0xB8893B, 0.25, dark: 0xD9B36A, 0.28)
    static let card = color(0xFFFFFF, 0.85, dark: 0xFFFFFF, 0.07)
    static let cardBorder = color(0x0E5C4A, 0.10, dark: 0xFFFFFF, 0.08)
    static let ornament = color(0xB8893B, 0.22, dark: 0xD9B36A, 0.20)

    /// Tints the glass; what is behind the panel still shows through a little.
    static let panel = LinearGradient(colors: [color(0xFFFDF8, 0.90, dark: 0x13261F, 0.88), color(0xF4EEDF, 0.90, dark: 0x0A1411, 0.88)],
                                      startPoint: .top, endPoint: .bottom)

    // The card that carries the moment (the next prayer, the adhan, the iqama, the reminder).
    static let hero = LinearGradient(colors: [color(0x15876B, dark: 0xE9C985), color(0x0A4E3F, dark: 0xC4954A)],
                                     startPoint: .topLeading, endPoint: .bottomTrailing)
    static let heroText = color(0xFFFFFF, dark: 0x1B1608)
    static let heroSecondary = color(0xFFFFFF, 0.78, dark: 0x1B1608, 0.72)
    static let heroRing = color(0xEACB85, dark: 0x1B1608)
    static let heroTrack = color(0xFFFFFF, 0.20, dark: 0x1B1608, 0.20)
    static let heroGhost = color(0xFFFFFF, 0.15, dark: 0x1B1608, 0.15)
    static let heroButton = color(0xFFFDF6, dark: 0x1B1608)
    static let heroButtonText = color(0x0B5745, dark: 0xE9C985)

    private static func color(_ light: UInt32, _ lightAlpha: CGFloat = 1, dark: UInt32, _ darkAlpha: CGFloat = 1) -> Color {
        func ns(_ rgb: UInt32, _ alpha: CGFloat) -> NSColor {
            NSColor(srgbRed: CGFloat(rgb >> 16 & 255) / 255, green: CGFloat(rgb >> 8 & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: alpha)
        }
        return Color(nsColor: NSColor(name: nil) { $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? ns(dark, darkAlpha) : ns(light, lightAlpha) })
    }

    /// Control Center's motion; a plain fade when Reduce Motion is on.
    static var spring: Animation {
        NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
            ? .easeInOut(duration: 0.2)
            : .spring(response: 0.38, dampingFraction: 0.82)
    }

    /// For fully vocalised text. SF Arabic draws a final kasra away from its letter ("الْفَلَقِ");
    /// Geeza Pro, Apple's naskh, places every mark correctly.
    static func dhikrFont(_ size: CGFloat) -> Font { .custom("Geeza Pro", size: size) }

    /// Outer panel and module corner radii, as in Control Center.
    static let panelRadius: CGFloat = 20
    static let moduleRadius: CGFloat = 14

    /// The setting in Settings → المظهر.
    enum Appearance: String, CaseIterable {
        case system, light, dark

        var title: String {
            switch self {
            case .system: "حسب الماك"
            case .light: "فاتح"
            case .dark: "غامق"
            }
        }

        var nsAppearance: NSAppearance? {
            switch self {
            case .system: nil
            case .light: NSAppearance(named: .aqua)
            case .dark: NSAppearance(named: .darkAqua)
            }
        }
    }
}

/// The frosted backdrop behind the panel. It blurs the desktop, adapts to light/dark, and turns
/// opaque by itself when Reduce Transparency is on.
struct SystemGlass: NSViewRepresentable {
    func makeNSView(context: Context) -> NSVisualEffectView {
        let v = NSVisualEffectView()
        v.blendingMode = .behindWindow
        v.material = .popover
        v.state = .active
        return v
    }
    func updateNSView(_ nsView: NSVisualEffectView, context: Context) {}
}

/// A Control Center module: a lighter rounded tile on the glass.
struct Module: ViewModifier {
    @Environment(\.colorScheme) private var scheme

    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: DS.moduleRadius, style: .continuous)
        content
            .padding(.vertical, 10).padding(.horizontal, 12)
            .background(DS.card, in: shape)
            .overlay(shape.strokeBorder(DS.cardBorder, lineWidth: 0.5))
            .shadow(color: .black.opacity(scheme == .dark ? 0 : 0.06), radius: 3, y: 1)
    }
}

/// The rich card for the moment itself, with a star watermark.
struct Hero: ViewModifier {
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: DS.moduleRadius + 1, style: .continuous)
        content
            .foregroundStyle(DS.heroText, DS.heroSecondary)
            .padding(14)
            .background(alignment: .trailing) {
                EightPointedStar().stroke(DS.heroTrack, lineWidth: 1.2).frame(width: 120, height: 120).offset(x: 34)
                    .allowsHitTesting(false)
            }
            .background(DS.hero)
            .clipShape(shape)
            .shadow(color: .black.opacity(0.22), radius: 7, y: 3)
    }
}

/// Two squares, one turned 45° (Rub el Hizb).
struct EightPointedStar: Shape {
    func path(in rect: CGRect) -> Path {
        let outer = min(rect.width, rect.height) / 2
        // Where the sides of the two squares cross.
        let inner = outer * cos(.pi / 4) / cos(.pi / 8)
        return Path { p in
            for i in 0..<16 {
                let angle = Double(i) * .pi / 8, r = i.isMultiple(of: 2) ? outer : inner
                let point = CGPoint(x: rect.midX + r * cos(angle), y: rect.midY + r * sin(angle))
                if i == 0 { p.move(to: point) } else { p.addLine(to: point) }
            }
            p.closeSubpath()
        }
    }
}

/// The panel's background: tinted glass with a faint star in the corner.
struct PanelBackground: View {
    var body: some View {
        ZStack(alignment: .topTrailing) {
            SystemGlass()
            DS.panel
            ZStack {
                EightPointedStar().stroke(DS.ornament, lineWidth: 1.1).frame(width: 200, height: 200)
                EightPointedStar().stroke(DS.ornament, lineWidth: 1.1).frame(width: 132, height: 132)
            }
            .frame(width: 0, height: 0)
            .offset(x: -30, y: 30)
        }
    }
}

/// A rounded button on the hero card: solid for the main action, see-through for the other.
struct HeroButtonStyle: ButtonStyle {
    var primary = false
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13, weight: .semibold))
            .foregroundStyle(primary ? DS.heroButtonText : DS.heroText)
            .padding(.vertical, 7).padding(.horizontal, 15)
            .background(primary ? DS.heroButton : DS.heroGhost, in: Capsule())
            .contentShape(Capsule())
            .opacity(configuration.isPressed ? 0.7 : 1)
    }
}

extension View {
    func module() -> some View { modifier(Module()) }
    func hero() -> some View { modifier(Hero()) }
}

/// The app's mark for the menu bar, in one color that follows the bar: a mihrab drawn as one line
/// that leaves and comes back to its point. The same path is in scripts/make_icons.swift.
enum AppMark {
    @MainActor static let menuBar: NSImage = {
        let image = NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
            let s: CGFloat = 0.19, dx: CGFloat = -0.5, dy: CGFloat = -0.4
            func pt(_ x: CGFloat, _ y: CGFloat) -> NSPoint { NSPoint(x: x * s + dx, y: y * s + dy) }
            let line = NSBezierPath()
            line.move(to: pt(22, 86)); line.line(to: pt(22, 48))
            line.curve(to: pt(50, 12), controlPoint1: pt(22, 33), controlPoint2: pt(32, 21))
            line.curve(to: pt(78, 48), controlPoint1: pt(68, 21), controlPoint2: pt(78, 33))
            line.line(to: pt(78, 60))
            line.curve(to: pt(54, 86), controlPoint1: pt(78, 76), controlPoint2: pt(68, 86))
            line.curve(to: pt(36.5, 68), controlPoint1: pt(44, 86), controlPoint2: pt(36.5, 78))
            line.curve(to: pt(52, 52), controlPoint1: pt(36.5, 58.5), controlPoint2: pt(43, 52))
            line.lineWidth = 1.7
            line.lineCapStyle = .round
            line.lineJoinStyle = .round
            NSColor.black.setStroke()
            line.stroke()
            NSColor.black.setFill()
            NSBezierPath(ovalIn: NSRect(x: 57 * s + dx - 1.3, y: 68 * s + dy - 1.3, width: 2.6, height: 2.6)).fill()
            return true
        }
        image.isTemplate = true
        return image
    }()
}
