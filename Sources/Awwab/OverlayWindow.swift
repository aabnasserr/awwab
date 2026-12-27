import AppKit
import Combine
import SwiftUI

/// Borderless panel at the top-center of the main screen: hanging from the notch on MacBooks,
/// just below the menu bar elsewhere. It exists only while the model has an overlay to show.
@MainActor
final class OverlayWindowController {
    private let panel: NSPanel
    private let host: FirstMouseHostingView
    private var cancellable: AnyCancellable?
    private weak var model: AppModel?
    private var hoverTimer: Timer?
    private var lastInside = Date.distantPast
    /// When the pointer arrived at the top edge; the peek waits a beat so passing by doesn't open it.
    private var reachedEdge: Date?

    init(model: AppModel) {
        self.model = model
        host = FirstMouseHostingView(rootView: AnyView(OverlayView().environmentObject(model).environmentObject(model.log)))
        host.sizingOptions = [.intrinsicContentSize]
        panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .statusBar
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.isMovable = false
        panel.contentView = host

        cancellable = model.$overlay
            .removeDuplicates()
            .receive(on: RunLoop.main)
            .sink { [weak self] state in
                self?.update(visible: state != nil)
            }

        // Polling the pointer needs no permission, unlike a global event monitor.
        // `--demo` pins a pill on screen, so the hover logic stays off.
        guard !CommandLine.arguments.contains("--demo") else { return }
        hoverTimer = Timer.scheduledTimer(withTimeInterval: 0.08, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.trackPointer() }
        }
    }

    /// Pushing the pointer to the top edge near the notch peeks; leaving for 1 s hides it.
    private func trackPointer() {
        guard let model, let screen = NSScreen.main else { return }
        let p = NSEvent.mouseLocation
        let atTopEdge = p.y >= screen.frame.maxY - 2 && abs(p.x - screen.frame.midX) <= 180
        switch model.overlay {
        case nil:
            guard atTopEdge else { reachedEdge = nil; return }
            let since = reachedEdge ?? Date()
            reachedEdge = since
            if Date().timeIntervalSince(since) >= 0.15 {
                reachedEdge = nil
                lastInside = Date()
                model.beginPeek()
            }
        case .peek?:
            if atTopEdge || panel.frame.insetBy(dx: 48, dy: 0).contains(p) {
                lastInside = Date()
            } else if Date() > max(lastInside.addingTimeInterval(1), model.holdPeekUntil) {
                model.endPeek()
            }
        default:
            break
        }
    }

    private func update(visible: Bool) {
        panel.appearance = DS.Appearance(rawValue: UserDefaults.standard.string(forKey: "appearance") ?? "")?.nsAppearance
        guard visible else {
            // Let the collapse animation finish before the panel goes away.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) { [weak self] in
                guard let self, self.model?.overlay == nil else { return }
                self.panel.orderOut(nil)
            }
            return
        }
        // $overlay fires before the value changes; size the panel once SwiftUI has the new content.
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.layout()
            self.panel.orderFrontRegardless()
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { self.layout() }
        }
    }

    private func layout() {
        guard let screen = NSScreen.main else { return }
        host.invalidateIntrinsicContentSize()
        host.layoutSubtreeIfNeeded()
        let size = host.intrinsicContentSize.width > 0 ? host.intrinsicContentSize : host.fittingSize
        // Like Control Center: a few points under the menu bar, or flush with the notch.
        let top = screenHasNotch ? screen.frame.maxY : screen.visibleFrame.maxY - 6
        let frame = NSRect(
            x: screen.frame.midX - size.width / 2,
            y: top - size.height,
            width: size.width, height: size.height)
        panel.setFrame(frame, display: true)
    }
}

/// Lets the first click on the (never-key) panel hit buttons directly.
final class FirstMouseHostingView: NSHostingView<AnyView> {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}
