# NightFox Manager (migration preview)

Native Tauri 2 / Rust backend and React 19 / TypeScript frontend. Motion and interaction patterns adapted from Leila (see THIRD_PARTY_NOTICES.md). The visual design restores the original NightFox VIP launcher identity: Nebula Vice Glass, original fox-and-crescent branding, navy/violet/magenta/cyan colors and a full labeled sidebar. The original VIP-Manager Nebula Coast palm/skyline vector is integrated as a layered coastal panorama, with a subtle NightFox fox-and-crescent spirit. Leila motion is retained and expanded with spring tilt, pointer lighting, bounded ripples, parallax and drift. The scene remains visible without motion. Nightly-inspired colors do not imply Mozilla affiliation. See DESIGN.md.

## Build on Windows x64

Install Node 22+, MSVC C++ build tools, Windows SDK, Rust per the repository toolchain, and WebView2. Build the unchanged Victory engine first or use your own existing compatible victory.exe. From the repository root:

```powershell
.\scripts\build-manager.ps1
```

The output is target/nightfox-manager/NightFox.exe beside victory.exe. Development: cd launcher/manager; npm ci; npm run build; npm run tauri dev (copy victory.exe beside the debug binary for launch testing).

## Compatibility

Reads and writes %LOCALAPPDATA%/foxhound/launcher.ini and controls.txt; preserves unknown INI keys and existing Victory cache/save paths. Uses the existing engine's shaders, warm, run and get-d3d12 commands. All thirteen original setting keys and the original base environment switches are retained. The shader stamp is intentionally separate, so the first manager launch may translate shaders again.

The old C# launcher and packaging script remain intact. Do not run both launchers simultaneously. Use the existing launcher for features not yet migrated: full live in-game settings menu, graphical key capture, desktop shortcut and precise legacy recommended-settings logic. The new manager has a persistent runtime bar with stop, warm-up skip and restart. Manager F1 brings its settings page forward; F2 writes the diagnostic capture trigger. Live controls file changes remain available. Automatic self-update is not implemented: the manager links to the official releases instead. No external engine or game downloads.

## Verification

This remains a source migration preview until Windows CI and real-engine testing pass. Configuration replacement is atomic; unreadable settings are not silently replaced. The UI displays the backend's single process snapshot and retains unsaved form edits. Run npm test in launcher/manager for UI logic and motion regression tests. Run the separate Windows manager CI, test the real engine with your own game files, and verify shader prep, cancellation, F1/F2, settings persistence, save profiles, and graphics combinations before replacing the legacy launcher. Cargo.lock for the standalone manager has not yet been generated; commit the resolved lockfile after a successful Windows build.
