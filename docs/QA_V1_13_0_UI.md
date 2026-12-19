# Umi Achievement Claimer 1.13.0 preview

## Local checks on Windows x64

| Check | Observed result |
| --- | --- |
| Build and isolated UI regression | 254 passed, zero failed |
| Optional Steam public artwork smoke | 10 passed, zero failed |
| Large sample | 1,200 synthetic achievements, 240 already unlocked, 960 eligible for bulk selection |
| Large installed library | 240 synthetic entries, one shared runtime excluded, at most 16 cover buttons at 1060 × 716 |
| Public artwork and rarity | Public Portal 2 schema, both icon states, nine visible or prefetched icons and 51 percentages loaded |
| Update discovery | The manual updater found the public 1.12.0 release, reported that this build was ahead and offered no downgrade |
| Local preview packaging | Separate EXE, ZIP and SHA-256 manifest under `build/preview` |

The UI checks exercise native WinForms controls off-screen. They cover English and Vietnamese, search without accents, grid/list persistence, favorite filtering, hidden selection recovery, bulk selection, keyboard operation, mouse hit targets, empty results, incomplete worker messages, cancellation, confirmation, local history, CSV selection, theme changes, update eligibility and closing the app. The offline tests use an isolated Windows profile directory for preferences and history.

The following client sizes were exercised in both languages with the activity log and technical details collapsed, using the default row font at 96 DPI.

| Client size | Complete rows |
| --- | ---: |
| 844 × 531 | 4 |
| 960 × 600 | 5 |
| 1060 × 716 | 8 |
| 1220 × 840 | 10 |
| 1366 × 768 | 9 |

At minimum size with both panels open, at least one full row and the footer remain available. The DWM checks accepted the requested dark treatment on the test machine. The suite also includes a 150% geometry and font simulation.

## Preview renders

The two images below come from the Windows client. The game and all achievement states are synthetic. The screenshots use the local fallback icons so they can be generated offline. The installed library and personal history are excluded.

![Vietnamese achievement workspace with two synthetic selections](images/v113-workspace-vi.png)

![Settings with language and palette choices](images/v113-settings-vi.png)

## Reproduce

```powershell
.\tests\run-ui.ps1 -Preview
.\tests\run-artwork.ps1 -Preview -SkipBuild
.\tools\package-release.ps1 -Preview -SkipBuild -SkipTests
```

The optional artwork test uses public Steam endpoints. The separate manual startup check used local installation manifests and cover caches. No Steam account data or games were included in the archive. Review screenshots from the actual machine are deliberately excluded from version control.

## Limits

No live Steam worker was started for a game and no real claim was submitted. Local readback and server persistence therefore remain unverified for individual games. The updater tests cover version comparison, availability and consent states. The installed stable executable was preserved, so replacement and restart were not tested on it. Client renders omit the native window compositor, and the scaling simulation does not substitute for a physical high-DPI monitor.
