<p align="center"><img src="docs/images/logo.png" width="96" alt="ASCT+ logo"></p>

<h1 align="center">ASCT+</h1>

<p align="center">
A modern, friendlier way to host and manage your own <b>ARK: Survival Ascended</b> dedicated servers on Windows,<br>
with a phone app and web page (<b>ASCT+ Mobile</b>) to keep an eye on them from anywhere.
</p>

<p align="center"><b>Unofficial community fork of the <a href="https://github.com/Ragonz/Ark-Server-Creation-Tool">ARK Server Creation Tool (ASCT)</a> by Ragonz.</b><br>
Not affiliated with, endorsed by, or supported by Studio Wildcard, Snail Games, or the original ASCT authors.</p>

<p align="center">
<a href="https://www.patreon.com/DracoMDNT"><img src="https://img.shields.io/badge/Support%20ASCT%2B-Patreon-F96854?logo=patreon&logoColor=white&style=for-the-badge" alt="Support ASCT+ on Patreon"></a>
<a href="https://discord.gg/yFs3N3DaDN"><img src="https://img.shields.io/badge/Join%20the-Discord-5865F2?logo=discord&logoColor=white&style=for-the-badge" alt="Join the ASCT+ Discord"></a>
<a href="https://www.youtube.com/channel/UCMomaHo1BanV4dVQM8Wb6dw"><img src="https://img.shields.io/badge/Watch%20on-YouTube-FF0000?logo=youtube&logoColor=white&style=for-the-badge" alt="ASCT+ on YouTube"></a>
</p>

<p align="center">
💬 <b><a href="https://discord.gg/yFs3N3DaDN">Join the Discord</a></b> for help, bug reports and ideas &nbsp;·&nbsp; ▶️ <b><a href="https://www.youtube.com/channel/UCMomaHo1BanV4dVQM8Wb6dw">Watch on YouTube</a></b>
</p>

> ❤️ **Enjoying ASCT+?** It's free and always will be. If it saves you time running your servers, you can support its development on **[Patreon](https://www.patreon.com/DracoMDNT)**. Every bit helps keep updates coming, and it's completely optional.

<p align="center"><img src="docs/images/desktop-dashboard.png" alt="ASCT+ dashboard (sample data)" width="900"></p>

> **Status: beta.** ASCT+ is used daily on a real multi-server cluster, but it is new. Back up your saves before trying it, and please report problems in [Issues](../../issues).

## What ASCT+ adds to ASCT

| | |
|---|---|
| **Redesigned app** | Dashboard with alerts for crashes and updates, a page per server, light and dark mode, accent colours, smooth animations |
| **Live numbers** | Players, memory and CPU per server with 1h / 6h / 24h charts, and how many different players were on each hour |
| **Daily restarts** | Warns players, saves, backs up, installs ARK updates, starts again |
| **Crash recovery** | Restarts a crashed server automatically (up to 3 times in 30 minutes); can be turned off per server |
| **Why did it crash?** | Explains every crash in plain English from ARK's logs (damaged save, out of memory, a mod, slomo, CurseForge down...) and what to do; stops auto-restart when restarting can't help |
| **Live rates** | Change taming, harvest, XP and breeding rates while the server runs, like official servers (dynamic config) |
| **Launch options** | Extra launch arguments you can turn on and off (e.g. `-ForceRespawnDinos`), turn off wild baby dinos or BattlEye, wipe wild dinos on every start |
| **Game settings** | Rates, breeding, player and dino levels, PvP/PvE, building, taming and more with search and plain explanations, no .ini editing needed |
| **Backups** | Timed backups while the server runs (presets or custom, optional time range), before restarts and updates; keeps 15 + one a day; flags bad saves; optional second copy on another drive; one-click restore |
| **Mods** | Add by CurseForge ID, turn on/off, reorder, remove with undo, copy mods to other servers, look up names |
| **Players & console** | Player list with kick/ban, RCON console, messages to everyone in game, one admin list and one ban list for all your servers |
| **Updater** | Shows which servers need an ARK update, live progress, update all servers in one go |
| **New maps** | Finds new official maps in the game files after an ARK update |
| **ASCT+ Mobile** | Web app for your phone, with a big-screen layout for any computer's browser: start/stop/update servers, players, mods, restart and backup settings, game settings, backups, crash explanations, log, activity |
| **Discord bot** (optional) | `/status /players /start /stop /restart /save /update /backup /broadcast /whycrash` |
| **Move from ASCT** (beta testing) | Copies your servers, worlds, mods, settings and ports from the original ASCT, and never changes the original |
| **Self-update** | ASCT+ can update itself from this repository's releases |

