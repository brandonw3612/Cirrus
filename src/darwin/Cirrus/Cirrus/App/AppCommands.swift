import AppKit
import CirrusCore
import SwiftUI

struct MainWindowCommandActions {
    let canGoBack: Bool
    let isPlaybackDetailPresented: Bool
    let goBack: () -> Void
    let navigate: (AppRoute) -> Void
    let togglePlaybackDetail: () -> Void
}

private struct SettingsPresentedKey: FocusedValueKey {
    typealias Value = Binding<Bool>
}

private struct MainWindowCommandActionsKey: FocusedValueKey {
    typealias Value = MainWindowCommandActions
}

extension FocusedValues {
    var isSettingsPresented: Binding<Bool>? {
        get { self[SettingsPresentedKey.self] }
        set { self[SettingsPresentedKey.self] = newValue }
    }

    var mainWindowActions: MainWindowCommandActions? {
        get { self[MainWindowCommandActionsKey.self] }
        set { self[MainWindowCommandActionsKey.self] = newValue }
    }
}

struct AppAboutCommands: Commands {
    @Bindable var softwareUpdateStore: SoftwareUpdateStore
    let openAbout: () -> Void

    var body: some Commands {
        CommandGroup(replacing: .appInfo) {
            Button("About \(AppAboutInfo.appName)") {
                openAbout()
            }

            Divider()

            Button("Check for Updates…") {
                softwareUpdateStore.checkForUpdates()
            }
            .disabled(!softwareUpdateStore.canCheckForUpdates)
        }
    }
}

struct AppSettingsCommands: Commands {
    @FocusedBinding(\.isSettingsPresented) private var isSettingsPresented

    var body: some Commands {
        CommandGroup(replacing: .appSettings) {
            Button("Settings…") {
                isSettingsPresented = true
            }
            .keyboardShortcut(",", modifiers: .command)
            .disabled(isSettingsPresented == nil)
        }
    }
}

struct AppViewCommands: Commands {
    @FocusedValue(\.mainWindowActions) private var actions

    var body: some Commands {
        CommandGroup(before: .sidebar) {
            Button("Back") {
                actions?.goBack()
            }
            .keyboardShortcut("[", modifiers: .command)
            .disabled(actions == nil || !(actions?.canGoBack ?? false) || (actions?.isPlaybackDetailPresented ?? false))

            Divider()

            Button("For You") {
                actions?.navigate(.forYou)
            }
            .disabled(actions == nil)

            Button("Discover") {
                actions?.navigate(.browse)
            }
            .keyboardShortcut("1", modifiers: .command)
            .disabled(actions == nil)

            Button("Library") {
                actions?.navigate(.library)
            }
            .keyboardShortcut("2", modifiers: .command)
            .disabled(actions == nil)

            Button("Cloud Drive") {
                actions?.navigate(.drive)
            }
            .keyboardShortcut("3", modifiers: .command)
            .disabled(actions == nil)
        }

        CommandGroup(after: .toolbar) {
            Button((actions?.isPlaybackDetailPresented ?? false) ? "Hide Now Playing" : "Show Now Playing") {
                actions?.togglePlaybackDetail()
            }
            .keyboardShortcut("f", modifiers: [.command, .shift])
            .disabled(actions == nil)
        }
    }
}

struct AppPlaybackCommands: Commands {
    @Bindable var playbackStore: PlaybackStore

    private var playbackModeBinding: Binding<PlaybackMode> {
        Binding(
            get: { playbackStore.playbackMode },
            set: { playbackStore.setPlaybackMode($0) }
        )
    }

    var body: some Commands {
        CommandMenu("Playback") {
            Button(playbackStore.isPlaying ? "Pause" : "Play") {
                playbackStore.togglePlayPause()
            }
            .keyboardShortcut("p", modifiers: .command)
            .disabled(!playbackStore.isControlAvailable)

            Button("Previous") {
                playbackStore.previous()
            }
            .keyboardShortcut(.leftArrow, modifiers: .command)
            .disabled(!playbackStore.isControlAvailable || !playbackStore.isPreviousAvailable)

            Button("Next") {
                playbackStore.next()
            }
            .keyboardShortcut(.rightArrow, modifiers: .command)
            .disabled(!playbackStore.isControlAvailable || !playbackStore.isNextAvailable)

            Divider()

            Button("Increase Volume") {
                playbackStore.increaseVolume()
            }
            .keyboardShortcut(.upArrow, modifiers: .command)
            .disabled(playbackStore.volume >= 0.999)

            Button("Decrease Volume") {
                playbackStore.decreaseVolume()
            }
            .keyboardShortcut(.downArrow, modifiers: .command)
            .disabled(playbackStore.volume <= 0.001)

            Button(playbackStore.isMuted ? "Unmute" : "Mute") {
                playbackStore.toggleMute()
            }
            .keyboardShortcut(.downArrow, modifiers: [.command, .option])

            Divider()

            Menu("Playback Mode") {
                Picker("Playback Mode", selection: playbackModeBinding) {
                    ForEach(PlaybackMode.selectableCases, id: \.self) { mode in
                        Text(mode.helpText)
                            .tag(mode)
                    }
                }
                .pickerStyle(.inline)
                .labelsHidden()
            }
            .disabled(!playbackStore.isControlAvailable || !playbackStore.isPlaybackModeSwitchable)
        }
    }
}

/// Handles bare Spacebar for play/pause without intercepting text inputs, IME composition,
/// focused controls, or modal sheets.
struct SpaceKeyPlayPauseMonitor: NSViewRepresentable {
    var isEnabled: () -> Bool
    var onTogglePlayPause: () -> Void

    func makeNSView(context: Context) -> MonitorView {
        let view = MonitorView()
        view.isEnabled = isEnabled
        view.onTogglePlayPause = onTogglePlayPause
        return view
    }

    func updateNSView(_ nsView: MonitorView, context: Context) {
        nsView.isEnabled = isEnabled
        nsView.onTogglePlayPause = onTogglePlayPause
    }

    static func dismantleNSView(_ nsView: MonitorView, coordinator: ()) {
        nsView.removeMonitor()
    }

    final class MonitorView: NSView {
        private static let spaceKeyCode: UInt16 = 49

        var isEnabled: (() -> Bool)?
        var onTogglePlayPause: (() -> Void)?
        private var monitor: Any?

        isolated deinit {
            removeMonitor()
        }

        override func hitTest(_ point: NSPoint) -> NSView? { nil }

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            removeMonitor()
            guard window != nil else { return }
            monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
                guard let self,
                      let window = self.window,
                      event.window === window,
                      window.isKeyWindow,
                      window.attachedSheet == nil,
                      !window.isSheet,
                      !event.isARepeat,
                      event.keyCode == Self.spaceKeyCode,
                      event.modifierFlags.intersection(.deviceIndependentFlagsMask).isEmpty,
                      self.isEnabled?() == true else {
                    return event
                }

                if let responder = window.firstResponder,
                   responder is NSText || responder is NSControl || responder is NSTextInputClient {
                    return event
                }

                self.onTogglePlayPause?()
                return nil
            }
        }

        func removeMonitor() {
            if let monitor {
                NSEvent.removeMonitor(monitor)
                self.monitor = nil
            }
        }
    }
}
