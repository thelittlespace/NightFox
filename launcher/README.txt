NightFox Desktop (VIP-derived preview)
======================

A compatibility layer that runs one Xbox Series title on Windows.
No game files are included, and none will be: bring your own copy.

What you need
-------------
- Your own copy of the title (its folder with the .exe).
- Windows 11, 64-bit (Windows 10's Direct3D 12 lacks Shader Model 6.6; the
  program says so and stops), a DirectX 12 graphics card with current drivers.
- 32 GB of RAM (the tested run has 27 GB committed: keep the page file on), an
  SSD for the title's files.
- 12 GB of video memory for the Series X profile at 1440p. Less: choose the
  Series S profile ("1080p class").
- Only for DLSS: NVIDIA's Streamline SDK, downloaded by you from NVIDIA
  (github.com/NVIDIA-RTX/Streamline, a release .zip; its licence does not let
  it be shipped here).

Tested on one PC only: RTX 4070 SUPER 12 GB, Ryzen 7 7800X3D, 32 GB RAM,
Windows 11, 1440p, Series X profile, DLSS Quality.

Start
-----
1. Unpack the entire ZIP anywhere, including the WebView2 DLLs and config.
   Microsoft Edge WebView2 Evergreen Runtime and .NET Framework 4.8 are required for the desktop UI.
   NightFox.exe --native opens the native recovery UI.
