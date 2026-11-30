# Windows development audit

Scope: static source review and regression changes; Windows branch only.

## Remediated
- Single asynchronous translation in flight; OCR continues independently. Epoch, source bounds, foreground window, candidate and five-second age checks before publishing.
- Exact frame digest reuse per crop, bounded ten-entry session cache; clear on source reset. No frame bytes retained by memo. Pooled scanline buffers cleared on return.
- Persistent matching captions remain visible while recognized; changed text hides previous output; five-second stale OCR expiry. Monotonic time for age checks.
- Window process identity validated in addition to handle; no capture from a background selected window. No guarantee against all occluding topmost windows.
- Explicit full-response timeout for provider network calls; bounded response size.
- Avoid redundant overlay positioning; profile read capped. Artifact checksum and portable file checks.

## Release gates still open
- Real Windows 10/11 hardware; 4K HDR/VRR and multi-monitor/negative origin, non-100% DPI, exclusive fullscreen and anti-cheat behavior.
- Measure capture/OCR/translation latency, FPS and memory on a real gaming GPU; no benchmark claims yet.
- DXGI protected-content and device-loss paths, GDI privacy limitations, focus switching and overlay click-through.
- Clean install/uninstall/upgrade and downloaded installer checks; publisher signature not present; no silent execution.
- Full native/transitive license and dependency vulnerability review; official online translation service terms and privacy review; no store/legal clearance.
- Remaining UI polish, localized diagnostics, live automatic region tracking if requested. Auto detection is a local user-triggered scan.
- GitHub Actions compilation/tests do not prove physical runtime or performance.

## Integration candidate 0.5.13

Windows build, core tests and package checks completed successfully on development run 46283752040. Integration is prepared on a branch based on the newer Master revision, not published. Shared Build & Test requires all four platform jobs; the release publishes nine exact assets only after verification. Physical acceptance, license clearance and Windows signing remain open.

## Comparative OCR review

