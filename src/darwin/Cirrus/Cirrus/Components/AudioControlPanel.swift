import CirrusCore
import SwiftUI

private enum EqualizerPresetLabels {
    static func displayName(for key: String) -> String {
        switch key {
        case "Off": String(localized: "Off")
        case "Custom": String(localized: "Custom")
        case "Acoustic": String(localized: "Acoustic")
        case "BassBooster": String(localized: "Bass Booster")
        case "BassReducer": String(localized: "Bass Reducer")
        case "Classical": String(localized: "Classical")
        case "Dance": String(localized: "Dance")
        case "Deep": String(localized: "Deep")
        case "Electronic": String(localized: "Electronic")
        case "HipHop": String(localized: "Hip-Hop")
        case "Jazz": String(localized: "Jazz")
        case "Latin": String(localized: "Latin")
        case "Loudness": String(localized: "Loudness")
        case "Lounge": String(localized: "Lounge")
        case "Piano": String(localized: "Piano")
        case "Pop": String(localized: "Pop")
        case "RNB": String(localized: "R&B")
        case "Rock": String(localized: "Rock")
        case "SmallSpeakers": String(localized: "Small Speakers")
        case "SpokenWord": String(localized: "Spoken Word")
        case "TrebleBooster": String(localized: "Treble Booster")
        case "TrebleReducer": String(localized: "Treble Reducer")
        case "VocalBooster": String(localized: "Vocal Booster")
        default: key
        }
    }

    static func frequencyLabel(for frequencyHz: Double) -> String {
        if frequencyHz >= 1000 {
            let khz = frequencyHz / 1000
            return khz.truncatingRemainder(dividingBy: 1) == 0
                ? "\(Int(khz))K"
                : String(format: "%.1fK", khz)
        }
        return "\(Int(frequencyHz.rounded()))"
    }

    static func gainText(for gain: Double) -> String {
        if abs(gain) < 0.05 {
            return "0"
        }
        let formatted = gain.truncatingRemainder(dividingBy: 1) == 0
            ? String(format: "%.0f", abs(gain))
            : String(format: "%.1f", abs(gain))
        return gain > 0 ? "+\(formatted)" : "-\(formatted)"
    }
}

private struct AudioPanelIconButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        HoverBody(configuration: configuration)
    }

    private struct HoverBody: View {
        let configuration: Configuration
        @State private var isHovered = false

        var body: some View {
            configuration.label
                .foregroundStyle(Color.primary.opacity(0.85))
                .frame(width: 28, height: 28)
                .background(
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(Color.primary.opacity(configuration.isPressed ? 0.14 : (isHovered ? 0.08 : 0)))
                )
                .scaleEffect(configuration.isPressed ? 0.94 : 1)
                .contentShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                .onHover { isHovered = $0 }
                .animation(.easeOut(duration: 0.14), value: isHovered)
                .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
        }
    }
}

private struct EqualizerVerticalSlider: View {
    let gain: Double
    let maxGainAbsolute: Double
    let isEffectActive: Bool
    let frequencyLabel: String
    let onGainChange: (Double) -> Void
    let onReset: () -> Void
    @Binding var isInteracting: Bool

    @State private var isHovered = false
    @State private var isDragging = false

    private let trackWidth: CGFloat = 4
    private let thumbSize: CGFloat = 13

    private var normalizedValue: Double {
        let limit = max(maxGainAbsolute, 1)
        return min(max((gain + limit) / (limit * 2), 0), 1)
    }

    private var isActive: Bool {
        isHovered || isDragging
    }

