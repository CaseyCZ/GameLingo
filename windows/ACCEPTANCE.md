# Windows acceptance — release gate

Status: **NOT RUN on physical gaming hardware**. Automated CI is not a substitute.
Record exact commit, run ID, installer SHA-256, Windows build, GPU/driver, displays,
DPI, HDR/VRR mode, game and graphics mode for each test. Record actual observation,
PASS/FAIL/BLOCKED and logs without personal OCR content. No stable release until
all applicable mandatory checks pass and unresolved defects are reviewed.

| ID | Scenario | Pass condition |
|---|---|---|
| A01 | Original mode | Original capture/OCR/translation remain usable; no regression |
| A02 | Manual mode, 1 and 10 zones | Correct regions, no overlap feedback, expected history |
| A03 | Automatic WGC window | Independently translated blocks; source disappearance clears each block |
| A04 | Automatic monitor | Overlay exclusion verified by captured pixels; fail closed on feedback |
| A05 | Static dialogue and fast dialogue | No repeated flicker, false confirmations or late text; measure p50/p95 latency |
| A06 | Natural / Solid / Custom | Original covered; no unreadable clipping; inspect moving and complex textures |
| A07 | Alt+Tab / minimize / restore, 20 cycles | No desktop capture in window mode; correct recovery |
| A08 | Window resize / resolution / DPI | Correct placement after changes; no stale overlays |
| A09 | Multi-monitor including negative origin | Correct capture source and coordinates at mixed DPI |
| A10 | 4K HDR / VRR | No unsupported-source crash, accurate color/position; report actual HDR limits |
| A11 | NVIDIA / AMD / Intel; Windows 10 22H2 / Windows 11 | Record tested combinations separately; unsupported cases blocked |
| A12 | Borderless / exclusive full screen | Report support limitations; no bypass of protected capture |
| A13 | Network loss / recovery / HTTP throttling | No crash or request flood; current cached text only; reconnect |
| A14 | 60-minute gaming session | No process/session crash; record working set, private bytes and handles every 5 min |
| A15 | Baseline vs translating FPS | Same game settings, same scene, record average / 1% low; agree limit before stable release |
| A16 | Profile create/load/import/export, restart | Data retained; only explicitly associated foreground game auto-selected |
| A17 | Upgrade from previous actual installed build | Profile/config hashes and values preserved; manual confirmation of updater |
| A18 | Czech / Slovak / English; approved GameLingo shell | No untranslated controls in supported locales; design and navigation accepted |
| A19 | Security and distribution | Dependency/advisory/asset license review complete; release provenance verified; signing status explicit |

CI separately checks core behavior, a simulated one-hour timeline, WPF window
lifecycle, version identity, installer payload contents and hashes, reinstall fixtures,
and collects NuGet advisory data. It does not validate hardware capture, actual
network availability, memory trends, FPS, or license compliance merely by passing.
