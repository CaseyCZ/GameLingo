import SwiftUI
import UIKit

// GameLingo 0.5 — original navigation, native SwiftUI controls.
// Remote Play, OCR, pairing and translation remain in CaptionAppModel.
private enum GLVisual {
    // The dashboard reuses the same tokens as every other GameLingo screen.
    // Do not allow an independent look to drift from settings or onboarding.
    static let navy = GLStyle.background
    static let card = GLStyle.surface
    static let border = GLStyle.border
    static let cyan = GLStyle.blue
    static let violet = GLStyle.violet
    static let muted = GLStyle.muted
    static let green = GLStyle.green
    static let accent = GLStyle.gradient
}

struct GameLingoHome: View {
    @EnvironmentObject private var model: CaptionAppModel
    @Environment(\.scenePhase) private var scenePhase
    @State private var screenDimmed = false
    @State private var dimmedScreen: UIScreen?
    @State private var savedBrightness: CGFloat?
    @ObservedObject var devices: GameLingoDevices

    @StateObject private var updates = GameLingoUpdateModel()
    @State private var showUpdateOffer = false
    @State private var showTranslationPrivacy = false
    @State private var offeredVersion: String?
    @State private var tab: Page = .home
    @State private var xboxSheet = false
    @State private var playStationSheet = false
    @State private var tvSheet = false
    @State private var setupSheet = false
    @State private var cameraSheet = false
    @AppStorage("gamelingo.cameraSourceSelected") private var cameraSource = false
    @State private var addDevicePicker = false
    @State private var sourcePicker = false
    @State private var outputPicker = false
    @State private var regionsSheet = false
    @State private var profilesSheet = false
    @State private var settingsSheet = false
    @State private var modeSheet = false
    @State private var appearanceSheet = false
    @State private var licenseSheet = false
    @State private var newsSheet = false
    @State private var showPSLoginPIN = false
    @State private var psLoginPIN = ""

    private enum Page: Int, CaseIterable, Identifiable {
        case home, regions, devices, settings, about

