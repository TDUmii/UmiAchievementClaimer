# Umi Achievement Claimer 1.12.0 UI and update verification

## What was checked

- Windows build completed from the checked-out source with the embedded x86 and x64 Steam workers.
- Native synthetic UI regression completed with **130 PASS / 0 FAIL**.
- Steam library discovery, Unicode names, AppID search, favorites, filters, hidden selections and explicit Claim confirmation remain covered.
- Steam Midnight, Carbon and Arcade rendering, Settings language switching, 150% simulated scaling, activity log expansion and artwork fallback remain covered.
- The new Settings update card, official release dialog and startup UPDATE badge compile into the same portable executable.

## Update behavior

The updater reads only `https://api.github.com/repos/TDUmii/UmiAchievementClaimer/releases/latest`. It accepts the executable asset named `UmiAchievementClaimer.exe`, reads its expected digest from `SHA256SUMS.release.txt`, downloads to a temporary file, calculates SHA-256 locally, and asks before scheduling replacement after the app exits. It does not execute a downloaded file before the digest matches and never changes Steam data.

The public repository still had release `v1.9.0` during this validation. The 1.12.0 release asset and checksum are published with the release tag, then the next startup check can discover that release. A network outage leaves the achievement workflow available and the manual update controls usable.

## Limits

Synthetic UI tests do not perform a real Steam scan or Claim. The updater's release API and download path are source-verified, while the final self-replacement step depends on Windows file locks and user permissions. Steam synchronization remains subject to each game's API, online session and server behavior.
