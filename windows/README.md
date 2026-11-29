# GameLingo Windows

Native standalone Windows x64 application. No phone, TV pairing, Remote Play, microphone or game injection. Requires Windows 10 2004+ or Windows 11 and the Visual C++ 2015–2022 x64 runtime if the OCR native runtime needs it.

Select a monitor or foreground visible game window, select OCR and subtitle rectangles, set source and target language, explicitly allow online translation and start. Ctrl+Alt+F8 stops capture; tray icon restores the window. Use borderless fullscreen. Up to ten zones; OCR and output rectangles must not overlap. Profiles and glossary rules are stored in LocalAppData/GameLingo/Windows. Cache is bounded and in memory, never persisted. No screenshot is sent or saved. Google receives OCR text/language codes via the same unofficial HTTPS endpoint as existing GameLingo; it may impose limits or change. Do not capture sensitive content.

This implementation uses visible desktop GDI capture (not Windows Graphics Capture). Occluded windows are not independently captured; a selected window must stay foreground. Multi-monitor, HDR, refresh rate, anti-cheat, screen exclusion and latency require physical testing. Automatic OCR means sparse text detection and temporal stabilization within configured zones, not automatic region discovery. Update button opens GitHub; automatic installation and Windows integration into the main release are not implemented. No compatibility or performance guarantee. Distributed binaries are unsigned development artifacts until separately approved.

Build: GitHub Actions Windows workflow downloads pinned OCR language models, checks Git blob IDs, tests core and packages a self-contained Windows x64 ZIP. No paid APIs.
