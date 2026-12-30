# AGENTS.md — reglas compartidas de ORVEX

Fuente única de reglas para Claude Code (implementación) y Codex (revisión independiente y validación de seguridad).

## Contexto
- Repositorio: AVL05/ORVEX, con historial Git independiente. PhoneBox es la base tecnológica. Ver la guía de migración en docs/custom/MIGRATION-ORVEX.md.
- Licencia MIT original y avisos de terceros se conservan. No eliminar `LICENSE` ni `THIRD-PARTY-NOTICES.txt`.
- Objetivo: panel personal en Galaxy Tab A SM-T580 (LineageOS 19.1) para un PC Windows 11.
- Documentación upstream: `docs/DEVELOPMENT.md`, `docs/RELEASING.md`, `SECURITY.md`. No duplicarla; ver `docs/custom/`.

## Ramas
- `main`: canal estable. Promociona desde `develop` solo con autorización explícita y una base aprobada.
- `develop`: rama principal de desarrollo de ORVEX.
- Ramas de trabajo: `feat/*`, `sec/*`, `fix/*` desde `develop`. Separar PR de seguridad, integración y presentación.
- Prohibido push, merge, publicar o desplegar sin autorización explícita de Alex.

## Reglas de seguridad del piloto (obligatorias)
1. Administración solo local (loopback). Nada expuesto a Internet; no publicar el puerto 8765 ni usar proxies inversos.
2. Mínimo privilegio. Agente como usuario estándar. Sin permisos Android opcionales (depuración inalámbrica, instalación de APK, contactos, micrófono, escucha de notificaciones, portapapeles, arranque).
3. Monitorización de sesiones de IA en solo lectura.
4. Aprobación remota solo mediante el mecanismo específico de la fase 13B (D-13B): desactivada por defecto, interruptor local, permiso por dispositivo, «aprobar una vez»/«rechazar» de una solicitud real y vigente, nunca «siempre»; lo que no se pueda mostrar entero y con seguridad se decide en el PC.
5. Sin ejecución arbitraria de comandos desde la tablet (widgets de comando, macros, shortcuts con shell deshabilitados en el perfil piloto). Única excepción (D-14): el Deck de pulsaciones fijas definidas en el agente, desactivado por defecto.
6. Sin acceso innecesario a credenciales (cuotas OAuth desactivadas salvo decisión registrada en `DECISIONS.md`).
7. Ningún secreto en Git (tokens, claves LAN/USB, keystores, perfiles exportados con credenciales).
8. Procedencia verificada de todo artefacto antes de instalarlo.
9. Un control oculto en la UI NO es un límite de seguridad: toda restricción se aplica en `RequestGate`/`Lan`/API del agente y se prueba con pruebas negativas.

## Flujo de trabajo
- Claude Code (agente principal) implementa y orquesta. Codex revisa solo bajo petición (ver Verificación).
- Cambios pequeños, preservando la arquitectura upstream y las dependencias existentes. Sin widgets o rediseños fuera de la fase aprobada.
- Antes de instalar dependencias globales, ejecutar scripts de instalación upstream o binarios no verificados: pedir autorización.
- Distinguir hechos verificados de suposiciones. Informes y documentación concisos, en español. No crear documentación redundante.
- Actualizar `docs/custom/HANDOFF.md` al terminar cada fase.

## Operaciones del propietario (no las ejecuta el agente)
`git pull/fetch/push`, administración remota de GitHub, instalar APK, reemplazar el agente de Windows instalado, firewall, configuración de Windows, reinicios, router. El agente entrega los comandos PowerShell exactos. Sí están autorizados: edición local, pruebas focalizadas, compilaciones y commits locales en `develop`/ramas de trabajo. Nunca push ni merge sin autorización.

## Especialistas opcionales (`.claude/agents/`)
Máximo tres, modelo Sonnet, **nunca se invocan automáticamente**: `windows-engineer` (.NET, C#, APIs de Windows), `android-engineer` (Kotlin, ciclo de vida, WebView, recursos), `security-engineer` (autenticación, autorización, TLS, operaciones sensibles). Sin equipos ni enjambres de agentes, ni agentes para Git, documentación, planificación o pruebas.

| Nivel | Alcance | Quién |
| --- | --- | --- |
| 0 | Comandos rutinarios y configuración | El propietario |
| 1 | Cambios pequeños | Agente principal |
| 2 | Funcionalidad completa | Agente principal; un especialista si se justifica |
| 3 | Arquitectura compleja o seguridad sensible | Especialista relevante si es necesario |

## Verificación por riesgo
- Pruebas focalizadas sobre lo cambiado y las fronteras de seguridad afectadas; suite completa solo si está justificada. No repetir compilaciones sin cambios de fuente relevantes.
- Revisión independiente de Codex solo ante un riesgo material sin resolver o a petición del propietario; no es obligatoria tras cada implementación.
- Si cambia `RequestGate.cs`, `Lan.cs`, `Program.cs`, `ApprovalStore.cs` o `AndroidManifest.xml`: planificar antes y añadir pruebas negativas.

## Uso eficiente
Grep antes de leer ficheros grandes; leer solo la documentación necesaria; no releer ficheros sin cambios; limitar la salida de herramientas; agrupar cambios; no pedir aprobación para decisiones rutinarias; parar al cumplir los criterios de aceptación. Nunca sacrificar corrección ni seguridad por ahorrar uso.

## Comandos oficiales (no ejecutados sin aprobación)
Ver `docs/DEVELOPMENT.md`: `dotnet test agent/PhoneBox.Agent.Tests`, `cd android && ./gradlew lintDebug assembleDebug testDebugUnitTest`, `python tools/check-release.py`, `cd tools/ui-tests && npm ci && npx playwright test`.
