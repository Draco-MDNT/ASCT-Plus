# Changelog

All notable changes to ASCT+. ASCT+ is based on ASCT v8 by Ragonz
(https://github.com/Ragonz/Ark-Server-Creation-Tool).

## [0.9.3] - unreleased

### Added
- **Need help?** page in the sidebar (F1): search how ASCT+ works. It shows the matching parts of the manual,
  with buttons to ask on Discord or open the full PDF manual.
- **Join the ASCT+ Discord** button in the sidebar, above the ARK server version.
- **Game Settings**: a search box, the **admin password** (`ServerAdminPassword`, used for `enablecheats`; ASCT+
  keeps its start-up password the same), and new groups: Building, Dinos & taming, Players, Items & world and
  Cluster transfers (decay, cave building, structure limits, tame limits, imprinting, speed leveling, damage,
  stamina, idle kick, friendly fire, damage numbers, stack size, spoil time, crops, fuel, loot quality,
  auto-save, fog, upload/download blocks, admin command logging).
- **ASCT+ Mobile**: the Save changes bar for mods now sits at the top of the screen, with a
  **Save mod changes** button under Add. Restart settings have Save at the top as well as the bottom.
- Manual: setting up ASCT+ Mobile on Android.
- Test builds: a test PC can get builds from a folder instead of GitHub (`test-channel.txt` next to the exe).

### Fixed
- Crossplay could not be turned off. The old "Allow crossplay" box added `-ServerPlatform=ALL` when ticked and nothing
  when unticked, but ARK lets every platform join when `-ServerPlatform` is left out, so unticking it changed nothing.

### Changed
- Configure → Network & Players now has one box per platform: PC (Steam), PC (Microsoft Store / Game Pass),
  Xbox Series X|S and PlayStation 5. With all four ticked nothing is added (ARK's default); otherwise ASCT+ adds
  e.g. `-ServerPlatform=XSX+PS5`. The list is only saved to the settings file when you limit it.
  Existing servers keep letting everyone join, which is what they were really doing before.
  Thanks to Elite master for the report and the idea.

## [0.9.2] - 2026-12-17

### Changed
- Settings, the server list and the activity log now live in `%AppData%\ASCTPlus` instead of the app folder,
  so unzipping an update into a different folder no longer shows an empty ASCT+. They're moved there
  automatically the first time (a `WHERE-ARE-MY-SETTINGS.txt` note is left in the app folder).
- Only one copy of ASCT+ can run at a time (they share the same settings).
- New setups use RCON ports from 32330 instead of 27015. Other programs often listen on 127.0.0.1:27015, which stole ASCT+'s connection, so no players were shown and commands failed. Existing setups keep their ports: change it in Configure → Admin & RCON if you're affected.

### Docs
- Clear "how to update" steps in the README and manual.

## [0.9.1] - 2026-12-17

### Added
- "Turn off BattlEye anti-cheat" switch on the Game Settings tab (like the original ASCT), also in ASCT+ Mobile's Restarts card.

### Fixed
- A server was marked "Online" a few seconds after starting instead of when it's actually ready (1-2 minutes later).
- Stop could seem to do nothing for a long time: it no longer waits for a world save while the server is still starting, and the save is limited to 45 seconds.
- Stop could crash ASCT+ if the server closed by itself at the same moment, and gave up before the server had really exited.
- The player count showed 0 when it couldn't be read; it now shows "—", and the server page says why (for example a blocked RCON port).
- Server passwords were written into the Activity log (and visible in ASCT+ Mobile) when game settings changed.
- First start on a new PC: no more pop-ups about the firewall rule (now in Activity), and start errors show a plain message.

## [0.9.0] - unreleased (first public beta)

### Added
- New design: dashboard with all servers, per-server pages (Overview, Players & Console,
  Game Settings, Mods, Backups, Log), light and dark mode, accent colours, Inter font, animations.
- Activity, Updater and Settings open as pages inside the main window.
- Live charts for players, memory and CPU (1h / 6h / 24h).
- Daily scheduled restarts with player warnings, save, backup and optional ARK update.
- Automatic restart after a crash (up to 3 times in 30 minutes).
- Automatic backups before restarts and updates; restore from the Backups tab.
- Mods tab: add by CurseForge ID, on/off switches, reorder, select many, remove with undo,
  copy mods to other servers, "Show mod names".
- Players list with kick/ban, RCON console, broadcast.
- Updater shows the in-game version (e.g. v102.5) and live progress per server.
- "Check for maps": finds new official maps in the installed game files.
- ASCT+ Mobile phone web app with login, loading screen, start/stop/restart/update, start/stop/update all,
  players, mods, restart settings, GameUserSettings.ini / Game.ini editor, backups, server log, activity.
- Optional Discord bot with slash commands.
- ASCT+ self-update from GitHub releases.
- Windows notifications and a tray icon with per-server actions.

### Changed
- Minimizing keeps ASCT+ on the taskbar; the window's X sends it to the tray. Servers keep
  running when ASCT+ is closed.
- Borderless window with only minimize, maximize and close at the top right.
- Faster start-up: process checks no longer block the window.
- "Latest version" detection no longer trusts a stale third-party build list over what your
  servers actually downloaded.

### Removed
- Separate pop-up windows for Activity, Updater and Settings.