    var body: some View {
        GeometryReader { proxy in
            let height = max(proxy.size.height, thumbSize)
            let usableHeight = max(height - thumbSize, 1)
            let centerY = height * 0.5
            let thumbCenterY = (1 - normalizedValue) * usableHeight + thumbSize * 0.5
            let fillTopY = min(centerY, thumbCenterY)
            let fillHeight = abs(thumbCenterY - centerY)
            let activeThumbSize: CGFloat = isActive ? thumbSize + 1.5 : thumbSize

            ZStack {
                Capsule(style: .continuous)
                    .fill(Color.primary.opacity(0.14))
                    .frame(width: trackWidth, height: usableHeight)

                if fillHeight > 0.5 {
                    Capsule(style: .continuous)
                        .fill(isEffectActive ? Color.accentColor : Color.secondary.opacity(0.55))
                        .frame(width: trackWidth, height: fillHeight)
                        .position(x: proxy.size.width * 0.5, y: fillTopY + fillHeight * 0.5)
                        .animation(
                            isDragging ? nil : .spring(duration: 0.28, bounce: 0.12),
                            value: gain
                        )
                }

                Circle()
                    .fill(Color.white)
                    .overlay(
                        Circle()
                            .strokeBorder(Color.black.opacity(isActive ? 0.24 : 0.16), lineWidth: 0.5)
                    )
                    .shadow(color: .black.opacity(isActive ? 0.24 : 0.16), radius: isActive ? 2.5 : 1.5, y: 1)
                    .frame(width: activeThumbSize, height: activeThumbSize)
                    .position(x: proxy.size.width * 0.5, y: thumbCenterY)
                    .animation(
                        isDragging ? nil : .spring(duration: 0.28, bounce: 0.12),
                        value: gain
                    )
                    .animation(.easeOut(duration: 0.14), value: isActive)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .contentShape(Rectangle())
            .onHover { hovering in
                isHovered = hovering
                isInteracting = hovering || isDragging
            }
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { gesture in
                        if !isDragging {
                            isDragging = true
                            isInteracting = true
                        }
                        let clampedY = min(max(gesture.location.y - thumbSize * 0.5, 0), usableHeight)
                        let ratio = 1 - (clampedY / usableHeight)
                        let limit = max(maxGainAbsolute, 1)
                        let rawGain = (ratio * 2 - 1) * limit
                        let steppedGain = (rawGain * 2).rounded() / 2
                        if abs(steppedGain - gain) >= 0.01 {
                            onGainChange(steppedGain)
                        }
                    }
                    .onEnded { _ in
                        isDragging = false
                        isInteracting = isHovered
                    }
            )
            .simultaneousGesture(
                TapGesture(count: 2)
                    .onEnded {
                        onReset()
                    }
            )
        }
        .accessibilityElement()
        .accessibilityLabel("\(frequencyLabel) Hz")
        .accessibilityValue("\(EqualizerPresetLabels.gainText(for: gain)) dB")
        .accessibilityAdjustableAction { direction in
            switch direction {
            case .increment:
                onGainChange(min(gain + 1, maxGainAbsolute))
            case .decrement:
                onGainChange(max(gain - 1, -maxGainAbsolute))
            @unknown default:
                break
            }
        }
    }
}

private struct EqualizerBandColumn: View {
    let frequencyHz: Double
    let gain: Double
    let maxGainAbsolute: Double
    let isEffectActive: Bool
    let onGainChange: (Double) -> Void

    @State private var isInteracting = false

    private var frequencyText: String {
        EqualizerPresetLabels.frequencyLabel(for: frequencyHz)
    }

    private var gainText: String {
        EqualizerPresetLabels.gainText(for: gain)
    }

    var body: some View {
        VStack(spacing: 5) {
            Text(gainText)
                .font(.system(size: 10, weight: isInteracting ? .semibold : .regular).monospacedDigit())
                .foregroundStyle(isInteracting ? .primary : .secondary)
                .lineLimit(1)
                .frame(height: 14)

            EqualizerVerticalSlider(
                gain: gain,
                maxGainAbsolute: maxGainAbsolute,
                isEffectActive: isEffectActive,
                frequencyLabel: frequencyText,
                onGainChange: onGainChange,
                onReset: { onGainChange(0) },
                isInteracting: $isInteracting
            )
            .frame(height: 108)

            Text(frequencyText)
                .font(.system(size: 10, weight: .medium).monospacedDigit())
                .foregroundStyle(isInteracting ? .primary : .secondary)
                .lineLimit(1)
                .frame(height: 14)
        }
        .frame(maxWidth: .infinity)
    }
}

struct AudioControlPanel: View {
    private static let systemDefaultDeviceSentinel = ""

    @Bindable var store: PlaybackStore

    private var presetBinding: Binding<String> {
        Binding(
            get: { store.equalizerPresetKey },
            set: { store.selectEqualizerPreset($0) }
        )
    }

    private var outputDeviceBinding: Binding<String> {
        Binding(
            get: { store.resolvedSelectedOutputDeviceId ?? Self.systemDefaultDeviceSentinel },
            set: { newValue in
                store.selectOutputDevice(newValue == Self.systemDefaultDeviceSentinel ? nil : newValue)
            }
        )
    }

    private var volumeBinding: Binding<Double> {
        Binding(
            get: { store.volume },
            set: { store.setVolume($0) }
        )
    }

    private var builtInPresetKeys: [String] {
        store.availableEqualizerPresetKeys.filter { $0 != "Off" && $0 != "Custom" }
    }

