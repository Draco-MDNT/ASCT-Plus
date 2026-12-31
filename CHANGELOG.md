# Changelog

All notable changes to ASCT+. ASCT+ is based on ASCT v8 by Ragonz
(https://github.com/Ragonz/Ark-Server-Creation-Tool).

## [0.9.11] - not released yet

### Added
- **Check for changes** in Admins & bans: how often servers check the admin list, from every minute to every 2 hours.
  (Tested by elitemaster866.)
- **Dino levels** in Game Settings: how much each level gives tamed dinos (weight, health, stamina, melee, oxygen, food,
  speed) and wild dinos (health, stamina, melee, weight, oxygen, food). Weight for tamed dinos moved here from Player
  levels. (Asked for by Z30.)

### Changed
- **Make admin** says that a player who's already online has to leave and rejoin first.

## [0.9.10] - 2026-12-31

### Added
- **Player levels** in Game Settings: how much each level-up point gives in weight, health, stamina, melee and the other
  stats, plus weight for tamed dinos. (Asked for by Z30.)
- **Admins & bans** in Players & Console: one admin list and one ban list for all your servers. Admins don't have to type
  enablecheats and the password. **Make admin** is next to each player, and **Ban** can ban from every server. If a server
  already used another ban list (like ARK's official one), those bans stay. (Idea by elitemaster866.)
- **Wipe wild dinos every time the server starts**, under Start-up options and in the phone app. Tames aren't touched.
- **Allow turrets and spikes on platform saddles**, under Building.
- **More breeding settings**: imprint stat bonus, time for a late cuddle, imprint loss, baby hunger, time between eggs, and
  switches for the imprint rider bonus and mate boost.
- **Titanosaurs can be fed**, under Dinos & taming.

### Changed
- The launch line now says `-ServerPlatform=ALL` when everyone can join, so you can see that crossplay is on. It works
  the same as before. (Suggested by elitemaster866.)
- **Turn off fog** is now called **Turn off weather fog**, because it doesn't change underwater or distance haze.
- **Manual, PDF and Need help?** updated.

### Fixed
- **Anyone can imprint babies** was saved in the wrong file, where ARK doesn't look for it. If you had it on, ASCT+ moves
  it to the right place the next time the server starts.

## [0.9.9] - 2026-12-23

### Added
- **Web page for computers**: ASCT+ Mobile now has a big-screen layout with a side menu, all your servers and a two-column
  server page. Point at a chart to see the numbers. Same address, password and features as the phone app.
- **Open on this PC** button in Settings > Phone App.
- **New server page**: adding a server opens a page in the main window, laid out like Setup, with Mods, Live rates and Backups
  added. It keeps what you've typed while you look at other pages.

### Changed
- **Create and install** makes the server and starts the download by itself. If another server is being updated, the new one
  waits its turn. Before, you had to press Update yourself.
- **Setup and the new server page** tell you when the name, map, game port or player count is missing or wrong, instead of not saving it.
- **Console**: removed the SaveWorld and ListPlayers buttons, on the PC and the phone. Both can still be typed.
- **Phone app**: no logo at the top left, so it doesn't clash with your theme color.
- **Manual, PDF and Need help?** updated, with new pictures.

### Fixed
- The mouse wheel works on the Setup page when the pointer is over the extra launch arguments list.

## [0.9.8] - 2026-12-23

### Added
- **Copy servers from the original ASCT (beta testing)**: finds the original on your PC and copies the servers you tick into ASCT+, with
  their worlds, characters, mods, settings and clusters. The original is only read, never changed. It's on the empty
  dashboard and in Settings. The manual also has the steps for doing it by hand.
- **Mods load before the world goes in** when copying a server: ASCT+ runs the copy on an empty world until its mods are loaded,
  waits 4 more minutes, stops it, then puts the real world in, so ARK can't delete modded items and structures.

- **Players per hour**: point at a bar in the dashboard chart to see how many different players were on during that hour.

### Changed
- **New dashboard**: alerts for crashes and updates at the top, four numbers, a card for each running server and a short list
  of the ones that are off. Each card shows that server's own player limit.
- **New server page**: Overview is now the chart, who's playing, status and actions. There's one console, one message box and
  one player list with kick and ban, all in Players & Console.
- **Configure is now called Setup**: one page instead of tabs. **Live rates** and the **admin password** are in Game Settings.
- **Backup settings are on the Backups page**: timed backups for that server, and how many to keep and the second copy for all
  servers. They save as you change them.
- **Status colours follow your theme**: online, up to date and the memory bar use your accent colour instead of green. Yellow now
  means a server crashed, something went wrong or an update is available, also in the tray icon and the phone app.
- **GitHub Actions workflows removed**: releases are built and uploaded by hand.
- **Drop-downs, sliders and the help topics** use the app's colours, so they're no longer white in dark mode.
- **Manual and Need help?** rewritten for the new layout, with new pictures and a list of where everything moved.
- **Game Settings uses the whole page**: only a slim bar with search, **Files** and **Save** stays at the top, and everything
  else scrolls, with a list of groups on the left. BattlEye and wild baby dinos moved into a Start-up options group. Copy from, Reload, Open folder and the
  two Notepad buttons are in the **Files** menu, and the file paths are at the bottom of the page.
- **ARK version numbers are gone**: ASCT+ now only says whether your servers are up to date or need an update. The number came
  from each server's last log, so it was often an old one.

## [0.9.7] - 2026-12-22

### Added
- **Dragontopia settings in Game Settings**: how often the Elemental Island shuts down and how long each shutdown lasts
  (`ElementalIslandShutdownFrequencyMultiplier` and `ElementalIslandShutdownDurationMultiplier`, new in ARK v103.5).
  The group only shows on servers whose map is Dragontopia.
- **Game Settings in the phone app**: the same list as on the PC (PvP or PvE, rates, breeding, taming, building...)
  with switches, plus and minus buttons and a search box, instead of editing the .ini files by hand. If the server is running, it
  asks first, then saves the world, stops, changes the settings and starts again. Passwords are never sent to the phone.
- **GitHub Actions**: every change is test-built on GitHub, and *Actions > Release > Run workflow* builds and publishes a
  release with the right file name.

### Changed
- **Game mode (PvP or PvE)** is now a clear choice near the top of Game Settings instead of a "PvE" checkbox further
  down. Same setting (`ServerPVE`), so servers keep the mode they had.

## [0.9.6] - 2026-12-21

### Fixed
- **Players couldn't connect after moving a server to another folder, or to a new server** (thanks Ziva for the
  report). The firewall rule ASCT+ made only covered the network type active at the time (often Private, not
  Public), and it was skipped when Windows had already made its own rule from the "Allow access?" pop-up, which is
  often a **block** rule for Public that beats any allow rule. Now each server gets its own rule
  (*ARK SA - name (ASCT+)*) for Private, Public and Domain networks, Windows' block rules for that server's
  `ArkAscendedServer.exe` are turned off (and logged in Activity), the rule follows the server when its install folder
  changes in Configure, and ASCT+'s rules for an exe that no longer exists are cleaned up.
- **Installing a server could fail if its folder name had a character Windows doesn't allow** (`* ? : | " < >`),
  e.g. from a server named `**ASA Server 0`: Windows couldn't create the folder and DepotDownloader failed. The
  install folder is now made from a cleaned-up version of the name, Configure shows a warning under the folder and
  won't save one Windows can't create, and the Updater and daily update stop with a clear message instead. Existing
  servers that work are never blocked. Thanks to Elite master for finding it and for the pull request (#1).

### Added
- **The install folder follows the server name** while you set up a new server (or one that isn't installed yet), as
  you type. Typing in the folder box or using Browse… stops it following. Idea and first version by Elite master (#1).

## [0.9.5] - 2026-12-19

### Added
- **Why did it crash?** ASCT+ now explains crashes in plain English. After every crash it reads the server's log and
  ARK's crash report (`.crashstack`) and says what happened and what to do, in Activity, a Windows notification, the
  Discord notify channel and a banner on the server's page. A **🩺 Why did it crash?** button on the Overview (or
  **Why isn't it starting?** while starting) checks any time and opens a window with the steps, recent changes to the
  server and the log lines it's based on, plus Copy, Open logs folder and Open save folder. Recognises damaged saves
  (and names the newest of ARK's own save copies to restore), running out of memory (including a too-small page file),
  the `slomo` RCON crash, CurseForge being unreachable, failed mod downloads, crashes inside a mod (names the mod),
  a full drive, a port already in use, a missing map, the PC restarting or losing power, and servers stuck while
  starting (says which step, e.g. which mod).
- When restarting can't fix it (damaged save, port in use, missing map), crash auto-restart now stops straight away
  instead of crashing 3 more times.
- ASCT+ Mobile: a **Why did it crash?** card on each server, a crash banner with **What to do**, and "Crashed: …" in the
  server list. New endpoint `GET /api/servers/{id}/diagnose`.
- Discord bot: `/whycrash`.
- **Timed backups while the server runs** (Configure → Restarts & Updates): presets (every 30 min, 1/2/3/6/12 hours,
  once a day) or a custom interval (`45m`, `1.5h`, `4 hours`...), optionally only between two times (can cross
  midnight). Saves the world first; players keep playing. Skipped when nobody has played since the last backup, when
  the save hasn't changed, during restarts/updates, or when the drive is nearly full (limit in Backup settings).
  Also in the phone app's Restarts card.
- **Backup settings** window (Settings → Backup settings…, or the Backups tab): keep the newest 15 per server, plus
  one a day for 7 days; backups made before updates and restores are kept separately; free-space limit; **second copy
  on another drive** with a Browse… button, drive check and "Copy current backups now".
- **Bad-save protection**: a backup whose save doesn't look like a valid ARK save, or is much smaller than the last
  one, is marked ⚠ (`-CHECK`), you're warned (Activity, notification, Discord), and nothing older is deleted until a
  good backup is made.
- Backups tab: timed schedule and next backup, what's kept, second copy folder, free space.
- Manual: crash explanations, timed backups, keep rules, second copy. The PDF manual is updated to match.

### Changed
- Backups now keep **15** per server instead of 7 (changed once automatically if it was still on 7).
- Backups no longer include ARK's own timestamped copies (`.arkrbf`, `.ark.gz`, dated `.ark`), which are already in
  the save folder and could make each backup several times bigger. Restores leave those copies in place.
- Backups before a daily-restart update are skipped when the save is identical to the last backup.
- Only one backup per server runs at a time.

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