Inspected actual upstream source (not imported): [Translumo preprocessing](https://github.com/ramjke/Translumo/blob/master/src/Translumo.OCR/WindowsOCR/WinOCREngineWithPreprocess.cs), [LunaTranslator OCR source](https://github.com/HIllya51/LunaTranslator/blob/main/src/LunaTranslator/textio/textsource/ocrtext.py), [MORT Windows OCR](https://github.com/kmonkeyhead/MORT/blob/main/MORT/OcrApi/WindowOcr/WindowOcr.cs). Translumo uses grayscale/threshold preprocessing, Luna uses similarity checks and text change detection, MORT uses the Windows OCR engine with raw bitmap buffers. GameLingo now retains its original local Tesseract result for strong reads, adds at most one independently implemented grayscale contrast pass for uncertain reads, and requires a material confidence improvement. Exact frame hashing remains unchanged to avoid confusing changed characters with similar frames. Also invalidate the displayed caption when OCR changes so the same text can reappear after a transient blank. No upstream code or new dependencies imported. Physical accuracy/latency evaluation remains required. Windows release note staging now uses canonical Git bytes, checks the ZIP before artifact upload and uses platform-neutral archive paths; the original mismatch was observed in CI but its precise cause was not isolated.

## Approved Translumo integration

Adapted upstream Windows OCR code at pinned commit dc7fe322d68ec5d7d2664a0fa044770bdfe0141d under Apache-2.0, retaining its license and modification notice. Keep existing crop-based DXGI/Vortice capture, revision validation, profiles, updater and Tesseract fallback; no SharpDX, OpenCV, speech, or external AI dependencies added. Per-zone original replacement only permits its own input/output overlap and requires successful Windows capture-affinity exclusion with DXGI; driver behavior and feedback-loop avoidance must still be verified on actual hardware. History is off by default and capped at three accepted translations per zone, in memory only. Tests cover old profiles, layout collisions, GDI rejection and bounded history. Windows native OCR results do not provide confidence; region detection uses neutral heuristic score, not measured confidence. Existing release 0.5.12 and Master remain unchanged.

## Switch to actual Translumo Windows application

At user direction the existing feature/windows-release Windows packaging job is switched to the original upstream application, pinned and patched reproducibly. Original WPF shell, hotkeys, source selection, Windows OCR, and BitBlt/DXGI paths remain; the multi-zone coordinator replaces the upstream single-region processing loop and uses existing GameLingo bounded translation/cache/revision helpers. No external predictor/Python archive is redistributed, so recognition quality is not claimed identical to the upstream binary. Default GDI, optional DXGI, per-zone opaque original replacement and optional three-caption history. Windows capture affinity is checked for each overlay; self-read detection is a secondary guard, not a guarantee. Practical game tests and dependency/asset license review are outstanding. Old standalone project retained for rollback; no Master change.

### Translation failure / cooldown regression

Observed repeated cooldown messages on actual Windows game screenshot. Use upstream Translumo-style Google POST (no text in URL), respect Retry-After on HTTP 429/503, gate OCR translation scheduling during cooldown while continuing OCR/cache, report a single failure until successful translation and clear the error then. No added provider or paid API. Network cause of the initial failed request is not established from the screenshot; mock tests cover POST and rate-limit gating; live endpoint availability must be tested on device.

### Original default with opt-in enhancements

Default processing routes to the actual upstream service, with its original OCR, prediction, capture and Google translator. Worker completion tracking prevents switching modes while the prior main worker is still active. Original models are restored via pinned official archive SHA-256; legacy Python 3.8/EasyOCR and paid providers/TTS excluded. Embedded options in original OCR page; no custom settings window. Original history is on by default. Optional whole-primary-screen mode uses separate geometry reader, non-overlap and 40-line bound, approximate local background color, stable text/cache and original Google translator. Manual zones remain optional. Model redistribution and real game acceptance still outstanding; no claim of identical performance for automatic mode.

## Automatic Windows Graphics Capture candidate

Independent implementation using documented Windows SDK interop and existing SharpDX device dependency, not GPL source. Explicit monitor/window choice, process identity and foreground checks, DWM frame bounds, bounded capture dimensions, no desktop fallback, periodic refresh for static/no-frame sources, reconnect with bounded grace, and diagnostic logging. Added core tests for negative monitor origin and capture-health policy. Existing manual and original modes unchanged. WGC runtime, 4K HDR/VRR, output positioning, anti-cheat and performance must be verified on real Windows hardware. The approved redesigned shell is not part of this capture patch.

## Automatic OCR stability

Three persisted stability levels and optional near-text confirmation. Numeric and negation differences do not qualify for additional similar-text confirmation. Exact frame digest avoids repeat OCR; no-new-frame ticks do not add evidence. Added core regression cases. Position stabilization and cache remain enabled as before. Windows OCR only in packaged derivative; Tesseract fallback and independent toggles remain outstanding. Real static/dynamic capture, timing and accuracy need physical acceptance.

## Automatic translation management

The optional automatic mode now uses the existing GameLingo Google POST client with bounded response, five-second deadline, protected number/controller tokens and HTTP 429/503 Retry-After cooldown. One request in flight, fair selection among up to 40 observed blocks. Current confirmed-but-missing overlays can remain briefly; no new result is accepted until that exact anchored track is observed again. Disappeared/recreated or source-reset tracks cannot accept old results, even if value-equal. Pending requests are cancelled when their tracked source disappears or capture is reset; cache reuse is optional and session-local, no disk or image uploads. Identical visible blocks share a result. Original Translumo and manual modes retain their existing provider paths. Tests cover stale replies, cache-off, duplicate blocks and fairness. No offline model, glossary editor or multi-line single-request batching added; those need separately validated integration. Real Google endpoint availability and WGC runtime remain physical test gates.

## Automatic background reconstruction

Added Natural (default), Solid and Custom appearance modes to existing settings. Natural uses bounded local edge-color interpolation, opaque replacement within the OCR rectangle and a feathered added margin where space allows. It estimates ink from contrasting sampled pixels, fits translated text to the available rectangle with WPF DPI awareness, and updates existing overlays on changed captured frames without reopening them. Solid uses median perimeter color. Custom preserves configured colors. Image patches are local only, capped at 256x64 each; original/manual modes are unchanged. This is approximate gradient reconstruction, not texture-aware inpainting; complex moving textures, text outside OCR bounds, high DPI and true exclusive fullscreen remain physical acceptance gates. One captured BMP is retained while automatic reconstruction is enabled. Tests cover negative coordinates, margin collision, opacity, color, screen edges and memory bounds.

## Automatic runtime resilience

Adaptive single-loop pacing (180/250/330 ms minimum, work-cost/idle adjustment capped at 1000 ms), bounded capture/OCR recovery delay 1/2/4/8 seconds, recreate OCR reader after an exception, safe idempotent overlay cleanup, per-track rendering retry after 2 seconds, foreground/geometry revalidation before render. Monitor exclusion/readback remains fail-closed rather than unsafe retries. Local settings diagnostics expose snapshot phase, capture/OCR/overlay/provider counts, visible blocks, elapsed session time and work/delay metrics; manual refresh and local Logs shortcut. No telemetry. Tests cover pacing and bounded backoff. Original and manual modes are not redesigned; cleanup helper also protects those modes. No claim of physical FPS, memory-leak freedom, native crash prevention, or one-hour gaming acceptance. A stalled native OCR call is not forcibly interrupted; only recoverable exceptions are handled. Dedicated restart control not yet integrated.

## Game profiles (packaged application)

Separate local pixel-zone profile storage reuses validation and atomic-save patterns from the standalone Profiles model without converting normalized geometry or overwriting zones.json. Profiles contain optional automatic/manual mode, zones, language pair, OCR stability, cache, background and configured appearance. Exact executable-path opt-in automatic matching applies only to automatic mode on explicit translation start with the game in foreground; no process launch or automatic capture on launch. Manual profile loading requires save of the options and source selection; language/appearance are applied explicitly on Load. Import/export strips executable association; duplicate names and ambiguous bindings are rejected; invalid existing data is preserved. Existing upstream hotkeys/tray are unchanged. Profile matching after restart requires an accessible foreground game process; elevated/protected processes may need manual selection. Original Translumo mode is not stored as a GameLingo profile. Reset affects draft options, not profile library or original appearance. Physical acceptance and redesigned shell integration remain pending.

## Windows update channel

Packaged Windows build identity records version/run ID/test channel. The in-app startup check and OCR settings download panel use only dedicated windows-vX.Y.Z-test-rRUN or windows-vX.Y.Z-stable-rRUN GitHub releases, reject drafts, mismatched prerelease flags, older versions/runs and invalid metadata. Same semantic version can advance by run ID. Download retains existing SHA-256, size, CDN and MOTW checks; no automatic execution, user opens the verified installer folder and closes GameLingo before manual install. Portable users are directed to release ZIP. Existing legacy standalone selector is preserved. CI now tests two silent installs with zones/profile fixtures and stages build identity; this is same-build reinstall, not real previous-version migration. Notes are updated in cs/en/sk on this branch. No Windows public release is created: the current Master publisher deletes older releases repository-wide, so independent persistent publication needs a coordinated policy before public use. Stable channel has no published candidate and must remain gated on physical tests. Authenticode signing and real in-place upgrade remain unverified.

## Quality gate additions

WPF smoke now shows and renders twelve windows across manual/automatic paths, updates automatic background, hides/restores text and closes each window; validates staged build identity and Czech resources. Core long-session simulation covers 14,400 logical 250 ms ticks, track bounds and late response acceptance. CI collects transitive NuGet inventory and advisory JSON separately; collection is not a clean security verdict. Added ACCEPTANCE.md with mandatory physical gaming checks and explicit untested status. Actual capture exclusion, FPS, memory trend, live service, full localization and approved shell remain open. No public or stable release is published.

## License and supply-chain review

Corrected stale third-party notices: original prediction files ARE included, and upstream OpenCV/SharpDX/pythonnet/TTS references remain. Confirmed Extended.Wpf.Toolkit 4.5.0 is under the non-commercial Xceed Community License; AGPL distribution compatibility unresolved. No blind dependency upgrades. New package provenance inventory records restored packages/declared licenses, copies bounded available notice texts, hashes all staged files and verifies extracted portable contents. CI retains provenance/checksum evidence. Synthetic tests cover inventory, path containment and tampering. RELEASE_GATE.md explicitly blocks public release until physical acceptance, license/advisory remediation, authenticity and publishing policy are resolved. No new external paid provider, no release or Master change. Audit does not establish absence of vulnerabilities or complete license compliance.

## GameLingo shell implementation

Replaced the packaged settings/control window with a resizable custom WindowChrome shell, actual shared GameLingo logo, navy/purple theme, real navigation to existing view models and a dashboard using the active processing router. Opens control center at startup; original chat overlay, settings services and hotkeys retained. The same optional editor is sectioned into OCR, profiles, diagnostics and updates. Start minimizes the control center before starting translation; selected window/foreground constraints remain. Fixed provenance relative-path failure and added its regression case. This is an initial implemented redesign, not pixel-perfect verification of the approved concept: profile/source/language editing remains in its respective views, full Slovak localization, dashboard right-hand quick controls and physical visual acceptance remain outstanding. No Master change.

## Dashboard quick settings

The dashboard now has functional mode/stability, language, explicit source and background controls with a shared validated save path. The right column stacks below the main panel on narrow windows. Profile/region/appearance buttons navigate to their existing editors. A revision guard reloads the OCR editor after a dashboard save; no implicit monitor selection. Pending dashboard changes require explicit save before starting; leaving the dashboard discards its uncommitted draft. Language dropdowns use the upstream enum names (full localized language labels and Slovak shell remain incomplete). Actual WPF layout and physical game capture still require verification.

## Slovak localization and restricted toolkit cleanup

Added Slovak XAML resource dictionary with identical keys and placeholder checks, and Slovak translations of GameLingo dashboard/settings/status strings. Existing English and Czech remain. Removed the upstream Extended.Wpf.Toolkit direct reference, preserving the existing WPF numeric control and MaterialDesign color picker; source scan and restored-package guard prevent accidental retention. Pending CI build verification. Remaining model redistribution and dependency license review block public release; raw exception messages and runtime language switching of already-created controls are not fully localized. No Master change.

## Installer-only distribution

Per owner request, Windows produces only GameLingo-Windows-x64-Setup.exe. Portable ZIP creation, checksum and packaging expectations are removed on the Windows branch. The staged payload is verified before packaging; reinstall CI compares installed file hashes against the provenance manifest and preserves profile fixtures. The distribution artifact contains only the installer (GitHub Actions itself may wrap the file in a ZIP). Historical artifacts remain unchanged. No public release or Master update.

## Startup crash regression (reported 2026-11-30)

User log showed Python.Runtime.Delegates TypeInitializationException / missing python38.dll on original mode hotkey. Upstream OcrEnginesFactory injected PythonEngineWrapper unconditionally even with EasyOCR disabled; the wrapper constructor initialized native Python. Removed EasyOCR factory branch and dependency for this Windows-only build, defer wrapper native setup until explicit Init, retain legacy configuration format. ProcessingRouter catches and reports service initialization exceptions instead of allowing an unhandled dispatcher failure. Existing smoke path now resolves the actual original and zone services and settings view model without starting capture/network or requiring Python. Pending Windows CI and physical retest; no Master change.

## In-app Windows OCR language installation

Before starting continuous or one-shot translation the router checks the actual source language (including matched profile). Missing OCR offers a localized explicit confirmation and elevated system DISM /Add-Capability /NoRestart, fixed executable path and capability whitelist. No arbitrary shell commands or elevation of GameLingo itself. Dashboard also offers a manual check/install for its selected source language. Handles UAC cancellation, nonzero exit codes, restart-required 3010 and rechecks actual Windows OCR availability. Capture never starts automatically after installing. Startup smoke tests capability whitelist mapping only; Windows Update, UAC and real installation require user-machine acceptance. No Master change.

## Provider 429 incident

Physical user log showed capture/OCR succeeded but the Google automatic HTTP endpoint returned three 429s 30 seconds apart. The automatic provider now uses process-wide request pacing and increasing 60/120/240/480/900-second backoff, respects longer Retry-After, retains state across automatic session restart, displays provider state in diagnostics/dashboard, and avoids sending provider error messages into the captured chat overlay. Monitor capture pauses when GameLingo owns foreground. Mock-clock regression tests cover pacing and backoff. Does not bypass rate limits, switch endpoint, or guarantee availability of unofficial Google translation. Process restart clears in-memory cooldown. Real provider recovery and capture require physical testing.

## Visual correction after first physical screenshot

The installed screenshot revealed native white disabled buttons, plain mode dropdowns, English language enum captions and the legacy chat surface over the control center. Added explicit dark button and combo templates, selectable mode and OCR stability tiles backed by existing selection state, localized language captions, icon navigation and gradient start action. Legacy chat surface becomes transparent and noninteractive during settings or GameLingo overlay modes while tray/hotkeys stay alive; original mode retains its separate output. CI smoke now shows actual settings shell and exercises navigation and resize. The original approved mockup image is not accessible in this session; this revision follows the recorded approved visual requirements, not a pixel-perfect match. Physical appearance and hit-testing remain to be verified. No translation engine changes or Master update.
