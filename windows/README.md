# GameLingo Windows — original Translumo with optional enhancements

The Windows application is built from pinned Translumo source
dc7fe322d68ec5d7d2664a0fa044770bdfe0141d. Default mode runs the original
TranslationProcessingService, OCR engine factory, Windows OCR, Google
translator, capture factory, and original selection hotkeys. The original
local prediction models are taken from the SHA-256-verified official
component archive; Python 3.8/EasyOCR is not bundled. TTS and paid providers
are disabled. No added external AI API. Existing settings are isolated from
an unmodified Translumo installation.

In the existing OCR settings page, select Original Translumo (default),
Automatic (selected game window or monitor via Windows Graphics Capture, multiple independently positioned
recognized lines), or Manual zones (existing optional zones). Save and start
using the original hotkey. Original dialogue history remains enabled unless
explicitly disabled. Automatic mode uses the original Google translator
and Windows OCR with additional line geometry, approximate sampled background
and bounded cached results. Stable text remains visible while recognized; absent
text is removed. No manual regions required for automatic mode. Original
mode retains its original capture preference and selection dialog.
Physical screen-exclusion, text fit, OCR and translation latency still need
acceptance testing; sampled color cannot reconstruct complex backgrounds.
The optional mode handles up to forty non-overlapping recognized lines and
supports a selected monitor or window, including negative monitor coordinates. No public release before dependency/model
redistribution audit. The upstream updater remains disabled; test installs
are manual. Master is unchanged.

Automatic capture source is selected in the existing OCR settings and is session-local. Prefer a game window (borderless/windowed); monitor capture requires overlay exclusion. Capture does not fall back to GDI or another window. The native Windows capture indicator remains enabled. GPU surfaces are read back in BGRA8; HDR tone mapping, exclusive fullscreen, anti-cheat behavior, true overlay exclusion on monitor capture and physical multi-monitor/DPI accuracy are not certified. Manual/Original modes retain their existing capture behavior.

Automatic translation uses the existing GameLingo Google POST client, with optional session-local exact-text cache, bounded request duration and rate-limit cooldown. Only OCR text and language codes are sent, after consent. Original and manual translation modes retain their original provider paths. No new paid service or external AI API.

Automatic appearance offers Natural (local approximate edge reconstruction with feathered margin), Solid (median sampled color) and Custom (configured colors). Natural does not recover arbitrary hidden texture. Changes stay within the optional automatic mode.

Automatic runtime diagnostics are available in the same optional settings panel. Capture/OCR retries back off up to 8 seconds; individual overlay rendering errors retry separately. The automatic loop adapts processing delay to work cost and idle image content. Unsafe monitor feedback still stops translation.

The optional settings panel now stores named game profiles locally (automatic/manual GameLingo modes), including language and appearance. Explicitly associated foreground executable paths can select an automatic profile when translation is started. Import/export omits executable bindings. Original Translumo hotkeys remain available.

Windows-only update channel: windows-vX.Y.Z-test-rRUN / windows-vX.Y.Z-stable-rRUN, checked at startup and in OCR settings. Test build downloads are opt-in by channel setting (test build defaults to test). SHA-256 is verified against GitHub asset metadata before offering the download folder. Run the installer manually after closing GameLingo. New Windows builds distribute only the Setup.exe; portable packaging is paused. Public Windows-only publishing is not enabled until the shared release cleanup policy is coordinated. Existing installer ID and user-data location stay unchanged.

See THIRD_PARTY.md and RELEASE_GATE.md for distribution blockers. WindowsProvenance.json records staged file hashes and restored package metadata; available notice files are included. Development artifacts are not approved stable/public releases.

The packaged application opens the new GameLingo control center with custom title bar, navy/purple theme, dashboard and navigation to OCR, profiles, appearance, languages, diagnostics, updates and hotkeys. The original processing router and chat overlay remain intact.

The dashboard now provides quick settings for mode, stability, languages, source and background with explicit save, plus links to profile, region and appearance editors. Source selection is explicit; no automatic monitor fallback.

Windows OCR is the shipped engine; EasyOCR/Python are not bundled. Original mode no longer resolves the Python wrapper just to initialize Windows OCR. Startup smoke now covers construction of the real processing services.

Missing Windows OCR is checked before translation. Use the main screen's Check / install Windows OCR button or accept the prompt when starting translation; only Windows DISM is elevated after consent. Restart translation manually after installation (restart Windows if requested).
