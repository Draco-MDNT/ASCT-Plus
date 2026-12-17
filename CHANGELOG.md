# Changelog

All notable changes to ASCT+. ASCT+ is based on ASCT v8 by Ragonz
(https://github.com/Ragonz/Ark-Server-Creation-Tool).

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
