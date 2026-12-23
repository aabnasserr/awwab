import Carbon.HIToolbox

/// ⌃⌥A from any app. Carbon hot keys need no accessibility permission.
@MainActor
final class HotKey {
    private static var action: (() -> Void)?
    private var ref: EventHotKeyRef?

    init(action: @escaping () -> Void) {
        Self.action = action
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, _, _ in
            MainActor.assumeIsolated { HotKey.action?() }
            return noErr
        }, 1, &spec, nil, nil)
        RegisterEventHotKey(UInt32(kVK_ANSI_A), UInt32(controlKey | optionKey),
                            EventHotKeyID(signature: 0x534C_4148, id: 1), GetApplicationEventTarget(), 0, &ref)
    }
}
