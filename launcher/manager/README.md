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

- The package contains NightFox.exe and nightfox-engine.exe (the existing Victory engine compiled without source changes), documentation and licenses. The archive is target/nightfox-windows-x64.zip. Prior package/ZIP files are backed up rather than deleted.
- -UpdateLauncher only replaces NightFox.exe; it keeps the installed engine, SDKs, other files and ZIP unchanged. Close the launcher before updating. Both nightfox-engine.exe and victory.exe are recognized, but an older engine must still support the current manager commands.
- Without switches, build only target/launcher/NightFox.exe and reuse a nearby existing engine if found. Use -Package if there is no engine.
- -NativeOnly (alias -Legacy) explicitly selects the older C# recovery build and its original Foxhound output locations. The separate build-manager.ps1 remains available for development.
- Existing VIP-branch profiles under %LOCALAPPDATA%/NightFox are not automatically migrated by this build change. The Tauri preview continues to use its existing %LOCALAPPDATA%/foxhound and Victory paths.

## Compatibility

Reads and writes %LOCALAPPDATA%/foxhound/launcher.ini and controls.txt; preserves unknown INI keys and existing Victory cache/save paths. Uses the existing engine's shaders, warm, run and get-d3d12 commands. All thirteen original setting keys and the original base environment switches are retained. The shader stamp is intentionally separate, so the first manager launch may translate shaders again.

The old C# launcher and its original packaging script remain intact as scripts/build-legacy-launcher.ps1. Do not run both launchers simultaneously. Use the existing launcher for features not yet migrated: full live in-game settings menu, graphical key capture, desktop shortcut and precise legacy recommended-settings logic. The new manager has a persistent runtime bar with stop, warm-up skip and restart. Manager F1 brings its settings page forward; F2 writes the diagnostic capture trigger. Live controls file changes remain available. Automatic self-update is not implemented: the manager links to the official releases instead. No external engine or game downloads.

## Verification

This remains a source migration preview until Windows CI and real-engine testing pass. Configuration replacement is atomic; unreadable settings are not silently replaced. The UI displays the backend's single process snapshot and retains unsaved form edits. Run npm test in launcher/manager for UI logic and motion regression tests. Run the separate Windows manager CI, test the real engine with your own game files, and verify shader prep, cancellation, F1/F2, settings persistence, save profiles, and graphics combinations before replacing the legacy launcher. Cargo.lock for the standalone manager has not yet been generated; commit the resolved lockfile after a successful Windows build.
