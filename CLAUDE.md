# CLAUDE.md

Lee primero `AGENTS.md` (reglas compartidas). Este archivo solo añade lo específico de Claude Code.

- Rol: agente de implementación principal. Codex revisa; no auto-apruebes tu propio trabajo de seguridad.
- Planifica antes de editar en cambios que toquen `RequestGate.cs`, `Lan.cs`, `Program.cs`, `ApprovalStore.cs` o `AndroidManifest.xml`.
- Usa `git` en ramas de `develop`; nunca commitees en `main`; no hagas push sin permiso.
- Responde y documenta en español; código, identificadores y commits en inglés.
- Contexto: `docs/custom/ARCHITECTURE.md`, `SECURITY.md`, `ROADMAP.md`, `DECISIONS.md`, `HARDWARE.md`, `HANDOFF.md`.
- No leas ni imprimas tokens, claves LAN/USB ni `config` real del agente. Usa fixtures redactadas.
- Contexto de la migración y procedencia de la base: `docs/custom/MIGRATION-ORVEX.md`.
