# Sea Fantasy — Angler's Log

**Community Companion v1.3.6 · Windows / Steam**

An unofficial companion for Sea Fantasy with a read-only browser save tracker and optional BepInEx native advisors. Built for player progression and achievement completion, with no automatic fishing, selling or crafting.

[☕ Support on Ko-fi](https://ko-fi.com/atlasgamingguides) · Optional tips are appreciated. The companion remains free.

![Angler's Log dashboard showing live save sync, level, gold, current rod and collection progress](docs/screenshots/tracker-overview.webp)

*Live dashboard with save-synced progression, equipment and collection tracking.*

## Download & install

[Download the complete v1.3.6 ZIP](releases/Sea-Fantasy-Anglers-Log-v1.3.6-Community.zip?raw=true). No earlier companion releases are required.

1. Extract the entire ZIP to a regular folder.
2. Install [Python 3 for Windows](https://www.python.org/downloads/windows/) (3.8+; a supported current version is recommended).
3. Close the game and run **Install-Sea-Fantasy.cmd**. The installer can reuse BepInEx 5.4.x Mono or obtain the official Windows x64 loader with your consent. It builds and tests the plugins before replacing old companion DLLs.
4. Run **Start-Sea-Fantasy.cmd** (or **Start-Sea-Fantasy-Native.cmd** — both launch the same tracker and sync service). Keep the console and browser open, then launch Sea Fantasy through Steam.
5. Save in-game and select your save slot in the tracker's Settings.

You only need to run one of the Start launchers. The optional native overlay loads through BepInEx when the game starts; there is no separate native overlay launcher.

For a browser-only tracker, skip the native installer. Open the HTML directly for manual import, or use the Start launcher for automatic sync.

**[Full installation, updating, troubleshooting & removal instructions](README.txt)**

## Features

| Browser tracker | Native in-game advisor |
| --- | --- |
| Save sync, level, gold and stat/Skill Star planning | Live fish labels, metal markers and crown completion icons |
| Quest and material locations | Pinned rod farming targets and live material progress |
| Rod upgrade recommendations and prerequisites | Smart auto rod selection and restoration |
| Hook combination optimizer | Hook crafting highlights |
| Conservative/aggressive material reserves | Safe sell quantity highlights |
| Fish finder and crown checklist | Crown farming rod mode |
| Recipe pinning | Missing Goldenfrog pins on the world map |

## In-game screenshots

| Live fish identification | Smart rod selection |
| --- | --- |
| ![Ironhead overlay with HP, XP, catch count, crown status and material drops](docs/screenshots/live-fish-label.webp) | ![Ironhead overlay showing a recommended Demon Sword Rod](docs/screenshots/smart-rod-selection.webp) |
| Identify fish before casting and see drop chances, current material reserves and crown status. | See the suggested rod for the fish in front of you; Auto mode can equip it before casting. |

| Material farming | Goldenfrog map pins |
| --- | --- |
| ![Pinned White Gold Rod farming targets and missing materials](docs/screenshots/material-farming.webp) | ![Goldenfrog marker on the world map near Redberry Island](docs/screenshots/goldenfrog-map.webp) |
| Follow pinned upgrades with missing quantities, locations, water types and time-of-day guidance. | Locate remaining Goldenfrogs directly on the world map. |

### Crown farming mode

![Crown-needed Puchimetal overlay with a crown bonus and Unicorn Rod recommendation](docs/screenshots/crown-farming.webp)

Spot fish still missing crowns, including metal fish, and see crown-focused rod recommendations.

## Hotkeys

| Key | Function |
| --- | --- |
| F4 | Off / Suggest / Auto / Crown fishing rod mode |
| F5 | Pause/resume automatic rod changes |
| F6 | Fish labels |
| F7 | Material farming panel |
| F8 | Sell / Hook Advisor |
| F9 | Top 5 / 10 / all sale suggestions |
| F10 | Material drop details |
| F11 | Goldenfrog map pins |

The default rod mode is Suggest. Auto/Crown require explicit selection. No mid-battle rod swapping; HP safety and required specialty rods are preserved.

## Supported game build

Native support is limited to the verified Windows x64 Unity Mono build with this SHA-256 for the game's `Assembly-CSharp.dll`:

```
b33dd202663f05141738b400e062614aba0defd908a47311b5b76a5d167a80df
```

If the game updates, the native components refuse unsupported versions. The tracker can be run without the native plugins. Please report any mismatch instead of bypassing the check.

## Project layout

- `Sea-Fantasy-Tracker.html` — standalone tracker UI and reference data.
- `sea_sync.py` — standard-library-only loopback save bridge.
- `Native/Advisor/` — native advisor source, including crown and farming policies.
- `Native/SeaFantasyGoldenFrogMap.cs` — Goldenfrog map add-on.
- `tests/` — native policy regression tests run by the installer.
- `releases/` — downloadable community package.
- `docs/screenshots/` — feature screenshots.

## Privacy & compatibility

This is an unofficial community project, not affiliated with METASLA or Steam. No game executable, game assembly, extracted Unity assets, game saves, exported player progress, or BepInEx binaries are distributed. The screenshots illustrate the companion using example gameplay and tracker progress. Save access is read-only; local sync is bound to loopback. The native advisor uses the game's ordinary equipment method when automatic rod mode is selected. The optional BepInEx download occurs only during installation with consent.

Farming rankings, catch effort and upgrade advice are estimates. Some location information is inferred or incomplete. Always review in-game actions. Tracker regressions and local sync integrations were tested; the combined installer still needs a fresh-install Windows test. Native source is compiled and policy tests are run on the recipient's PC before DLL replacement.

## Reporting issues

Include your game build, companion version, relevant hotkey/mode and the relevant non-personal lines of the BepInEx log. Never upload your game save or private credentials.