        var id: Int { rawValue }
        var title: String { GameLingoUIContract.tabs[rawValue].title }
        var icon: String { GameLingoUIContract.tabs[rawValue].symbol }
    }

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                ScrollView {
                    VStack(alignment: .center, spacing: 11) {
                        if tab == .home { brandHeader }
                        switch tab {
                        case .home: homePage
                        case .regions: regionsPage
                        case .devices: devicesPage
                        case .settings:
                            GameLingoSettingsOverview(model: model, onDevices: {
                                tab = .devices
                            })
                        case .about: aboutPage
                        }
                    }
                    .frame(maxWidth: .infinity)
                    .multilineTextAlignment(.center)
                    .padding(.horizontal, 16)
                    .padding(.top, 12)
                    .padding(.bottom, 16)
                }
                .id(tab)
                bottomTabs
            }
            .background(GLNeonBackground())
            .accessibilityHidden(screenDimmed || sourcePicker || outputPicker || showUpdateOffer || addDevicePicker || showTranslationPrivacy)
            .toolbar(.hidden, for: .navigationBar)
        }
        .tint(GLVisual.cyan)
        .preferredColorScheme(.dark)
        .sheet(isPresented: $xboxSheet) { xboxScreen }
        .sheet(isPresented: $playStationSheet) {
            GameLingoPlayStationSetup(devices: devices)
                .environmentObject(model)
        }
        .sheet(isPresented: $tvSheet) { tvScreen }
        .sheet(isPresented: $setupSheet) {
            GameLingoSetupView(devices: devices, onFinished: {}, onSourceSelected: { cameraSource = $0 })
                .environmentObject(model)
        }
        .fullScreenCover(isPresented: $cameraSheet) {
            GameLingoCameraScreen(model: model, devices: devices, receiver: model.tv)
                .environment(\.locale, Locale(identifier: model.appLanguage.rawValue))
        }
        .overlay {
            if showUpdateOffer {
                GameLingoUpdateOffer(version: updates.available ?? "", onLater: {
                    showUpdateOffer = false
                }, onDownload: {
                    showUpdateOffer = false
                    guard !model.isRunning, !updates.busy, updates.available != nil else { return }
                    tab = .about
                    updates.download()
                })
            } else if showTranslationPrivacy {
                GLTranslationPrivacyOffer(onCancel: { showTranslationPrivacy = false }, onStart: {
                    showTranslationPrivacy = false
                    guard !model.isRunning else { return }
                    startCurrentSource()
                })
            } else if addDevicePicker {
                GLAddDevicePicker(onCancel: { addDevicePicker = false },
                    onXbox: { addDevicePicker = false; xboxSheet = true },
                    onPlayStation: { addDevicePicker = false; playStationSheet = true },
                    onTV: { addDevicePicker = false; tvSheet = true })
            } else if sourcePicker || outputPicker {
                selectionOverlay
            }
        }
        .overlay {
            if screenDimmed {
                Color.black
                    .ignoresSafeArea()
                    .contentShape(Rectangle())
                    .onTapGesture { restoreScreen() }
                    .accessibilityLabel("Obnovit obrazovku")
                    .accessibilityAddTraits(.isButton)
                    .accessibilityAction { restoreScreen() }
            }
        }
        .statusBarHidden(screenDimmed)
        .persistentSystemOverlays(screenDimmed ? .hidden : .automatic)
        .onChange(of: scenePhase) { _, phase in
            if phase != .active { restoreScreen() }
        }
        .onReceive(model.tv.$receiverConnected) { connected in
            if !connected { restoreScreen() }
        }
        .onDisappear { restoreScreen() }
        .task { if !model.isRunning && devices.completedSetup { updates.checkAtStartup() } }
        .onChange(of: updates.available) { _, _ in offerUpdateIfReady() }
        .onChange(of: setupSheet) { _, open in
            if !open && !model.isRunning { updates.checkAtStartup(); offerUpdateIfReady() }
        }
        .onChange(of: model.isRunning) { _, running in
            if running { showUpdateOffer = false }
            else {
                restoreScreen()
                if devices.completedSetup { updates.checkAtStartup(); offerUpdateIfReady() }
            }
        }
        .onAppear {
            devices.refreshXbox(model.xbox.consoles)
            devices.refreshPlayStation(model.playStation.registered)
            devices.prepareTV(model.tv)
            if !devices.completedSetup { setupSheet = true }
        }
        .onChange(of: devices.preferredTelevisionID) { previous, selected in
            // prepareTV updates the IP; GameLingoTVReceiver clears both overlays on
            // the former receiver before replacing its authenticated session.
            if previous != selected { devices.prepareTV(model.tv) }
        }
        .onChange(of: devices.subtitleOutput) { previous, output in
            if output != .googleTV { restoreScreen() }
            if previous == .googleTV && output == .phone {
                // The saved TV may differ from an IP manually typed in setup.
                // Always clear the selected receiver rather than a new target.
                let previousIP = devices.chosenTelevision?.ipAddress ?? model.tv.ip
                model.tv.clearOverlays(at: previousIP)
            } else if output == .googleTV {
                devices.prepareTV(model.tv)
            }
        }
        .onReceive(model.xbox.$consoles) { consoles in
            devices.refreshXbox(consoles)
        }
        .onReceive(model.playStation.registrations.$consoles) { consoles in
            devices.refreshPlayStation(consoles)
        }
        .onReceive(model.playStation.$needsLoginPIN) { required in
            guard required else { return }
            psLoginPIN = ""
            showPSLoginPIN = true
        }
        .alert("Přihlašovací PIN PlayStation", isPresented: $showPSLoginPIN) {
            SecureField("PIN", text: $psLoginPIN)
                .keyboardType(.numberPad)
            Button("Potvrdit") {
                model.playStation.submitLoginPIN(psLoginPIN)
                psLoginPIN = ""
            }
            Button("Zrušit", role: .cancel) {
                model.stop()
                psLoginPIN = ""
            }
        } message: {
            Text("Zadej PIN uživatele konzole, ne osmimístný párovací kód.")
        }
        .sheet(isPresented: $regionsSheet) {
            if model.automaticGameDialogue {
                NavigationStack { GLAutomaticZonesView(model: model) }
            } else { SubtitleSettingsView(model: model) }
        }
        .sheet(isPresented: $profilesSheet) {
            NavigationStack {
                GameLingoProfilesScreen(model: model)
            }
            .preferredColorScheme(.dark)
        }
        .sheet(isPresented: $modeSheet) {
            NavigationStack {
                GameLingoTranslationModeView(model: model)
            }
            .preferredColorScheme(.dark)
        }
        .sheet(isPresented: $appearanceSheet) {
            NavigationStack {
                GameLingoAppearanceSettingsView(model: model)
            }
            .preferredColorScheme(.dark)
        }
        .sheet(isPresented: $settingsSheet) {
            GameLingoSettingsView(model: model)
        }
        .sheet(isPresented: $newsSheet) { GLNewsPage() }
        .sheet(isPresented: $licenseSheet) {
            NavigationStack {
                GameLingoLicenseView()
            }
            .preferredColorScheme(.dark)
        }
    }

    private func offerUpdateIfReady() {
        guard !model.isRunning, devices.completedSetup, !setupSheet,
              let version = updates.available, offeredVersion != version else { return }
        offeredVersion = version
        showUpdateOffer = true
    }

    private var brandHeader: some View {
        HStack(spacing: 10) {
            VStack(alignment: .center, spacing: 3) {
                GLBrandWordmark(compact: true)
                Text("Titulky a překlady her v reálném čase")
                    .font(.caption)
                    .foregroundStyle(GLNeon.mist)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            Spacer(minLength: 0)
            Button { newsSheet = true } label: {
                GLRocketIcon().foregroundStyle(GLStyle.blue).frame(width: 36, height: 44)
            }.accessibilityLabel("Co je nového")
            GLHelpButton(title: "GameLingo", explanation:
                "Vyber Xbox nebo PlayStation, nastav výstup titulků na telefon či Google TV, uprav čtyři oblasti OCR a spusť překlad.")
        }
        .padding(.bottom, 5)
    }

    private var heroBanner: some View {
        GLNeonPanel(emphasized: true, radius: 23) {
            VStack(alignment: .center, spacing: 10) {
                HStack(alignment: .center) {
                    Color.clear.frame(width: 34, height: 34)
                    VStack(alignment: .center, spacing: 4) {
                        Text("HRAJ. ROZUMĚJ.")
                            .font(.system(size: 11, weight: .heavy, design: .rounded))
                            .tracking(2)
                            .foregroundStyle(GLNeon.cyan)
                        Text("Překlad přímo při hraní")
                            .font(.system(size: 17, weight: .heavy, design: .rounded))
                            .foregroundStyle(.white)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    .frame(maxWidth: .infinity)
                    .multilineTextAlignment(.center)
                    Image(systemName: "waveform")
                        .font(.title2)
                        .foregroundStyle(GLNeon.accent)
                        .shadow(color: GLNeon.purple.opacity(0.55), radius: 10)
                        .frame(width: 34, height: 34)
                }
                HStack(spacing: 8) {
                    Button { if !model.isRunning { selectConsoleSource(.xbox) } } label: {
                        VStack(alignment: .center, spacing: 6) {
                            GLPlatformBadge(family: .xbox, size: 42)
                            Text("Xbox").font(.subheadline.bold()).lineLimit(1).minimumScaleFactor(0.7)
                        }.foregroundStyle(!cameraSource && devices.chosenConsole?.family == .xbox ? GLNeon.cyan : .white)
                    }.buttonStyle(.plain)
                    .frame(maxWidth: .infinity, alignment: .center)
                    Rectangle()
                        .fill(GLNeon.edge)
                        .frame(width: 1, height: 58)
                    Button { if !model.isRunning { selectConsoleSource(.playStation) } } label: {
                        VStack(alignment: .center, spacing: 6) {
                            GLPlatformBadge(family: .playStation, size: 42)
                            Text("PlayStation").font(.subheadline.bold()).lineLimit(1).minimumScaleFactor(0.7)
                        }.foregroundStyle(!cameraSource && devices.chosenConsole?.family == .playStation ? GLNeon.cyan : .white)
                    }.buttonStyle(.plain)
                    .frame(maxWidth: .infinity, alignment: .center)
                    Rectangle().fill(GLNeon.edge).frame(width: 1, height: 58)
                    Button { if !model.isRunning { cameraSource = true } } label: {
                        VStack(spacing: 6) {
                            GLPlatformBadge(family: nil, size: 42, isCamera: true)
                            Text("Kamera").font(.subheadline.bold()).lineLimit(1)
                        }.foregroundStyle(cameraSource ? GLNeon.cyan : .white)
                    }.buttonStyle(.plain).frame(maxWidth: .infinity)
                }
                .disabled(model.isRunning)
                .opacity(model.isRunning ? 0.55 : 1)
            }
            .padding(12)
        }
    }

    private var activeConsoleName: String {
        cameraSource ? GLInterfaceText.localized("Kamera") : (devices.chosenConsole?.name ?? GLInterfaceText.localized("Vybrat zařízení"))
    }

    private var activeConsoleStatus: String {
        guard model.isRunning else {
            return consoleActuallyReady ? GLInterfaceText.localized("Nastaveno") : GLInterfaceText.localized("Připojit")
        }
        // Remote Play creation is asynchronous. No decoded video frame means
        // we are still connecting, not actively translating the game.
        return model.frameCount > 0 ? GLInterfaceText.localized("Snímání aktivní") : GLInterfaceText.localized("Připojuji…")
    }

    private var consoleActuallyReady: Bool {
        if cameraSource { return true }
        guard let choice = devices.chosenConsole else { return false }
        if choice.family == .xbox {
            return model.xbox.signedIn && devices.activeXbox(from: model.xbox) != nil
        }
        return model.playStation.findSavedConsole(id: choice.id) != nil
    }

    private var outputActuallyReady: Bool {
        if devices.subtitleOutput == .phone { return true }
        guard let selectedTV = devices.chosenTelevision else { return false }
        return model.tv.receiverConnected &&
            model.tv.ip.trimmingCharacters(in: .whitespacesAndNewlines) ==
            selectedTV.ipAddress
    }

    // Explicitly localized actions follow the app language, not the OS language.
    private var selectionOverlay: some View {
        ZStack(alignment: .bottom) {
            Color.black.opacity(0.65).ignoresSafeArea()
                .onTapGesture { sourcePicker = false; outputPicker = false; addDevicePicker = false }
                .accessibilityHidden(true)
            GLNeonPanel(emphasized: true, radius: 24) {
                VStack(spacing: 10) {
                    HStack {
                        GLBackButton { sourcePicker = false; outputPicker = false; addDevicePicker = false }
                            .labelStyle(.iconOnly)
                            .frame(width: 44, height: 44)
                            .foregroundStyle(GLNeon.cyan)
                        Text(LocalizedStringKey(sourcePicker ? "Vybrat zařízení" : "Výstup titulků"))
                            .font(.headline).foregroundStyle(.white)
                            .accessibilityAddTraits(.isHeader)
                            .frame(maxWidth: .infinity)
                        GLHelpButton(title: sourcePicker ? "Vybrat zařízení" : "Výstup titulků",
                            explanation: sourcePicker ? "Vyber zdroj obrazu podle zařízení." : "Vyber zdroj obrazu a výstup titulků.")
                            .frame(width: 44, height: 44)
                    }
                    if sourcePicker {
                        selectionRow("Xbox", icon: "gamecontroller.fill",
                                     family: .xbox, selected: !cameraSource && devices.chosenConsole?.family == .xbox) {
                            sourcePicker = false
                            selectConsoleSource(.xbox)
                        }
                        selectionRow("PlayStation", icon: "gamecontroller.fill",
                                     family: .playStation, selected: !cameraSource && devices.chosenConsole?.family == .playStation) {
                            sourcePicker = false
                            selectConsoleSource(.playStation)
                        }
                        selectionRow("Kamera", icon: "camera.fill", selected: cameraSource) {
                            sourcePicker = false
                            cameraSource = true
                        }
                    } else {
                        selectionRow("Telefon", icon: "smartphone", selected: devices.subtitleOutput == .phone) {
                            outputPicker = false
                            devices.subtitleOutput = .phone
                        }
                        selectionRow("Google TV", icon: "tv.fill", selected: devices.subtitleOutput == .googleTV) {
                            outputPicker = false
                            devices.subtitleOutput = .googleTV
                            devices.prepareTV(model.tv)
                            if !outputActuallyReady { tvSheet = true }
                        }
                    }
                    Button {
                        sourcePicker = false; outputPicker = false; addDevicePicker = false
                    } label: {
                        Text("Zrušit").font(.subheadline.weight(.semibold))
                            .foregroundStyle(GLNeon.cyan)
                            .frame(maxWidth: .infinity, minHeight: 44)
                    }
                    .buttonStyle(.plain)
                }.padding(16)
            }
            .padding(.horizontal, 16).padding(.bottom, 12)
            .accessibilityAddTraits(.isModal)
        }
    }


    private func openSelectedConsole() {
        if !model.isRunning { sourcePicker = true }
    }

    private func selectConsoleSource(_ family: GLConsoleFamily) {
        cameraSource = false
        if devices.chosenConsole?.family != family,
           let record = devices.consoles.first(where: { $0.family == family }) { devices.selectConsole(record.id) }
        if family == .xbox { xboxSheet = true } else { playStationSheet = true }
    }

    private func startCurrentSource() {
        guard !model.isRunning else {
            model.stop()
            return
        }
        if cameraSource {
            devices.prepareTV(model.tv)
            if devices.subtitleOutput == .googleTV && !outputActuallyReady { tvSheet = true; return }
            cameraSheet = true
            return
        }
        guard let record = devices.chosenConsole else {
            setupSheet = true
            return
        }
        // Align the receiver before checking readiness, not after the
        // stream has started. This matters when switching between TVs.
        devices.prepareTV(model.tv)
        guard outputActuallyReady else {
            if devices.subtitleOutput == .googleTV { tvSheet = true }
            return
        }
        if record.family == .xbox {
            guard let xbox = devices.activeXbox(from: model.xbox) else {
                xboxSheet = true
                return
            }
            model.start(xbox)
        } else {
            guard let ps = model.playStation.findSavedConsole(id: record.id) else {
                playStationSheet = true
                return
            }
            model.start(ps)
        }
    }

    private var homePage: some View {
        VStack(spacing: 10) {
            heroBanner
            HStack {
                Text("Moje zařízení")
                    .font(.system(size: 18, weight: .bold, design: .rounded))
                    .foregroundStyle(.white)
                Spacer()
                Button { tab = .devices } label: {
                    Label("Přidat", systemImage: "plus")
                        .font(.subheadline.weight(.semibold))
                        .foregroundStyle(GLNeon.cyan)
                }
                .accessibilityLabel("Přidat zařízení")
            }
            Button { openSelectedConsole() } label: {
                GameLingoDeviceRow(
                    icon: cameraSource ? "camera.fill" : (devices.chosenConsole?.family.icon ?? "gamecontroller"),
                    name: activeConsoleName,
                    subtitle: cameraSource ? "" : (devices.chosenConsole?.family.rawValue ?? "Konzole"),
                    connected: model.isRunning && model.frameCount > 0,
                    status: activeConsoleStatus,
                    family: cameraSource ? nil : devices.chosenConsole?.family
                )
            }
            .buttonStyle(.plain)
            .disabled(model.isRunning)
            .opacity(model.isRunning ? 0.55 : 1)
            Button { if !model.isRunning { outputPicker = true } } label: {
                GameLingoDeviceRow(
                    icon: devices.subtitleOutput == .phone ? "smartphone" : "tv.fill",
                    name: GLInterfaceText.localized(devices.subtitleOutput.rawValue),
                    subtitle: "",
                    connected: outputActuallyReady,
                    status: devices.subtitleOutput == .phone ? "Na telefonu" :
                        (outputActuallyReady ? "TV připojena" : "Spárovat"),
                    isTelevision: devices.subtitleOutput == .googleTV
                )
            }
            .buttonStyle(.plain)
            .disabled(model.isRunning)
            .opacity(model.isRunning ? 0.55 : 1)
            actionButton
            if model.isRunning && devices.subtitleOutput == .googleTV && outputActuallyReady {
                Button { dimScreen() } label: {
                    Label("Ztmavit obrazovku", systemImage: "moon.fill")
                        .font(.subheadline.weight(.semibold))
                        .frame(maxWidth: .infinity, minHeight: 44)
                        .foregroundStyle(GLVisual.cyan)
                }
                .buttonStyle(.plain)
            }
            LazyVGrid(columns: [GridItem(.flexible()),
                                GridItem(.flexible())], spacing: 9) {
                tile("Oblasti", icon: "rectangle.dashed") { regionsSheet = true }
                tile("Profily her", icon: "gamecontroller") { profilesSheet = true }
                tile("Režim překladu", icon: "slider.horizontal.3") { modeSheet = true }
                tile("Vzhled titulků", icon: "paintpalette") { appearanceSheet = true }
            }
            readiness
            if devices.subtitleOutput == .phone && model.automaticGameDialogue && model.phoneFontScale > 0 {
                ForEach(model.automaticOutputs) { output in
                    GLCard {
                        Text(model.automaticZones.first { $0.id == output.zone }?.name ?? GLInterfaceText.localized("Překlad"))
                            .font(.caption)
                        Text(output.text)
                            .font(.system(size: max(1, 17 * model.phoneFontScale), weight: .semibold))
                            .foregroundStyle(model.phoneTextColor.color)
                            .multilineTextAlignment(.center)
                            .padding(9)
                            .background(model.phoneBackground.fill, in: RoundedRectangle(cornerRadius: 12))
                    }
                }
            }
            if devices.subtitleOutput == .phone && model.phoneFontScale > 0 && !model.phoneSubtitle.isEmpty {
                GLCard {
                    GLHeader(title: "Dialog")
                    Text(model.phoneSubtitle)
                        .font(.system(size: max(1, 23 * model.phoneFontScale),
                                      weight: .bold))
                        .foregroundStyle(model.phoneTextColor.color)
                        .multilineTextAlignment(.center)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 11)
                        .padding(.horizontal, 9)
                        .background(model.phoneBackground.fill,
                                    in: RoundedRectangle(cornerRadius: 12))
                }
            }
            if devices.subtitleOutput == .phone && model.phoneFontScale > 0 && !model.lastChoices.isEmpty {
                GLCard {
                    GLHeader(title: "Přeložené herní texty")
                    Text(model.lastChoices)
                        .font(.system(size: max(1, 21 * model.phoneFontScale),
                                      weight: .semibold))
                        .foregroundStyle(model.phoneTextColor.color)
                        .multilineTextAlignment(.center)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 11)
                        .padding(.horizontal, 9)
                        .background(model.phoneBackground.fill,
                                    in: RoundedRectangle(cornerRadius: 12))
                }
            }
            if devices.subtitleOutput == .googleTV && !model.lastCzech.isEmpty {
                GLCard {
                    Text(model.lastCzech)
                        .font(.headline)
                        .foregroundStyle(.white)
                }
            }
        }
    }

    private func dimScreen() {
        guard !screenDimmed, model.isRunning, devices.subtitleOutput == .googleTV,
              outputActuallyReady, scenePhase == .active,
              let scene = UIApplication.shared.connectedScenes.compactMap({ $0 as? UIWindowScene })
                  .first(where: { $0.activationState == .foregroundActive && $0.windows.contains(where: { $0.isKeyWindow }) })
        else { return }
        let screen = scene.screen
        savedBrightness = screen.brightness
        dimmedScreen = screen
        screenDimmed = true
        screen.brightness = 0
    }

    private func restoreScreen() {
        if let screen = dimmedScreen, let brightness = savedBrightness {
            screen.brightness = brightness
        }
        savedBrightness = nil
        dimmedScreen = nil
        screenDimmed = false
    }

    private var actionButton: some View {
        Button {
            if model.isRunning { startCurrentSource() }
            else { showTranslationPrivacy = true }
        } label: {
            HStack(spacing: 13) {
                Image(systemName: model.isRunning ? "stop.fill" : "play.fill")
                    .font(.system(size: 19, weight: .bold))
                    .foregroundStyle(.white)
                    .frame(width: 34, height: 34)
                    .background(.white.opacity(0.18), in: Circle())
                Text(LocalizedStringKey(model.isRunning ? "Zastavit překlad" : "Spustit překlad"))
                    .font(.system(size: 18, weight: .heavy, design: .rounded))
                    .lineLimit(1)
                    .minimumScaleFactor(0.84)
                    .frame(maxWidth: .infinity)
                    .multilineTextAlignment(.center)
                Image(systemName: "arrow.right")
                    .font(.system(size: 17, weight: .semibold))
                    .frame(width: 34, height: 34)
            }
            .foregroundStyle(.white)
            .padding(.horizontal, 15)
            .frame(height: 54)
            .background(GLNeon.accent,
                        in: RoundedRectangle(cornerRadius: 20))
            .overlay(RoundedRectangle(cornerRadius: 20)
                .strokeBorder(.white.opacity(0.35), lineWidth: 1))
            .shadow(color: GLNeon.purple.opacity(0.35), radius: 16, y: 7)
        }
        .buttonStyle(.plain)
        .disabled(cameraSource && model.cacheChanging)
        .accessibilityHint(model.isRunning
                           ? "Ukončit aktuální Remote Play a překlad"
                           : (cameraSource ? "Překlad kamerou" : "Spustit překlad z vybrané konzole"))
    }

    private var readiness: some View {
        GLNeonPanel(emphasized: consoleActuallyReady && outputActuallyReady) {
            HStack(spacing: 13) {
                Image(systemName: model.isRunning ? "waveform" :
                      (consoleActuallyReady && outputActuallyReady
                       ? "checkmark.circle.fill" : "exclamationmark.circle"))
                    .font(.system(size: 29, weight: .medium))
                    .foregroundStyle(consoleActuallyReady && outputActuallyReady
                                     ? GLStyle.green : GLNeon.mist)
                    .shadow(color: GLStyle.green.opacity(0.20), radius: 9)
                    .frame(width: 44, height: 44)
                VStack(alignment: .center, spacing: 4) {
                    Text(verbatim: model.isRunning ? GLInterfaceText.localizedStatus(model.status) :
                         GLInterfaceText.localized(consoleActuallyReady && outputActuallyReady
                          ? "Připraveno ke spuštění" :
                             (!consoleActuallyReady
                              ? "Nejprve připoj konzoli" : "Spáruj televizi")))
                        .font(.subheadline.bold())
                        .foregroundStyle(consoleActuallyReady && outputActuallyReady
                                         ? GLStyle.green : .white)
                    Text(verbatim: GLInterfaceText.localized(model.isRunning
                         ? "Sleduj živý stav překladu"
                         : (cameraSource ? "Překlad kamerou" : "Překlad se spustí až po ověření konzole a výstupu.")))
                        .font(.caption)
                        .foregroundStyle(GLNeon.mist)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .frame(maxWidth: .infinity)
                .multilineTextAlignment(.center)
                GLHelpButton(title: "Stav překladu",
                    explanation: "Uložená konzole není automaticky připojená. Snímání aktivní se objeví až po přijetí video snímků; Google TV odpovídá na kontrolu spojení.")
                    .frame(width: 44, height: 44)
            }
            .padding(15)
        }
    }

    private var regionsPage: some View {
        VStack(alignment: .center, spacing: 14) {
            GLNeonTitle(title: "Oblasti obrazovky",
                        subtitle: model.automaticGameDialogue ? "Automatické oblasti překladu" : "Čtyři nezávislé oblasti pro rozpoznávání a překlad",
                        icon: "viewfinder", help: "Modrá oblast čte původní titulky. Zelená určuje místo přeložených dialogů. Žlutá čte volby a herní texty, oranžová zobrazuje jejich překlad. Polohu a rozměry měň podle konkrétní hry. Oblasti se ukládají do profilů.")
            Button { regionsSheet = true } label: {
                GLDetailRow(icon: "rectangle.dashed",
                            title: "Otevřít editor oblastí",
                            detail: "")
            }
            .buttonStyle(.plain)
            if model.automaticGameDialogue {
                ForEach(model.automaticZones) { zone in
                    areaLine(zone.name, zone.enabled ? "Aktivní" : "Vypnutá", zone.enabled ? .green : .gray)
                }
            } else {
                areaLine("Modrá", "Čtení dialogů", .blue)
                areaLine("Zelená", "Výstup přeložených titulků", .green)
                areaLine("Žlutá", "Čtení herních textů a voleb", .yellow)
                areaLine("Oranžová", "Překlad herních textů", .orange)
            }
        }
    }

    private func areaLine(_ name: String, _ detail: String, _ color: Color) -> some View {
        GLNeonPanel(radius: 15) {
            HStack(spacing: 11) {
                RoundedRectangle(cornerRadius: 5).fill(color).frame(width: 9, height: 34)
                VStack(alignment: .center, spacing: 3) {
                    Text(LocalizedStringKey(name)).font(.subheadline.bold())
                    Text(LocalizedStringKey(detail)).font(.caption).foregroundStyle(GLVisual.muted)
                }
                .frame(maxWidth: .infinity)
                .multilineTextAlignment(.center)
                Color.clear.frame(width: 9, height: 34)
            }
            .padding(14)
        }
    }

    private var profilesPage: some View {
        VStack(alignment: .center, spacing: 14) {
            GLNeonTitle(title: "Profily her",
                        subtitle: "Pro každou hru vlastní oblasti, rychlost OCR a titulky",
                        icon: "gamecontroller", help: "Profil ukládá aktuální OCR oblasti, volby a nastavení překladu pro konkrétní hru, film nebo aplikaci. Údaje o účtech Sony a Microsoft se do profilů neukládají.")
            Button { profilesSheet = true } label: {
                Label("Spravovat profily her", systemImage: "gamecontroller.fill")
                    .font(.headline)
                    .frame(maxWidth: .infinity)
                    .padding(17)
                    .background(GLVisual.accent, in: RoundedRectangle(cornerRadius: 15))
            }
            .buttonStyle(.plain)
            ForEach(model.gameProfiles) { profile in
                HStack {
                    Image(systemName: "gamecontroller")
                        .foregroundStyle(GLVisual.cyan)
                    Text(profile.name)
                    Spacer()
                    Button("Použít") { model.applyGameProfile(profile) }
                        .disabled(model.isRunning)
                        .font(.subheadline.bold())
                }
                .padding(15)
                .background(GLVisual.card, in: RoundedRectangle(cornerRadius: 14))
            }
            if model.gameProfiles.isEmpty {
                Text("Zatím nemáš žádný uložený profil.")
                    .font(.subheadline)
                    .foregroundStyle(GLVisual.muted)
            }
        }
    }

    private var devicesPage: some View {
        GameLingoDevicesPanel(
            devices: devices,
            addXbox: { xboxSheet = true },
            addPlayStation: { playStationSheet = true },
            onAddDevice: { addDevicePicker = true }
        )
    }

    private var aboutPage: some View {
        VStack(alignment: .center, spacing: 15) {
            GLNeonTitle(title: "O aplikaci",
                        subtitle: "GameLingo – hraj a rozuměj svým hrám",
                        icon: "info.circle", help: "Tady najdeš verzi aplikace, aktualizace, původní autory a úplné licenční texty.")
            GLNeonPanel(emphasized: true) {
                VStack(spacing: 11) {
                    GLBrandWordmark()
                    Text("Překlad herních dialogů a textů")
                        .font(.subheadline)
                        .foregroundStyle(GLNeon.mist)
                    Text(GLInterfaceText.localized("Verze:") + " " + GameLingoUpdateModel.currentVersion)
                        .font(.caption.bold())
                        .foregroundStyle(GLNeon.cyan)
                }
                .frame(maxWidth: .infinity)
                .padding(23)
            }
            GameLingoUpdatePanel(updates: updates, running: model.isRunning)
            NavigationLink {
                GameLingoPrivacyView()
            } label: {
                GLDetailRow(icon: "hand.raised.fill", title: "Soukromí",
                            detail: "Jak GameLingo pracuje s obrazem a textem")
            }
            .buttonStyle(.plain)
            Button {
                licenseSheet = true
            } label: {
                GLDetailRow(icon: "doc.text",
                            title: "Licence (AGPLv3)",
                            detail: "Otevřený kód a původní autoři")
            }
            .buttonStyle(.plain)
            Link(destination: URL(string: "https://github.com/CaseyCZ/GameLingo")!) {
                GLDetailRow(icon: "chevron.left.forwardslash.chevron.right",
                            title: "Zdrojový kód (GitHub)",
                            detail: "GameLingo – veřejný repozitář")
            }
            .buttonStyle(.plain)
            GLNeonPanel {
                Text("GameLingo je nezávislý projekt a není oficiální aplikací Sony ani Microsoftu.")
                    .font(.caption)
                    .foregroundStyle(GLNeon.mist)
                    .padding(16)
            }
        }
    }

    private func infoRow(_ title: String, _ text: String) -> some View {
        VStack(alignment: .center, spacing: 5) {
            Text(LocalizedStringKey(title)).font(.headline)
            Text(LocalizedStringKey(text)).font(.subheadline).foregroundStyle(GLVisual.muted)
        }
        .frame(maxWidth: .infinity, alignment: .center)
        .multilineTextAlignment(.center)
        .padding(15)
        .background(GLVisual.card, in: RoundedRectangle(cornerRadius: 15))
    }

    private func sectionTitle(_ title: String, detail: String) -> some View {
        VStack(alignment: .center, spacing: 6) {
            Text(LocalizedStringKey(title)).font(.title2.bold())
            Text(LocalizedStringKey(detail)).font(.subheadline).foregroundStyle(GLVisual.muted)
        }
        .padding(.vertical, 6)
    }

    private func tile(_ title: String, icon: String,
                      action: @escaping () -> Void) -> some View {
        Button(action: action) {
            GLNeonPanel(radius: 19) {
                VStack(spacing: 6) {
                    Image(systemName: icon)
                        .font(.system(size: 24, weight: .medium))
                        .foregroundStyle(GLNeon.accent)
                    Text(LocalizedStringKey(title))
                        .font(.system(size: 14, weight: .bold,
                                      design: .rounded))
                        .multilineTextAlignment(.center)
                        .foregroundStyle(.white)
                        .lineLimit(2)
                        .minimumScaleFactor(0.85)
                        .frame(maxWidth: .infinity)
                }
                .frame(maxWidth: .infinity)
                .frame(height: 74)
                .padding(.horizontal, 5)
            }
        }
        .buttonStyle(.plain)
    }

    private var bottomTabs: some View {
        HStack(spacing: 0) {
            ForEach(Page.allCases) { option in
                Button {
                    withAnimation(.easeInOut(duration: 0.16)) { tab = option }
                } label: {
                    VStack(spacing: 4) {
                        Image(systemName: option.icon).font(.system(size: 20))
                        Text(LocalizedStringKey(option.title))
                            .font(.system(size: 10, weight: .medium))
                    }
                    .foregroundStyle(tab == option ? .white : GLNeon.mist)
                    .frame(maxWidth: .infinity)
                    .frame(minHeight: 44)
                    .padding(.vertical, 5)
                    .background(
                        tab == option
                        ? GLNeon.purple.opacity(0.32) : Color.clear,
                        in: RoundedRectangle(cornerRadius: 14))
                    .overlay(RoundedRectangle(cornerRadius: 14)
                        .strokeBorder(tab == option ? GLNeon.purple.opacity(0.60) :
                                      .clear, lineWidth: 1))
                    .shadow(color: tab == option ? GLNeon.purple.opacity(0.24) :
                             .clear, radius: 10)
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(tab == option ? .isSelected : [])
            }
        }
        .padding(.horizontal, 9)
        .padding(.top, 5)
        .padding(.bottom, 3)
        .background(GLNeon.ink.opacity(0.98))
        .overlay(alignment: .top) {
            Rectangle().fill(GLNeon.edge).frame(height: 1)
        }
    }

    private var xboxScreen: some View {
        GameLingoXboxScreen(devices: devices, auth: model.xbox)
            .environmentObject(model)
    }

    private var tvScreen: some View {
        GameLingoTVSetupScreen(devices: devices, tv: model.tv) {
            tvSheet = false
        }
    }
}

private struct GameLingoDeviceRow: View {
    let icon: String
    let name: String
    let subtitle: String
    let connected: Bool
    let status: String
    var family: GLConsoleFamily? = nil
    var isTelevision: Bool = false

    var body: some View {
        GLNeonPanel(emphasized: connected) {
            HStack(spacing: 10) {
                if family != nil || isTelevision {
                    GLPlatformBadge(family: family, isTelevision: isTelevision,
                                    size: 44)
                } else {
                    Image(systemName: icon)
                        .font(.system(size: 23))
                        .foregroundStyle(GLNeon.accent)
                        .frame(width: 44, height: 44)
                        .background(GLNeon.panel,
                                    in: RoundedRectangle(cornerRadius: 15))
                }
                VStack(alignment: .center, spacing: 5) {
                    Text(name)
                        .font(.system(size: 17, weight: .bold, design: .rounded))
                        .foregroundStyle(.white)
                        .lineLimit(1)
                        .minimumScaleFactor(0.85)
                    HStack(spacing: 7) {
                        Circle()
                            .fill(connected ? GLStyle.green : GLNeon.mist)
                            .frame(width: 7, height: 7)
                        Text(LocalizedStringKey(status))
                            .font(.caption.weight(.semibold))
                            .foregroundStyle(connected ? GLStyle.green :
                                                GLNeon.mist)
                            .lineLimit(1)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .center)
                Image(systemName: "chevron.right")
                    .font(.subheadline.weight(.bold))
                    .foregroundStyle(GLNeon.mist)
                    .frame(width: 44, height: 44, alignment: .trailing)
            }
            .padding(11)
        }
        .accessibilityElement(children: .combine)
        .accessibilityHint("Otevřít a spravovat zařízení")
    }
}
