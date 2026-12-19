# Architecture

Umi is a portable .NET Framework WinForms app for Windows x64. The native worker is built for x86 and x64 and embedded in the application with the Umi logo. The desktop process does not load a game's Steam API.

## Main components

| Area | Responsibility |
| --- | --- |
| `src/App` | STA entry point and the WinForms message loop |
| `src/Detection` | Steam library manifests, installation folders, API discovery, architecture and archive inspection |
| `src/Core` | Game and achievement models, local preferences, snapshots, preflight, rarity and update checks |
| `src/UI/ClaimerForm.Layout.cs` | Header, inline library and workspace navigation, disclosure panels, layout and command state |
| `src/UI/ClaimerForm.cs` | Detection, artwork lifetime, process orchestration, result validation and cleanup |
| `src/UI/LibraryView.cs` | Virtualized grid/list, local cover loading, favorites, search and keyboard navigation |
| `src/UI/AchievementGrid.cs` | Model order, checked set, visible rows, sorting, painting and themed scrollbar |
| `src/Worker` | Separate Steam API process communicating over UTF-8 pipes |
| `src/Properties` | Application version and assembly identity |

## Data flow

1. At startup the library reads installed manifests on a background task. It requests local covers for visible games, with at most three concurrent loads. A generation number prevents late images from replacing the current inventory.
2. Explicit game selection starts detection and a read-only list. The UI collects achievement rows and publishes them as one batch only after the worker exits, both pipes close and the count, unique IDs and completion marker agree. Empty, cancelled and failed scans are distinct states.
3. The canonical items and the checked set live separately from the visible rows. Searching, sorting, switching language or returning to the library keeps checks. Bulk selection and deselection apply to visible rows. Clear all also removes hidden checks.
4. Review receives the locked selection, the game's identity, total count and number hidden. Approval serializes only the selected API IDs to a temporary file. Cancel is the initial focused action. The selected-mode worker runs only after approval.
5. The worker reports locally verified and accepted counts separately. Interrupted operations are never automatically retried. The local pending record can be compared with a later read-only scan. Successful distinct snapshots are scoped to Windows profile and AppID, up to 30 per game.
6. The optional public metadata requests use Steam AppIDs. Store and Community metadata supply image URLs or relative filenames. Only validated HTTPS Steam CDN images are requested. Global rarity is optional. Missing or stale images leave a fallback.
7. The startup update check reads the official GitHub release. The manual dialog exposes retry, release details and verified installation for eligible versions. Downloading and replacing an executable both require user interaction.

## Verification

The UI regression harness uses a separate settings folder, synthetic manifests, achievement data and worker messages. A disposable child process tests cancellation. The optional network test checks public artwork. The preview build and packaging switches write under `build/preview` and do not prune stable packages. [QA notes](QA_V1_13_0_UI.md) describe the checks and limits.
