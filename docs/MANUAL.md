# ASCT+ Manual

The complete guide to **ASCT+** (the Windows app) and **ASCT+ Mobile** (the same
servers in a web page, on your phone or any computer).

> **About the pictures:** every screenshot in this manual uses made-up sample data (server names,
> players and mods are examples). Your screens show your own servers and may look slightly
> different, depending on your version, theme and accent color.

---

## Contents

1. [What ASCT+ is](#1-what-asct-is)
2. [Before you start](#2-before-you-start)
3. [Installing ASCT+](#3-installing-asct)
4. [First launch and Settings](#4-first-launch-and-settings)
5. [Creating your first server](#5-creating-your-first-server)
6. [The dashboard](#6-the-dashboard)
7. [A server's page](#7-a-servers-page)
   - [Overview](#71-overview) · [Players & Console](#72-players--console) · [Game Settings](#73-game-settings) · [Mods](#74-mods) · [Backups](#75-backups) · [Log](#76-log)
8. [Setting up a server](#8-setting-up-a-server)
   - [Extra launch arguments](#81-extra-launch-arguments) · [Live rates](#82-live-rates-change-rates-without-a-restart)
9. [Daily restarts, crash recovery and backups](#9-daily-restarts-crash-recovery-and-backups)
10. [Updating ARK servers (the Updater)](#10-updating-ark-servers-the-updater)
11. [New official maps](#11-new-official-maps)
12. [Activity](#12-activity)
13. [Clusters](#13-clusters)
14. [Letting players join (ports and firewall)](#14-letting-players-join-ports-and-firewall)
15. [ASCT+ Mobile (phone app)](#15-asct-mobile-phone-app)
   - [Web page on a computer](#web-page-on-a-computer)
16. [Discord bot](#16-discord-bot)
17. [The tray icon, closing and minimizing](#17-the-tray-icon-closing-and-minimizing)
18. [Updating ASCT+ itself](#18-updating-asct-itself)
19. [Moving from the original ASCT](#19-moving-from-the-original-asct)
20. [Keyboard shortcuts](#20-keyboard-shortcuts)
21. [Files and folders](#21-files-and-folders)
22. [Troubleshooting](#22-troubleshooting)
23. [FAQ](#23-faq)
24. [Staying safe and legal](#24-staying-safe-and-legal)

---

## 1. What ASCT+ is

ASCT+ installs, runs and looks after **ARK: Survival Ascended dedicated servers** on a Windows PC.
It is a community fork of the [ARK Server Creation Tool](https://github.com/Ragonz/Ark-Server-Creation-Tool)
by Ragonz, with a new interface and many extra features: live charts, daily restarts, crash recovery,
backups, a mod manager, a phone app and an optional Discord bot.

Two things are worth knowing from the start:

- **ASCT+ and your servers are separate programs.** Closing ASCT+ does **not** stop your servers.
  When you open ASCT+ again it finds the running servers by itself.
- **Automatic jobs need ASCT+ running.** Daily restarts, crash recovery, the phone app and the
  Discord bot only work while ASCT+ is open or sitting in the system tray.

### What's new in v0.9.11

- **Dino levels** in Game Settings: how much weight, health and so on each level-up point gives a tamed dino
  ([section 7.3](#73-game-settings)).
- **Check for changes** in Admins & bans: how often your servers check the admin list ([section 7.2](#72-players--console)).

### What's new in v0.9.10

- **Player levels** in Game Settings: how much weight, health and so on each level-up point gives ([section 7.3](#73-game-settings)).
- **Admins & bans**: one admin list and one ban list for all your servers ([section 7.2](#72-players--console)).
- **Wipe wild dinos every time the server starts**, turrets and spikes on platform saddles, and more breeding settings.

### What's new in v0.9.9

- **New server page**: adding a server opens a page in the main window, laid out like Setup. **Create and install** makes
  the server and downloads it by itself ([section 5](#5-creating-your-first-server)).
- **Web page on a computer**: the phone app now has a big-screen layout. **Settings → Phone app → Open on this PC**
  ([section 15](#web-page-on-a-computer)).
- **Console**: the `SaveWorld` and `ListPlayers` buttons are gone. **Save world** is at the top of the server's page and the
  player list is next to the console. You can still type both commands.

### Where things moved in v0.9.8

| Looking for | It's now here |
|---|---|
| **Configure** | The **Setup** tab on the server's page, all on one page |
| **Live rates** | **Game Settings → Live rates** |
| **Admin password** | **Game Settings → Server** |
| **Timed backups**, how many to keep, second copy | The server's **Backups** tab |
| **Kick, ban, console, message players** | The server's **Players & Console** tab |
| **GameUserSettings.ini, Game.ini, Copy settings, Reload** | **Game Settings → Files** |

Also new: a dashboard with alerts and a players-per-hour chart, copying servers from the original ASCT (beta testing), and
status colors that follow your theme. **Yellow** means a crash, a problem or an update.

## 2. Before you start

| You need | Notes |
|---|---|
| Windows 10/11 64-bit or Windows Server 2019+ | ASCT+ is Windows only |
| [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/9.0) | Install it before running ASCT+ |
| RAM | About **10–12 GB per running map**, more with many mods, players and big bases |
| Disk | About 15 GB per server, plus space for backups. An SSD makes start-up much faster |
| Internet | To download the server files and mods |

## 3. Installing ASCT+

1. Download **`ASCTPlus.zip`** from the project's **Releases** page on GitHub.
2. Unzip it into **its own folder**, for example `C:\ASCTPlus`. Avoid `Program Files` and synced
   folders such as OneDrive.
3. Run **`ARK Server Creation Tool.exe`**.
   - Windows asks for **administrator** rights. ASCT+ needs them to create firewall rules and to manage the server processes.
   - **SmartScreen** may say it "protected your PC", because ASCT+ isn't code-signed. If you downloaded it from the official repository, click **More info → Run anyway**.

**Building it yourself** instead: install the .NET 9 SDK, download the source, run `BUILD.bat`.
The app appears in the `ASCT-build` folder.

### Moving from the original ASCT (beta testing)

> This is new and still being tested. Keep the original until you've joined the copy and checked your base, dinos and items.
> Please report problems on the ASCT+ Discord.

ASCT+ can copy your servers over: worlds, characters, dinos, mods, `.ini` settings, clusters and each server's options.
It only **reads** the original and works on its own copy, so the original keeps working if you ever want to go back.

1. In the original ASCT, **stop the servers** you want to copy.
2. In ASCT+, click **Copy my servers from the original ASCT…** (shown while you have no servers), or
   **Settings → Copy from the original ASCT… (beta testing)**.
3. ASCT+ looks for the original by itself. If it can't find it, click **Choose folder…** and pick the folder that has the
   original `ARK Server Creation Tool.exe` in it.
4. Tick the servers you want, check **Copy to**, and click **Copy servers**. It needs as much free space as the servers
   use now, because it's a full copy.
5. Leave **Load the mods first, then put the world in** ticked. If ARK opens a world before a mod is ready, it deletes that
   mod's items and structures. So for each copied server with mods, ASCT+ starts it on an empty world, waits until it's fully
   loaded plus 4 minutes, stops it, and only then puts your real world in. Nobody can join while that happens.
6. When it says it's done, start a copied server and join it to check everything is there.

![Copying servers from the original ASCT](images/desktop-transfer.png)

Good to know:

- If ASCT+ is closed while it's loading mods, your world is put back automatically the next time you start that server
  from ASCT+.
- **Don't run the same server in both tools at once.** They use the same ports.
- **Ports, RCON and passwords carry over**: game port, RCON port, admin password and join password. If ASCT+ already uses a
  port (or RCON was on 27015, which Steam often takes), the copy gets a free one and ASCT+ tells you the new number.
- **Start when ASCT+ opens** is turned off for the copies. Turn it on in Setup when you've switched over, and turn it
  off in the original.
- Playing on the copy doesn't change the original's world, so delete the original only when you're happy with ASCT+.

**Doing it by hand instead:**

1. Stop the server in the original ASCT and close it.
2. In File Explorer, copy the server's whole folder (the one with `ShooterGame` in it) to where you want it, for example
   `C:\ASCTPlus\InstalledServers\The Island`. **Copy, don't move.** Your world is in `ShooterGame\Saved\SavedArks` and your
   settings are in `ShooterGame\Saved\Config\WindowsServer`.
3. In ASCT+, click **Add server**. Set **Install folder** to the copied folder, and use the same map, game port, player
   slots and cluster as before. Click **Create and install**: it checks the files that are there and downloads what's missing.
4. Open the server's **Mods** tab and paste your mod IDs from the original, in the same order.
5. If you use a cluster, also copy the original's `ClusterData` folder and set it in **Settings → Cluster Data Folder**.
6. If you use mods, load them before your world goes in:
   1. In the copied server's `ShooterGame\Saved` folder, move `SavedArks` and `SaveGames` (if it's there) somewhere safe,
      such as your Desktop.
   2. Start the server. When it says **Online**, let it run another 3 to 4 minutes, then stop it.
   3. Delete the new `SavedArks` and `SaveGames` it made, and move yours back.
7. Start the server and join it.

## 4. First launch and Settings

The first time, ASCT+ opens **Settings**. Later you reach it from **Settings** in the sidebar (or **Ctrl+,**).

![Settings](images/desktop-settings.png)

| Setting | What it does |
|---|---|
| **Install folder** | Where new servers are installed (default: `InstalledServers` next to ASCT+). Each server gets its own sub-folder |
| **Cluster data folder** | Shared folder for character and dino transfers between servers in a cluster |
| **Default port / Port increment** | The first server gets the default game port (7777); each new server gets the next free port, this many higher |
| **Automatically create firewall rules** | Lets players through Windows Firewall when a server starts: one rule per server (*ARK SA - name (ASCT+)*) for Private, Public and Domain networks, and turns off Windows' own block rules for that server |
| **Allow servers to start when ASCT opens** | Master switch for each server's own "Start with ASCT" setting |
| **Prompt start all servers in cluster** | When you start one server of a cluster, asks whether to start the rest |
| **Backups to keep** | How many saved-game backups to keep per server (default 15); older ones are deleted automatically. **Backup settings…** has the rest: one a day kept for 7 days, the free-space limit, and a second copy on another drive |
| **CurseForge API key** | Optional, free from console.curseforge.com. Lets ASCT+ find mod names for mods your servers haven't downloaded yet |
| **Dark mode, accent colour, animations** | Light or dark look, the accent colour used for buttons, highlights and "all good" statuses, and smooth animations on or off |
| **Discord button** | The *Join the ASCT+ Discord* button in the sidebar: **Discord blue**, **Match accent colour** (follows your accent), or **Hidden**. With it hidden, **Need help? → Ask on Discord** still opens the Discord |
| **Keep ASCT+ running in the tray** | Closing the window keeps ASCT+ running (recommended). See [section 17](#17-the-tray-icon-closing-and-minimizing) |
| **Windows notifications** | Pop-ups for crashes, restarts, updates and servers coming online |
| **Discord bot** | See [section 16](#16-discord-bot) |
| **Phone app** | See [section 15](#15-asct-mobile-phone-app). **Open on this PC** opens it in this PC's browser. Turning it off asks you to confirm first, because anyone using it is disconnected; tick **Don't show this again** to skip that question |

Tip: to use your own app icon, put a file named `custom-icon.ico` next to the ASCT+ exe and restart ASCT+.

Click **Save** when you're done.

## 5. Creating your first server

1. Click **Add server** (dashboard, or the **+** next to *Servers* in the sidebar, or **Ctrl+N**).

![New server page](images/desktop-new-server.png)

2. Fill in the basics:
   - **Server name**: only used inside ASCT+. The name players see is set in Game Settings.
   - **Map**: pick an official map. Use **Check for maps** if a new map came out (see [section 11](#11-new-official-maps)).
   - **Install folder**, **Cluster** (optional), **Game port**. The install folder follows the server name as you
     type it (until you edit the folder yourself). Folder names can't contain `* ? : | " < >`: ASCT+ warns you
     and won't save one Windows can't create.
3. Everything else on the page is already set. Change it now if you want to (mods, daily restart, backups, live
   rates, admin password), or later on the server's own page. If you look at another page first, **New server** stays
   in the sidebar with what you've typed until you create it or click **Cancel** (or close ASCT+).
4. Click **Create and install**. The **Updater** opens and the download starts by itself. If another server is being
   updated, the new one waits its turn. The first time, ASCT+ offers to download **DepotDownloader**
   (the tool that downloads server files from Steam). Click **Yes**.
5. Wait for the download (around 10–15 GB). The progress shows next to the server.
6. Open the server from the sidebar and click **Start**. The first start takes a few minutes;
   the status changes from *Starting* to *Online* when players can join.

## 6. The dashboard

![Dashboard](images/desktop-dashboard.png)

- **Alerts** at the top: a server that crashed or needs an ARK update gets its own line with a button to fix it, and
  **Dismiss**. When nothing needs you, there's nothing here.
- **Four numbers**: players online, servers online, PC memory (and which server uses the most) and the next daily restart.
- **Running**: one card per running server with its players out of that server's own limit, memory, last backup, and
  **Open** and **Stop**.
- **Off**: servers that aren't running, in a short list with **Start** and why they're off (for example, crashed).
- **Players in the last 24 hours**: one bar per hour. Point at a bar to see how many different players were on during that
  hour. Someone who leaves and comes back, or moves between your servers, counts once. It fills in while ASCT+ is open.
- **Latest activity**: the newest lines from Activity. **See all** opens the rest.
- **Start all**, **Stop all**, **Update all** and **Add server** at the top right.
- The **⋯** button on a card opens every action for that server:

![Server menu](images/desktop-server-menu.png)

The **sidebar** lists Dashboard, Activity, Updater, Settings and **Need help?**, then all servers with a status dot and
player count. The dot is your **accent colour** when the server is on (dimmer while it starts), grey when it's off, and
**yellow** when it crashed or needs an ARK update. At the bottom you'll see **Join the ASCT+ Discord**, whether your **ARK servers** are
up to date, and your ASCT+ version with its update button.

**Need help?** (or **F1**) opens a help page inside ASCT+. Type what you're stuck on (for example *no players*,
*mods*, *backup* or *port*) and it shows the matching parts of this manual. **Ask on Discord** opens the ASCT+
Discord, and **Open the full manual (PDF)** opens this manual.

![Need help](images/desktop-help.png)

## 7. A server's page

Click a server in the sidebar or **Open** on its card. The header shows its name, status and map,
with **Save world**, **Restart** and **Start/Stop**. Below it are the tabs: **Overview**, **Players & Console**,
**Game Settings**, **Mods**, **Backups**, **Setup** (see [section 8](#8-setting-up-a-server)) and **Log**.

### 7.1 Overview

![Server overview](images/desktop-server-overview.png)

- **Chart**: Players, RAM or CPU over the last 1 hour, 6 hours or 24 hours. History is kept while ASCT+ runs.
- **Playing now**: who's on. **Players & Console** opens the full list, where you can message, kick or ban.
- **Status**: memory, uptime, CPU, whether it needs an ARK update, daily restart, last backup, mods and cluster.
- **Actions**: **Update this server**, **Why did it crash?**, and a switch to start and stop the whole cluster together.

The same page in light mode:

![Light mode](images/desktop-light-mode.png)

### 7.2 Players & Console

![Players and console](images/desktop-players-console.png)

- **Kick** removes a player from the server; **Ban** bans their account ID. Tick **Ban them from all my servers** to put them
  on the ban list every server shares.
- **Make admin** lets a player use admin commands on all your servers without typing `enablecheats` and the password. Click
  it again to remove them. Only do this for people you trust.
- **Admins & bans** shows both lists. Add someone who isn't online by their ID (32 letters and numbers; they can see it by
  typing `whoami` in the game's console). ASCT+ has to be open for servers to read the lists. A server that
  was already running when you add the first player needs one restart. If a server already used another list, such as ARK's
  official ban list, those players stay on it too.
- **Check for changes** (in Admins & bans) sets how often servers check the admin list: every minute up to every 2 hours,
  or **Normal**, which is 10 minutes unless you changed it in the .ini yourself. A new time is used after each server's next restart. Someone who's already online when you make
  them an admin has to leave and rejoin after the check. The ban list has no setting for this in ASCT+.

![Admins and bans](images/desktop-admins-bans.png)

- **Message players** sends a message to everyone in game. It shows in the chat box (bottom left) as the server.
  ARK: Survival Ascended doesn't show these in the middle of the screen. Typing `Broadcast <message>` in the
  console does the same thing.
- **Console** sends RCON admin commands. There are quick buttons for `DestroyWildDinos`
  and `SetTimeOfDay 12:00`; type any other command yourself.
  Many commands reply with nothing: "No reply from the server" is normal for those.
- **`slomo` can't be sent from ASCT+.** ARK's server crashes when `slomo` comes over RCON, so ASCT+ doesn't send it.
  Change the game speed in game instead: open the console (**Tab**), type `enablecheats <admin password>`, then
  `admincheat slomo 1` (1 is normal speed).

RCON must be on for this tab (it is by default). See [section 8](#8-setting-up-a-server).

### 7.3 Game Settings

![Game settings](images/desktop-game-settings.png)

An easy editor for the most-used settings in `GameUserSettings.ini` and `Game.ini`, in groups:

| Group | Settings |
|---|---|
| **Server** | Name players see, **game mode (PvP or PvE)**, join password, **admin password**, log admin commands to chat, message of the day, third person, crosshair, map position, join/leave messages |
| **Start-up options** | BattlEye off, wild baby dinos off, wipe wild dinos on every start |
| **Live rates** | Change rates while the server runs, without a restart (see [section 8.2](#82-live-rates-change-rates-without-a-restart)) |
| **Rates** | XP, taming, harvesting, resource respawn, difficulty, day/night, hunger and thirst |
| **Breeding** | Mating interval and speed, egg hatching and laying, baby growth and hunger, imprinting (amount, stat bonus, late cuddles), anyone can imprint, imprint rider bonus, mate boost |
| **Dinos & taming** | Max tamed dinos on the server and per tribe, dinos don't decay (PvE), feeding Titanosaurs, dino damage, speed leveling (players, ground dinos and flyers), flyer stamina recovery |
| **Players** | Player damage, stamina drain, kick idle players and after how long, friendly fire off, damage numbers, hit markers |
| **Player levels** | How much each level-up point gives: weight, health, stamina, melee, oxygen, food, water, fortitude, crafting, speed |
| **Dino levels** | The same for tamed dinos: weight, health, stamina, melee, oxygen, food, speed |
| **Items & world** | Item stack size, spoil time, crop growth, how long fuel lasts, supply crate loot quality, auto-save interval, weather fog off |
| **Building** | Structures don't decay (PvE), building in caves (PvE), building near supply drops (PvE), max structures in an area, structure damage taken |
| **Cluster transfers** | Block uploading or downloading survivors, dinos and items |
| **Dragontopia** | Only shown when the server's map is Dragontopia: how often the Elemental Island shuts down (1 = every 3 in-game days, 0.5 = every 6) and how long each shutdown lasts. 0 for *how often* keeps it always shut down (safe); 0 for *how long* keeps it always charged (dangerous) |

- The list on the left jumps to a group, and shows where you are as you scroll.
- **Search** box at the top: type part of a setting's name (for example *taming*, *xp* or *password*) to show only
  matching settings.
- **Admin password** (Server group): the `ServerAdminPassword` players use in game to turn on admin commands.
  Open the console and type `enablecheats <password>`. ASCT+ also uses it to show players and run commands, and
  keeps the password on the server's start-up line the same, so changing it here is enough.
- **Player levels**: 1 is normal. **Weight per level** at 5 gives five times as much weight for each point. It applies
  after the server restarts.

![Player levels](images/desktop-player-levels.png)

- **Dino levels**: the same for tamed dinos, but ARK's normal for **health is 0.2** and for **melee is 0.17**, not 1.
  So 0.4 health is twice as much for each point, and 1 is five times as much. Everything else is normal at 1.
  Wild dinos don't change. It applies after the server restarts.

![Dino levels](images/desktop-dino-levels.png)

- **Turn off weather fog** (under Items & world) stops foggy weather after a restart. Underwater haze and the haze in the
  distance come from each player's own graphics settings, so it doesn't change those.
- **Allow turrets and spikes on platform saddles** (under Building) sets `OverrideStructurePlatformPrevention`.
- **Wipe wild dinos every time the server starts** (under Start-up options): every start and restart removes all wild dinos
  so fresh ones spawn (`-ForceRespawnDinos`). Tamed dinos, buildings and players aren't touched. It's saved right away.
- **Kick idle players** is a start-up option: it applies the next time the server starts.
- **Turn off BattlEye anti-cheat** (under Start-up options): starts the server without BattlEye. It can help if players get kicked by BattlEye or can't join. It's saved right away and applies the next time the server starts.
- **Turn off wild baby dinos** (under Start-up options): stops baby dinos from spawning in the wild (ASCT+ starts the
  server with `-NoWildBabies`). It's saved right away and applies the next time the server starts. Babies already in
  the world aren't removed; to clear them, start once with `-ForceRespawnDinos` (see [section 8.1](#81-extra-launch-arguments)).
- Hover over a setting to see what it does. Click **Save** to write the files.
- The **Files** menu opens **GameUserSettings.ini** and **Game.ini** for anything not listed. **Open folder** opens their folder, and **Reload from files** picks up changes made outside ASCT+.
- **Files → Copy settings from…** copies settings from another server or from `.ini` files on the PC:

![Copy settings](images/desktop-copy-settings.png)

> ARK reads these files when the server starts and rewrites `GameUserSettings.ini` when it shuts down.
> So if the server is running when you save, ASCT+ saves the world, shuts the server down, applies your
> settings and starts it again. Warn your players first.

### 7.4 Mods

![Mods](images/desktop-mods.png)

- **Add**: paste one or more CurseForge mod IDs (separated by commas, spaces or new lines).
  You can put a name after an ID: `928708 Awesome Spyglass`.
- **Switch**: turns a mod on or off without removing it.
- **Order**: mods load from top to bottom. Use the arrows, or *Move to top*.
- **Trash**: removes a mod. An **Undo** bar appears for a few seconds.
- **Select several** with the checkboxes (or Ctrl/Shift-click) to turn them on/off, move, remove or copy them together.
- **Copy to servers…** adds the selected mods to other servers:

![Copy mods](images/desktop-copy-mods.png)

- **Show mod names** looks up names for mods that only show an ID. Names appear once a server has
  downloaded the mod, or right away with a CurseForge API key.
- Click **Save**. Running servers use the new mod list after their next restart.

### 7.5 Backups

![Backups](images/desktop-backups.png)

A backup is a zip of the server's saved game (`SavedArks`) and its two `.ini` files, stored in the
server's `ASCT-Backups` folder. Each shows when and why it was made (timed, daily restart, before an update,
Back up now, phone app, Discord, before a restore). ARK's own timestamped copies (`.arkrbf`, `.ark.gz` and dated
`.ark` files) are left out because they're already in the save folder, which keeps backups much smaller; a restore
leaves them in place.

- **Back up now** makes one immediately.
- **Restore…** replaces the saved game with a backup; **Restore from a file…** uses a backup zip from
  somewhere else. The current save is backed up first, so a restore can be undone. If the server is
  running, it saves and shuts down first and is **not** started again automatically.
- **Open backups** and **Open save folder** open those folders in Explorer.
- On the right: **Timed backups** for this server, and **Storage** (how many to keep, free space, second copy), which is
  shared by all servers. Changes there are saved as you make them.
- A backup marked **⚠ Looked wrong when made** had a problem (the save didn't look like a valid ARK save, or it was
  much smaller than the last backup). Check before restoring it. While the newest backup is marked like this, ASCT+
  deletes nothing older.

**Timed backups** (on the right of the Backups tab): back a server up while it runs, with no restart. Pick a preset
(every 30 minutes, hour, 2, 3, 6 or 12 hours, once a day) or **Custom…** and type any interval (`45m`, `90`, `1.5h`,
`4 hours`, `1:30`; 10 minutes or more). Turn on **Only between two times** to limit them to a time range (it can cross midnight,
e.g. 18:00 to 02:00). The world is saved first, then zipped while players keep playing. A timed backup is skipped
when nobody has played since the last backup (turn off **Skip if nobody has played** to back up anyway), when the save hasn't changed, during a
restart or update, or when the drive has less free space than the limit (20 GB by default; you get a warning).

**What's kept** (**Storage** on the Backups tab, or Settings → Backup settings): the newest **15** backups per server, **plus** the newest of each of
the last **7 days**, **plus** up to 15 made before updates and restores, counted separately so a run of hourly
backups can never delete them. Backups before a daily-restart update are also skipped when the save is exactly the
same as the last backup (a server nobody started), instead of piling up identical copies.

**Second copy**: under **Storage**, turn on **Second copy on another drive** and click **Browse…**
to pick a folder on another drive (picking a whole drive makes an `ASCT+ Backups` folder on it). Each server gets
its own subfolder and old copies are removed by the same rules. If the drive isn't connected, ASCT+ warns you and
keeps backing up to the main drive. **Copy current backups now** copies the ones you already have.

### 7.6 Log

![Server log](images/desktop-server-log.png)

The live `ShooterGame.log` of the server. Type in the box to show only the lines containing that text.
**Errors & Warnings** shows only problems, **Auto-scroll** follows new lines, **Clear** empties the view,
and you can **Open in Notepad** or **Open Log Folder**.

## 8. Setting up a server

How a server is installed, reached and kept running is on the **Setup** tab of its page (it used to be called
**Configure**).
Right-clicking a server in the sidebar and choosing **Setup** opens the same tab. It's one page: use the list on the
left to jump to a section, make your changes and click **Save** at the top.

![Setup](images/desktop-setup.png)

| Section | Settings |
|---|---|
| **Basics** | Name (inside ASCT+ only), map, install folder, cluster, active event, start with ASCT+ |
| **Network & Players** | Game port (UDP), max players, which platforms can join (Steam, MS Store / Game Pass, Xbox, PS5), specific IP address (only for PCs with several network addresses) |
| **Restarts & Updates** | Daily restart and time, warning minutes, install ARK updates when restarting, restart after a crash |
| **Admin & RCON** | RCON on/off, RCON port (blank = automatic) |
| **Advanced** | Extra launch arguments (see [section 8.1](#81-extra-launch-arguments)), and the full launch line, which you can write yourself if you know what you're doing |

- **Mods** and **Backups** (with timed backups) have their own tabs. The **admin password**, **live rates** and the
  **BattlEye** switch are in **Game Settings**.
- The tab always shows what's saved. If you switch to another tab before clicking **Save**, unsaved changes on
  Setup are dropped.
- **Creating a new server** uses the same layout on its own page, with **Mods**, **Live rates** and **Backups** added,
  because the server has no page yet.

The RCON port is only used on the PC itself. **Never port-forward it.**

### 8.1 Extra launch arguments

Add your own launch arguments without giving up the ones ASCT+ builds for you (map, port, mods, RCON and the rest).
Open the server's **Setup → Advanced**.

1. Type an argument in the box under **Extra launch arguments**, for example `-ForceRespawnDinos`, and press
   **Enter** or click **＋ Add**. You can paste several at once, separated by spaces.
2. Tick or untick **On** to turn one on or off without deleting it. Double-click an argument to edit it.
3. Select one or more and click **Remove Selected** to delete them.
4. Click **Save**. If the server is running, restart it to use the change.

- Switches start with `-` (e.g. `-ForceRespawnDinos`). If you leave the dash off, ASCT+ adds it.
- Options start with `?` (e.g. `?AllowFlyerCarryPvE=True`). ASCT+ puts these in the map part of the launch line,
  where ARK expects them.
- Keep a value with spaces together using quotes, e.g. `-Example="two words"`.
- The **Launch arguments** box below the list shows the full line the server will start with.
- If **Write the launch arguments myself** is ticked, the extra arguments are not added; ASCT+ uses exactly what
  you typed instead.

### 8.2 Live rates (change rates without a restart)

Change taming, harvest, XP, breeding and other rates while the server is running, the way official servers do.
Open the server's **Game Settings → Live rates**.

![Live rates](images/desktop-live-rates.png)

1. Turn on the switch and click **Save live rates**.
2. Restart the server once. (Turning live rates on or off only takes effect when the server starts.)
3. From then on, type new values and click **Save live rates**. ASCT+ tells the running server to use them straight away.

- Leave a box blank to use the normal value from **Game Settings**. While a live rate is set, it replaces the same
  setting from Game Settings.
- Use numbers like `2` or `1.5`.
- Rates apply immediately when **RCON** is on (Setup → Admin & RCON). Without RCON they apply at the next
  world save.
- **To undo a rate while the server is running, type your normal value back in.** Clearing a box only puts it back
  to normal after the next restart.
- Rates you can change live: taming speed, harvest amount, XP, mating interval, mating speed, egg hatch speed, baby
  mature speed, baby cuddle interval, imprint amount, baby food use, crop growth speed, spoiling time, dino food
  drain, structure damage and hexagon rewards.
- ASCT+ serves the rates to the server from a small built-in web server that only this PC can reach
  (`http://127.0.0.1:27080`), which also hands out the admin and ban lists. It's separate from the phone app, so live rates keep working when the phone app is
  off. ASCT+ must be running for the server to fetch new rates.
- When live rates are on, ASCT+ adds `-UseDynamicConfig` to the launch line and sets `CustomDynamicConfigUrl` in
  `GameUserSettings.ini` each time the server starts. Turning live rates off removes ASCT+'s address again (a URL
  you added yourself is left alone).

## 9. Daily restarts, crash recovery and backups

**Daily restart** (per server, in Setup → Restarts & Updates):

1. Players get warnings in the in-game chat, starting the chosen number of minutes before (default 10).
2. The world is saved and the server stops.
3. A backup is made.
4. If *Install ARK updates when restarting* is on, any ARK update is downloaded.
5. The server starts again.

**Timed backups** run while a server is online, on the schedule set on the Backups tab (see
[Backups](#75-backups)).

**Crash recovery**: if a server closes without ASCT+ asking it to, ASCT+ starts it again after a short
delay, up to **3 times in 30 minutes**. After that it leaves it off and reports it in Activity, so a
broken server doesn't loop forever. Closing a server's console window yourself also counts as a crash. To stop a
server from starting again by itself, untick **Restart automatically if it crashes** in **Setup → Restarts &
Updates** (or under **Restarts** in the phone app), or stop it from ASCT+ instead of closing its window.

**Why did it crash?** Every time a server crashes, ASCT+ reads ARK's log and crash report and works out why, in plain
English: the reason goes in Activity, a Windows notification and your Discord notify channel, and the server's page
shows a banner with **What to do**. Click **Why did it crash?** on the Overview (it says **Why isn't it starting?**
while a server is starting) to check any time. It recognises, among others:

| What it says | What it means |
|---|---|
| The world save file is damaged | ARK found the save corrupt (usually after a power cut or forced restart mid-save). It names the newest of ARK's own save copies to restore. |
| The PC ran out of memory | RAM and page file were full. It shows how much the server used and warns if the page file is too small. |
| The slomo command crashed the server | ARK's server crashes when `slomo` is sent over RCON. |
| The server couldn't reach CurseForge | The mod check at start-up failed (internet, firewall or CurseForge down). |
| A mod failed to download / A mod crashed the server | Names the mod, so you know which one to turn off. |
| Port is already being used · The drive is full · The map couldn't be loaded | Self-explanatory, with the fix. |
| The PC restarted or lost power · The server was closed without an error | The log just stops: something outside ARK ended it. |
| ARK itself crashed | An error inside ARK with no sign of a cause on your side. |

When restarting can't help (a damaged save, a port in use, a missing map), ASCT+ **doesn't** auto-restart the server,
so it doesn't keep crashing. The same explanation is in ASCT+ Mobile (**Why did it crash?** on a server) and the
Discord bot (`/whycrash`). **Copy** in the window copies everything, handy for asking for help in the ASCT+ Discord.

**Before any update** (from the Updater, the phone or Discord) a backup is always made first.

All of this needs ASCT+ to be running (open or in the tray) at the time.

## 10. Updating ARK servers (the Updater)

![Updater](images/desktop-updater.png)

- Each server shows its status, and whether an ARK update is available.
- Click a server (hold **Ctrl** or **Shift** for several, or use **Select All**) and click **Update Selected Servers**. For each one, ASCT+ saves and stops it if it's running, backs it up,
  downloads the update, and starts it again if it was running. The status column shows each step live.
- **Validate game files (slower)** checks every file; use it if a server won't start after an update.
- **Update all** on the dashboard (or **Ctrl+U**) updates every server that needs it, one at a time.

## 11. New official maps

When Wildcard releases a new official map, it arrives in the game files with an ARK update. In
**Add server / Setup**, click **Check for maps**: ASCT+ reads the list of files that came with your
installed server files and adds any official maps it doesn't know yet to the Map list. It also checks
quietly every time you open the server setup. You need at least one installed and updated server for this.

## 12. Activity

![Activity](images/desktop-activity.png)

A history of everything that happened to your servers: starts, stops, crashes, restarts, backups,
updates, and actions from the phone app or Discord. Warnings are yellow and errors are red. Pick one server, search, or
show **Problems only**. **Open Log File** opens the full text log.

## 13. Clusters

Servers with the same **cluster** ID let players transfer characters, items and dinos between maps.
Set it in Setup → Basics (**New cluster…** makes a new unique ID). All servers in a cluster share
the cluster data folder from Settings. Choose a unique ID; don't reuse one from a public guide.

## 14. Letting players join (ports and firewall)

- **Same house**: players on your network find the server under *Unofficial* in the server browser
  (tick *Show player servers*), or connect to your PC's local IP.
- **Over the internet**: on your router, forward each server's **game port, UDP**, to your PC.
  Each server has its own port (7777, 7787, 7797... by default).
- **Only forward game ports.** Never forward RCON ports, the phone app port (8080), or Remote Desktop.
- ASCT+ creates the Windows Firewall rules for you if that setting is on: each time a server starts it checks
  there's an allow rule for that server's `ArkAscendedServer.exe` on **Private, Public and Domain** networks.
- When a new `ArkAscendedServer.exe` first runs, Windows may show an *Allow access?* pop-up. If it's closed, Windows
  adds **block** rules for it, which beat any allow rule. ASCT+ turns those off (and says so in Activity).
- **Moving a server to another folder**: stop it, move the folder, change **Install folder** in Setup and save.
  ASCT+ moves the firewall rule to the new location and removes its rules for old locations. Where the ASCT+ app
  itself lives doesn't matter.
- Some internet providers use CGNAT, which blocks port forwarding. Ask your provider for a public IP, or
  rent a server/VPS instead.

## 15. ASCT+ Mobile (phone app)

ASCT+ Mobile is a web app served by ASCT+ on your PC. You open it in your phone's browser and can add
it to your home screen like an app, or open it in a browser on any computer. Nothing goes through any outside server.

### Turning it on

1. In ASCT+ **Settings → Phone app**, turn on the phone and web app. ASCT+ creates a password.
2. Keep **"Only allow Tailscale and home network"** on.
3. Note the address shown under *Open on your phone, or in a browser on any computer*, e.g. `http://your-pc-name:8080`.

### Using it away from home, safely: Tailscale

[Tailscale](https://tailscale.com) is a free private network between your own devices.

1. Install Tailscale on the PC and on your phone, and sign in with the same account on both.
2. On the phone, with Tailscale connected, open `http://<your PC's Tailscale name>:8080` in Safari or Chrome.
3. On iPhone: **Share → Add to Home Screen**. On Android: **⋮ → Add to Home screen**.

At home on the same Wi-Fi, the PC's local address works too.
**Never port-forward the phone app's port** to make it reachable from the internet.

### Web page on a computer

The same address and password work in any computer's browser. On a wide window it becomes a desktop page: a side menu
with all your servers, a dashboard, and each server's page in two columns. Point at a chart to see the numbers.
On the PC itself, click **Settings → Phone app → Open on this PC**. From another computer, use the address shown there
(home network, or Tailscale on both computers).

![Dashboard in a web browser](images/web-dashboard.png)

![A server's page in a web browser](images/web-server.png)

Everything in [What you can do](#what-you-can-do) works the same there. **Appearance** at the bottom left sets the theme and
accent colour for that browser only. Make the window narrow and it turns into the phone layout.

### Setting it up on Android

1. Install **Tailscale** from the Google Play Store and sign in with the same account as the PC. You can skip this
   if you'll only use the app on your home Wi-Fi.
2. Open **Chrome** and go to the address from ASCT+ Settings, for example `http://your-pc-name:8080`.
   Away from home, turn Tailscale on first.
3. Log in with the phone app password.
4. Tap **⋮** (top right) → **Add to Home screen** → **Add**. If Chrome offers **Install app**, that works too.
5. Open **ASCT+ Mobile** from the home screen icon. It opens full-screen, like an app.

If it says it can't reach your PC: check that the PC is on and ASCT+ is running, that Tailscale is connected on the
phone (away from home), and that the address is right. Samsung Internet and other browsers work the same way through
their menu (**Add page to → Home screen**).

### Logging in

<img src="images/mobile-login.png" width="230" alt="Login">

Enter the password from ASCT+ Settings. You stay logged in for 90 days. After 5 wrong passwords,
logins from that device are blocked for 5 minutes. A loading screen shows while the app connects to
your PC; if the PC can't be reached it tells you, with a **Try again** button.

### What you can do

<p>
<img src="images/mobile-overview.png" width="230" alt="Overview">
<img src="images/mobile-server.png" width="230" alt="Server">
<img src="images/mobile-players-mods.png" width="230" alt="Players and mods">
</p>

- **Overview**: players online across all servers with a chart, PC memory, servers online,
  **Start all / Stop all / Update all**, and a list of your servers.
- **Server page**: live players/RAM/CPU chart, **Start, Stop, Restart, Save, Backup, Update**, update status and restart info.
- **Players**: list, **Kick**, and message everyone in game. **Console** for admin commands.
- **Mods**: add by ID, switch on/off, reorder, remove, **Show mod names**. As soon as something changes, a
  **Save changes** bar appears at the top of the screen and a **Save mod changes** button shows under **Add**
  (optionally use the same list on all servers).

<p>
<img src="images/mobile-restart-settings.png" width="230" alt="Restart settings">
<img src="images/mobile-game-settings.png" width="230" alt="Game settings">
<img src="images/mobile-ini-editor.png" width="230" alt="ini editor">
<img src="images/mobile-backups-log.png" width="230" alt="Backups and log">
</p>

- **Restarts**: daily restart and time, warning minutes, update during the restart, restart after a crash,
  start with ASCT+, turn off BattlEye, turn off wild baby dinos, wipe wild dinos on every start, player slots, timed backups, then **Save changes** (at the top or
  bottom of the card).
- **Game settings → Change game settings**: the same settings as on the PC ([section 7.3](#73-game-settings)), with a
  search box. A dot marks what you've changed and **Save** shows how many. If the server is running, it asks first,
  then saves the world, stops, changes the settings and starts again. Passwords are never sent to the phone: leave the
  box blank to keep the one that's set, or type a new one.
- **GameUserSettings.ini / Game.ini**: edit the whole file, for settings that aren't in the list. Passwords show as
  `********` and stay as they are. A copy of the previous file is kept on the PC.
- **Backups**: see recent backups and **Back up now**. Restoring is done on the PC on purpose,
  so you can check nobody is playing first.
- **Server log**: the last lines of the server log.

<p>
<img src="images/mobile-updating.png" width="230" alt="Update progress">
<img src="images/mobile-activity.png" width="230" alt="Activity">
</p>

- **Updates with progress**: while a server updates, its card and page show each step
  (backing up, downloading, starting).
- **Activity**: the same history as on the PC.

**Done on the PC only:** creating or removing servers, most of the **Setup** tab, live rates, and restoring backups.

### Changing the password

ASCT+ Settings → Phone app → **New password**. Every phone and browser is logged out.

## 16. Discord bot

Control your servers from a Discord server with slash commands:
`/status`, `/players`, `/start`, `/stop`, `/restart`, `/save`, `/update`, `/backup`, `/broadcast`, `/whycrash`.

`/whycrash` explains in plain English why a server crashed (or why it isn't starting) and what to do. Crash
explanations are also posted to the notify channel automatically.

1. Go to the [Discord Developer Portal](https://discord.com/developers/applications), create an application, add a **Bot**, and copy its **token**.
2. Invite the bot to your Discord server (OAuth2 → URL Generator, scopes `bot` and `applications.commands`).
3. In ASCT+ Settings → Discord Bot, paste the token, turn the bot on and save.
4. **Allowed IDs** (optional): user or role IDs, separated by commas, that may use the commands.
   People with *Administrator* or *Manage Server* permission can always use them.
5. **Notify channel ID** (optional): a channel for restart and update messages.

The bot is only online while ASCT+ is running. **Keep the token secret.** Anyone with it controls your bot.

## 17. The tray icon, closing and minimizing

- **Minimize** (–) puts ASCT+ on the taskbar like any app.
- **Close** (✕) hides ASCT+ to the **system tray** (next to the clock) when *Keep ASCT+ running in the tray*
  is on. Daily restarts, crash recovery, the phone app and the bot keep working.
- The **tray icon** menu has *Open ASCT*, *Activity*, a submenu per server (Open, Start, Stop, Restart with
  warning...) and **Exit ASCT**.
- **Exit ASCT** closes ASCT+ completely. **Your servers keep running**, but nothing watches them until you open ASCT+ again.

## 18. Updating ASCT+ itself

**The easy way:** when a new ASCT+ release is published, the card at the bottom of the sidebar offers it.
Click **Update**: ASCT+ downloads the release, replaces its own files in the same folder and restarts.
Your settings, servers, saves, backups and logs are kept, and your ARK servers keep running.

> **"The update couldn't be installed ... being used by another process"?** That's a bug in v0.9.3 and older
> (fixed in v0.9.4): after an earlier update, ASCT+ kept its temporary update folder in use. Exit ASCT+ (tray icon
> → **Exit ASCT**), open it again from its normal shortcut, and click **Update** again. Your servers keep running.

**By hand:**
1. Exit ASCT+ (tray icon → **Exit ASCT**). Your servers keep running.
2. Unzip the new `ASCTPlus.zip` **into the same folder** ASCT+ is already in, the one with
   `ARK Server Creation Tool.exe`, and choose **Replace** when Windows asks.
3. Open ASCT+ again.

> **Where your settings live.** Since v0.9.2, ASCT+ keeps your settings and server list in
> `%AppData%\ASCTPlus` (paste that into File Explorer's address bar to open it), not in the app folder.
> So even if you unzip an update somewhere else, it still finds your servers. The first time v0.9.2
> or newer runs, it moves your settings there by itself and leaves a `WHERE-ARE-MY-SETTINGS.txt`
> note in the app folder. Only one copy of ASCT+ can run at a time, because they all share these settings.
>
> With **v0.9.1 or older**, the settings were in the app folder, so always update into that same folder.

## 19. Moving from the original ASCT

There are two ways:

- **Copy your servers** into ASCT+ and leave the original as it is. See
  [Moving from the original ASCT (beta testing)](#moving-from-the-original-asct-beta-testing).
- **Take over the same servers**, without copying anything. ASCT+ then replaces the original:

1. Exit the old ASCT (your servers can keep running).
2. Copy the ASCT+ files over your old ASCT folder (recommended), or unzip ASCT+ into a new folder and copy
   your old `ASCTGlobalConfig.json` into it before the first start. ASCT+ then moves it to `%AppData%\ASCTPlus`.
3. Open ASCT+. Your servers, ports and settings are picked up. New features (daily restarts, crash
   recovery, backups) start with safe defaults: check each server's **Setup → Restarts & Updates**.

## 20. Keyboard shortcuts

| Keys | Action |
|---|---|
| **Ctrl+D** | Dashboard |
| **Ctrl+H** | Activity |
| **Ctrl+,** | Settings |
| **Ctrl+N** | Add a server |
| **Ctrl+U** | Update all servers |
| **F1** | Need help? (search the manual) |
| **F5** | Refresh |

## 21. Files and folders

| Where | What |
|---|---|
| `%AppData%\ASCTPlus\ASCTGlobalConfig.json` | All your ASCT+ settings and server list. **Contains passwords and tokens: keep it private** |
| `%AppData%\ASCTPlus\ASCT_RestartLog.txt` | Full activity log |
| `web\` (next to the exe) | ASCT+ Mobile page files |
| `<server folder>\ShooterGame\Saved\SavedArks` | The saved world |
| `<server folder>\ShooterGame\Saved\Config\WindowsServer` | `GameUserSettings.ini` and `Game.ini` |
| `<server folder>\ShooterGame\Saved\Logs` | `ShooterGame.log` and crash reports |
| `<server folder>\ASCT-Backups` | Backups made by ASCT+ |

## 22. Troubleshooting

**ASCT+ won't open.** Install the .NET 9 *Desktop* Runtime (x64). If it still fails, check Windows Event Viewer → Application.

**A server stops while starting.** Click **Why did it crash?** on its Overview first: it reads the logs for you and
says what to do. Or open its **Log** tab. Common causes:
- *Mod server unreachable* or *mod is already being installed*: a mod download failed or is still
  running. Wait a minute and start again, or temporarily turn off the newest mod.
- *Ran out of memory / paging file too small*: the PC is out of memory. Increase the Windows paging file,
  close other programs, or run fewer servers at once.
- After an ARK update: run the Updater with **Validate game files**.

**Players can't see or join the server.** Check the game port is forwarded as **UDP** to the right PC,
the server says *Online*, and the client game is on the same version. In Windows Defender Firewall → Advanced
settings → Inbound Rules there should be an enabled **ARK SA - server name (ASCT+)** rule and no red (block) rule for
that server's `ArkAscendedServer.exe`; restarting the server from ASCT+ fixes both. In the
browser, players need *Unofficial* and *Show player servers*.

**ASCT+ shows no players (or "Can't read the player list") while people are on the server.** Another program on
the PC is probably using the RCON port. Many programs (Steam-related tools, other game servers) listen on
`127.0.0.1:27015`, which was ASCT+'s default RCON port before v0.9.2, and Windows then sends ASCT+ to that program
instead of ARK. Fix: the server's **Setup** tab **→ Admin & RCON → RCON port**, set `32330` (or any free port), save, and restart the
server. To check, run `netstat -ano | findstr :27015` in Command Prompt: more than one process ID listening means a conflict.

**The server crashed when I ran `slomo`.** ARK: Survival Ascended's server crashes when `slomo` is sent over RCON
(from any RCON tool). Since v0.9.4 ASCT+ refuses to send it. Run it in game instead: open the console (**Tab**), type
`enablecheats <admin password>`, then `admincheat slomo 1`. The admin password is in **Game Settings**.

**Messages to players show in chat, not in the middle of the screen.** That's how ARK: Survival Ascended shows
messages sent from ASCT+, the phone app or Discord, including `Broadcast`. The message of the day can't be pushed to
players who are already online; change it with `SetMessageOfTheDay <text>` and players see it when they join.

**Every message to players showed twice.** Versions before v0.9.4 sent both `Broadcast` and `ServerChat`, and ASA
shows both in chat. Update ASCT+.

**Console says "Server received, but no response".** That's normal for commands that don't reply. If
no command works, check RCON is on and the admin password is set.

**The phone app shows "Can't reach your PC".** Check that Tailscale is connected on the phone and the
PC, the PC is awake, ASCT+ is running, and the phone app is turned on in Settings.

**"The update couldn't be installed ... being used by another process".** Exit ASCT+ (tray icon → **Exit ASCT**),
open it again from its normal shortcut and click **Update** again. This only happens when updating from v0.9.3 or
older; v0.9.4 fixes it.

**Live rates don't change anything in game.** Check that the server was restarted after you turned live rates on,
that ASCT+ is running, and that RCON is on so changes apply straight away (otherwise wait for the next world save).
Look in **Activity** for a "Live rates" message. If it says the port couldn't be used, another program is using
port 27080.

**I cleared a live rate but the server still uses it.** A cleared box isn't sent to the server, so the server keeps
the last value until it restarts. Type your normal value back in and click **Save live rates** to undo it live.

**An extra launch argument isn't working.** Check it's ticked **On**, that **Write the launch arguments myself**
isn't ticked under **Setup → Advanced**, and that you restarted the server after saving. The **Launch arguments** box shows
exactly what the server starts with.

**My server keeps starting again after I close it.** That's crash recovery. Untick **Restart automatically if it
crashes** in **Setup → Restarts & Updates**, or stop the server from ASCT+ instead of closing its window.

**Daily restart didn't happen.** ASCT+ must be running at that time (open or in the tray), and the PC must be awake.

## 23. FAQ

**Do my servers stop if I close ASCT+?** No. Closing or exiting ASCT+ never stops servers.

**Does ASCT+ cost anything?** No. It's free and open source under the GPLv3. Donations are optional.

**Can I run ASCT+ on a rented Windows server/VPS?** Yes, the same way as on a home PC.

**Is ASCT+ Mobile a store app?** No, it's a web app you add to your home screen. It needs no account and no store.

**Can I host for console players?** Yes. In Setup → Network & Players, keep Xbox and PlayStation ticked
under "Who can join". With all four platforms ticked everyone can join, and the launch line says `-ServerPlatform=ALL`. Untick a platform to keep
it out, for example only Xbox and PS5, or PC (Steam) only. ASCT+ then adds `-ServerPlatform=` to the launch line.

**Does ASCT+ collect my data?** No. See [NOTICE.md](../NOTICE.md#network-services) for the few services it contacts.

## 24. Staying safe and legal

- **Never share `ASCTGlobalConfig.json`** or post it in an issue: it has your passwords, phone app key and bot token.
- **Only forward game ports (UDP).** Keep RCON, the phone app and Remote Desktop private. Use Tailscale for remote access.
- **Back up** your saves somewhere outside the PC from time to time.
- **Follow the game's rules.** You're responsible for following the ARK: Survival Ascended terms for
  hosting unofficial servers, the terms of the mods you use, and the privacy laws that apply to the
  player data your server shows (player names and IDs). Don't publish other people's player data.
- **Download ASCT+ only from the official repository**, or build it yourself.
- ASCT+ is **unofficial** and comes with **no warranty**. See [DISCLAIMER.md](../DISCLAIMER.md) and [LICENSE](../LICENSE).

---

*ASCT+ is free. If it helps you, you can support development on Patreon: https://www.patreon.com/DracoMDNT*

*ASCT+ is a modified version of the ARK Server Creation Tool by Ragonz, licensed under the GNU GPLv3.
ARK: Survival Ascended is a trademark of Studio Wildcard. ASCT+ is not affiliated with or endorsed by Studio Wildcard.*
