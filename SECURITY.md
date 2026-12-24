# Security

## Keep these private

`ASCTGlobalConfig.json` (in `%AppData%\ASCTPlus`; next to the exe in v0.9.1 and older) contains your server admin
passwords, the ASCT+ Mobile password and session key, your Discord bot token and your
CurseForge API key. **Never** upload it, commit it, paste it in an issue, or send it to anyone.
When you report a bug, attach logs only, and check them for passwords first.

If one of these leaks:
- **Discord bot token**: reset it in the Discord Developer Portal (Bot → Reset Token) and paste the new one into ASCT+ Settings.
- **ASCT+ Mobile password**: change it in ASCT+ Settings → Phone app. That logs out every phone.
- **Admin password**: change `ServerAdminPassword` and restart the server.
- **CurseForge key**: delete it in the CurseForge console and create a new one.

## ASCT+ Mobile (the phone app and web page)

- It is a small web server on your PC (port 8080 by default) protected by a password, a
  signed login cookie and a lockout after 5 wrong passwords.
- It uses plain HTTP, so **only use it over [Tailscale](https://tailscale.com) or your own home Wi-Fi.**
  Keep **"Only allow Tailscale and home network"** turned on (default).
- **Never port-forward the phone app port, the RCON ports, or Remote Desktop** on your router.
  Only the game ports (UDP) need forwarding.
- Passwords in GameUserSettings.ini are never sent to the phone: they show as `********` and
  are kept when you save.

## Running as administrator

ASCT+ asks for administrator rights because it creates Windows Firewall rules and starts,
watches and stops the server processes. Only download it from this repository's Releases
or build it yourself from source.

## Reporting a vulnerability

Please don't open a public issue for security problems. Use GitHub's
**Security → Report a vulnerability** (private advisory) on this repository instead.
We'll reply as soon as we can. Thanks for helping keep server hosts safe.
