SEA FANTASY — ANGLER'S LOG
Community Companion v1.3.6  |  Windows Steam edition
===================================================

An unofficial companion for Sea Fantasy: a browser-based tracker plus an
optional native BepInEx in-game advisor. It is not affiliated with METASLA
or Steam. You must own and install the game separately.

QUICK START — FULL EXPERIENCE
-----------------------------
1. Extract the ENTIRE ZIP into a normal folder (for example Documents\
   Sea Fantasy Angler's Log). Do not run files inside the ZIP.
2. Install Python 3.8 or newer for Windows (a currently supported Python 3
   release is recommended). Use https://www.python.org/downloads/windows/
   and enable "Add Python to PATH" during installation.
3. Close Sea Fantasy, any older tracker sync consoles, and old external
   Sea Fantasy overlay applications.
4. Double-click Install-Sea-Fantasy.cmd. Confirm the game folder.
   If you already have a working BepInEx 5.4.x Mono loader, the installer
   will reuse it. If not, it offers to download the official Windows x64
   BepInEx 5.4.23.3 release from GitHub and checks the pinned file hash
   before installing. You can decline and install BepInEx yourself.
   The installer locally builds both plugin DLLs and runs crown tests
   before installing them. Previous companion DLLs are backed up outside
   the active plugins folder; no other mods are intentionally replaced.
5. Double-click Start-Sea-Fantasy.cmd. It opens the tracker at
   http://127.0.0.1:17654/ in your default browser. Leave the console and
   browser tab open while playing.
6. Launch Sea Fantasy normally through Steam, load your save, and save
   in-game. Open Settings in the tracker and choose the correct save slot
   (1, 2 or 3). Auto-sync checks the file every three seconds.

Only the installer needs permission to write to the Steam game folder.
If Windows refuses access, close the game and use right-click > Run as
administrator on Install-Sea-Fantasy.cmd. Do not change folder permissions,
disable security software, or run the sync launcher as administrator.

No previous versions of this companion are required. After installation
you do NOT need to rerun the installer every day. Just use the Start
launcher and start the game. Keep the whole extracted folder together.
Start-Sea-Fantasy-Native.cmd is a compatibility alias for the same launcher.

REQUIREMENTS & SUPPORTED BUILD
------------------------------
- Windows 10/11 x64 and the Windows Steam Unity Mono version of Sea Fantasy.
- Python 3.8+ for full local synchronization; no extra pip packages.
- BepInEx 5.4.x Mono (not BepInEx 6 IL2CPP) for native features.
- The Windows .NET Framework 4.x C# compiler, normally already available
  in Windows. The installer uses the copy on your own PC.
- A modern browser (Chrome or Edge recommended).

Native plugins are intentionally tied to this verified game assembly:
Assembly-CSharp.dll SHA-256:
b33dd202663f05141738b400e062614aba0defd908a47311b5b76a5d167a80df
If Steam updates the game and the hash no longer matches, the installer
and native plugins refuse to run against unverified internals. Do not
bypass the check. The browser tracker can still be used, but data and
save compatibility may need a new verification.

Official BepInEx release page:
https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.3
If installing independently, use BepInEx_win_x64_5.4.23.3.zip from the
official release, extract its contents into the game executable folder,
then launch and close the game once. Rerun Install-Sea-Fantasy.cmd.
This package does not redistribute BepInEx or the game's assemblies.

TRACKER-ONLY OPTION
-------------------
Skip Install-Sea-Fantasy.cmd and use Start-Sea-Fantasy.cmd if you do not
want in-game mods. You can also open Sea-Fantasy-Tracker.html directly in
your browser for manual save import / folder access in a supported browser.
Direct HTML mode does not connect to the native advisor; the sync launcher
with Python is required for live in-game companion integration.

FEATURES
--------
Browser tracker:
- Overview: player level, gold, equipment, skill-star counts, next stat
  allocations and Power-first 65/35 Power/Technique build guidance.
- Quest overview: required materials and known fishing locations.
- Rod upgrades: ready-to-craft, farmable, undiscovered and obsolete rods;
  next-upgrade recommendations, sidegrade comparison, prerequisites,
  missing materials, and hover tooltips with fish/material sources.
- Hook crafting: best compatible owned material combinations, expected
  stats, upgrade comparison, budget and recipe reserves.
- Fish finder: species, drop rates, XP, locations and water/time hints,
  ranked farming areas where known; collection and crown checks.
- Collection: original-world and Demon World crown achievement checklist
  from the recorded maximum fish size; hide completed crowns.
- Inventory: conservative/aggressive Sell / Keep Advisor, quest and
  future crafting protection, useful hook reserves and potential sale gold.
- Rod recipe pinning and live progress with the optional native plugin.

Native advisor:
- Fish labels show species, base HP, XP, caught status, metal markers,
  already-achieved crowns, and material names / reserve counts / drop rates.
- In-game farming panel lists incomplete materials for the pinned recipe
  and best known location, day/night and water type. Completed materials
  disappear. The same panel updates from live inventory.
- Sell menu: green outlines and recommended quantities for safe sales,
  ranked by potential gold, using the selected tracker reserve mode.
- Craft Hook menu: recommended materials, selection markers and estimated
  hook stats based on the live inventory and tracker reserve policy.
- Smart Auto Rod Swapper: uses owned compatible rods and fish mechanics,
  switches before the bite, restores the preferred rod when fishing ends,
  and does not swap during the fishing battle.
- Crown Farming mode: prefers Unicorn Rod (+15%) and White Gold Rod (+3%)
  against species still missing their crown when the story allows the
  bonus. Finished species use the normal smart ranking. The game rerolls
  size after a catch; this is not a guaranteed crown or a spawn hack.
- Goldenfrog map: reveals native pins for uncollected Goldenfrogs on the
  original-world regular map; removes obtained frogs from the display.

HOTKEYS (default)
-----------------
F4   Cycle rod mode: Off -> Suggest -> Auto -> Crown farming.
F5   Pause / resume automatic rod changes (manual override).
F6   Toggle live fish labels.
F7   Toggle pinned material farming panel.
F8   Toggle Sell / Hook Advisor menu overlays.
F9   Cycle sell highlights: top 5 / 10 / all.
F10  Toggle detailed drop rows in fish labels.
F11  Toggle missing Goldenfrog map pins.

The rod mode defaults to Suggest. Select Auto or Crown with F4 to opt in.
Auto swaps are the only automated equipment action. The normal HP guard
skips a rod if its maximum HP would be below current HP. This can prevent
Unicorn Rod even in Crown mode. HP behavior is determined by the game. Advanced users can change AllowHpClamp in the existing BepInEx
config, but this can reduce HP. Mandatory rods such as Frog Rod retain
their special requirements.

HOW TO USE THE ADVISORS
-----------------------
1. Save in-game; wait for the browser to sync. Choose the proper save slot.
2. Select Conservative (more reserved materials) or Aggressive in the
   Inventory tab. The native Sell Advisor uses this same policy.
3. To farm a rod, open Rod upgrades and pin the desired recipe using its
   tracking button. The in-game panel shows the remaining ingredients.
4. In the game's sell menu, enter the materials tab. Only highlighted
   quantities are suggested; always review them before selling.
5. In Craft Hook, select the highlighted materials manually. Reopen the
   menu after syncing if its saved context has changed.
6. For crown completion open Collection, select Crown achievements, and
   use hide-completed and original/Demon World filters. In-game gold
   crown icons mean the species' crown was already recorded, not that
   the current visible fish is a guaranteed crown.

Save sync is based on the last in-game save written. Live labels and farm
counts can update sooner. The sale/hook advisors deliberately withhold
stale or invalid recommendations. Keep the browser tab open and save
again if recommendations are unavailable.

UPDATING EXISTING INSTALLATIONS
------------------------------
Close the game and old sync console, extract this release into a clean
folder, and run the installer. Both old root-level and nested copies of
these two DLL names are backed up under BepInEx\SeaFantasyAdvisorBackups.
This avoids loading two versions at once. Other mods/configs are retained.
Browser preferences and pins stay in the browser's local storage at the
same 127.0.0.1:17654 origin. Use Export progress in the old tracker before
updating if you want an additional backup. Do not distribute your exports.
Old external screen-capture overlays are not included — the native
fullscreen-compatible overlay supersedes them.

TROUBLESHOOTING
---------------
No browser opens:
  Start the launcher, leave its console running, and visit
  http://127.0.0.1:17654/ manually. If Python is missing, install it and
  rerun. If the port is in use, close all older sync consoles first.

No save / wrong progress:
  Save in the game. In Settings select the correct slot. Default folder:
  %USERPROFILE%\AppData\LocalLow\METASLA\SeaFantasy
  If your folder differs, run "py -3 sea_sync.py --save-dir PATH" from the
  extracted folder, quoting PATH when it contains spaces.
  The browser shows neutral starter values until it reads a save.

No native overlay:
  Check BepInEx\LogOutput.log (or LogOutput.txt, depending on version)
  inside the game folder. Look for Native Advisor 1.3.6 and Goldenfrog
  map ready. Confirm both DLLs exist in BepInEx\plugins. Make sure you
  selected the Windows x64 Mono loader, not an IL2CPP loader. The game
  must be closed during installation. F6 enables fish labels; F8 enables
  shop overlays. You can play fullscreen with the native overlay.

"Waiting for synced tracker" or no sell highlights:
  Keep the Python console and browser open, resume auto-sync, choose the
  matching save slot, save again, and refresh the browser page. Check
  that recommended sell quantities are positive and you are in Mat.
  Old PowerShell-only sync helpers cannot provide the advisor endpoints.

Rod does not swap:
  Check F4 mode; Suggest only displays suggestions. F5 manual override
  must be released. Own the recommended rod. Crown bonuses unlock after
  the game's required story checkpoint and are not applicable to every
  fixed-result species. Higher current HP can block lower-HP rods by
  default. The plugin restores the original rod after fishing.

No Goldenfrog pins:
  Open the original world's normal map (not a teleport/dungeon map).
  Press F11 to enable them. Already collected frogs are hidden.

If compiling fails:
  Copy the console error for troubleshooting. The plugin files are not
  replaced unless compilation and crown regression tests pass. If you
  approved a first-time loader installation, BepInEx itself may remain
  installed after a compile failure. No administrator rights are required
  outside game-folder access. The tracker-only option still works.

UNINSTALL / ROLLBACK
-------------------
Close the game and sync console first. In the game's BepInEx\plugins
folder remove ONLY SeaFantasySellAdvisor.dll and
SeaFantasyGoldenFrogMap.dll (or their exact-name copies in old folders).
Leave BepInEx and other mods alone. To restore a previous version, copy
the backed-up companion DLLs from the latest appropriate
BepInEx\SeaFantasyAdvisorBackups directory to their former relative paths
under BepInEx\plugins, making sure there is only one copy per plugin.
If desired, delete the extracted tracker folder and clear the site's
local browser storage. Do not delete game saves or other BepInEx files.

PRIVACY, BEHAVIOR & VALIDATION
-----------------------------
This ZIP contains the companion code, factual stat/recipe information,
launchers and instructions. No personal save, game DLL, Unity asset,
screenshots, individual progress export, BepInEx binary, or old overlay
is bundled. Game names and trademarks belong to their respective owners.

The helper binds only to 127.0.0.1 and reads saves without writing them.
The native plugin runs inside the game using BepInEx/Harmony. It displays
read-only advice and may call the game's normal equipment method only
when Auto/Crown is selected. It does not automate fishing, selling or
crafting, directly edit saves, or contact any remote server during play.
The optional official BepInEx download is only initiated with consent
during installation. Browser progress is stored on the user's own machine.

The advisor is a community tool: damage/XP estimates, material reserves,
and farming rankings are recommendations, not guarantees; some habitats
and boss repeatability are incomplete or inferred. Review actions
yourself and back up game saves as normal. Use the mod at your discretion.

Release checks: clean-state tracker, all tracker tabs, crown threshold
boundaries and save parsing tested; local HTTP sync, both reserve modes,
native-context payloads, keep targets, farm pins and live progress tested
against local test data. ZIP integrity verified. The existing v1.3.6 native
mode was confirmed in use by the original tester. The new combined
Windows installer and first-time BepInEx download were NOT executed in
the build environment; each recipient's installer compiles and tests the
native code locally before replacing DLLs. This is an initial community
release, not a guarantee of compatibility beyond the verified build.
