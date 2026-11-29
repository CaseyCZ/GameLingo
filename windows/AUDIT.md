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
