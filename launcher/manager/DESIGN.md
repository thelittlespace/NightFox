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

## NightFox Nebula Coast

The actual owner-authored VIP coastal artwork from commit `94d551915ed113dd8a8998035da0a61d1567be3b` (original blob `45d5517598655e032f221569c5a4249d70913ac3`) is adapted at source level, not replaced by a concept screenshot. The original palms, shoreline and city geometry remain recognizable. The sky has deeper Nightly tones, a restrained fox-and-crescent spirit, and the same original sunset. The palm geometry is isolated as a transparent foreground so the background and foreground can move independently. Both SVGs are local vector artwork; no remote image or game asset is used.

The home workspace now has a coastal panorama hero, original NightFox mark, one main action, real hardware values, three compact readiness/profile/runtime panels, and a branded persistent runtime dock. No fabricated GPU utilization, engine services, release versions, or updater settings are shown. Other pages use the same material, typography and palette. Existing API calls, settings, state machine, local paths and game behavior are not replaced.

Leila's interaction patterns are carried forward through time-based parallax, a bounded 30 Hz particle loop, spring-based card tilt, pointer-following glass edges, bounded click ripples, animated route selection, short staggered entries and a real-progress highlight. Ambient motion stops when unfocused, hidden, preparing or running, and when the system or user disables motion; the static artwork remains visible. Test at both native window sizes, including keyboard navigation, scroll, long paths, static motion preference, and busy-state transitions.

## Graphics QoL and testing

Three keyboard-operable horizontal tabs with spring selection (Image & Display, DLSS & Frame Generation, Performance). The graphics setup and MFG Control Center share the upscaling tab. Distinguish files present, verified installer, requested multiplier and strict synthetic GPU result. Native hardware support is determined by the engine, not by a launcher label. Profile/runtime and advanced settings are separate collapsible panels. Visual bindings and bounded text diagnostics avoid duplicate pages; existing Nebula Coast scene and motion remain intact.

## Nebula Motion / workspace polish

Frame-paced 30/60 Hz scenic profiles, stable particle positions on resize, softened shoreline reflections, layered pointer illumination and cinematic halo animation. The static coast remains local and recognizable. Decorative motion stops when hidden, unfocused or during runtime. Pointer lighting is rAF-coalesced, total ripple count bounded, keyboard focus visible, navigation uses short directional transitions and scroll restoration. The graphics tabs stay accessible while scrolling. Quick jump is keyboard-first and only navigates, never performs destructive or install actions. Browser tests exercise the new routes in static mode; visual/native motion acceptance remains a manual task.

## Control Center and full/reduced/off contract

The four settings sections distinguish gameplay configuration, save/runtime, local appearance, and maintenance. Graphics retains three horizontal tabs. Use the same Nebula glass and original artwork throughout. The Full mode alone enables parallax, aurora ribbon, subtle fox glow, shoreline drift, pointer-linked stars, meteor, hero orbit, spring tabs, tilt and ripple. Reduced has only short fades and colors, without an ambient frame loop. Off is static with no decorative animation or transition. Respect system motion preference and pause expensive effects during runtime/inactive focus. Appearance preferences are independent of engine settings. The browser test checks mode feature separation through actual DOM/CSS and a deterministic mocked focus/IPC environment; native WebView2 performance/appearance needs physical acceptance.
