import SwiftUI
import UniformTypeIdentifiers
import UserNotifications
import WebKit

@main
@MainActor
struct YikeFocusApp: App {
    var body: some Scene {
        #if os(macOS)
        Window("一刻", id: "main") {
            YikeContent().frame(minWidth: 360, minHeight: 500)
        }
        .defaultSize(width: 1060, height: 800)
        #else
        WindowGroup {
            YikeContent()
        }
        #endif
    }
}

@MainActor
private struct YikeContent: View {
    @StateObject private var app = YikeHost()
    @Environment(\.scenePhase) private var phase

    var body: some View {
        ZStack {
            Color(red: 234 / 255, green: 243 / 255, blue: 236 / 255).ignoresSafeArea()
            YikeWebView(webView: app.webView)
        }
        .fileImporter(isPresented: $app.importing, allowedContentTypes: [.json]) { result in
            app.importBackup(result)
        }
        .fileExporter(isPresented: $app.exporting, document: app.backup,
                      contentType: .json, defaultFilename: app.backupName) { result in
            switch result {
            case .success: app.sendBackupEvent("saved")
            case .failure(let error) where (error as NSError).code == NSUserCancelledError: break
            case .failure: app.sendBackupEvent("error")
            }
        }
        .onChange(of: phase) { phase in
            if phase == .active { app.resume() }
        }
    }
}

#if os(macOS)
private struct YikeWebView: NSViewRepresentable {
    let webView: WKWebView
    func makeNSView(context: Context) -> WKWebView { webView }
    func updateNSView(_ view: WKWebView, context: Context) {}
}
#else
private struct YikeWebView: UIViewRepresentable {
    let webView: WKWebView
    func makeUIView(context: Context) -> WKWebView { webView }
    func updateUIView(_ view: WKWebView, context: Context) {}
}
#endif

struct YikeBackup: FileDocument {
    static let readableContentTypes: [UTType] = [.json]
    var data: Data

    init(data: Data) { self.data = data }

    init(configuration: ReadConfiguration) throws {
        guard let data = configuration.file.regularFileContents else { throw CocoaError(.fileReadCorruptFile) }
        self.data = data
    }

    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper {
        FileWrapper(regularFileWithContents: data)
    }
}

@MainActor
final class YikeHost: NSObject, ObservableObject, WKNavigationDelegate {
    private static let maximumBackup = 8 * 1024 * 1024
    private let snapshotURL: URL?
    private let reminders = TimerReminders()
    private var bridge: YikeBridge?
    let webView: WKWebView

    @Published var importing = false
    @Published var exporting = false
    @Published var backup: YikeBackup?
    @Published var backupName = "Yike-Focus.yike.json"

    override init() {
        snapshotURL = try? FileManager.default.url(for: .applicationSupportDirectory, in: .userDomainMask,
                                                    appropriateFor: nil, create: true)
            .appendingPathComponent("YikeFocus", isDirectory: true).appendingPathComponent("state.json")
        let snapshot = snapshotURL.flatMap { try? String(contentsOf: $0, encoding: .utf8) }
        let configuration = WKWebViewConfiguration()
        configuration.websiteDataStore = .default()
        configuration.mediaTypesRequiringUserActionForPlayback = []
        #if os(macOS)
        let platform = "mac"
        #else
        let platform = "ios"
        configuration.allowsInlineMediaPlayback = true
        #endif
        let metadata = [
            "platform": platform,
            "snapshot": snapshot ?? ""
        ]
        let json = String(decoding: (try? JSONEncoder().encode(metadata)) ?? Data("{}".utf8), as: UTF8.self)
        configuration.userContentController.addUserScript(WKUserScript(
            source: "window.YikeAppleHost = \(json);",
            injectionTime: .atDocumentStart, forMainFrameOnly: true
        ))
        webView = WKWebView(frame: .zero, configuration: configuration)
        super.init()
        let bridge = YikeBridge(host: self)
        self.bridge = bridge
        configuration.userContentController.add(bridge, name: "yikeNative")
        webView.navigationDelegate = self
        #if os(iOS)
        webView.scrollView.contentInsetAdjustmentBehavior = .never
        webView.scrollView.bounces = false
        #endif
        if let page = Bundle.main.url(forResource: "index", withExtension: "html") {
            webView.loadFileURL(page, allowingReadAccessTo: page)
        }
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let page = Bundle.main.url(forResource: "index", withExtension: "html")
        decisionHandler(action.request.url?.standardizedFileURL == page?.standardizedFileURL ? .allow : .cancel)
    }

    func receive(_ message: [String: Any]) {
        switch message["action"] as? String {
        case "save":
            guard let state = message["state"] as? String else { return }
            do {
                guard let destination = snapshotURL else { throw CocoaError(.fileWriteUnknown) }
                try FileManager.default.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
                try Data(state.utf8).write(to: destination, options: .atomic)
            } catch {
                webView.evaluateJavaScript("window.onAppleSaveError?.()")
            }
        case "timer":
            if let json = message["timer"] as? String,
               let snapshot = (try? JSONSerialization.jsonObject(with: Data(json.utf8))) as? [String: Any] {
                reminders.update(snapshot)
            }
        case "alarms":
            if let json = message["alarms"] as? String { reminders.updateClockAlarms(json) }
        case "requestNotifications":
            reminders.requestAccess()
        case "importBackup":
            importing = true
        case "exportBackup":
            guard let text = message["json"] as? String, let name = message["name"] as? String else { return }
            guard text.utf8.count <= Self.maximumBackup else { sendBackupEvent("large"); return }
            backupName = name.hasSuffix(".json") ? String(name.dropLast(5)) : "Yike-Focus.yike"
            backup = YikeBackup(data: Data(text.utf8))
            exporting = true
        default:
            break
        }
    }

    func resume() {
        webView.evaluateJavaScript("if (typeof refresh === 'function') { refresh(); syncDial(); }")
    }

    func importBackup(_ result: Result<URL, Error>) {
        do {
            let file = try result.get()
            let scoped = file.startAccessingSecurityScopedResource()
            defer { if scoped { file.stopAccessingSecurityScopedResource() } }
            let size = try file.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
            guard size <= Self.maximumBackup else { sendBackupEvent("large"); return }
            let data = try Data(contentsOf: file)
            guard data.count <= Self.maximumBackup else { sendBackupEvent("large"); return }
            guard let text = String(data: data, encoding: .utf8) else { sendBackupEvent("error"); return }
            sendBackupEvent("import", text: text)
        } catch let error as NSError where error.code == NSUserCancelledError {
        } catch {
            sendBackupEvent("error")
        }
    }

    func sendBackupEvent(_ event: String, text: String = "") {
        webView.callAsyncJavaScript("onNativeBackup(event, text)", arguments: ["event": event, "text": text],
                                    in: nil, in: .page, completionHandler: nil)
    }
}

private final class YikeBridge: NSObject, WKScriptMessageHandler {
    weak var host: YikeHost?

    init(host: YikeHost) { self.host = host }

    func userContentController(_ manager: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.frameInfo.isMainFrame, message.frameInfo.request.url?.isFileURL == true,
              let payload = message.body as? [String: Any] else { return }
        Task { @MainActor in self.host?.receive(payload) }
    }
}
