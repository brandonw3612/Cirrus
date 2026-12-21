import CirrusCore
import Foundation
import SwiftUI
import WebKit

struct LastFmAuthSession: Identifiable {
    let id = UUID()
    let url: URL
}

struct LastFmLoginSheet: View {
    @Environment(\.dismiss) private var dismiss

    let authURL: URL
    let onCallback: (String) async -> Bool

    @State private var isLoading = true
    @State private var isCompleting = false

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Text("Connect to Last.fm")
                    .font(.headline)
                Spacer()
                if isLoading || isCompleting {
                    ProgressView()
                        .controlSize(.small)
                }
                Button("Cancel") {
                    dismiss()
                }
                .buttonBorderShape(.capsule)
                .buttonStyle(.glass)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)

            Divider()

            LastFmAuthWebView(
                url: authURL,
                onLoadingChange: { isLoading = $0 },
                onCallbackURL: { callbackUrl in
                    guard !isCompleting else { return }
                    isCompleting = true
                    Task {
                        _ = await onCallback(callbackUrl)
                        dismiss()
                    }
                }
            )
        }
        .frame(width: 520, height: 600)
    }
}

private struct LastFmAuthWebView: NSViewRepresentable {
    let url: URL
    let onLoadingChange: (Bool) -> Void
    let onCallbackURL: (String) -> Void

    func makeCoordinator() -> Coordinator {
        Coordinator(onLoadingChange: onLoadingChange, onCallbackURL: onCallbackURL)
    }

    func makeNSView(context: Context) -> WKWebView {
        let webView = WKWebView()
        webView.navigationDelegate = context.coordinator
        webView.load(URLRequest(url: url))
        return webView
    }

    func updateNSView(_ nsView: WKWebView, context: Context) {}

    final class Coordinator: NSObject, WKNavigationDelegate {
        let onLoadingChange: (Bool) -> Void
        let onCallbackURL: (String) -> Void
        private var hasTriggeredCallback = false

        init(onLoadingChange: @escaping (Bool) -> Void, onCallbackURL: @escaping (String) -> Void) {
            self.onLoadingChange = onLoadingChange
            self.onCallbackURL = onCallbackURL
        }

        func webView(
            _ webView: WKWebView,
            decidePolicyFor navigationAction: WKNavigationAction,
            decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void
        ) {
            if ProcessInfo.processInfo.environment["XCODE_RUNNING_FOR_PREVIEWS"] != "1",
               let rawURL = navigationAction.request.url?.absoluteString,
               (try? LastFmController.isCallbackUrl(url: rawURL)) == true {
                decisionHandler(.cancel)
                guard !hasTriggeredCallback else { return }
                hasTriggeredCallback = true
                onCallbackURL(rawURL)
                return
            }

            onLoadingChange(true)
            decisionHandler(.allow)
        }

        func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
            onLoadingChange(false)
        }

        func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
            onLoadingChange(false)
        }
    }
}

#if DEBUG
#Preview("Last.fm Login Sheet") {
    LastFmLoginSheet(authURL: URL(string: "about:blank")!) { _ in
        false
    }
}
#endif
