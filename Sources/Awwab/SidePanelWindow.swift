import AppKit
import Combine
import SwiftUI

/// Takes Space and Escape while open, without bringing the app forward.
private final class KeyPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    /// The transparent shadow margin may reach under the menu bar and the Dock.
    override func constrainFrameRect(_ frameRect: NSRect, to screen: NSScreen?) -> NSRect { frameRect }
}

/// The adhkar panel on the right side of the screen, where Notification Center opens.
@MainActor
final class SidePanelController {
    static let width: CGFloat = 400
    /// Transparent space around the panel for its shadow.
    static let margin: CGFloat = 30

    private let panel: KeyPanel
    private weak var model: AppModel?
    private var cancellable: AnyCancellable?
    private var keyMonitor: Any?

    init(model: AppModel) {
        self.model = model
        panel = KeyPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.isMovable = false
        panel.contentView = FirstMouseHostingView(rootView: AnyView(
            AdhkarPanelView().environmentObject(model).environmentObject(model.log)))

        cancellable = model.$sidePanel
            .map { $0 != nil }
            .removeDuplicates()
            .receive(on: RunLoop.main)
            .sink { [weak self] in $0 ? self?.open() : self?.close() }

        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self, event.window === self.panel else { return event }
            switch event.keyCode {
            case 53: self.model?.sidePanel = nil  // Escape
            case 49, 36: self.model?.sayCurrentDhikr()  // Space, Return
            default: return event
            }
            return nil
        }
    }

    private func frame(on screen: NSScreen) -> NSRect {
        let v = screen.visibleFrame, m = Self.margin
        return NSRect(x: v.maxX - Self.width - 10 - m, y: v.minY + 10 - m,
                      width: Self.width + 2 * m, height: v.height - 16 + 2 * m)
    }

    private func open() {
        guard let screen = NSScreen.main else { return }
        panel.appearance = DS.Appearance(rawValue: UserDefaults.standard.string(forKey: "appearance") ?? "")?.nsAppearance
        let end = frame(on: screen)
        let still = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        panel.setFrame(still ? end : end.offsetBy(dx: 60, dy: 0), display: true)
        panel.alphaValue = 0
        panel.orderFrontRegardless()
        panel.makeKey()
        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.28
            ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
            panel.animator().setFrame(end, display: true)
            panel.animator().alphaValue = 1
        }
    }

    private func close() {
        NSAnimationContext.runAnimationGroup { ctx in
            ctx.duration = 0.2
            ctx.timingFunction = CAMediaTimingFunction(name: .easeIn)
            if !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion {
                panel.animator().setFrame(panel.frame.offsetBy(dx: 60, dy: 0), display: true)
            }
            panel.animator().alphaValue = 0
        } completionHandler: { [weak self] in
            MainActor.assumeIsolated {
                guard let self, self.model?.sidePanel == nil else { return }
                self.panel.orderOut(nil)
            }
        }
    }
}
