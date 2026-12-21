import CirrusCore
import SwiftUI

struct AccountButton: View {
    @Environment(AccountStore.self) private var accountStore

    var isSelected: Bool = false
    var onAccountTap: (() -> Void)? = nil

    @State private var isLoginSheetPresented = false

    var body: some View {
        accountButton
            .frame(maxWidth: .infinity)
            .buttonBorderShape(.capsule)
            .disabled(!accountStore.isCoreReady)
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
    }

    @ViewBuilder
    private var accountButton: some View {
        if isSelected {
            Button(action: handleButtonTap) {
                buttonLabel
            }
            .buttonStyle(.glassProminent)
        } else {
            Button(action: handleButtonTap) {
                buttonLabel
            }
            .buttonStyle(.glass)
        }
    }

    private var buttonLabel: some View {
        HStack(spacing: 8) {
            avatarView(size: 28, iconFont: .title2)

            Text(accountStore.user?.nickname ?? String(localized: "Log In"))
                .font(.title3)
                .lineLimit(1)
                .truncationMode(.tail)

            Spacer()
        }
    }

    private func handleButtonTap() {
        if accountStore.isLoggedIn {
            onAccountTap?()
        } else {
            isLoginSheetPresented = true
        }
    }

    private func avatarView(size: CGFloat, iconFont: Font) -> some View {
        RemoteImage(url: accountStore.avatarURL(size: Int(size * 2)), maxPixelSize: size * 2) {
            Image(systemName: "person.circle")
                .font(iconFont)
        }
        .frame(width: size, height: size)
        .clipShape(.circle)
    }
}

#if DEBUG
#Preview("Logged Out") {
    AccountButton()
        .padding()
        .frame(width: 220)
        .environment(AccountStore.preview(signedIn: false))
}

#Preview("Logged In") {
    AccountButton()
        .padding()
        .frame(width: 220)
        .environment(AccountStore.preview(signedIn: true))
}
#endif
