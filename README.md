<p align="center">
  <a href="https://alpcankara.github.io/PursuitLab/"><img src="docs/images/banner.png" alt="Pursuit Lab: save editor for classic Need for Speed games" width="100%"></a>
</p>

<p align="center">
  <a href="https://github.com/AlpCanKara/PursuitLab/releases/latest"><img src="https://img.shields.io/github/v/release/AlpCanKara/PursuitLab?style=for-the-badge&label=release&color=1f55ff" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Web-1f55ff?style=for-the-badge" alt="Platform: Windows and web">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-1f55ff?style=for-the-badge" alt="License: GPL-3.0"></a>
</p>

<h3 align="center">
  <a href="https://github.com/AlpCanKara/PursuitLab/releases/latest">⬇️ Download for Windows</a>
  &nbsp;·&nbsp;
  <a href="https://alpcankara.github.io/PursuitLab/">🌐 Open in your browser</a>
</h3>

**Pursuit Lab** opens your Need for Speed: Underground 2 and Most Wanted (2005) save files and lets you change what is inside: money, cars, performance parts, career progress and more. Use it as a Windows app, or in your browser with nothing to install. Your saves are read and written on your own computer.

## 🎮 Supported games

| Game | Saves | Status |
| --- | --- | --- |
| **Underground 2** (2004) | PC version, nfsu2-web profile ZIPs | ✅ Available |
| **Most Wanted** (2005) | Browser version | ✅ Available |
| **Carbon** (2006) | PC version | 🚧 Coming soon. Listed in the library, cannot be opened yet |

## 📸 Screenshots

| | |
| --- | --- |
| ![Game library](docs/images/library.png) | ![Most Wanted overview](docs/images/most-wanted-overview.png) |
| **Game library** | **Most Wanted:** career overview |
| ![Most Wanted Blacklist](docs/images/most-wanted-blacklist.png) | ![Underground 2 overview](docs/images/underground-2-overview.png) |
| **Most Wanted:** the Blacklist | **Underground 2:** profile and save check |

<sub>Taken in the web version.</sub>

## ✨ What you can do

### Underground 2

- 💰 **Garage:** money, cars, regular performance and Outrun parts, part unlocks.
- 🎨 **Styling:** copy parts between two cars of the same model, or keep a look in a `.plu2style` file.
- 🔧 **Dyno:** ECU, turbo, gears, suspension, brakes, tires, aerodynamics and NOS for five race types, with a power and speed simulation.
- 🏁 **Career:** stages, races, shops, unlock conditions and messages.

Opens 54,966-byte career saves and nfsu2-web profile ZIPs, together with the matching `GARAGE.DAT`.

The parts catalog, race list and simulation read `GLOBALB.BUN` from the `GLOBAL` folder of your own game. That file is not included.

### Most Wanted

- 👤 **Profile:** money and profile name.
- 🏆 **Blacklist:** rivals, races, police milestones and career stage.
- 🚗 **Garage:** car gallery, performance parts, Heat, Bounty and impound strikes.
- 🎁 **Junkman:** add reward tokens to your inventory.

### Safety

- 💾 The previous version of a save is kept every time you save.
- ✅ Save integrity is checked, and your edits can be reviewed before they are written.

> [!IMPORTANT]
> Close the game before saving, and keep your own copy of any save you care about.

## 🚀 Getting started

**Windows app**

1. Download `Pursuit-Lab-Launcher-v1.0.0.exe` from the [latest release](https://github.com/AlpCanKara/PursuitLab/releases/latest).
2. Run it. There is no installer; Windows with .NET Framework 4 is enough.
3. Pick a game, open your save, make your changes and save.

> [!NOTE]
> The app is not code-signed, so Windows SmartScreen may show a warning.

**Web version**

Open [alpcankara.github.io/PursuitLab](https://alpcankara.github.io/PursuitLab/) and drop your save onto the page. Chrome and Edge can write straight back to the file; other browsers download the edited save.

**Languages:** the web version is in English, Spanish and Turkish. The Windows app is in Turkish, with a language option in the Most Wanted section.

## 🖼️ Game icons

Icons, covers and character pictures belong to Electronic Arts and are not part of this repository or the download. The Windows app reads them from the games on your own computer:

- **Underground 2:** from the installed game. If it is not in the default folder, choose it with the **Oyun verileri…** (Game data) button.
- **Most Wanted:** icons and rival portraits from the files that the browser version keeps on your computer (Chrome or Edge).

If a game is not found, the app shows plain text and simple patterns instead. The web version does not show game icons.

## 🛠️ Building from source

**Windows app:** needs only Windows and .NET Framework 4. The result is written to the `build` folder.

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

**Web version:** the `web/` folder needs no build step. To try it locally, run this and open `http://localhost:8642/web/index.html`:

```powershell
powershell -ExecutionPolicy Bypass -File development\Serve.ps1
```

Translations are in `web/data/*-languages.txt`.

## 🙏 Credits

Pursuit Lab builds on these open projects. Thank you to their authors.

| Project | License | Used for |
| --- | --- | --- |
| [NFSU2 Savegame Editor](https://github.com/hackch/NFSU2-Savegame-Editor), Christopher Hack | MIT ([notice](assets/hackch-LICENSE.txt)) | Underground 2 save format, performance catalog, car names and Dyno engine |
| [nfsu2profilemaster](https://github.com/GabriLex/nfsu2profilemaster), GabriLex | MIT ([notice](assets/nfsu2profilemaster-LICENSE.txt)) | Source data of the Underground 2 car catalog |
| [nfsu2-web](https://github.com/th0mk/nfsu2-web), th0mk | MIT | `GARAGE.DAT` and profile ZIP format |
| [nfs-mw-save-editor](https://github.com/sprintstate/nfs-mw-save-editor), sprintstate | GPL-3.0 | Most Wanted save layout, Blacklist tables, career stage and car templates. Some templates are downloaded from this project when used and verified with SHA-256 |
| [NFSU2 Save Editor](https://github.com/Starladdey/nfsu2-save-editor), Starladdey | MIT | Test saves used during development (not in this repository) |
| [NFSU2SaveEditorV2](https://github.com/matheusdmm/NFSU2SaveEditorV2), matheusdmm | Not specified | A test save used to try the checksum repair (not in this repository) |

The Carbon support in development also draws on two sources. Their code is not in this release:

- [Command & Conquer Generals Zero Hour source code](https://github.com/electronicarts/CnC_Generals_Zero_Hour), Electronic Arts (GPL-3.0): decoder for compressed save blocks.
- [NFS-Carbon-Save-Editor](https://github.com/TheLastOfLogic/NFS-Carbon-Save-Editor), TheLastOfLogic: ideas about the save format. No code was used.

The same list is in the app at the end of the **Settings** window, and in the web version under **Settings → Credits**.

## 📄 License

Pursuit Lab is licensed under the [GNU General Public License v3.0](LICENSE).

Need for Speed is a trademark of Electronic Arts Inc. This project is not affiliated with Electronic Arts.
