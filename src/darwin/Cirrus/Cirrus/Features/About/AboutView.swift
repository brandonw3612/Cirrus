import AppKit
import SwiftUI

struct AboutView: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(\.openURL) private var openURL
    @Environment(ThemeStore.self) private var themeStore

    @State private var isReferencesPresented = false

    private var authorCreditText: AttributedString {
        (try? AttributedString(markdown: AppAboutInfo.authorCreditMarkdown))
            ?? AttributedString(String(localized: "A project by @brandonw3612. Made with love in the Netherlands."))
    }

    var body: some View {
        VStack(spacing: 16) {
            appIconView

            VStack(spacing: 4) {
                Text(AppAboutInfo.appName)
                    .font(.title.bold())

                Text("Version \(AppAboutInfo.versionDisplay)")
                    .font(.callout.monospacedDigit())
                    .foregroundStyle(.secondary)
                    .textSelection(.enabled)
            }

            Text(AppAboutInfo.summary)
                .font(.subheadline)
                .foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.horizontal, 8)

            GlassEffectContainer(spacing: 8) {
                HStack(spacing: 8) {
                    Button {
                        openURL(AppAboutInfo.repositoryURL)
                    } label: {
                        Label("GitHub", systemImage: "chevron.left.forwardslash.chevron.right")
                            .font(.callout)
                            .padding(.horizontal, 4)
                            .padding(.vertical, 2)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                    .help(AppAboutInfo.repositoryURL.absoluteString)

                    Button {
                        openURL(AppAboutInfo.licenseURL)
                    } label: {
                        Label(AppAboutInfo.licenseName, systemImage: "doc.text")
                            .font(.callout)
                            .padding(.horizontal, 4)
                            .padding(.vertical, 2)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                    .help(AppAboutInfo.licenseURL.absoluteString)

                    Button {
                        isReferencesPresented.toggle()
                    } label: {
                        Label("Acknowledgements", systemImage: "books.vertical")
                            .font(.callout)
                            .padding(.horizontal, 4)
                            .padding(.vertical, 2)
                    }
                    .buttonBorderShape(.capsule)
                    .buttonStyle(.glass)
                    .popover(isPresented: $isReferencesPresented, arrowEdge: .bottom) {
                        OpenSourceReferencesPopover()
                            .environment(themeStore)
                    }
                }
            }
            .padding(.top, 2)

            Divider()
                .padding(.top, 2)

            VStack(spacing: 6) {
                Text(authorCreditText)
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .multilineTextAlignment(.center)

                Text(AppAboutInfo.licenseNote)
                    .font(.caption)
                    .foregroundStyle(.tertiary)
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.horizontal, 28)
        .padding(.top, 18)
        .padding(.bottom, 24)
        .frame(width: 400)
        .background(AboutWindowConfigurator())
        .onExitCommand {
            dismiss()
        }
        .previewTheme(themeStore)
    }

    @ViewBuilder
    private var appIconView: some View {
        if let iconImage = NSApp?.applicationIconImage {
            Image(nsImage: iconImage)
                .resizable()
                .interpolation(.high)
                .scaledToFit()
                .frame(width: 88, height: 88)
        } else {
            Image(systemName: "opticaldisc")
                .font(.system(size: 56))
                .foregroundStyle(.tint)
                .frame(width: 88, height: 88)
        }
    }
}

private struct OpenSourceReferencesPopover: View {
    @Environment(ThemeStore.self) private var themeStore

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Open-Source References")
                .font(.headline)
                .padding(.horizontal, 14)
                .padding(.top, 12)

            Divider()

            ScrollView {
                VStack(spacing: 2) {
                    ForEach(AppAboutInfo.openSourceReferences) { reference in
                        OpenSourceReferenceRow(reference: reference)
                    }
                }
                .padding(.horizontal, 8)
                .padding(.bottom, 10)
            }
            .frame(maxHeight: 260)
        }
        .frame(width: 300)
        .previewTheme(themeStore)
    }
}

private struct OpenSourceReferenceRow: View {
    let reference: OpenSourceReference
    @State private var isHovered = false

    var body: some View {
        Link(destination: reference.url) {
            HStack(spacing: 8) {
                Text(reference.name)
                    .font(.callout)
                    .foregroundStyle(.primary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                Spacer()
                Image(systemName: "arrow.up.right")
                    .font(.caption2.weight(.semibold))
                    .foregroundStyle(isHovered ? .secondary : .tertiary)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 6)
            .background(
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(Color.primary.opacity(isHovered ? 0.08 : 0))
            )
            .contentShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
        }
        .onHover { isHovered = $0 }
        .help(reference.url.absoluteString)
    }
}

/// Configures the About window to behave like a standard macOS About panel:
/// draggable by its background, without minimize or fullscreen buttons.
private struct AboutWindowConfigurator: NSViewRepresentable {
    func makeNSView(context: Context) -> AnchorView {
        AnchorView()
    }

    func updateNSView(_ nsView: AnchorView, context: Context) {}

    final class AnchorView: NSView {
        private weak var configuredWindow: NSWindow?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            guard ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1" else {
                return
            }
            guard let window, configuredWindow !== window else { return }
            configuredWindow = window
            window.isMovableByWindowBackground = true
            window.isExcludedFromWindowsMenu = true
            window.standardWindowButton(.miniaturizeButton)?.isHidden = true
            window.standardWindowButton(.zoomButton)?.isHidden = true
        }
    }
}

#if DEBUG
#Preview("About") {
    AboutView()
        .environment(ThemeStore.preview())
}
#endif
