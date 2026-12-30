# CLAUDE.md

@AGENTS.md

Solo lo específico de Claude Code:

- Rol: agente principal de implementación y orquestación. No auto-apruebes tu propio trabajo de seguridad: documenta el riesgo residual y deja la revisión de Codex al propietario.
- Planifica antes de editar en cambios que toquen `RequestGate.cs`, `Lan.cs`, `Program.cs`, `ApprovalStore.cs` o `AndroidManifest.xml`.
- Usa `git` en ramas de `develop`; nunca commitees en `main`; no hagas push sin permiso.
- Responde y documenta en español; código, identificadores y commits en inglés.
- Contexto bajo demanda (lee solo lo necesario): `docs/custom/ARCHITECTURE.md`, `SECURITY.md`, `ROADMAP.md`, `HARDWARE.md`, `HANDOFF.md`, `IDENTITY.md`, `DESIGN-SYSTEM-ORVEX.md`; decisiones pasadas en `docs/history/DECISIONS.md`.
- No leas ni imprimas tokens, claves LAN/USB ni `config` real del agente. Usa fixtures redactadas.
