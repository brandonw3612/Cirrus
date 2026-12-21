import CirrusCore
import Foundation
import SwiftUI

private struct SubtleIconButton: View {
    let systemName: String
    var tint: Color? = nil
    let helpText: LocalizedStringKey
    let action: () -> Void

    @State private var isHovered = false

    var body: some View {
        Button(action: action) {
            Image(systemName: systemName)
                .font(.system(size: 12, weight: .medium))
                .foregroundStyle(tint ?? (isHovered ? Color.primary : Color.secondary))
                .frame(width: 24, height: 24)
                .background(
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(Color.primary.opacity(isHovered ? 0.08 : 0))
                )
                .contentShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        }
        .buttonStyle(.plain)
        .focusEffectDisabled()
        .onHover { isHovered = $0 }
        .help(helpText)
        .animation(.easeOut(duration: 0.12), value: isHovered)
    }
}

struct ProxyLoginSheet: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(AccountStore.self) private var accountStore

    @State private var viewModel: ProxyLoginViewModel
    @State private var copiedField: String?
    private let autoStart: Bool

    init(viewModel: ProxyLoginViewModel = ProxyLoginViewModel(), autoStart: Bool = true) {
        _viewModel = State(initialValue: viewModel)
        self.autoStart = autoStart
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            headerSection

            VStack(alignment: .leading, spacing: 6) {
                groupedCard {
                    proxyRow(
                        title: String(localized: "IP Address"),
                        value: viewModel.host,
                        fieldKey: "host",
                        canCopy: true
                    )

                    Divider()
                        .padding(.leading, 14)

                    proxyRow(
                        title: String(localized: "Port"),
                        value: viewModel.port.map(String.init) ?? "—",
                        fieldKey: "port",
                        canCopy: viewModel.port != nil
                    )

                    if viewModel.port != nil {
                        Divider()
                            .padding(.leading, 14)

                        certificateRow
                    }
                }

                if let hint = viewModel.certificateHintMessage {
                    Text(hint)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .padding(.horizontal, 4)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }

            statusCard

            HStack(spacing: 10) {
                Spacer()

                Button {
                    Task {
                        await viewModel.cancel(accountStore: accountStore)
                        dismiss()
                    }
                } label: {
                    Text("Cancel")
                        .font(.body)
                        .padding(4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
                .keyboardShortcut(.cancelAction)
                .disabled(viewModel.isWorkingOnAction)

                Button {
                    Task {
                        await viewModel.finish(accountStore: accountStore)
                        dismiss()
                    }
                } label: {
                    Text("Finish")
                        .font(.body)
                        .padding(4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glassProminent)
                .keyboardShortcut(.defaultAction)
                .disabled(!viewModel.isReady || viewModel.isWorkingOnAction)
            }
            .padding(.top, 2)
        }
        .padding(20)
        .frame(width: 400)
        .animation(.snappy(duration: 0.25), value: viewModel.state)
        .animation(.snappy(duration: 0.2), value: viewModel.isCertificateTrusted)
        .interactiveDismissDisabled()
        .task {
            guard autoStart,
                  ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            await viewModel.start()
        }
        .onDisappear {
            viewModel.cleanupOnDisappear()
        }
    }

    // MARK: - Sections

    private var headerSection: some View {
        HStack(alignment: .center, spacing: 12) {
            Image(systemName: "network.badge.shield.half.filled")
                .font(.system(size: 20, weight: .medium))
                .foregroundStyle(.tint)
                .frame(width: 40, height: 40)
                .background(.tint.opacity(0.14), in: RoundedRectangle(cornerRadius: 10, style: .continuous))

            VStack(alignment: .leading, spacing: 2) {
                Text("Login via Proxy")
                    .font(.headline)

                Text("Set the proxy server of NetEase Music as follows.")
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private func proxyRow(
        title: String,
        value: String,
        fieldKey: String,
        canCopy: Bool
    ) -> some View {
        HStack(spacing: 8) {
            Text(title)
                .foregroundStyle(.primary)

            Spacer()

            Text(value)
                .font(.body.monospaced())
                .foregroundStyle(.secondary)
                .textSelection(.enabled)

            if canCopy {
                SubtleIconButton(
                    systemName: copiedField == fieldKey ? "checkmark" : "doc.on.doc",
                    tint: copiedField == fieldKey ? .green : nil,
                    helpText: "Copy \(title)"
                ) {
                    copyToPasteboard(value, fieldKey: fieldKey)
                }
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
    }

    private var certificateRow: some View {
        HStack(spacing: 8) {
            Text("CA Certificate")
                .foregroundStyle(.primary)

            Spacer()

            if viewModel.isCertificateTrusted {
                HStack(spacing: 5) {
                    Image(systemName: "checkmark.circle.fill")
                        .font(.subheadline)
                        .foregroundStyle(.green)
                    Text("Trusted")
                        .foregroundStyle(.secondary)
                }
            } else if viewModel.isTrustingCertificate {
                ProgressView()
                    .controlSize(.small)
            } else {
                Button {
                    Task {
                        await viewModel.trustCertificate()
                    }
                } label: {
                    Text("Trust")
                        .font(.body)
                        .padding(.horizontal, 4)
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
            }

            SubtleIconButton(
                systemName: "folder",
                helpText: "Reveal CA Certificate in Finder"
            ) {
                viewModel.revealCertificateInFinder()
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 9)
    }

    private var statusCard: some View {
        groupedCard {
            HStack(spacing: 10) {
                switch viewModel.state {
                case .preparing:
                    ProgressView()
                        .controlSize(.small)
                    Text("Preparing proxy server…")
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                    Spacer()

                case .capturing:
                    ProgressView()
                        .controlSize(.small)
                    Text("Capturing requests…")
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                    Spacer()

                case .verifying:
                    ProgressView()
                        .controlSize(.small)
                    Text("Verifying user credentials…")
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                    Spacer()

                case .ready(let user):
                    userAvatar(for: user)

                    VStack(alignment: .leading, spacing: 1) {
                        Text(user.nickname)
                            .font(.subheadline.weight(.medium))
                            .lineLimit(1)
                            .truncationMode(.tail)
                        Text("Ready to finish signing in")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }

                    Spacer()

                    Image(systemName: "checkmark.circle.fill")
                        .font(.title3)
                        .foregroundStyle(.green)

                case .error(let detail):
                    Image(systemName: "exclamationmark.triangle.fill")
                        .foregroundStyle(.red)

                    VStack(alignment: .leading, spacing: 2) {
                        Text("An error occurred.")
                            .font(.subheadline.weight(.medium))
                            .foregroundStyle(.red)
                        if let detail, !detail.isEmpty {
                            Text(detail)
                                .font(.caption)
                                .foregroundStyle(.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }

                    Spacer()
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 10)
        }
    }

    // MARK: - Helpers

    private func groupedCard<Content: View>(@ViewBuilder content: () -> Content) -> some View {
        VStack(spacing: 0) {
            content()
        }
        .background(.quaternary.opacity(0.45), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay {
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(.separator.opacity(0.5), lineWidth: 0.5)
        }
    }

    private func userAvatar(for user: UserProfile) -> some View {
        RemoteImage(url: NeteaseImageURL.resized(user.avatarImageUrl, size: 64), maxPixelSize: 64) {
            Image(systemName: "person.crop.circle.fill")
                .font(.title2)
                .foregroundStyle(.secondary)
        }
        .frame(width: 28, height: 28)
        .clipShape(.circle)
    }

    private func copyToPasteboard(_ value: String, fieldKey: String) {
        PasteboardService.copy(value)
        copiedField = fieldKey
        Task {
            try? await Task.sleep(for: .seconds(1.5))
            if copiedField == fieldKey {
                copiedField = nil
            }
        }
    }
}

#if DEBUG
#Preview("Capturing") {
    ProxyLoginSheet(
        viewModel: ProxyLoginViewModel(
            port: 8080,
            state: .capturing,
            isCertificateTrusted: false
        ),
        autoStart: false
    )
    .environment(AccountStore.preview(signedIn: false))
}

#Preview("Ready") {
    ProxyLoginSheet(
        viewModel: ProxyLoginViewModel(
            port: 8080,
            state: .ready(.previewSample()),
            isCertificateTrusted: true
        ),
        autoStart: false
    )
    .environment(AccountStore.preview(signedIn: false))
}
#endif
