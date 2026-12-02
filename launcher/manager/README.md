# NightFox Manager (migration preview)

Native Tauri 2 / Rust backend and React 19 / TypeScript frontend. Motion and interaction patterns adapted from Leila (see THIRD_PARTY_NOTICES.md). The visual design restores the original NightFox VIP launcher identity: Nebula Vice Glass, original fox-and-crescent branding, navy/violet/magenta/cyan colors and a full labeled sidebar. The original VIP-Manager Nebula Coast palm/skyline vector is integrated as a layered coastal panorama, with a subtle NightFox fox-and-crescent spirit. Leila motion is retained and expanded with spring tilt, pointer lighting, bounded ripples, parallax and drift. The scene remains visible without motion. Nightly-inspired colors do not imply Mozilla affiliation. See DESIGN.md.

## Build on Windows x64 — same commands as the original NightFox

Install Node.js 22+, MSVC C++ build tools, Windows SDK, Rust per the repository toolchain, and the WebView2 Evergreen Runtime once. For example, install Node if missing: `winget install OpenJS.NodeJS.LTS`.

From the repository root, build and start the full package as before:

```powershell
.\scripts\build-launcher.ps1 -Package
.\target\nightfox-windows-x64\NightFox.exe
```

For design/launcher updates only (requires an existing package):

```powershell
.\scripts\build-launcher.ps1 -UpdateLauncher
.\target\nightfox-windows-x64\NightFox.exe
```

- The package contains NightFox.exe and nightfox-engine.exe (the Victory-derived compatibility engine with the restored MFG integration), documentation and licenses. The archive is target/nightfox-windows-x64.zip. Prior package/ZIP files are backed up rather than deleted.
- -UpdateLauncher only replaces NightFox.exe; it keeps the installed engine, SDKs, other files and ZIP unchanged. Close the launcher before updating. Both nightfox-engine.exe and victory.exe are recognized, but an older engine must still support the current manager commands.
- Without switches, build only target/launcher/NightFox.exe and reuse a nearby existing engine if found. Use -Package if there is no engine.
- -NativeOnly (alias -Legacy) explicitly selects the older C# recovery build and its original Foxhound output locations. The separate build-manager.ps1 remains available for development.
- Previous VIP-branch profiles under %LOCALAPPDATA%/NightFox can now be explicitly imported from Settings / Profiles & runtime. Current settings and controls are backed up; existing saves are referenced in place, never moved. MFG opt-in is reset during import. Without import, existing Tauri paths remain unchanged.

## Compatibility

Reads and writes %LOCALAPPDATA%/foxhound/launcher.ini and controls.txt; preserves unknown INI keys and existing Victory cache/save paths. Uses the existing engine's shaders, warm, run and get-d3d12 commands. All thirteen original setting keys plus the DLSS preset and MFG profile settings and the original base environment switches are retained. The shader stamp is intentionally separate, so the first manager launch may translate shaders again.

The old C# launcher and its original packaging script remain intact as scripts/build-legacy-launcher.ps1. Do not run both launchers simultaneously. Use the existing launcher for features not yet migrated: full live in-game settings menu, desktop shortcut, fully live in-game setting changes and precise legacy recommended-settings logic. Graphical key capture and a raw controls editor are available. The new manager has a persistent runtime bar with stop, warm-up skip and restart. Manager F1 brings its settings page forward; F2 writes the diagnostic capture trigger. Live controls file changes remain available. Automatic self-update is not implemented: the manager links to the official releases instead. No external engine or game downloads.

## Verification

This remains a source migration preview until Windows CI and real-engine testing pass. Configuration replacement is atomic; unreadable settings are not silently replaced. The UI displays the backend's single process snapshot and retains unsaved form edits. Run npm test in launcher/manager for UI logic and motion regression tests. Run the separate Windows manager CI, test the real engine with your own game files, and verify shader prep, cancellation, F1/F2, settings persistence, save profiles, and graphics combinations before replacing the legacy launcher. Rust Tauri, Dialog and Opener dependencies are constrained to the JavaScript lockfile's major/minor series. Both build scripts resolve the standalone Cargo.lock before Tauri's compatibility check; the CI exports that lockfile for reproducibility. A fully pinned standalone lockfile still needs to be committed after validation.

## Graphics / MFG

The three horizontal tabs separate Image & Display, DLSS & Frame Generation, and Performance. The runtime/profile settings and advanced overrides are collapsed separately. The Streamline picker accepts the SDK root or bin/x64 and distinguishes SR and FG file requirements. FidelityFX has its own folder picker. Lossless Scaling remains external.

The optional pinned MFG v1.7.2 integration (RTX 20/30) is opt-in and does not ship a DLL. Use Enable 2x profile, Verify / Install, then Strict GPU test. The Direct and isolated WinMM modes share the verified cache and per-session Follow game JSON; optional Game FG compatibility is off by default. A strict pass requires actual reported matching presents; it is not evidence of stable gameplay. Logs and diagnostic output are available on System. Rebuild the full package with -Package for the new engine commands; -UpdateLauncher alone cannot add MFG support to an older engine. No game files or GPU SDKs are downloaded by the manager except explicitly confirmed third-party MFG and Microsoft runtime installation.

## Nebula workspace polish

Cinematic (60 Hz cap), Balanced (30 Hz cap) and Off modes retain the same local coastal artwork. Decorative effects stop when the window is inactive, minimized or the runtime is active. Ctrl+K or Quick jump opens a keyboard-operable search of the five pages and three graphics categories. Navigation retains page scroll positions; controls provide search and advisory duplicate-key warnings. The latest game log can be inspected and copied, failed actions remain visible, and the MFG cache shows a pinned SHA-256 integrity state distinct from GPU results. A missing explicitly configured cache blocks gameplay rather than silently switching folders.

## Control Center & motion experience

Settings are grouped into Graphics (the same three horizontal sub-tabs), Profiles & runtime, Appearance, and Advanced & maintenance. Graphics resets are atomic and scoped. The compatibility preset uses a 1080p/30 fps baseline with DLSS and all FG/MFG disabled; existing game paths, SDK directories, save profile, controls and expert overrides are retained. The maintenance page creates a unique local launcher.ini/controls.txt backup, not a game-save backup. The appearance section has saved startup, scroll memory, launch confirmation, density and contrast preferences.

Full animation (formerly Cinematic) enables the 60 FPS-capped scenic canvas, independent palm/sky motion even at rest, pointer-linked particles, aurora/fox light, sparse meteors, halo/orbit and shimmer, 3D tilt and spring transitions. Reduced animation (formerly Balanced) has static coastal art and short fades/color feedback only: no scenic frame loop, 3D or ripples. No animations disables CSS and Motion transitions. Windows reduced-motion settings override both animated modes. Full scenic effects pause while the manager is unfocused, hidden or the runtime is busy. Previous motion selections migrate automatically.
