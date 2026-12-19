---
name: Umi Achievement Claimer - Steam Midnight
description: A native Windows game client for reviewing and explicitly selecting Steam achievements.
colors:
  canvas: "#0F121C"
  surface: "#1A1F2D"
  surface-muted: "#151925"
  border: "#32394C"
  primary: "#B1A3FF"
  cyan: "#91D0F8"
  text: "#EFF2FC"
  muted-text: "#A5B0C8"
  success: "#71DBAF"
  warning: "#F8C177"
  disabled: "#293042"
  primary-hover: "#C3B5FF"
  primary-pressed: "#9F91ED"
  secondary-hover: "#282D3B"
  window-chrome: "#000000"
theme-presets:
  default: "Steam Midnight"
  options: ["Steam Midnight", "Carbon", "Arcade", "Custom accent"]
typography:
  display:
    fontFamily: "Bahnschrift with Segoe UI fallback"
    fontWeight: 700
  heading:
    fontFamily: "Bahnschrift"
    fontSize: "18pt"
    fontWeight: 700
  title:
    fontFamily: "Bahnschrift"
    fontSize: "16pt"
    fontWeight: 700
  metric:
    fontFamily: "Bahnschrift"
    fontSize: "18pt"
    fontWeight: 700
  body:
    fontFamily: "Segoe UI"
    fontSize: "9.5pt"
    fontWeight: 400
  achievement:
    fontFamily: "Segoe UI"
    fontSize: "9.5pt"
    fontWeight: 400
  caption:
    fontFamily: "Segoe UI"
    fontSize: "9pt"
    fontWeight: 400
  log:
    fontFamily: "Consolas"
    fontSize: "9pt"
    fontWeight: 400
rounded:
  button: "8px"
  card: "10px"
spacing:
  small: "8px"
  compact: "12px"
  gap: "16px"
  card: "16px"
  page: "22px"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.canvas}"
    rounded: "{rounded.button}"
    padding: "0 5px"
  button-primary-hover:
    backgroundColor: "{colors.primary-hover}"
    textColor: "{colors.canvas}"
    rounded: "{rounded.button}"
  button-secondary:
    backgroundColor: "{colors.surface-muted}"
    textColor: "{colors.text}"
    rounded: "{rounded.button}"
  button-ghost:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.button}"
  card:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.card}"
    padding: "16px"
  input:
    backgroundColor: "{colors.surface-muted}"
    textColor: "{colors.text}"
---

# Steam Midnight in the 1.13 preview

The main action changes with the task. The home screen offers games to open. The achievement workspace keeps selection and review in the same window. Both share the status header, diagnostic log and native Windows frame.

## Layout

- At 96 DPI the default client is 1060 × 716, constrained by the working area. The minimum outer window is 860 × 570. The header is 58 px high, the collapsed log 39 px and the horizontal inset 22 px.
- The library uses a flexible cover grid with a 16 px gap, switching to one or two columns of compact rows on request. A tile uses the cached Steam header at approximately 2.14:1, an up-to-two-line game name and a separate star. AppIDs and recent status appear in list mode. Only visible controls and artwork are requested.
- The game strip groups a 151 × 71 cover, title, AppID, architecture and progress beside Library, Rescan and the information disclosure. The full path, API, interface and preflight live under this disclosure.
- Search, four state filters, six sorting choices and Quick select share one row. A 50 px achievement row at normal scale contains the checkbox target, icon, name, description, optional global percentage and explicit state. The grid reserves complete rows whenever it scrolls.
- The footer stays on screen. It shows selected and hidden counts, contextual next steps, details and a single primary review action. The review dialog sizes itself to one through five rows. A longer selection scrolls.
- Show the update badge only when a newer release exists. Give a running worker a visible stop action. Use the native dark caption where supported, with standard system buttons and resizing.

## Type, color and interaction

Bahnschrift sets the product label at 13.5 pt, game titles at 16 pt, the library heading at 19 pt and dialog headings at 18 pt. Supporting controls and rows use Segoe UI at 9–10 pt. The log, path and review API identifiers use Consolas. Names follow the system language supplied by the game. Labels around them follow the selected Umi language.

The code in `UiTheme.cs` defines runtime colors. Lavender marks checked rows and the primary action. Mint accompanies an unlocked label or success message. Amber indicates a warning. Focus, hover, row highlight and checked state remain distinct. SVG-like line icons are drawn with GDI+ from a 24-unit coordinate system, independent of symbol fonts.

The collapsed log stays quiet. Copy log appears on expansion. Technical details and the log may be open at the same time even at minimum size. Status labels and controls must fit both Vietnamese and English. Preserve full names and technical values through tooltips or the inspector.

## Review

Use [the preview QA report](docs/QA_V1_13_0_UI.md) to reproduce checks. Review a full library, a missing cover, an empty library, a long name, a hidden selection, a pending operation, an empty game, a failed scan and a narrow window. Client renders establish the layout. Physical DPI and the final composed Windows frame need separate verification.
