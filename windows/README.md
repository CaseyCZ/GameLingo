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
Automatic full screen (primary monitor, GDI, multiple independently positioned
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
uses the primary monitor only. No public release before dependency/model
redistribution audit. The upstream updater remains disabled; test installs
are manual. Master is unchanged.