Your existing ASCT servers are picked up automatically, and **closing ASCT+ never stops your servers**.

<p align="center">
<img src="docs/images/mobile-overview.png" width="230" alt="ASCT+ Mobile overview">
<img src="docs/images/mobile-server.png" width="230" alt="ASCT+ Mobile server page">
<img src="docs/images/mobile-players-mods.png" width="230" alt="ASCT+ Mobile mods">
</p>

<p align="center"><img src="docs/images/web-dashboard.png" width="760" alt="The same app in a computer's web browser"></p>

## Requirements

- Windows 10 or 11 (64-bit), or Windows Server 2019+
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (x64)
- Memory: roughly **10–12 GB of RAM per running map**, more with mods and players. Make sure your Windows paging file is large enough (see the manual), otherwise servers can crash with "out of memory"
- Disk: about 15 GB per server install, plus backups
- For players outside your home: forward each server's **game port (UDP)** on your router. Never forward the RCON port or the phone app port

## Quick start

1. Download `ASCTPlus.zip` from the [latest release](../../releases/latest) and unzip it into its own folder (for example `C:\ASCTPlus`).
2. Run `ARK Server Creation Tool.exe`. Windows asks for administrator rights (needed for firewall rules and managing server processes). SmartScreen may warn because the app isn't code-signed: click **More info → Run anyway** if you downloaded it from this repository.
3. Check the folders in the first-run Settings and click **Save**.
4. Click **Add server**, give it a name, pick a map and click **Create and install**. ASCT+ downloads the server files by itself.
5. Open the server and press **Start**.

### Updating

Click **Update** on the card at the bottom of ASCT+'s sidebar when a new version is out. That's all.
To update by hand, exit ASCT+ from the tray icon and unzip the new release **into the same folder** (choose *Replace*).
Your settings and server list are kept in `%AppData%\ASCTPlus` (v0.9.2 and newer), so they're never lost when you update.

The full guide, with screenshots of every screen, is in the **[ASCT+ Manual](docs/MANUAL.md)** (also as a [PDF](docs/ASCTPlus-Manual.pdf)).

## Building from source

Install the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), then run:

| Script | What it does |
|---|---|
| `BUILD.bat` | Builds into `ASCT-build\` |
| `INSTALL.bat` | Copies that build into an existing ASCT+ folder you choose (keeps settings, servers and logs; makes a backup first) |
| `MAKE-RELEASE.bat` | Builds and zips `ASCTPlus.zip` for a GitHub release (maintainers) |

Or open `ARK Server Creation Tool.sln` in Visual Studio 2022.

## Safety and privacy, in short

- **Your settings file (`ASCTGlobalConfig.json`) holds passwords and tokens.** Never share it, upload it, or post it in an issue.
- **ASCT+ Mobile is for your Tailscale network or home Wi-Fi only.** Never port-forward its port (8080). See [SECURITY.md](SECURITY.md).
- ASCT+ has no telemetry. The only outside services it talks to are listed in [NOTICE.md](NOTICE.md#network-services).

## Credits and license

- **ASCT+** is a modified version of the [ARK Server Creation Tool](https://github.com/Ragonz/Ark-Server-Creation-Tool) by **Ragonz** and contributors. Huge thanks to them: ASCT+ would not exist without their work. The original README is kept in [docs/ORIGINAL-ASCT-README.md](docs/ORIGINAL-ASCT-README.md).
- Like the original, ASCT+ is licensed under the **GNU General Public License v3.0**, see [LICENSE](LICENSE). You may use, share and modify it, but any version you distribute must stay open source under the GPLv3.
- Third-party components and their licenses are listed in [NOTICE.md](NOTICE.md).
- ARK: Survival Ascended is a trademark of Studio Wildcard. ASCT+ is a fan-made tool; see [DISCLAIMER.md](DISCLAIMER.md).

## Support the project

ASCT+ is free and always will be. If it saves you time, you can support development on Patreon: **https://www.patreon.com/DracoMDNT**

You can also support the original ASCT authors: https://www.patreon.com/Ragonz
