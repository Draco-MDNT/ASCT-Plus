# Notices

## Modified version of ASCT

ASCT+ is a **modified version** of the *ARK Server Creation Tool* (ASCT),
https://github.com/Ragonz/Ark-Server-Creation-Tool, by Ragonz and contributors,
which is licensed under the GNU General Public License v3.0.

As required by section 5 of the GPLv3: this work was modified by the ASCT+ maintainers,
starting in December 2026. The changes are listed in [CHANGELOG.md](CHANGELOG.md) and can be
seen in this repository's history. ASCT+ as a whole is licensed under the GPLv3
([LICENSE](LICENSE)), and its complete source code is in this repository.

Copyright for the original ASCT code remains with its authors. Copyright for the
ASCT+ changes belongs to the ASCT+ contributors.

## Third-party components

| Component | Used for | License |
|---|---|---|
| [Discord.Net](https://github.com/discord-net/Discord.Net) | Optional Discord bot | MIT |
| [Newtonsoft.Json](https://www.newtonsoft.com/json) | Reading and writing settings | MIT (`ASA-Manager/Licenses`) |
| [WindowsFirewallHelper](https://github.com/falahati/WindowsFirewallHelper) | Creating firewall rules | MIT (`ASA-Manager/Licenses`) |
| [Inter](https://rsms.me/inter/) font by Rasmus Andersson | App typeface (bundled) | SIL Open Font License 1.1 (`ASA-Manager/Licenses`) |
| [DepotDownloader](https://github.com/SteamRE/DepotDownloader) | Downloading the ARK server files from Steam. **Not bundled**: downloaded by ASCT+ from its official GitHub release the first time it's needed | GPL-2.0 |

NuGet packages pulled in by Discord.Net (System.Reactive, System.Linq.Async and others) are
under the MIT license.

## Network services

ASCT+ sends no telemetry or analytics. It only contacts:

| Service | When | What is sent |
|---|---|---|
| Steam (through DepotDownloader) | Installing or updating server files | Anonymous download of the public ARK dedicated server (app 2430930) |
| api.steamcmd.net | Checking whether an ARK update is out | A request for public app info, no personal data |
| api.github.com / github.com | Checking for and downloading ASCT+ updates and DepotDownloader | A normal web request |
| api.curseforge.com | Only if you enter your own CurseForge API key, to look up mod names | The mod IDs and your key |
| Discord | Only if you turn on the Discord bot | What the bot needs to answer commands and post notices |
| Windows notifications / firewall | Local only | Nothing leaves your PC |

ASCT+ Mobile is served by your own PC. Nothing goes through any server run by the ASCT+ maintainers.

## Trademarks

"ARK", "ARK: Survival Ascended" and "ARK: Survival Evolved" are trademarks of Studio Wildcard.
Map names are used only to identify the official maps a server runs. "Steam" is a trademark of
Valve Corporation. "CurseForge" is a trademark of Overwolf. "Discord" is a trademark of Discord Inc.
"Tailscale" is a trademark of Tailscale Inc. Their use here does not imply any affiliation or endorsement.
