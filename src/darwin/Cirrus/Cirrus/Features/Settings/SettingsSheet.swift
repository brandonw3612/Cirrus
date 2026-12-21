import CirrusCore
import Foundation
import SwiftUI

struct SettingsSheet: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(ThemeStore.self) private var themeStore
    @Environment(LanguageStore.self) private var languageStore
    @Environment(SoftwareUpdateStore.self) private var softwareUpdateStore
    @Environment(AccountStore.self) private var accountStore

    @State private var viewModel: SettingsViewModel
    @State private var isLoginSheetPresented = false
    @State private var isLogoutConfirmationPresented = false
    @State private var lastFmAuthSession: LastFmAuthSession?
    @State private var updateSourceModeDraft: UpdateSourceKind = .officialGitHub
    @State private var updateSourceDraft: String = ""
    @State private var updateSourceValidationError: String?
    @State private var updateSourceStatusMessage: String?

    init() {
        _viewModel = State(initialValue: SettingsViewModel())
    }

    #if DEBUG
    init(previewViewModel: SettingsViewModel) {
        _viewModel = State(initialValue: previewViewModel)
    }
    #endif

    private var authorCreditText: AttributedString {
        (try? AttributedString(markdown: AppAboutInfo.authorCreditMarkdown))
            ?? AttributedString(String(localized: "A project by @brandonw3612. Made with love in the Netherlands."))
    }

    private var audioQualityBinding: Binding<AudioQuality> {
        Binding(
            get: { viewModel.selectedAudioQuality },
            set: { viewModel.setAudioQuality($0) }
        )
    }

    private var directSwitchBinding: Binding<Bool> {
        Binding(
            get: { viewModel.snapshot.isDirectSwitchEnabled },
            set: { viewModel.setDirectSwitchEnabled($0) }
        )
    }

    private var crossfadeEnabledBinding: Binding<Bool> {
        Binding(
            get: { viewModel.snapshot.isAudioCrossfadeEnabled },
            set: { viewModel.setAudioCrossfadeEnabled($0) }
        )
    }

    private var crossfadeDurationBinding: Binding<Double> {
        Binding(
            get: { viewModel.snapshot.audioCrossfadeDuration },
            set: { viewModel.setAudioCrossfadeDuration($0) }
        )
    }

    private var proxyModeBinding: Binding<ProxyMode> {
        Binding(
            get: { viewModel.proxyModeDraft },
            set: { viewModel.selectProxyMode($0) }
        )
    }

    private var ipFixBinding: Binding<Bool> {
        Binding(
            get: { viewModel.snapshot.isIpFixEnabled },
            set: { viewModel.setIpFixEnabled($0) }
        )
    }

    private var httpFallbackBinding: Binding<Bool> {
        Binding(
            get: { viewModel.snapshot.isHttpFallbackEnabled },
            set: { viewModel.setHttpFallbackEnabled($0) }
        )
    }

    var body: some View {
        @Bindable var themeStore = themeStore
        @Bindable var languageStore = languageStore
        @Bindable var softwareUpdateStore = softwareUpdateStore

        VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text("Settings")
                    .font(.title.bold())
                Spacer()
            }
            .padding(20)

            Form {
                accountSection
                appearanceSection(
                    themeBinding: $themeStore.theme,
                    languageBinding: $languageStore.language
                )
                playbackSection
                networkSection
                softwareUpdateSection(updateStore: softwareUpdateStore)
                aboutSection
            }
            .formStyle(.grouped)
            .scrollContentBackground(.hidden)

            HStack {
                Spacer()

                Button {
                    dismiss()
                } label: {
                    Text("Done")
                        .font(.body)
                        .padding(4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glassProminent)
                .keyboardShortcut(.defaultAction)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 16)
        }
        .frame(width: 520)
        .frame(minHeight: 520, idealHeight: 620, maxHeight: 720)
        .onExitCommand {
            dismiss()
        }
        .task(id: accountStore.isCoreReady) {
            guard ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            viewModel.attachIfNeeded(isCoreReady: accountStore.isCoreReady)
        }
        .onAppear {
            syncUpdateSourceDraft()
        }
        .sheet(isPresented: $isLoginSheetPresented) {
            #if DEBUG
            if ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] == "1" {
                ProxyLoginSheet(
                    viewModel: ProxyLoginViewModel(
                        port: 8080,
                        state: .capturing,
                        isCertificateTrusted: false
                    ),
                    autoStart: false
                )
                .environment(accountStore)
            } else {
                ProxyLoginSheet()
                    .environment(accountStore)
            }
            #else
            ProxyLoginSheet()
                .environment(accountStore)
            #endif
        }
        .sheet(item: $lastFmAuthSession) { session in
            LastFmLoginSheet(authURL: session.url) { callbackUrl in
                await viewModel.completeLastFmCallback(callbackUrl)
            }
        }
        .alert("Cirrus", isPresented: $isLogoutConfirmationPresented) {
            Button("Confirm", role: .destructive) {
                Task {
                    await accountStore.logOut()
                }
            }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Are you sure you want to log out current account? If you need to use it later, another authentication is required.")
        }
        .previewTheme(themeStore)
    }

    // MARK: - Sections

    private var accountSection: some View {
        Section("Account") {
            if let user = accountStore.user {
                HStack(spacing: 12) {
                    avatarView(size: 40)

                    VStack(alignment: .leading, spacing: 2) {
                        Text(user.nickname)
                            .font(.headline)
                            .lineLimit(1)
                            .truncationMode(.tail)

                        Text("NetEase Cloud Music")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                    }

                    Spacer()

                    Button(role: .destructive) {
                        isLogoutConfirmationPresented = true
                    } label: {
                        Text("Log out")
                            .font(.body)
                            .padding(4)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                    .disabled(accountStore.isLoading)
                }
                .padding(.vertical, 2)
            } else {
                HStack(spacing: 12) {
                    Image(systemName: "person.crop.circle")
                        .font(.system(size: 32))
                        .foregroundStyle(.secondary)
                        .frame(width: 40, height: 40)

                    VStack(alignment: .leading, spacing: 2) {
                        Text("Not signed in")
                            .font(.headline)

                        Text("Sign in with NetEase Cloud Music to access your account.")
                            .font(.subheadline)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }

                    Spacer()

                    Button {
                        isLoginSheetPresented = true
                    } label: {
                        Text("Log in")
                            .font(.body)
                            .padding(4)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glassProminent)
                    .disabled(!accountStore.isCoreReady || accountStore.isLoading)
                }
                .padding(.vertical, 2)
            }

            if viewModel.lastFm.isConfigured || viewModel.lastFm.isAuthenticated {
                lastFmRow
            }
        }
    }

    private var lastFmRow: some View {
        HStack(spacing: 12) {
            Image(systemName: "waveform.badge.mic")
                .font(.system(size: 18, weight: .medium))
                .foregroundStyle(.secondary)
                .frame(width: 32, height: 32)
                .background(.quaternary.opacity(0.6), in: .circle)

            VStack(alignment: .leading, spacing: 2) {
                Text("Last.fm")
                    .font(.body.weight(.medium))

                if viewModel.lastFm.isAuthenticated, let username = viewModel.lastFm.username, !username.isEmpty {
                    Text("Connected as \"\(username)\".")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                } else {
                    Text("Scrobble tracks you listen to on Last.fm.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            Spacer()

            if viewModel.lastFm.isAuthenticating {
                ProgressView()
                    .controlSize(.small)
            } else if viewModel.lastFm.isAuthenticated {
                Button("Disconnect") {
                    viewModel.disconnectLastFm()
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
            } else {
                Button("Connect") {
                    if let url = viewModel.lastFmAuthenticationURL() {
                        lastFmAuthSession = LastFmAuthSession(url: url)
                    }
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
                .disabled(!viewModel.lastFm.isConfigured)
            }
        }
        .padding(.vertical, 2)
    }

    private func appearanceSection(
        themeBinding: Binding<AppTheme>,
        languageBinding: Binding<AppLanguage>
    ) -> some View {
        Section("Appearance") {
            HStack {
                Text("Theme")
                Spacer()
                GlassPicker(
                    AppTheme.allCases,
                    selection: themeBinding,
                    toolTip: \.displayName,
                    systemImage: \.symbolName
                )
                .controlSize(.large)
            }

            Picker("Language", selection: languageBinding) {
                ForEach(AppLanguage.allCases) { option in
                    Text(option.displayName).tag(option)
                }
            }

            if languageStore.requiresRestart {
                HStack(spacing: 10) {
                    Label("Restart Cirrus to apply the new language.", systemImage: "info.circle")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                    Spacer()
                    Button("Quit Cirrus") {
                        languageStore.quitToApplyLanguage()
                    }
                    .controlSize(.small)
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                }
            }
        }
    }

    private var playbackSection: some View {
        Section("Playback") {
            Picker("Audio Quality", selection: audioQualityBinding) {
                ForEach(viewModel.availableAudioQualities, id: \.self) { quality in
                    Text(quality.displayName).tag(quality)
                }
            }

            Toggle(isOn: directSwitchBinding) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Direct Switch")
                    Text("Skip straight to the previous track instead of restarting the current one.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            Toggle(isOn: crossfadeEnabledBinding) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Audio Crossfade")
                    Text("Smoothly blend the end of one track into the next.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            if viewModel.snapshot.isAudioCrossfadeEnabled {
                HStack(spacing: 12) {
                    Text("Crossfade Duration")
                    Spacer()
                    Slider(value: crossfadeDurationBinding, in: 3...12, step: 1)
                        .frame(width: 150)
                    Text("\(Int(viewModel.snapshot.audioCrossfadeDuration.rounded())) s")
                        .font(.callout.monospacedDigit())
                        .foregroundStyle(.secondary)
                        .frame(width: 34, alignment: .trailing)
                }
            }
        }
    }

    private var networkSection: some View {
        Section("Network") {
            Picker("Web Proxy", selection: proxyModeBinding) {
                ForEach(ProxyMode.selectableCases, id: \.self) { mode in
                    Text(mode.displayName).tag(mode)
                }
            }

            if viewModel.proxyModeDraft == .customProxy {
                VStack(alignment: .leading, spacing: 8) {
                    HStack(spacing: 8) {
                        TextField("Host (e.g. 127.0.0.1)", text: $viewModel.customProxyHostDraft)
                            .textFieldStyle(.roundedBorder)
                            .onSubmit { viewModel.applyCustomProxy() }
                            .onChange(of: viewModel.customProxyHostDraft) { _, _ in
                                viewModel.proxyValidationError = nil
                                viewModel.proxyStatusMessage = nil
                            }

                        TextField("Port", text: $viewModel.customProxyPortDraft)
                            .textFieldStyle(.roundedBorder)
                            .frame(width: 82)
                            .onSubmit { viewModel.applyCustomProxy() }
                            .onChange(of: viewModel.customProxyPortDraft) { _, _ in
                                viewModel.proxyValidationError = nil
                                viewModel.proxyStatusMessage = nil
                            }

                        Button("Apply") {
                            viewModel.applyCustomProxy()
                        }
                        .buttonBorderShape(.capsule)
                        .buttonStyle(.glass)
                        .disabled(!viewModel.hasPendingCustomProxyChanges)
                    }

                    if let error = viewModel.proxyValidationError {
                        Text(error)
                            .font(.caption)
                            .foregroundStyle(.red)
                    } else if let status = viewModel.proxyStatusMessage {
                        Label(status, systemImage: "checkmark.circle.fill")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }
                .padding(.vertical, 2)
            }

            Toggle(isOn: ipFixBinding) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Roaming")
                    Text("Enable this option to listen to music outside of mainland China.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            Toggle(isOn: httpFallbackBinding) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("HTTP Fallback")
                    Text("Use HTTP instead of HTTPS for API requests when secure connections fail.")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
        }
    }

    private var updateSourceModeBinding: Binding<UpdateSourceKind> {
        Binding(
            get: { updateSourceModeDraft },
            set: { selectUpdateSourceMode($0) }
        )
    }

    private var hasPendingCustomUpdateSourceChanges: Bool {
        guard updateSourceModeDraft == .customStaticMirror else { return false }
        let trimmed = updateSourceDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return false }
        if softwareUpdateStore.activeUpdateSource.kind != .customStaticMirror {
            return true
        }
        guard let resolved = UpdateSourceResolver.resolve(trimmed) else {
            return trimmed != softwareUpdateStore.activeUpdateSource.displayValue
        }
        return resolved != softwareUpdateStore.activeUpdateSource
    }

    private func syncUpdateSourceDraft() {
        let active = softwareUpdateStore.activeUpdateSource
        updateSourceModeDraft = active.kind
        updateSourceDraft = active.kind == .customStaticMirror ? active.displayValue : ""
        updateSourceValidationError = nil
        updateSourceStatusMessage = nil
    }

    private func selectUpdateSourceMode(_ mode: UpdateSourceKind) {
        updateSourceModeDraft = mode
        updateSourceValidationError = nil
        updateSourceStatusMessage = nil

        switch mode {
        case .officialGitHub:
            _ = softwareUpdateStore.applyUpdateSource(UpdateSourceResolver.officialGitHubSlug)
        case .customStaticMirror:
            if updateSourceDraft.isEmpty, softwareUpdateStore.activeUpdateSource.kind == .customStaticMirror {
                updateSourceDraft = softwareUpdateStore.activeUpdateSource.displayValue
            }
        }
    }

    private func applyCustomUpdateSource() {
        updateSourceValidationError = nil
        updateSourceStatusMessage = nil

        guard let resolved = softwareUpdateStore.applyUpdateSource(updateSourceDraft) else {
            updateSourceValidationError = String(localized: "Enter a valid HTTP/HTTPS URL.")
            return
        }

        updateSourceModeDraft = resolved.kind
        updateSourceDraft = resolved.kind == .customStaticMirror ? resolved.displayValue : ""
        updateSourceStatusMessage = String(localized: "Saved.")
    }

    private func softwareUpdateSection(updateStore: SoftwareUpdateStore) -> some View {
        @Bindable var updateStore = updateStore

        return Section("Updates") {
            HStack {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Check for Updates")
                    if let lastChecked = updateStore.lastUpdateCheckDate {
                        Text("Last checked: \(lastChecked.formatted(date: .abbreviated, time: .shortened)).")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }

                Spacer()

                Button("Check Now") {
                    updateStore.checkForUpdates()
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
                .disabled(!updateStore.canCheckForUpdates)
            }

            Toggle("Check Automatically", isOn: $updateStore.automaticallyChecksForUpdates)

            if updateStore.automaticallyChecksForUpdates && updateStore.allowsAutomaticUpdates {
                Toggle("Download Automatically", isOn: $updateStore.automaticallyDownloadsUpdates)
            }

            Toggle("Preview Builds", isOn: $updateStore.arePreviewBuildsEnabled)

            Picker("Source", selection: updateSourceModeBinding) {
                Text("GitHub").tag(UpdateSourceKind.officialGitHub)
                Text("Custom").tag(UpdateSourceKind.customStaticMirror)
            }

            if updateSourceModeDraft == .customStaticMirror {
                VStack(alignment: .leading, spacing: 8) {
                    HStack(spacing: 8) {
                        TextField(
                            text: $updateSourceDraft,
                            prompt: Text(verbatim: "https://mirror.example.com/cirrus/")
                        ) {
                            Text("Mirror URL")
                        }
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .onSubmit { applyCustomUpdateSource() }
                        .onChange(of: updateSourceDraft) { _, _ in
                            updateSourceValidationError = nil
                            updateSourceStatusMessage = nil
                        }

                        Button("Apply") {
                            applyCustomUpdateSource()
                        }
                        .buttonBorderShape(.capsule)
                        .buttonStyle(.glass)
                        .disabled(!hasPendingCustomUpdateSourceChanges)
                    }

                    if let error = updateSourceValidationError {
                        Text(error)
                            .font(.caption)
                            .foregroundStyle(.red)
                    } else if let status = updateSourceStatusMessage {
                        Label(status, systemImage: "checkmark.circle.fill")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                }
                .padding(.vertical, 2)
            }
        }
    }

    private var aboutSection: some View {
        Section("About") {
            VStack(alignment: .leading, spacing: 2) {
                Text(AppAboutInfo.appName)
                    .font(.headline)
                Text(authorCreditText)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.vertical, 2)

            LabeledContent("Version", value: AppAboutInfo.versionDisplay)

            LabeledContent("License") {
                Link(destination: AppAboutInfo.licenseURL) {
                    HStack(spacing: 4) {
                        Text(AppAboutInfo.licenseName)
                        Image(systemName: "arrow.up.right")
                            .font(.caption2.weight(.semibold))
                    }
                }
                .help(AppAboutInfo.licenseURL.absoluteString)
            }

            externalLinkRow(title: String(localized: "View on GitHub"), url: AppAboutInfo.repositoryURL)

            DisclosureGroup("Open-Source References") {
                ForEach(AppAboutInfo.openSourceReferences) { reference in
                    externalLinkRow(title: reference.name, url: reference.url)
                }
            }
        }
    }

    private func externalLinkRow(title: String, url: URL) -> some View {
        Link(destination: url) {
            HStack(spacing: 8) {
                Text(title)
                    .foregroundStyle(.primary)
                Spacer()
                Image(systemName: "arrow.up.right")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.tertiary)
            }
            .contentShape(Rectangle())
        }
        .help(url.absoluteString)
    }

    private func avatarView(size: CGFloat) -> some View {
        RemoteImage(url: accountStore.avatarURL(size: Int(size * 2)), maxPixelSize: size * 2) {
            Image(systemName: "person.crop.circle.fill")
                .font(.system(size: size * 0.85))
                .foregroundStyle(.secondary)
        }
        .frame(width: size, height: size)
        .clipShape(.circle)
    }
}

// MARK: - Previews

#if DEBUG
extension SettingsViewModel {
    static func previewSignedIn() -> SettingsViewModel {
        SettingsViewModel(
            previewSnapshot: SettingsSnapshot(
                audioQuality: .lossless,
                availableAudioQualities: [.standard, .higher, .lossless, .hiRes, .spatial, .surround, .master],
                isDirectSwitchEnabled: false,
                isAudioCrossfadeEnabled: true,
                audioCrossfadeDuration: 6,
                proxyMode: .customProxy,
                customProxyHost: "127.0.0.1",
                customProxyPort: 7890,
                isIpFixEnabled: true,
                isHttpFallbackEnabled: false
            ),
            previewLastFm: LastFmStateSnapshot(
                isAvailable: true,
                isConfigured: true,
                isAuthenticated: true,
                isAuthenticating: false,
                username: "alex_music"
            )
        )
    }
}

#Preview("Signed Out") {
    SettingsSheet(previewViewModel: SettingsViewModel(previewSnapshot: SettingsViewModel.defaultSnapshot()))
        .environment(ThemeStore.preview())
        .environment(LanguageStore.preview())
        .environment(SoftwareUpdateStore.preview())
        .environment(AccountStore.preview(signedIn: false))
}

#Preview("Signed In") {
    SettingsSheet(previewViewModel: SettingsViewModel.previewSignedIn())
        .environment(ThemeStore.preview())
        .environment(LanguageStore.preview(language: .simplifiedChinese, launchLanguage: .system))
        .environment(SoftwareUpdateStore.preview())
        .environment(AccountStore.preview(signedIn: true))
}
#endif