2. Start NightFox.exe. Windows may warn about an unknown publisher (the
   programs are not signed): "More info" > "Run anyway". You can build both
   programs yourself from the source instead (see the repository's README).
3. In Einrichtung, choose the folder holding your own copy of the title.
   Create a desktop shortcut under System & Profile if wanted.
   "Cache folder" (optional): where the translated shaders and compiled
   pipelines are kept (several GB). The default is on drive C:; choose a
   folder on another drive if C: is short of room. They are made again
   there on the next start.
4. Choose Graphics, Frame Generation, Performance and System settings, then press Spielen.
   "Empfohlene Einstellungen" in Einrichtung checks this PC: graphics card and
   its memory, monitor resolution and refresh rate, RAM, processor threads
   and Windows' GPU scheduling. It shows what it found and what it would
   set, and sets it only if you agree. Measured on one PC (RTX 4070 SUPER
   12 GB, 1440p); for other hardware its choices are rules, not tests.
   - First time, and after an update of NightFox: the title's shaders are
     translated behind a loading screen (2 to 5 minutes).
   - Every time: the pipelines earlier runs asked for are compiled (seconds;
     minutes after an update of NightFox or of the graphics driver).
   - The first time you reach a scene, its pipelines are compiled while you
     play (short hitches). They are remembered; the next start compiles them
     ahead.
5. While playing, F1 opens the settings. Each one says whether it takes
   effect "at once" or "after restart". "Controls", "Restart the game" and
   "Quit the game" are there too.

Controls
--------
A gamepad works. For keyboard and mouse, "Controls" in the launcher or the F1
menu gives every pad function two keys or mouse buttons and sets mouse look
(on/off, sensitivity, invert). Changes apply at once. Defaults: WASD move,
mouse or IJKL look, Enter or Space = A, Backspace = B, X = X, Y = Y,
Esc = Menu, Tab = View, Q/E = bumpers, right/left mouse button or Z/C =
left/right trigger, F or Shift = left stick press, H or middle button = right
stick press, arrow keys = d-pad.

Settings
--------
Resolution       1080p class = Series S profile (lightest, no DLSS);
                 1440p or 4K = Series X profile.
DLSS             Off / DLAA / Quality / Balanced / Performance. NVIDIA only,
                 needs the Streamline folder.
MFG Unlocker     Optional third-party mod for GeForce RTX 20/30. Off by default.
                 On: downloads and checks v1.7.2 when playing with DLSS
                 and Frame Generation selected; restart to apply. In the mod
                 menu (Backspace), choose Follow game for launcher multipliers.
Frame Generation Native RTX 40 or later, or RTX 20/30 with MFG Unlocker.
                 On legacy RTX, try 2x before experimental 3x through 6x. Enable
                 Windows hardware GPU scheduling. Turn the mod off if unstable.
Display          Fullscreen (borderless) / borderless window / window.
VRAM limit       The most video memory the layer plans with. Auto = what
                 Windows reports for your card.
Texture loading  All detail loaded (12 GB or more) / detail on demand.
Frame rate       The title's own 30 fps / a 60 fps target (experimental).
Process priority Normal / above normal / high.
Further switches One NAME=value a line; see the repository's README.

Where things are
----------------
Settings   %LOCALAPPDATA%\NightFox\launcher.ini
Logs       %LOCALAPPDATA%\NightFox\logs   (attach the newest to a bug report)
Caches     %LOCALAPPDATA%\NightFox\cache   (shaders and pipelines; safe to delete)
Saves      %LOCALAPPDATA%\NightFox\data (existing legacy saves remain in place)
Controls   %LOCALAPPDATA%\NightFox\controls.txt

Known problems are listed in the release notes and the repository's README.

NightFox is an independent fork of readmet3xt-lab/foxhound, with GPL-3.0-or-later
licensing and original NightFox brand assets. Existing launcher.ini and controls.txt
are read from the previous Foxhound directory when needed. The MFG cache is under
%LOCALAPPDATA%\NightFox\mfg-unlocker\v1.7.2. The Graphics & MFG, Performance and
System tabs use the same settings in the launcher and F1 menu.

MFG Control Center
------------------
Enable the optional MFG Unlocker on RTX 20/30, select WinMM or Direct, and configure
DLSS and Streamline. Installieren / pruefen verifies the pinned DLL without launching
the game. GPU-Test starten runs the strict 1920x1080 probe for the selected multiplier
and method. A pass refers only to the synthetic test, not gameplay. Logs are local:
%LOCALAPPDATA%\NightFox\logs\get-mfg.log and mfg-test.log. In game, Backspace opens
the mod menu; use Follow game for the launcher multiplier.

Desktop navigation: the center page scrolls independently of the navigation and
Play bar. Use mouse wheel, scrollbar or focus the page and use Page Down. Each
page remembers its scroll position and expanded details when you switch pages.
The Diagnose page shows one selectable log at a time; it is a bounded excerpt.
The MFG Control Center separates setup, the saved multiplier and the GPU test.

Startup: the animated original NightFox mark stays visible until the modern UI
acknowledges its first render. Windows reduced-motion settings are respected.
If WebView2 fails, retry or explicitly choose native recovery. In Diagnose,
select the launcher, game, installation or test log and copy the excerpt.
The MFG test refreshes local progress and logs while running. Cancellation is
polled by its worker; an already running child downloader may finish.
Settings use an atomic file replacement; advanced edits must be saved or
discarded before playing or testing. Changed cache metadata invalidates the
in-session verification; the next install/test still verifies SHA-256.

The game-preparation dialog has scrollable details, indeterminate progress when
the total is unknown and a measured count/percentage only when available.
For UI-only development updates on the same compatible engine, run
scripts\build-launcher.ps1 -UpdateLauncher with NightFox closed. This refreshes
the existing unpacked package without rebuilding the engine or the ZIP.

Full package rebuilds now stage all files and the ZIP before publication. A
previous unpacked package and ZIP are kept in timestamped .backup-* siblings
under target/; local SDKs, manually added config files and mods remain there.
The new package is deliberately clean; copy only your own needed trusted files
back after reviewing them. Backups may be removed manually after checking the
new package. Your AppData settings and saves are not moved or deleted.

MFG: the launcher reports the requested and accepted multiplier, matching
presents and final Streamline status from the strict synthetic probe. A pass
requires a successful engine exit, complete matching evidence and an unchanged
profile. These are not gameplay FPS. Preparation cancellation and pipeline
skip are observed by the worker before and during subprocess execution.

Storage cleaner: scan before selecting files; the newest eight recognized session
logs, current diagnostic logs, SDKs, verified MFG DLLs, shaders, pipeline caches,
profiles, saves and backup packages stay protected. Only older NightFox session
logs (30 days) and abandoned pinned-version MFG partial ZIPs (7 days) qualify.
The scan expires after five minutes. Logical file bytes are not guaranteed free
space; the volume overview is measured separately. No RAM/VRAM trimming.

Only fixed local NTFS volumes are eligible. Each confirmed deletion writes a
new local cleaner-*.log audit report in AppData/NightFox, with planned files,
attempts and completed removals. A failed operation stops and reports the
actual completed subset; no rollback of already deleted files is promised.

The storage overview also measures protected cache files read-only, with a
bounded metadata walk (up to 12,000 entries / approximately 2.5 seconds).
Partial measurements are labeled as such. Cache files are never selectable.
The last audit report can be located directly in Windows Explorer.

The startup artwork stays upright and fixed. The original fox tail and chest
move subtly, the eye blinks and individual stars shimmer in a 5.6-second
procedural loop. No rotation or external image download. Reduced-motion mode
and startup errors retain the static original mark.

The startup screen embeds a 160-pixel version of the original icon for clearer
localized motion; the existing Windows shortcut and favicon are unchanged.

Desktop graphics navigation: the five main entries are Start, Grafik, Speicher,
Diagnose and System & Profile. Grafik includes a horizontal tab strip for
Einrichtung, Anzeige, Upscaling, Frame Generation and Leistung. Only the
active tab is rendered. The current graphics tab, its scroll position and
expanded details are remembered during the session. Use Left/Right or Home/End
with tab focus; narrow windows scroll the tab strip horizontally. Existing
settings, engine commands, MFG diagnostics and storage cleanup are unchanged.

The MFG Control Center offers a one-step optional profile: WinMM, DLSS
Balanced, fullscreen, 1080p under 10 GB VRAM, and 2x if no DLSS FG mode was
saved. Explicit consent is still required. Managed WinMM writes the v1.7.2
Game FG option before process start; it is a GPU-name compatibility override,
not real FG support. Disable it if it interferes with detection. Both loaders
receive a private Follow game JSON; the previous mod JSON is untouched. The
latest bounded gameplay-log excerpt reports DLSS evaluation and FG output
observations separately from the synthetic probe. The UI uses short opacity
transitions only on navigation and respects Windows/reduced motion settings.
