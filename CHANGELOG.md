# Changelog

## 1.0.0 — 2026-12-30

Primera versión pública de ORVEX, derivada de PhoneBox 0.10.14 (ver atribución en el README).

### ORVEX

- Home: a month calendar widget that runs entirely on the tablet.
- Deck: a sixth section with fixed shortcut buttons for Photoshop, Premiere Pro, VS Code, the browser, Discord and gaming. Off by default; the combinations are compiled into the agent and an application's buttons only work while it is in front.
- Multimedia: switch the Windows audio output from the tablet.
- Alerts: a sound when an agent finishes or needs you, and a warning when the GPU stays at 85 °C or more.
- Claude Code approvals from the tablet for terminal commands that can be shown whole. Off by default, behind three switches on the PC and a per-device permission.
- Fixes: no widget cuts its content at any size, the Multimedia columns no longer overlap, the Gaming chart has a legend, and times and Spanish labels are consistent.
- Identity: ORVEX has its own names throughout: `ORVEX.exe`, `%LOCALAPPDATA%\ORVEX`, `%APPDATA%\ORVEX`, Android package `io.github.avl05.orvex` and `ORVEX-Setup.exe`.
- Upgrading: settings and keys of an earlier Windows install are copied on first start; originals are kept. Wi-Fi tablets are not: they pair again. The Android app is a new package, so it is paired and laid out again. See [docs/custom/IDENTITY.md](docs/custom/IDENTITY.md).
- Fixes: switching command approvals off now cancels a command already waiting on the tablet; reinstalling the same version with `Install-Orvex.ps1` keeps the previous agent for `-Rollback`.
- Fixes: the page overview is reachable again under the ORVEX header, Home names session changes in the panel language and never shows a cut session row.
- Fixes: dragging a volume slider no longer turns the page and its fill follows the value; controls the tablet may not use appear disabled; pairing always starts with every permission unticked; the firewall check looks for a rule for this program; recent activity survives an agent restart and is never cut; permission requests are told in the panel language.

- Security: local administration on the agent now requires the same Windows user; remote approvals stay off unless the owner switches them on; device revocations survive storage failures.
- Performance: the agent caches the counted network adapters and queries processes without exceptions; the panel keeps hardware widget nodes between updates.
- Android: minimal-privilege variant (`release` and `-Porvex.minimal=true`); release builds are no longer signed with the debug key.
- Windows: per-user ORVEX package with verified install, rollback and uninstall (`tools/make-orvex-package.ps1`).
- Fixes: two untranslated Spanish strings and a clipped activity row.

Las versiones anteriores pertenecen al proyecto original: [historial](docs/history/CHANGELOG-upstream.md).
