import AppKit
import SwiftUI

/// Apple's own look: system materials, system font (SF Arabic), label colors and the user's
/// accent color, so the pill follows light/dark mode and accessibility settings like Control Center.
enum DS {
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
            .background(Color.white.opacity(scheme == .dark ? 0.08 : 0.5), in: shape)
            .overlay(shape.strokeBorder(Color.white.opacity(scheme == .dark ? 0.06 : 0.35), lineWidth: 0.5))
            .shadow(color: .black.opacity(scheme == .dark ? 0 : 0.06), radius: 3, y: 1)
    }
}

extension View {
    func module() -> some View { modifier(Module()) }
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
