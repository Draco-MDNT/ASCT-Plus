# Changelog

All notable changes to ASCT+. ASCT+ is based on ASCT v8 by Ragonz
(https://github.com/Ragonz/Ark-Server-Creation-Tool).

## [0.9.4] - 2026-12-18

### Added
- **Live rates** (Configure → Live Rates): change taming, harvest, XP, breeding, crop, spoiling, food drain, structure
  damage and hexagon rates while the server runs, the way official servers do (ARK's dynamic config). ASCT+ serves the
  rates from a small web server that only this PC can reach (`127.0.0.1:27080`, separate from the phone app), adds
  `-UseDynamicConfig`, sets `CustomDynamicConfigUrl` in GameUserSettings.ini when the server starts, and sends
  `ForceUpdateDynamicConfig` over RCON when you save so changes apply straight away. Thanks to Elite master for the idea.
- **Extra launch arguments** (Configure → Advanced): add your own arguments such as `-ForceRespawnDinos` on top of
  the ones ASCT+ builds, and turn each one on or off, without writing the whole launch line yourself. `-` switches go
  at the end, `?` options go in the map part. Thanks to Elite master for the idea.
- **Turn off wild baby dinos**: a switch at the top of Game Settings (also in ASCT+ Mobile's Restarts card) that
  starts the server with `-NoWildBabies`.
- **Configure is now a tab** on the server page, next to Overview and Players & Console, instead of a separate
  window. Right-click a server → Configure Server opens it. A new server still opens the full window.
- **Phone app warning**: turning off the phone web app in Settings asks you to confirm first, with a
  "Don't show this again" option.
- **Discord button option** (Settings → Interface): show the sidebar's Join the ASCT+ Discord button in Discord's
  blue, in your accent colour, or hide it.
- Manual: live rates, extra launch arguments, the Configure tab, messaging players, and new troubleshooting entries
  (slomo, messages in chat). The PDF manual is updated to match.

### Fixed
- **Updating ASCT+ could fail** with "The update couldn't be installed ... being used by another process" after an
  earlier update. The update script started ASCT+ from inside its temporary update folder, which kept that folder in
  use. ASCT+ now always runs from its own folder, the update script starts it from there, and every update uses a
  fresh temporary folder. (Updating *to* 0.9.4 from 0.9.3 or older can still hit this once: exit ASCT+ from the tray, open it
  again and click Update.)
- Default paths that use the current folder (such as the default servers folder) could point into the temporary
  update folder after an update.
- **slomo crashed the server.** ARK: Survival Ascended's server crashes when `slomo` is sent over RCON. The slomo
  buttons are gone from the console (desktop and phone), and typing `slomo` now explains how to run it in game
  (`enablecheats <admin password>`, then `admincheat slomo 1`) instead of sending it.
- **Messages to players showed twice in chat.** On ASA, `Broadcast` shows in chat just like `ServerChat`, so
  Message players, restart warnings, the phone app and the Discord bot's `/broadcast` sent every line twice. They
  now send one `ServerChat` line. Typing `Broadcast <message>` in the console sends it the same way.

### Changed
- Configure no longer has its own Mods tab or BattlEye box: mods are on the server page's Mods tab and BattlEye is at
  the top of Game Settings. Saving Configure could otherwise undo a change made on those tabs.
- Removed the ⚙ Configure button from the server page header (it's a tab now).
- Removed the console's **Broadcast…** quick button: it did the same thing as **Message players**.

### For developers
- `MAKE-TEST-BUILD.bat` makes numbered test builds (`ASCTPlus-x.y.z-test.N.zip`) for a test PC, whose Update button
  picks them up from its test folders. A failed build now stops instead of making an empty zip.

## [0.9.3] - 2026-12-18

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
