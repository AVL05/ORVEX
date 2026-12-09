# AGENTS.md — reglas compartidas de ORVEX

Fuente única de reglas para Claude Code (implementación) y Codex (revisión independiente y validación de seguridad).

## Contexto
- Repositorio: AVL05/ORVEX, con historial Git independiente. PhoneBox es la base tecnológica. Ver la guía de migración en docs/custom/MIGRATION-ORVEX.md.
- Licencia MIT original y avisos de terceros se conservan. No eliminar `LICENSE` ni `THIRD-PARTY-NOTICES.txt`.
- Objetivo: panel personal en Galaxy Tab A SM-T580 (LineageOS 19.1) para un PC Windows 11.
- Documentación upstream: `docs/DEVELOPMENT.md`, `docs/RELEASING.md`, `SECURITY.md`. No duplicarla; ver `docs/custom/`.

## Ramas
- `main`: canal estable. Promociona desde `develop` solo con autorización explícita y una base aprobada.
- `develop`: rama principal de desarrollo de ORVEX y base de fase 11.
- Ramas de trabajo: `feat/*`, `sec/*`, `fix/*` desde `develop`. Separar PR de seguridad, integración y presentación.
- Prohibido push, merge, publicar o desplegar sin autorización explícita de Alex.

## Reglas de seguridad del piloto (obligatorias)
1. Administración solo local (loopback). Nada expuesto a Internet; no publicar el puerto 8765 ni usar proxies inversos.
2. Mínimo privilegio. Agente como usuario estándar. Sin permisos Android opcionales (depuración inalámbrica, instalación de APK, contactos, micrófono, escucha de notificaciones, portapapeles, arranque).
3. Monitorización de sesiones de IA en solo lectura.
4. Sin aprobación ni rechazo remoto de permisos. Las decisiones de Claude Code/Codex se toman en el PC.
5. Sin ejecución arbitraria de comandos desde la tablet (widgets de comando, macros, shortcuts con shell deshabilitados en el perfil piloto).
6. Sin acceso innecesario a credenciales (cuotas OAuth desactivadas salvo decisión registrada en `DECISIONS.md`).
7. Ningún secreto en Git (tokens, claves LAN/USB, keystores, perfiles exportados con credenciales).
8. Procedencia verificada de todo artefacto antes de instalarlo.
9. Un control oculto en la UI NO es un límite de seguridad: toda restricción se aplica en `RequestGate`/`Lan`/API del agente y se prueba con pruebas negativas.

## Flujo de trabajo
- Cambios pequeños, preservando la arquitectura upstream. Sin rediseño de UI ni widgets nuevos salvo fase aprobada.
- Antes de instalar dependencias globales, ejecutar scripts de instalación upstream o binarios no verificados: pedir autorización.
- Distinguir hechos verificados de suposiciones en informes.
- Claude Code implementa; Codex revisa el mismo SHA por separado, con fixtures redactadas.
- Actualizar `docs/custom/HANDOFF.md` al terminar cada fase.

## Comandos oficiales (no ejecutados sin aprobación)
Ver `docs/DEVELOPMENT.md`: `dotnet test agent/PhoneBox.Agent.Tests`, `cd android && ./gradlew lintDebug assembleDebug testDebugUnitTest`, `python tools/check-release.py`, `cd tools/ui-tests && npm ci && npx playwright test`.
