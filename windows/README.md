# GameLingo Windows — Translumo-based candidate

This Windows build now uses the **original Translumo WPF application**, pinned to
https://github.com/ramjke/Translumo/tree/dc7fe322d68ec5d7d2664a0fa044770bdfe0141d .
The shared Windows job checks out that exact source, applies the checked-in
`translumo-patches/prepare.py` and three C# files, and publishes the resulting
Translumo executable under the existing GameLingo installer name. The former
GameLingo.Windows project is retained as source history, not the packaged UI.

Use the original Translumo select-area hotkey to open the new zone editor.
Add up to ten regions: choose separate output or replace original text. Choose
dialogue history (last three accepted translations) if wanted; it is off by
default. GDI/BitBlt is the default, with optional upstream DXGI. Windows OCR
must be installed for the selected game language. No Python model bundle,
TTS or paid translation provider is used. Text only is sent to the existing
GameLingo Google HTTPS translator after consent. Start/stop using the original
Translumo hotkeys. Separate outputs must not intersect any capture region or
other output. Original replacement requires successful Windows display
affinity exclusion, not DXGI. Driver-specific exclusion, clipping and actual
latency require physical testing. If the overlay is read back, the session
stops; choose a separate output if needed.

The application uses the original Translumo settings UI and fresh isolated
GameLingo/Translumo settings. Old Windows profiles are not migrated. The
upstream update check is disabled in this candidate; install the new test
package manually. Existing original-project licensing and upstream Apache
2.0 license are included. Upstream transitive dependency/asset licensing and
vulnerability review remain a release gate. No publication from Master is
authorized by this work.
