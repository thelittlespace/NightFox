# NightFox — Nebula Vice / Nightly

The canonical design references are NightFox's existing VIP launcher branch
(`785c821601397c8010642988d0f0c0831c578fe3`, `launcher/ui/nightfox.css`,
`launcher/ui/nebula.css`, `branding/`) and the owner's VIP-Manager
Nebula/Vice Glass contract (`docs/design/NEBULA.md`, `ui/vice-glass.css`).
The Leila motion components already present in the Tauri manager are retained.
The existing orange mockup was not the intended NightFox branding.

| Role | Value |
| --- | --- |
| Background | #101024 |
| Navigation | #15152b |
| Panel | #1b2037 |
| Raised panel | #2b2e49 |
| Main text | #fbf2ff |
| Muted text | #b8bfd9 |
| Violet accent | #bd9aff |
| Cyan highlight | #77dfec |
| Magenta highlight | #ef91d1 |
| Primary gradient | #5454cf to #8950c2 |

- Original fox-and-crescent PNGs and Windows ICO are reused byte for byte.
- Wide labeled navigation rail, left selection marker, independent main scroll,
  a horizontal panorama launcher hero with one primary action, and quiet
  Nebula glass surfaces. Existing settings, path fields, checks, controls and
  dialog actions remain in their current workspaces.
- Leila-inspired pointer particles, glow, ripple, tilt, animated navigation,
  page transitions, progress and notices. No constant logo rotation; softer
  particle speed and a finite panel sweep. The existing motion switch remains.
- No changes to engine, runtime commands, IPC contracts, settings, or data
  locations. The original C# and VIP branch implementations remain untouched.
  This is a visual pass over the Tauri migration preview, not a feature merge.

Visual acceptance: build and inspect the app at 1180x760 and 900x620, check
keyboard focus, scroll containment, long GPU/file names, disabled and running
states, reduced motion, and the original icon on the title bar/taskbar.

## Refined workspace

A persistent runtime footer presents real process status on every page, with contextual stop, skip and restart. Main pages scroll independently; the footer never moves with their content. Graphics and runtime settings are visually grouped, invalid combinations are disabled, unsaved drafts are marked, and destructive draft replacement uses a keyboard-accessible native dialog. Motion preferences persist and system reduced-motion is respected. Particles pause during game preparation and execution.