    private var isEqualizerActive: Bool {
        store.equalizerPresetKey != "Off"
            || store.equalizerBandGains.contains(where: { abs($0) >= 0.05 })
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            equalizerSection

            Divider()

            outputDeviceSection

            Divider()

            volumeSection
        }
        .padding(16)
        .frame(width: 392)
        .onAppear {
            store.refreshOutputDevices()
        }
    }

    // MARK: - Sections

    private var equalizerSection: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Label {
                    Text("Equalizer")
                        .font(.system(size: 13, weight: .semibold))
                } icon: {
                    Image(systemName: "slider.vertical.3")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundStyle(.secondary)
                }

                Spacer(minLength: 8)

                Picker("Equalizer Preset", selection: presetBinding) {
                    Text(EqualizerPresetLabels.displayName(for: "Off"))
                        .tag("Off")

                    if !builtInPresetKeys.isEmpty {
                        Divider()
                        ForEach(builtInPresetKeys, id: \.self) { key in
                            Text(EqualizerPresetLabels.displayName(for: key))
                                .tag(key)
                        }
                    }

                    Divider()
                    Text(EqualizerPresetLabels.displayName(for: "Custom"))
                        .tag("Custom")
                }
                .labelsHidden()
                .pickerStyle(.menu)
                .frame(width: 158)
            }

            equalizerBandsView
        }
    }

    private var equalizerBandsView: some View {
        let bandCount = min(store.equalizerBandFrequencies.count, store.equalizerBandGains.count)

        return ZStack {
            // 0 dB center reference hairline aligned with the midpoint of the 108 pt slider tracks.
            Rectangle()
                .fill(Color.primary.opacity(0.12))
                .frame(height: 1)
                .padding(.horizontal, 12)
                .allowsHitTesting(false)

            HStack(spacing: 0) {
                ForEach(0..<bandCount, id: \.self) { index in
                    EqualizerBandColumn(
                        frequencyHz: store.equalizerBandFrequencies[index],
                        gain: store.equalizerBandGains[index],
                        maxGainAbsolute: store.equalizerMaxGainAbsolute,
                        isEffectActive: isEqualizerActive,
                        onGainChange: { newGain in
                            store.setEqualizerBandGain(at: index, gainDb: newGain)
                        }
                    )
                }
            }
            .padding(.horizontal, 6)
            .padding(.vertical, 10)
        }
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(Color.primary.opacity(0.04))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .strokeBorder(Color.primary.opacity(0.07), lineWidth: 0.5)
        )
    }

    private var outputDeviceSection: some View {
        HStack(spacing: 8) {
            Label {
                Text("Output Device")
                    .font(.system(size: 13, weight: .semibold))
            } icon: {
                Image(systemName: "hifispeaker")
                    .font(.system(size: 13, weight: .medium))
                    .foregroundStyle(.secondary)
            }

            Spacer(minLength: 8)

            if store.isSwitchingOutputDevice {
                ProgressView()
                    .controlSize(.small)
                    .scaleEffect(0.75)
            }

            Picker("Output Device", selection: outputDeviceBinding) {
                Text("System Default")
                    .tag(Self.systemDefaultDeviceSentinel)

                if !store.availableOutputDevices.isEmpty {
                    Divider()
                    ForEach(store.availableOutputDevices) { device in
                        Text(device.name)
                            .tag(device.id)
                    }
                }
            }
            .labelsHidden()
            .pickerStyle(.menu)
            .frame(width: 196)
            .disabled(!store.canSelectOutputDevice)
        }
    }

    private var volumeSection: some View {
        HStack(spacing: 10) {
            Button {
                store.toggleMute()
            } label: {
                Image(systemName: store.volumeSymbolName)
                    .font(.system(size: 14, weight: .medium))
                    .contentTransition(.symbolEffect(.replace))
            }
            .buttonStyle(AudioPanelIconButtonStyle())
            .help(store.isMuted ? "Unmute" : "Mute")

            GlidySlider(
                value: volumeBinding,
                range: 0...1,
                axis: .horizontal,
                cornerRadius: 6,
                scaleFactor: 1,
                updateOnInteraction: true
            )
            .frame(height: 12)

            Text(store.volumePercentageText)
                .font(.system(size: 12, weight: .medium).monospacedDigit())
                .foregroundStyle(.secondary)
                .frame(width: 36, alignment: .trailing)
        }
    }
}

#if DEBUG
#Preview("Audio Control Panel") {
    @Previewable @State var store = PlaybackStore.preview()
    AudioControlPanel(store: store)
}
#endif
