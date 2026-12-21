import AppKit
import CirrusCore
import Copycat
import Foundation
import Observation
import Security

@Observable
final class ProxyLoginViewModel {
    enum State: Equatable {
        case preparing
        case capturing
        case verifying
        case ready(UserProfile)
        case error(String?)
    }

    let host = "127.0.0.1"

    private(set) var port: Int?
    private(set) var state: State = .preparing
    private(set) var isWorkingOnAction = false
    private(set) var isCertificateTrusted = false
    private(set) var isTrustingCertificate = false
    private(set) var certificateHintMessage: String?

    @ObservationIgnored private var session: AccountController?
    @ObservationIgnored private var proxy: CopycatProxy?
    @ObservationIgnored private var captureTask: Task<Void, Never>?
    @ObservationIgnored private var hasStarted = false
    @ObservationIgnored private var isFinalizing = false

    init(
        port: Int? = nil,
        state: State = .preparing,
        isCertificateTrusted: Bool = false
    ) {
        self.port = port
        self.state = state
        self.isCertificateTrusted = isCertificateTrusted
    }

    isolated deinit {
        stopProxy()
    }

    var isReady: Bool {
        if case .ready = state {
            return true
        }
        return false
    }

    var caCertificateURL: URL? {
        proxy?.caCertificateURL
    }

    func start() async {
        guard !hasStarted else { return }
        hasStarted = true
        state = .preparing
        port = nil

        do {
            let currentSession = try AccountController.current
            session = currentSession
            try currentSession.clearCredentials()
        } catch {
            state = .error(error.userFacingMessage)
            return
        }

        let proxy = CopycatProxy()
        self.proxy = proxy
        let stream = proxy.makeCapturedHeadersStream()

        proxy.onError = { [weak self] error in
            Task { @MainActor [weak self] in
                guard let self, !self.isReady, !self.isFinalizing else { return }
                self.state = .error(error.userFacingMessage)
                self.proxy?.onError = nil
            }
        }

        do {
            let startedPort = try await Task.detached {
                try proxy.start(preferredPort: 3612, autoTrustCertificate: false)
            }.value

            if Task.isCancelled || isFinalizing {
                proxy.stop()
                return
            }

            port = startedPort
            let certURL = proxy.caCertificateURL
            isCertificateTrusted = await Task.detached {
                Self.checkCertificateTrust(at: certURL)
            }.value
            state = .capturing

            captureTask = Task { [weak self] in
                await self?.consumeCapturedHeaders(from: stream)
            }
        } catch {
            proxy.stop()
            state = .error(error.userFacingMessage)
        }
    }

    func trustCertificate() async {
        guard let proxy, !isTrustingCertificate else { return }
        isTrustingCertificate = true
        certificateHintMessage = nil
        defer { isTrustingCertificate = false }

        do {
            try await Task.detached {
                try proxy.trustRootCertificate()
            }.value
            isCertificateTrusted = true
            certificateHintMessage = nil
        } catch {
            let certURL = proxy.caCertificateURL
            if FileManager.default.fileExists(atPath: certURL.path) {
                let opened = NSWorkspace.shared.open(certURL)
                if !opened {
                    NSWorkspace.shared.activateFileViewerSelecting([certURL])
                }
                certificateHintMessage = String(localized: "Opened CA certificate. Add it to Keychain Access and set it to Always Trust.")
            } else {
                certificateHintMessage = error.userFacingMessage
            }
        }
    }

    func revealCertificateInFinder() {
        guard let certURL = proxy?.caCertificateURL,
              FileManager.default.fileExists(atPath: certURL.path) else {
            return
        }
        NSWorkspace.shared.activateFileViewerSelecting([certURL])
    }

    func finish(accountStore: AccountStore) async {
        guard !isFinalizing else { return }
        isFinalizing = true
        isWorkingOnAction = true
        defer { isWorkingOnAction = false }

        stopProxy()
        await accountStore.reload()
    }

    func cancel(accountStore: AccountStore) async {
        guard !isFinalizing else { return }
        isFinalizing = true
        isWorkingOnAction = true
        defer { isWorkingOnAction = false }

        stopProxy()
        await accountStore.logOut()
    }

    func cleanupOnDisappear() {
        stopProxy()
    }

    private func consumeCapturedHeaders(from stream: AsyncStream<CapturedHeaders>) async {
        for await captured in stream {
            if Task.isCancelled || isReady || isFinalizing {
                break
            }

            state = .verifying
            do {
                if let session,
                   let verifiedUser = try await session.verifyCredentialsJson(credentialsJson: captured.rawJSON) {
                    proxy?.onError = nil
                    state = .ready(verifiedUser)
                    break
                } else if !isFinalizing {
                    state = .capturing
                }
            } catch {
                if !Task.isCancelled && !isFinalizing {
                    proxy?.onError = nil
                    state = .error(error.userFacingMessage)
                }
                break
            }
        }
    }

    private func stopProxy() {
        captureTask?.cancel()
        captureTask = nil
        proxy?.onError = nil
        proxy?.onHeadersCaptured = nil
        proxy?.terminate()
    }

    private nonisolated static func checkCertificateTrust(at url: URL) -> Bool {
        guard let pem = try? String(contentsOf: url, encoding: .utf8) else {
            return false
        }
        let base64 = pem
            .components(separatedBy: .newlines)
            .filter { !$0.hasPrefix("-----") && !$0.isEmpty }
            .joined()
        guard let derData = Data(base64Encoded: base64),
              let certificate = SecCertificateCreateWithData(nil, derData as CFData) else {
            return false
        }

        var trustSettings: CFArray?
        let status = SecTrustSettingsCopyTrustSettings(certificate, .user, &trustSettings)
        guard status == errSecSuccess else {
            return false
        }
        guard let settings = trustSettings as? [[String: Any]], !settings.isEmpty else {
            return true
        }
        return settings.contains { entry in
            guard let result = entry[kSecTrustSettingsResult as String] as? NSNumber else {
                return true
            }
            let value = SecTrustSettingsResult(rawValue: result.uint32Value)
            return value == .trustRoot || value == .trustAsRoot
        }
    }
}
