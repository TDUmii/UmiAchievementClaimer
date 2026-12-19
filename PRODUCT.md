# Umi Achievement Claimer

Umi is a native, portable Windows utility for people reviewing Steam games and profiles they are authorized to use. The 1.13 preview opens on an installed-game library, then presents one game's achievements at a time.

## User workflow

- Pick a cover or compact list row. Search names and AppIDs, filter favorites, or browse to an installation folder. Loading the library only reads installation manifests and local artwork.
- Review the chosen game, AppID, architecture and unlocked fraction. The information button exposes the folder, technical details and read-only preflight. A failed read, interrupted scan, valid empty game and filter with no matches each explain a different next action.
- Search by name, description or API ID. Vietnamese text can be found without accents. Sort by name, progress state or global rarity when available.
- Select only locked achievements. Checking a box and highlighting a row are distinct actions. Bulk changes affect visible results unless Clear all is explicitly chosen. Selected reveals all existing checks regardless of the previous search.
- Review the exact names and API IDs before approval. The dialog identifies the game, hidden check count and possible consequences. Cancel has initial focus and is the default action.
- Inspect local history, compare a pending operation and perform another read-only scan when needed. The selected history row determines the timeline and CSV export. Rescan is limited to the currently open game.
- Vietnamese is the first-run default. English, library mode, favorites, recent game IDs, themes and custom accent are saved locally. The native Windows frame, resize behavior and system buttons remain available.

## Boundaries

The app does not choose achievements automatically, retry writes or edit game saves. An interrupted operation may already have made changes. The confirmation warns users to close the game first. A local Steam API readback cannot independently establish server-side persistence.

Keep game context and write controls disabled during active work. The x86 and x64 Steam workers remain separate processes. Listing and selected submission have distinct modes, with timeouts of 90 and 120 seconds. Successful distinct states are kept locally, up to 30 per Windows profile and Steam AppID. Multiple Steam accounts under a single Windows profile can share these records.

Automatic update discovery only checks public GitHub releases. Download and restart require user action. Optional artwork or public statistics failures leave the core review workflow available. Missing percentages are unknown.

See [design notes](DESIGN.md), [architecture](docs/ARCHITECTURE.md), [preview checks](docs/QA_V1_13_0_UI.md) and [usage instructions](README.md).
