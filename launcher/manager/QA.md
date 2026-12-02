# NightFox QA — graphics and MFG

## Automated (Windows CI)
- TypeScript build and frontend logic, motion budget, quick-jump and control-binding unit tests.
- Real Edge/Chromium rendering, scroll restoration, quick jump, graphics/MFG state, control filtering and binding interactions at 1180×760 and 900×620, with mocked Tauri IPC. No real GPU support is implied.
- The usual PowerShell full package command; packaged engine CLI help includes get-mfg and upscaler-check --require-mfg.
- Installer SHA-256, corrupt/duplicate/traversal archive fixtures, package rollback and launcher-only replacement tests. No third-party DLL is downloaded or run.
- Rust manager unit tests and engine Clippy/diagnostics/test workflow.

## Physical Windows acceptance (not covered by the CI runner)
1. Use the normal -Package build. Start NightFox.exe beside nightfox-engine.exe. Confirm startup at both window sizes, actual WebView2, navigation, three graphics tabs, three motion modes and runtime footer.
2. Select your local game EXE, verify cache and save paths. Import the old VIP profile only when requested. Check backup files and original saves.
3. Choose native 1080/1440/3440/4K, each display mode, texture/ambient/water/VRAM option, 30/40/60 target and profiles. Check resulting runtime logs and real gameplay; test diagnostic build only if present.
4. On RTX 20/30: select full Streamline SDK, enable HAGS, opt in to MFG 2x, Verify / Install, test Direct and WinMM separately. Check strict probe requested/accepted count, status 0 and matching samples. Test Game FG compatibility off, then on only if necessary. Increase multiplier cautiously; higher values remain experimental. A successful strict probe is not a gameplay certification.
5. On RTX 40: native FG 2x only. RTX 50: request 2x–6x within reported driver limits. On non-RTX: native DLSS controls disabled. Test FSR 3 with SDK (Series S or Series X with DLSS), and external Lossless Scaling in windowed mode.
6. Test launch, shader rebuild, pipeline skip, stop/restart, F1 settings, F2 capture (diagnostics), visual key capture, save/reload controls and in-game changes. Close app; verify settings persisted. Test -UpdateLauncher without replacing the engine/ZIP.
7. Test missing/corrupt SDK and cache, disabled HAGS, unavailable engine, invalid config, missing game, insufficient commit memory, cancelled installer and failing strict probe. Collect logs from System / Diagnostics.

Outstanding migration parity: full live in-game setting changes, desktop shortcut and automatic updater are not represented as finished features. The user must verify a real game launch on their own Windows PC; CI does not contain the game or an RTX GPU.

Motion acceptance: exercise Cinematic and Balanced at both supported sizes and 100%/150% DPI, then switch to Off and system reduced motion. Minimize, unfocus, run a shader task, and confirm the decorative scene and hover/ripple effects stop. Check that the fixed footer and sticky graphics tabs do not cover focused controls. Use Ctrl+K to jump to MFG, and confirm search/keyboard/scroll behavior. Test log copy in native WebView2, unplug a configured cache drive, and verify that the user is directed to Library rather than a silent alternate cache. MFG digest state is UI evidence based on cached file metadata; installation and launch independently reverify.

Control Center regression: visit all four settings sections; confirm three graphics tabs only in Graphics, resets preserve paths/profile, compatibility mode disables FG/MFG, backup files are unique, and cancelling a launch confirmation does not invoke start. Verify startup/scroll preferences, compact layout and contrast. Test Full vs Reduced vs No animations with the same coast: Full has ambient canvas and ribbon only when active; Reduced stops scenic work, retains short fades; Off disables CSS and Motion transitions. Exercise system reduced motion and busy/inactive focus. No synthetic browser test measures actual GPU frame rate.
