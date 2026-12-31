# Handoff de ORVEX

## 1.0.0 · Deck, salida de audio, avisos y aprobaciones opcionales (2026-12-30)

- Nuevo (D-14): sección Deck, cambio de salida de audio, avisos sonoros y de GPU caliente, y aprobación opcional de comandos de Claude Code. Temporizador retirado.
- Requiere agente y APK nuevos; con el agente anterior el Deck se muestra como no disponible.
- Activación (propietario, en `/jarvis`): «Deck por aplicación»; para aprobaciones, los dos interruptores e instalar el gancho; en tablets Wi-Fi, permisos «Deck» y «Aprobaciones». Discord: asignar Ctrl+Alt+Mayús+F9/F10/F11.
- Sin verificar: respuesta real de Claude Code a una aprobación desde la tablet, sonido en la SM-T580 y pulsaciones en Photoshop, Premiere y Discord.
- Pendiente: revisión independiente de Codex de D-14 antes de publicar la release.

## 1.0.0 · Preparación de la primera versión pública (2026-12-30)

- Versión 1.0.0 (`versionCode` 69), nombre e icono ORVEX en interfaz y ejecutable, instalador `packaging/orvex/ORVEX.iss`, scripts de firma del APK, README público y capturas de demostración.
- Corregido durante la validación: botón de conexión tapado por la cabecera, actividad reciente sin traducir o vacía y fila de sesión cortada.
- Validado en la SM-T580: V03, V05 y V06 en «USB preferido» y «Wi-Fi preferido». Pendiente el resto de la matriz, incluido «Automático».
- Falta para publicar (propietario): crear la clave Android, autorizar la promoción a `main` y la release.

## 1.0 · Fase 01: línea base y validación física (2026-12-29, en curso)

- **Hecho:** candidato `91b779a` compilado (agente Release y APK `debug`, misma firma que la instalada) en `%USERPROFILE%\PhoneBox-pilot-artifacts\10-01-91b779a\`, con copia de la APK y el agente instalados. Candidato instalado por el propietario y verificado por hash; V01–V03 superadas. Línea base del agente y de la tablet por USB en [PERFORMANCE-1.0.md](PERFORMANCE-1.0.md) (**CONDITIONAL GO**).
- **Pendiente:** resto de [VALIDATION-1.0.md](../custom/VALIDATION-1.0.md), Wi-Fi, widgets, 8 h, energía y juego. El candidato queda instalado; reversión con `Install-Candidate.ps1 -Rollback`.
- Aprobaciones remotas desactivadas; auditoría independiente de Codex pendiente.

## Fase 00B · Endurecimiento técnico y CI (2026-12-29)

- **Validaciones reparadas:** `check-release.py` (identidad ORVEX), comprobaciones Kotlin (`test-agent-stream.py`, `test-bridge-checks.py`); los scripts Unix se omiten en Windows y se ejecutan en la CI de Linux.
- **Warnings:** el agente compila sin avisos. Quedan avisos de analizadores en el proyecto de pruebas.
- **Pruebas intermitentes:** eran carreras en las propias pruebas (nivel aleatorio de la demo, cola de valores, selector de idioma antes de cargar) y colisiones de puertos en los fixtures de Kestrel.
- **13B.2:** auditoría interna y tres correcciones en [SECURITY.md](../custom/SECURITY.md). Las aprobaciones siguen desactivadas.
- **ADB:** el agente solo arranca un servidor si Windows ve un dispositivo ADB; nunca reinicia ni mata uno existente.
- **CI:** `.github/workflows/ci.yml` en `develop` y en PR a `main`. No publica ni firma nada.
- **Pendiente:** revisión independiente de Codex, validación física en la tablet y variante Android sin permisos opcionales.

## Fase 00 · Limpieza y sincronización (2026-12-29)

Sin cambios funcionales, sin instalar ni activar nada. Punto de recuperación local fuera del repositorio: `..\ORVEX-recovery-2026-12-29` (bundle de todas las refs, `.claude/agents`, `.wrongstack` y la APK debug anterior).

**Cambios:** test de `adb` aislado (arrancaba un `adb.exe` real si había Android SDK y dejaba procesos huérfanos); lint Android en verde (cadenas `wl_*` solo en/es); Pillow 13.0.0 en la herramienta de marca (recursos idénticos byte a byte); `.gitignore` cubre claves privadas y binarios; documentación al día.

**Verificación:** .NET Release 6260/6260; Android `lintDebug`, `assembleDebug`, 86 tests OK; `verify.py` de marca OK (199 ficheros); NuGet y npm sin vulnerabilidades conocidas. Playwright 1533/1584 con 6 workers y el equipo cargado; de las 51 fallidas, 50 pasan con 2 workers. `deck-meter-scale.spec.js:29` es intermitente (nivel animado de la demo).

**Fallos preexistentes, sin corregir:**
- `check-release.py`: espera el catálogo y los enlaces del README de PhoneBox.
- `test-agent-stream.py` y `test-bridge-checks.py`: no compilan; su lista de fuentes no incluye tipos de la fase 11 (`TransportPref`).
- `test-unix-*.py`: no ejecutables de forma válida en Windows.
- Warnings de compilación .NET (`CS0649`, `CS8604`, `xUnit1031`).
- No hay `.github/workflows`.

**Pendiente:** validación física en la SM-T580 (Wi-Fi, USB, fases 11–13B) y los instrumented tests de Android; revisión de seguridad de 13B.2.

## Historial independiente · 2026-12-09

- Continúa la fase 11 desde develop. Ambas ramas parten del mismo commit inicial, con el piloto funcional 09 y el prototipo 10B. La rama main queda reservada al futuro canal estable.
- El [paquete de marca](../../assets/brand/BRAND-GUIDELINES.md) y la [guía de integración](MIGRATION-ORVEX.md) están preparados para revisión visual. La última instalación documentada sigue siendo la APK 09 y el agente 09C.
- El primer push queda pendiente de autorización. Las entradas siguientes documentan el piloto anterior y contienen referencias históricas que se consultan en el repositorio de origen o en la copia de seguridad.

## 13B.2 · Cierre de bloqueos de aprobaciones (2026-12-09) — construido, sin instalar ni activar

Sin GO físico. Resuelve el NO-GO de la revisión de 13B.1 (commit de referencia `e99d538`). Detalle y límites en `SECURITY.md` (13B.2).

| Bloqueo | Corrección | Código | Pruebas |
| --- | --- | --- | --- |
| Política demasiado amplia (Read, Bash genérico, Codex) | `Read` delegado; Codex informativo; Bash solo por lista cerrada de operaciones completas | `PilotApprovalPolicy.cs` | `PilotApprovalCoreTests` (lista, rechazos, Read, Codex, segundo plano) |
| Revocación USB tras leer el POST; consumo atómico; presencia | Credencial revalidada tras el cuerpo y dentro de la sección crítica; caducidad releída tras autorizar; presencia por canal, no por POST | `PilotApi.cs` (`ChannelFor`, `Touch`, `Decide`), `PilotApprovals.cs` | `PilotApprovalRoutesTests` (USB/Wi-Fi con cuerpo lento, dos dispositivos, presencia, reloj), `PilotApprovalCoreTests` (caducidad durante autorización, cancelación concurrente) |
| Ganchos ajenos, temporales, concurrencia | Propio = ruta canónica + argumentos exactos; temporal único; cerrojo por fichero | `PilotHooks.cs` | `PilotHooksInstallTests` (ajenos con mismo nombre, 24 operaciones concurrentes) |

Operaciones que admite cada producto: **Claude Code**, solo `Bash` con las órdenes de la lista (git status/log/branch --show-current/rev-parse, --version de git/node/dotnet/python/npm, pwd, whoami, hostname, ls, dir); todo lo demás, en su aviso original. **Codex**: ninguna (informativo). Limitaciones: `git` puede ejecutar programas de la configuración del repositorio; sin confirmación del producto; el ejecutable del agente está en ruta escribible por el usuario; tras mover el agente hay que quitar el gancho antes. Pruebas: 285/285 en los grupos afectados; no se ejecutaron DailyOperation, AdbLifecycle ni pruebas de interfaz (sin cambios de interfaz). Instalación y rollback: como en 13B.1 (botones de `/jarvis`, copia `*.orvex-*.bak`).

## 13B.1 · Corrección de seguridad de las aprobaciones (2026-12-09) — construido, sin instalar ni activar

Sustituye la arquitectura de 13B (ganchos HTTP por curl, `ApprovalStore`) tras el NO-GO de la revisión independiente sobre `1176f19`/`b6297fa`. **Sin GO**: falta revisión independiente y validación física. No se instaló nada, no se activaron ganchos ni aprobaciones y no se tocó la configuración de Claude Code ni Codex.

| Hallazgo | Corrección | Código | Pruebas | Límite pendiente |
| --- | --- | --- | --- | --- |
| P1 · origen no autenticado (loopback implícito, coincidencias parciales de Codex) | Tubería con nombre de usuario actual; cliente = ejecutable del agente verificado en ambos extremos; sesión ligada por árbol de procesos (Claude: PID de sesión; Codex: `codex.exe` del paquete de la Tienda + id de hilo exacto); sesiones inactivas y no verificables se delegan; cancelación ligada a la conexión | `PilotHookChannel.cs`, `PilotHookIdentity.cs` | `PilotHookChannelTests`, `PilotApprovalCoreTests` (identidad) | Un proceso hostil del mismo usuario no se puede excluir (documentado); Codex sin PID por hilo; Codex CLI fuera de la Tienda queda informativo |
| P1 · acción mostrada ≠ autorizada | Lista cerrada (Bash simple, Read en workspace); visible y digest de una sola estructura; cwd y todos los parámetros mostrados; el resto, delegado | `PilotApprovals.cs` (`ApprovalSpec`), `PilotApprovalPolicy.cs` | `PilotApprovalCoreTests` (esquemas, digest) | Los esquemas reales de Codex no se han visto en vivo: si difieren, se delega |
| P1 · autorización/revocación/concurrencia | Decisión atómica con autorización releída en la sección crítica; barrido 1 s y cierre por lectura sin tablet autorizada; estados sent/unconfirmed/expired/cancelled/delegated; nunca «confirmada» ni «resuelta en el PC» | `PilotApprovals.cs`, `PilotApi.cs` (`Decide`, `Approvals`), UI `jarvis.js`/`jarvis-shell.js`/`main.js` | `PilotApprovalCoreTests`, `PilotApprovalRoutesTests` (USB y Wi-Fi reales) | Sin evidencia oficial para confirmar el resultado (PermissionRequest sin `tool_use_id`) |
| P1 · cliente del gancho (curl.exe por PATH) | Cliente propio sin red, sin curl/proxy, que reduce el evento y no escribe nada; sin Stop/PostToolUse | `OrvexHookClient` en `PilotHookChannel.cs`, `Program.cs` | `PilotHookChannelTests` (reducción, impostor) | Ejecutable en ruta escribible por el usuario |
| P2 · instalación/retirada | Entrada propia por forma exacta, solo `PermissionRequest`, idempotente, selectiva, copia previa y detección de cambios concurrentes; rutas `/api/claude|codex/hook` del upstream desactivadas en el piloto | `PilotHooks.cs`, `JarvisLocal.cs` (`/api/jarvis/hooks`), `Program.cs` | `PilotHooksInstallTests` | Ventana de milisegundos entre la última comprobación y el reemplazo |

Pruebas: 258/258 en los grupos `PilotApproval*`, `PilotHook*`, `PilotProfile`, `PilotApiWiring`, `PilotIdentity`, `Wireless*`, `ApprovalStore`, `ClaudeHook`, `CodexHook`; Playwright de Agentes/13A/13B verde. **No** se ejecutaron `DailyOperation`, `AdbLifecycle` ni pruebas con servidores ADB reales; el servidor 5037 no se tocó (el servidor extra de 13B ya no existe).

Activación (si se aprueba, la hace el propietario): instalar agente y APK nuevos; `/jarvis › Aprobaciones remotas`: interruptor global (+ USB o permiso «Aprobaciones» del dispositivo); instalar el gancho de Claude Code y/o de Codex con sus botones (Codex pedirá confiar el gancho); probar con `git status` desde una sesión activa. Retirada: botones «Quitar», interruptores apagados, o restaurar la copia `.orvex-*.bak`.

## 13B · Aprobaciones y notificaciones (2026-12-09) — construido, sin instalar ni activar

- **Viabilidad (versiones instaladas: Claude Code 2.1.337 con app de escritorio, Codex CLI 0.173 / Codex Desktop 0.174):** *observar y responder* con el mecanismo oficial de ganchos `PermissionRequest` en ambos (Claude Code: `~/.claude/settings.json`; Codex: `hooks.json`, con revisión de confianza la primera vez). Ninguno tiene el gancho instalado todavía (comprobado, sin leer su contenido). Preguntas (`AskUserQuestion`) y cambios de archivos: solo informativos/PC. Sin simulación de teclado, sin bases de datos ni transcripciones.
- **Arquitectura:** el gancho (ya existente en el agente) llega a `ClaudeHook`/`CodexHook` → `ApprovalStore`. En el perfil piloto la tarjeta solo se ofrece si: interruptor global activo, una tablet con permiso consultó en los últimos 5 s, hay una sesión viva con ese `session_id` y la acción cabe entera (Bash, lecturas, web, MCP ≤800 caracteres, sin patrones de credenciales). La tablet recibe las solicitudes en el marco `work` (SSE, ≤1 s) y responde con `POST /api/approvals/decide` (id + digest + allow/deny). Resultados (aprobada, rechazada, caducada, resuelta en el PC) en memoria, máx. 20, sin el comando.
- **Seguridad:** apagado por defecto; interruptor global + interruptor USB + permiso `approvals` por dispositivo Wi-Fi (necesario incluso para leer); un solo uso, caduca con la solicitud, se invalida al reiniciar o al resolverse en el PC (ganchos `continued`); nunca «siempre»; WorkBuddy/OpenCode/etc. nunca llegan a la tablet; `Lan.cs`, `RequestGate.cs`, `Program.cs` y `AndroidManifest.xml` sin cambios. Decisión D-13B en `DECISIONS.md`, sección en `SECURITY.md`, regla 4 de `AGENTS.md` actualizada.
- **UI:** Agentes (tarjetas con acción exacta, cuenta atrás, «Rechazar» / «Aprobar una vez»; si es de riesgo alto, doble toque; historial de las últimas 4), Inicio (aviso «N aprobaciones pendientes» que abre Agentes) y centro de notificaciones (solicitud nueva con aviso; desenlaces solo en el historial; respeta «No molestar»). `/jarvis`: sección «Aprobaciones remotas» (interruptores, instalar/quitar cada gancho) y casilla «Aprobaciones» por dispositivo.
- **Límites:** cambios de archivos (Edit/Write) y órdenes largas o con credenciales se aprueban en el PC (no se puede mostrar su contenido de forma segura); el gancho solo existe para sesiones iniciadas con él instalado/confiado; el id de sesión de Codex se asocia por el sufijo del nombre del rollout; con varias solicitudes simultáneas la lista crece y desplaza las sesiones (se puede desplazar).
- **Pruebas:** `PilotApprovalTests` (16 con casos: cerrado por defecto en todas las rutas, USB sin interruptor, sin clave, id/digest/«always»/cuerpo grande, repetición, resolución local, caducidad, reinicio, no ofrecido sin tablet/switch, lo que se queda en el PC, permisos por dispositivo) + `PilotProfile`/`PilotApiWiring`/`PilotIdentity`/`Wireless` 166/166; Playwright 36/36. Las pruebas de `PilotProfile` que pedían rechazar `GET /api/approvals` en la puerta se actualizaron: ahora lo decide `PilotApi` (403 sin interruptores).
- **Incidencia de pruebas:** los grupos `DailyOperation`/`AdbLifecycle`/`UsbLink`… de `dotnet test` **arrancan servidores ADB reales con puerto aleatorio** (causa más probable de los servidores extra de la 11C). Una ejecución mía de esta fase dejó uno (puerto 59210); no se cerró sin autorización. No volver a ejecutar esos grupos con la tablet conectada.
- **Artefactos** (`%USERPROFILE%\ORVEX-artifacts\13b-1176f19\`): agente SHA-256 `94720aef…82f2`, APK SHA-256 `d41252c7…90e6` (completos en `SHA256SUMS.txt`). Rollback: agente `13a-7102f23` (o `11b-4df82da`), APK `13a-7102f23`.

## 13A · Identificación real de agentes (2026-12-09) — construido, sin instalar

- **Fuentes (verificadas en esta máquina, solo estructura):** *Claude Code* (aplicación de escritorio, `entrypoint: claude-desktop`): `~/.claude/sessions/<pid>.json` trae `cwd`, `sessionId`, `name`/`nameSource`, `status`; el título real sale del nombre puesto por el usuario o de los registros `custom-title`/`ai-title` del final de `~/.claude/projects/<carpeta>/<sessionId>.jsonl` (ya existía; solo se leen esos dos registros). *Codex* (Codex Desktop, `originator: Codex Desktop`): el `rollout-*.jsonl` trae `cwd` en su primer registro, y el título real está en `~/.codex/session_index.jsonl` (`id`, `thread_name`, `updated_at`; gana la última entrada del `id`, que es el sufijo de 36 caracteres del nombre del rollout). Ambos productos usan almacenes distintos; no se usan formatos internos nuevos ni SQLite.
- **Cambios:** `Config.cs` (3 interruptores, apagados); `SessionMonitor` (`AgentSession.Cwd`, `CodexTitle`, `PilotSnapshot()`, títulos solo cuando el interruptor está activo, `Snapshot()` quita `Cwd` y títulos de Codex); `PilotApi` (proyecto/título/`dir`, `slot`/`siblings` estables por proyecto y `identity` en el marco de trabajo); `/jarvis` (sección y `POST /api/jarvis/identity`, solo local); UI: Agentes, Inicio y notificaciones usan `sessName`/`sessLabel` (proyecto, título, `#slot` si hay varias sesiones del mismo proyecto; «Sin título todavía» cuando los títulos están activos y no hay; carpeta en el detalle).
- **Sin cambios:** lectura por vigilancia ya existente (sin procesos ni sondeos nuevos), sin historial de conversaciones, sin IA/MCP, sin aprobaciones ni mensajes, sin nuevos permisos en rutas ni en dispositivos.
- **Logotipos:** no se encontró un recurso oficial redistribuible (Anthropic exige permiso escrito para su logotipo; OpenAI solo publica el logotipo de OpenAI). Se conservan los iconos provisionales (`CC`/`CX`, `✳`/`◎`); no se recreó ningún logotipo.
- **Pruebas:** `PilotIdentityTests` (8: apagado por defecto, cada interruptor abre solo lo suyo, ruta nunca absoluta, slots y ids de dos sesiones del mismo proyecto, control de caracteres/longitud, `identity`, títulos de Codex desde el índice sin contenido, `Snapshot` sin `Cwd`/título de Codex) + `PilotApiWiring`/`SessionDetails`/`DailyOperation` (138/138 en total); Playwright 35/35. Sin servidores ADB adicionales.
- **Validación local con sesiones reales (sin contenido):** 2 sesiones de Claude Code y 2 de Codex abiertas; las 4 con directorio, las 4 con título real (Claude por nombre/título propio, Codex por el índice).
- **Límites:** el id opaco de sesión es estable mientras el agente corre (cambia al reiniciarlo, por diseño); si el cwd es un worktree, el proyecto es el nombre de esa carpeta; una sesión sin título muestra el proyecto con «Sin título todavía»; CLI en WSL/otras carpetas de configuración de Claude no reciben título real; Codex requiere que el índice exista.
- **Artefactos** (`%USERPROFILE%\ORVEX-artifacts\13a-7102f23\`): `agent\PhoneBoxAgent.exe` SHA-256 `e7474ea2…34ef`, `apk\app-debug.apk` SHA-256 `b699cbbc…190d` (hashes completos en `SHA256SUMS.txt`). Rollback: agente `11b-4df82da`, APK `12-18c85ab`.

## 11C · Diagnóstico del «Sin conexión con el PC» por USB tras instalar la 11B (2026-12-09)
- **Causa raíz (demostrada, no es la UI ni TLS):** la tablet solo estaba en un servidor ADB efímero (`adb -L tcp:63582`, arrancado a las 18:56 por otra herramienta; hay además 53054 y 63421 sin dispositivos). El agente solo habla con el servidor de su puerto (5037), que mostraba `List of devices attached` vacío y ningún `reverse`. Sin dispositivo en 5037 el agente no lo identifica, no lee la clave USB de la app (proveedor `content://…usb/key`, solo por adb) ni escribe su huella; sin clave, el túnel responde **401** a todo (`https://127.0.0.1:52397/api/state` → 401 sin clave y con clave falsa; `http://127.0.0.1:8765/api/state` → 200). El panel interpreta ese 401 como «Sin conexión». Diagnóstico del agente: «Tablet over USB: not connected (0 device(s))». El `reverse` manual en 63582 solo enruta TCP; no da la clave. Un servidor ADB posee en exclusiva la interfaz USB de Windows, por eso 5037 dejó de verla.
- **Descartado:** regresión de la 11B (la UI solo usa `body.offline`, que ya existía; el APK 11 anterior funcionaba con el mismo agente); TLS (el túnel negocia y devuelve 401 de aplicación); el exe de adb (`%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe` existe y los cuatro servidores arrancaron de él). Nota: el diagnóstico dice «trusted adb.exe found: False» aunque ese fichero existe; apunta a un `pilotControls.adbPath` configurado hacia una ruta inexistente (no se leyó el config real). Solo afecta al autoarranque de un servidor cuando no hay ninguno.
- **Cambio de código (solo diagnóstico, sin cambiar seguridad):** `AdbReverse.NoPhoneState()` — si Windows lista un dispositivo USB ADB pero el servidor no, el estado dice que otro servidor ADB puede tenerlo (consulta a Windows como mucho cada 30 s). No detiene, arranca ni elige servidores. Pruebas: `AdbUnreachable|DailyOperation|UsbLink|PilotUsb` 125/125.
- **Resultado (recuperado sin recompilar ni reinstalar):** se cerraron, con PIDs y puertos reverificados, los servidores efímeros 53054, 63421, 63582, 54567 y 60888 (por `kill-server` de su puerto). Al reenchufar el cable, otro servidor efímero (54567) volvió a ganar la tablet y el 5037 no la recuperaba solo, así que se reinició el 5037 (`kill-server` + `start-server` con el `adb.exe` del SDK, autorizado). Resultado: el 5037 lista la tablet, el agente reconecta (instancia 2), crea el `reverse` (no-rebind) y lee la clave; el diagnóstico dice «connected (1 device(s))». La tablet (captura por ADB) muestra «En línea · USB» con CPU/GPU/RAM/VRAM, red y agentes reales (alias «Project N»). Túnel sin clave sigue en 401 (garantías intactas).
- **`adb.exe` del SDK:** existe (`Test-Path` True, 07/12); el «False» anterior no se reprodujo.
- **Origen de los servidores extra:** sin registros; solo una coincidencia temporal con mis ejecuciones de `dotnet test` (18:56, 19:39, 19:40). No probado. Si reaparecen, comprobar `Get-CimInstance Win32_Process -Filter "Name='adb.exe'"` (los extra se ven como `-L tcp:<puerto>` distinto de 5037) antes de enchufar la tablet.
- **Defecto de la 11B detectado (pendiente, sin corregir):** el logotipo de la cabecera sale roto en la tablet: `MainActivity.kt` bloquea las respuestas `image/svg+xml` que no son documento principal (`DOCUMENT_TYPES`), y la marca se sirve como SVG. Arreglo mínimo: usar PNG para la cabecera y el reloj sin conexión (la marca trae PNG), sin tocar esa política de seguridad.
- **11D · Logotipo (APK `11d-b7bfc49`):** cabecera y reloj sin conexión usan los PNG existentes (`orvex-logo-horizontal-dark.png` y `orvex-logo-stacked-dark.png`, 1600 px, RGBA, sin recoloreado; el reloj se atenúa con CSS a escala de grises, como indica la guía). Se eliminaron los SVG de marca del panel (cabecera, reloj, navegación y favicon SVG; queda `favicon.ico`); no queda ninguna otra referencia SVG de marca. `DOCUMENT_TYPES` y la política del WebView no se tocaron. Playwright: prueba nueva de que las imágenes cargan + 6 de navegación/conexión/reloj. Artefacto: `%USERPROFILE%\ORVEX-artifacts\11d-b7bfc49\apk\app-debug.apk` (el agente no cambia). Rollback: `11b-4df82da\apk\app-debug.apk`. Durante la compilación solo corrió el servidor ADB 5037 (sin servidores nuevos).

## 11 · Interfaz ORVEX en producción y flujo de agentes (2026-12-09) — construido, sin instalar
- **Qué cambia:** el panel por defecto es la interfaz ORVEX (prototipo 10B): dock inferior, cabecera con el logotipo, JetBrains Mono local, acento azul. Sin segundo dashboard: se reutilizó `jarvis.js` / `widgets/jarvis*.js` / `jarvis.css` y sus rutas reales; `design/orvex/` queda como referencia.
- **Inicio personalizable** (`widgets/jarvis-home.js`): rejilla 12 × 6, 14 widgets con datos reales (reloj, conexión, red, hardware, CPU, GPU, RAM, agentes, multimedia, volumen, accesos/OBS, estado de OBS, batería de la tablet, resumen de gaming); editar, añadir, quitar, arrastrar, redimensionar, restaurar, guardar y cancelar; sin solapes (el diseño guardado se sanea al cargar); persistido solo en la tablet (`orvex.home.v1`). Cada fuente se consulta solo si hay un widget que la usa.
- **Notificaciones** (`jarvis-shell.js`): avisos compactos de eventos reales de sesión (espera, turno completado, interrupción), historial local, descartar y No molestar. Sin permisos Android nuevos ni avisos de otras apps. Reloj mínimo tras 8 s sin PC (estado de conexión real).
- **Marca:** logotipo en cabecera, favicon, iconos Android (launcher, splash API 31+, notificación; recursos aditivos `ic_orvex*`) y Windows (icono del ejecutable y de la bandeja, variante conectado/desconectado). **Pendiente de tu confirmación visual** (no hay aprobación registrada): se revierte con `git revert` del commit de iconos o conservando la APK/agente instalados. Sin cambios de paquete, firma, ejecutable, directorios ni API. Logos de Claude Code/Codex: se mantiene el icono neutro (procedencia no establecida).
- **Backend:** sin cambios en `RequestGate`, `Lan`, `Program`, `PilotProfile` ni rutas; solo los iconos de la bandeja. Permisos, USB y aprobaciones (solo en el PC) intactos.
- **No disponible a propósito:** aprobar/rechazar, micrófono y medidor, seek, cambio de dispositivo de audio, vista previa de OBS, ajustes de pantalla de la tablet, nombres reales de proyecto (se mantienen los alias seguros), latencia/Internet fabricados (la conexión se rotula «Enlace local (USB), no Internet»). El widget de gaming de Inicio consulta `/gaming` solo si está en el diseño.
- **Flujo de agentes:** `AGENTS.md` con verificación por riesgo y niveles 0–3; `CLAUDE.md` importa `@AGENTS.md`; tres especialistas opcionales en `.claude/agents/` (Sonnet, nunca automáticos).
- **Pruebas:** Playwright `jarvis.spec.js` 33/33 sobre la demo web (navegación, sin desbordes a 1280 × 800, Inicio por defecto, edición/persistencia/saneado, catálogo, notificaciones y No molestar, reloj sin conexión, sin peticiones externas, Multimedia/OBS/Gaming existentes); Gradle `assembleDebug testDebugUnitTest` correcto; .NET `PilotProfile|PilotApiWiring|PilotMedia|BridgeGate` 178/178 (backend sin cambios). Sin suite completa.
- **Artefactos:** `%USERPROFILE%\ORVEX-artifacts\11b-4df82da\` (`agent\PhoneBoxAgent.exe`, `apk\app-debug.apk`, `SHA256SUMS.txt`). La APK se compiló desde el commit anterior a la corrección del recurso de la bandeja (solo cambió el agente).
- **Sin validar físicamente:** aspecto y tacto en la tablet, rendimiento del WebView, iconos reales en lanzador y bandeja.

## 12 · Conectividad inalámbrica segura — revisión (2026-12-09) — sin cambios de código; activación física pendiente de tu autorización
- **Decisión:** la implementación inalámbrica previa (ver la sección siguiente y [WIRELESS.md](../custom/WIRELESS.md)) cubre los requisitos de la fase: emparejamiento con QR/enlace, un solo uso, 3 min y aprobación en el PC; huella TLS fijada; token por dispositivo (DPAPI en Windows, Keystore en Android); revocación desde `/jarvis`; reconexión con backoff y mDNS para cambios de IP; política Automático/Wi-Fi/USB sin streams duplicados; indicador real («En línea · Wi-Fi/USB», de `transport()`); administración solo en 127.0.0.1:8765; sin ADB inalámbrico, UPnP ni ejecución de comandos; rutas sin ampliar; desactivado por defecto. No se encontraron carencias que justifiquen cambiar `RequestGate`/`Lan`/`Program`; modificar código sin validación física añadiría riesgo sin evidencia.
- **Verificado ahora:** `WirelessTests` 59/59 (TLS real: sin token, revocado, ruta fuera de lista, Origin, admin local inaccesible, repetición, un stream por dispositivo); listeners actuales solo en 127.0.0.1 (8765, 52397), sin 8766/8767; un único servidor ADB (5037). Agente 11B y APK 11D ya contienen el código: **no hay artefactos nuevos**.
- **Estado:** NO-GO definitivo hasta probar Wi-Fi en la tablet física. Requiere tu autorización para: activar el interruptor y reiniciar el agente (abre el listener 8767), reglas de firewall (PowerShell elevado) y emparejar.
- **Procedimiento (tú):** (1) `http://127.0.0.1:8765/jarvis` › Conexión inalámbrica: elegir el adaptador de casa, activar, reiniciar agente. (2) PowerShell elevado: `tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "$env:LOCALAPPDATA\PhoneBoxPilot\PhoneBoxAgent.exe"`. (3) Iniciar emparejamiento; en la tablet pegar el enlace o abrir el QR; aprobar en el PC. (4) Comprobar «Wi-Fi» en Inicio, desenchufar USB, reiniciar agente y reabrir la app; revocar y confirmar 401. **Rollback:** desactivar el interruptor y reiniciar; `-Action Remove`; borrar el dispositivo en `/jarvis`.
- **Activación (2026-12-09, autorizada):** reglas de firewall creadas por el propietario (TCP 8767 y UDP 5353, solo `PhoneBoxAgent.exe`, Privado, LocalSubnet, verificadas); adaptador Wi-Fi seleccionado (192.168.0.188, red Privada); función activada y agente reiniciado. 8765/52397 solo en loopback, 8766 cerrado, USB operativo, un único servidor ADB. Emparejada la «Samsung SM-T580» y **verificada conexión Wi-Fi real** (seis conexiones TCP de 192.168.0.187 al 8767 con el USB desenchufado). El dispositivo tiene permisos media/obs/quick concedidos en el emparejamiento.
- **Defecto hallado y corregido:** el widget «Conexión» de Inicio (fase 11) tenía «USB» fijo; ahora usa `transport()` (APK `12-<hash>`; la cabecera ya era correcta). Pendiente tras instalarla: reinicio del agente y reapertura de la app, cambio de IP, revocación y 401.

## Inalámbrico (antes «11», ahora fase 12 de la hoja de ruta) (2026-12-09) — instalada, validación Wi-Fi física pendiente de tu autorización
- **Qué es:** listener inalámbrico dedicado, opcional y **desactivado por defecto**; el USB no cambia. Arquitectura, amenazas, protocolo, firewall, solución de problemas y reversión en [WIRELESS.md](../custom/WIRELESS.md). El perfil piloto sigue activo y la API Wi-Fi heredada (8766) cerrada.
- **Commits (develop, locales, sin push):** `1bb702e` agente, `46f65cd` Android, `bee2535` documentación (este apunte va en un commit posterior de solo documentación). Candidato construido desde `bee2535` (código idéntico).
- **Artefactos** (`%USERPROFILE%\ORVEX-artifacts\11-bee2535\`): `agent\PhoneBoxAgent.exe` SHA-256 `8E4E1818…F5F` (win-x64, autocontenido, sin firmar) y `apk\app-debug.apk` SHA-256 `70A9D4F3…C5DF` (firma de depuración local, mismo paquete y firma que la 09). Hashes completos en `SHA256SUMS.txt`.
- **Instalado:** agente 11 en `%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe` (reiniciado en el sitio; el túnel USB estable reutilizó la regla 8765→52397) y APK 11 con `adb install -r`. Reversión: `PhoneBoxAgent.09C-febd4ce7.exe.bak` (SHA-256 `A509D197…6BDE`), `config.json.bak-pre11`, y la APK anterior en `rollback\app-09C-installed.apk` (SHA-256 `30383AA0…F60B`, idéntica a la 09C).
- **Comprobado en hardware real (USB, tras instalar):** Inicio en la tablet «En línea · USB» con telemetría real (CPU/GPU/RAM/VRAM), sesiones reales de Claude Code y Codex, multimedia con carátula y volumen, accesos rápidos. Listeners del agente solo en loopback (127.0.0.1:8765 y 52397): **el puerto inalámbrico no existe** mientras no lo actives.
- **Pruebas:** .NET `WirelessTests` 59/59 (unidad + extremo a extremo con TLS real: no autenticado, revocado, ruta fuera de lista con todos los permisos, Origin de navegador, administración local inaccesible, certificado distinto, permisos por dispositivo, repetición de escrituras, un stream por dispositivo, emparejamiento caduca/un solo uso/aprobación/rechazo) y 570/570 en el subconjunto Pilot*/UsbLink/BridgeGate/Pairing/Lan (USB sin regresión). Android `TransportPolicyTest` 12/12 (orden, backoff con jitter, histéresis, estados) y `assembleDebug` correcto. No se ejecutó la suite completa ni Playwright (no se tocó JS ni upstream).
- **NO validado físicamente** (lo cubren las pruebas, no el hardware): emparejamiento real, conexión por la red doméstica, telemetría y controles por Wi-Fi, reconexión tras pérdida de Wi-Fi y tras reiniciar el agente, conmutación a USB y vuelta, revocación, rechazo de clientes no autenticados y de la administración local desde la LAN, mDNS/NSD, y el consumo en juego.
- **Bloqueo (necesita tu autorización):** el Firewall de Windows bloqueará la entrada. Hace falta crear dos reglas con un PowerShell **elevado** (no lo he hecho). Propuesta exacta: entrantes, permitir, solo `PhoneBoxAgent.exe`, perfil **Privado**, remoto **LocalSubnet**: `ORVEX Wireless` (TCP 8767) y `ORVEX Wireless mDNS` (UDP 5353). Comando: `powershell -File tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe"` (con la ruta ya expandida); quitarlas: `-Action Remove`. Tu conexión de red debe estar en perfil **Privado** (no lo cambio yo).
- **Pasos para la prueba física (tú, ~5 min):** (1) abre `http://127.0.0.1:8765/jarvis`, sección *Conexión inalámbrica*, marca el adaptador de casa y activa; (2) pulsa *Reiniciar agente*; (3) ejecuta el comando del firewall como administrador; (4) *Iniciar emparejamiento*; en la tablet pulsa el botón Wi-Fi del resumen de páginas, pega el enlace (o escanea el QR con la cámara), compara el código, aprueba en el PC y concede permisos; (5) desconecta el cable USB y avísame para seguir con la lista de validación (reconexión, fallback, revocación, rechazo de no autenticados).
- **Límites conocidos:** activar/cambiar puerto exige reiniciar el agente; mDNS e IPs de emparejamiento solo IPv4 (el listener acepta IPv6); sin cámara en la app (QR con la cámara del sistema o enlace pegado); el perfil de red Privado lo aplica el firewall; `pilot.pid` puede quedar obsoleto tras reiniciar (el agente actual es el proceso `PhoneBoxAgent` de la carpeta del piloto).

## 10B · Refinamiento final del diseño ORVEX (2026-12-09, solo prototipo)
- Prototipo renombrado a `design/orvex/` (antes `design/jarvis2/`), documentación en `DESIGN-SYSTEM-ORVEX.md` y `DESIGN-ASSETS.md`, capturas (12) en `screenshots/orvex/`. Marca **ORVEX temporal tipográfica**; el logotipo definitivo está pendiente del propietario. Claves del prototipo `orvex.proto.*`.
- Novedades: widgets de Inicio que se adaptan a su tamaño (más widgets opcionales: micrófono, volumen, batería, resumen de gaming), editor con asas, vista previa de tamaños y sin descartar nunca widgets guardados, filtros de Agentes, Sistema con enlace ORVEX separado de Internet, Gaming con gráficos corregidos y referencia de frametime configurable, centro de audio (salida, micrófono simulado, OBS plegable), notificaciones compactas arriba a la derecha, No molestar y controles de tablet simulados.
- **No se tocó** la aplicación instalada (APK 09-febd4ce7, agente 09C-febd4ce7), ni el código de producción, colectores, permisos, USB/Wi-Fi o espacios de nombres de producción. Sin APK nuevo, sin push; sin acceso real al micrófono, Wi-Fi ni aprobaciones remotas.
- Codex: consultado el kit de marca de OpenAI; solo trae el logo de OpenAI (no el de Codex), así que se mantiene un icono neutro (ver `DESIGN-ASSETS.md`).
- Pendiente del propietario: aprobar o ajustar el diseño, aportar el logotipo ORVEX y decidir el logo de Codex, y confirmar el alcance de las futuras integraciones de audio de Windows (tabla de capacidades en `DESIGN-SYSTEM-ORVEX.md`).

## 09 · Controles rápidos y productividad diaria (2026-12-09)
- JARVIS **no es un asistente de IA**: sin IA conversacional, OpenAI, MCP, modelos locales ni voz. Hoja de ruta actualizada (09 Controles rápidos, 10 Centro de información, 11 Personalización, 12 Instalación final); la fase «JARVIS Intelligence» se ha eliminado.
- «IA» pasa a **Agentes / Agents** (navegación, textos y tests). Mismo modelo de permisos: aprobar y rechazar solo en el PC.
- **OBS**: escena de programa y mute explícito de micrófonos aprobados (elegidos entre las entradas que lista OBS), Studio Mode y duraciones. Misma conexión autenticada; sin ruta de emisión/grabación ni peticiones arbitrarias; contraseña solo en el PC. Sondeo adaptativo (2 s con la tablet mirando, 8 s si no, hasta 30 s sin OBS). Ver `MULTIMEDIA.md`.
- **Accesos rápidos**: lista aprobada en el PC, identificador opaco, lanzamiento directo sin shell con validación previa; sin rutas ni argumentos hacia o desde Android. Ver `QUICK-CONTROLS.md`.
- **Inicio** rediseñado (sistema, agentes, reproducción, acciones rápidas), solo muestra lo activado y soportado. Sin framework nuevo.
- **`/jarvis`**: sección «Controles rápidos de la tablet» (OBS, micrófonos, accesos con orden/Inicio/sugerencias, acciones de Inicio). Recarga de config sin reiniciar. Todo nuevo **desactivado por defecto**.
- Rutas nuevas por USB (lista cerrada, `PilotProfile.PhoneAllowed`): GET `/api/quick`, `/api/quick/icon`; POST `/api/obs/scene`, `/api/obs/mic`, `/api/quick/launch`. Puente nativo y lista de imágenes de la app ampliados en consecuencia (APK nuevo).
- Tests: `QuickControlsTests`, ampliaciones en `ObsTests`, `PilotMediaTests` y `jarvis.spec.js` (Playwright). Commits locales (código y documentación); sin push.
- **Instalado (2026-12-09).** Agente `09A-85ee9ed9` (SHA-256 `6DDCDC7C…36F8`; reversión `%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.08A-900b1d57.exe.bak`; copia de config `config.json.bak-pre09`), reiniciado en el sitio: el puerto USB estable reutilizó la regla 8765→52397 sin tocar nada. APK `09-69dd8ab5` (SHA-256 `4FE575B8…1B50`, `install -r`; el anterior 09-85ee9ed9 queda como artefacto) con los retoques de Inicio. El atajo de inicio con Windows sigue en su sitio. **Nuevos permisos todos desactivados**: OBS escena/micrófonos, lanzamiento de aplicaciones y la lista de accesos (vacía) esperan tu autorización.
- **Comprobado en hardware real**: Inicio, Agentes y Multimedia en la tablet con los valores por defecto (Inicio muestra solo «Volumen general» en acciones rápidas), y la página local `/jarvis` con los interruptores nuevos. **No comprobado en hardware real**: cambio de escena/mute con OBS, lanzamiento de una aplicación desde la tablet (están desactivados y OBS estaba cerrado); cubierto por pruebas con un OBS simulado y con la API.
- Capturas reales: `7-home-tablet.png`, `7-agents-tablet.png`, `7-media-obs-tablet.png` (OBS cerrado), `7-desktop-quick-controls.png`. Capturas **de la demo web con datos inventados** (controles activados): `7-home-quick-actions-DEMO.png`, `7-agents-DEMO.png`, `7-media-obs-controls-DEMO.png`.
- **Fase 09 cerrada (2026-12-09, con autorización del usuario).** Activados `obsControls` y `quickLaunch`. Agente `09C-febd4ce7` (SHA-256 `A509D197…6BDE`; reversión `PhoneBoxAgent.09A-85ee9ed9.exe.bak`, config `config.json.bak-pre09quick`) y APK `09-febd4ce7` (SHA-256 `30383AA0…F60B`). Permisos multimedia anteriores intactos; USB estable (regla 8765→52397), inicio con Windows sin cambios.
- **Micrófonos aprobados** (elegidos por el usuario entre las entradas de OBS): Mic/Aux, Gopro Hero 12, Audio del escritorio, Captura de juego. **Accesos** (sin argumentos ni scripts): Visual Studio Code, Spotify (alias de la Tienda), OBS Studio, Steam, Explorador de archivos; todos en Inicio.
- **Comprobado en hardware real con OBS 33.0.3 abierto** (sin emitir ni grabar): cambio de escena desde la tablet; silencio y activación de Mic/Aux desde la tablet; silencio y cambio de escena hechos directamente en OBS reflejados en la tablet en pocos segundos; escena de programa (Empezando en breve) y micrófonos restaurados. Accesos desde la tablet: OBS (ya abierto) no se duplica, Spotify, Steam y VS Code se abren y un segundo toque no abre otra copia; Explorador abre una ventana nueva. Acciones rápidas visibles en Inicio.
- Cambio de código de esta entrega: Explorador de archivos permitido (sin argumentos) y comprobación «ya abierto» por programa (las apps de la Tienda se detectan por nombre; Explorador nunca cuenta como abierto); respuesta `202 already-running`, la tablet muestra «ya está abierta».
- Observaciones: en Modo estudio, el programa real es el que muestra OBS en «Programa»; la vista previa puede quedar en otra escena tras restaurar (inocuo). Quedó abierta una ventana del Explorador de archivos.
- Capturas reales con todo activado: `8-home-tablet-quick-enabled.png` (Mic/Aux silenciado desde OBS), `8-home-tablet-final.png`, `8-media-obs-tablet.png`, `8-desktop-quick-controls-enabled.png`.

## 08B · Inicio con Windows activado, fase 08 cerrada (2026-12-09)
- Activado con tu autorización desde la propia página local (`/api/jarvis/startup`): atajo `PhoneBox.lnk` en tu carpeta Inicio → `PhoneBoxAgent.exe --config "%LOCALAPPDATA%\PhoneBoxPilot\config.json"`, minimizado, usuario estándar, sin servicio ni administrador. Configuración e integraciones intactas; el agente sigue en marcha (PID 27136) con su icono JARVIS.
- Windows **no** se reinició. **Pendiente del usuario**: en el próximo reinicio normal comprobar que aparece el icono JARVIS, que la tablet pasa a «En línea» (si no había servidor ADB, se intentará un `adb start-server`) y que no hay dos instancias. Para quitarlo: icono › «Iniciar con Windows» o `/jarvis`.
- **Fase 08 cerrada.**

## 08 · Operación diaria y gestión de escritorio (2026-12-09)
- Commit `900b1d57` (código) · agente `08A-900b1d57` instalado (SHA-256 61537962…BF08). Copia de reversión: `%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.07A-139f0319.exe.bak`. El APK no cambia (sigue 07-139f0319).
- **Puerto USB estable**: `usb-port.txt` junto al config guarda el puerto del túnel; una regla `tcp:8765` idéntica de la tablet se adopta sin crear ni borrar nada (sigue sin existir ningún borrado; DECISIONS 08). Probado: el agente se reinició y la regla 8765→52397 existente se adoptó sola (`adopted, not changed` en el log) y la tablet volvió a «En línea» tras reiniciar la app.
- Servidor ADB: si no escucha nadie en 5037, un único `adb start-server` acotado (3 intentos, 30 s) con el `adb.exe` del SDK del usuario o `pilotControls.adbPath`; nunca kill-server ni reemplazo. Tras reanudar Windows y desde «Reconectar» se salta la espera (`AdbReverse.Nudge`).
- Bandeja JARVIS (icono propio, ES/EN): estado agente/tablet, abrir configuración, reconectar, diagnóstico, ayuda de recuperación guiada, editar config, registro, iniciar con Windows, salir.
- Página local `http://127.0.0.1:8765/jarvis` + `/api/jarvis/*` (solo puerto local; el túnel USB no las sirve, probado): inicio con Windows, controles multimedia, OBS (URL solo loopback, contraseña de solo escritura), PresentMon, USB, diagnóstico sin secretos. Captura: `screenshots/jarvis/6-desktop-management.png`.
- Inicio con Windows: atajo en la carpeta Inicio del usuario con el mismo `--config`; **NO activado** y Windows **no reiniciado** (requieren tu autorización). Guía: `OPERATIONS.md`.
- Tests nuevos `DailyOperationTests` (puerto persistente, adopción solo de regla idéntica, adb de confianza, rutas bloqueadas por USB, URL de OBS): 306 de los grupos Pilot* correctos.
- Limitación: si otro programa ocupa el puerto guardado, se elige otro y la regla vieja queda huérfana (recuperación manual guiada en OPERATIONS.md). Tras reiniciar la tablet, Android 12L solo permite el arranque vía «app de inicio».

## 07D · OBS conectado en solo lectura (2026-12-09)
- Tras ejecutar `tools/set-obs-password.ps1` (contraseña introducida por el usuario con entrada oculta), el agente (mismo PID 21224, sin reiniciar) se conecta a OBS por `ws://127.0.0.1:4455` con autenticación. La tablet muestra estado «Sin emitir», escena activa «Empezando en breve» y las 6 escenas. Captura: `screenshots/jarvis/5-media-tablet-obs.png`.
- Sin emisión ni grabación iniciadas; la tarjeta de OBS no tiene botones ni rutas de escritura. **Fase 07 cerrada.**

## 07C · Cierre de la fase 07: reconexión y OBS (2026-12-09)
- Tras desenchufar y enchufar el cable: `transport_id` 3, reverse 8765→52397 intacto (mismo agente PID 21224, listeners solo loopback) y los controles de Spotify responden (reproducir/pausar probado, estado restaurado).
- OBS 33.0.3 está abierto y su WebSocket escucha en el puerto 4455 (en `::`, todas las interfaces: es el valor por defecto de OBS; el agente usa 127.0.0.1). Activado `obs.enabled: true` en el config del agente (copia previa `config.json.bak-pre07obs`); la tablet muestra «OBS pide una contraseña en el PC», que es el estado `auth` esperado.
- Nuevo `tools/set-obs-password.ps1`: pide la contraseña con entrada oculta y solo cambia `obs.password` (copia + validación JSON); probado con un config de prueba (clave `null` y clave ausente, con comillas, barras y `$` en la contraseña). La contraseña nunca ha pasado por el chat ni la he leído.
- **Pendiente del usuario**: ejecutar el script y confirmar que OBS muestra escena/escenas/estados en la tablet. No se ha iniciado ninguna emisión ni grabación.

## 07B · Controles multimedia activados y probados (2026-12-09)
- Copia previa: `%LOCALAPPDATA%\PhoneBoxPilot\config.json.bak-pre07controls` (SHA-256 3FB896BB…E137). Solo se añadió `"pilotControls": {"mediaControls": true}` (inserción de texto, el resto intacto); el agente (PID sin cambios) lo recogió sin reiniciar y la tablet habilitó los controles. Controles **dejados activados**.
- **Spotify (tablet → PC)**: reproducir, pausar, siguiente (cambió pista y carátula) y anterior (×2, volvió a la pista anterior): correcto. Volumen general (31→18 %), silencio general, volumen de Spotify (100→49 %) y silencio de Spotify: correcto y reflejado por el sondeo del agente.
- **Windows → tablet**: tecla de silencio y subir volumen en Windows (18→24 %, con silencio quitado) aparecieron en la tablet.
- **Restauración**: salida JBL Go 3 al 31 % sin silencio, Spotify al 100 % sin silencio (estado original); Spotify queda abierto en pausa (estaba cerrado al empezar).
- La tablet volvió sola a Inicio por inactividad a los 90 s fuera de Juegos (comportamiento esperado de `idleReturnSec`).
- Captura con controles habilitados: `screenshots/jarvis/5-media-tablet-controls.png`.
- Reconexión: un cambio de `transport_id` (1→2) sin acción mía mantuvo el reverse y los controles. Un `adb reconnect` posterior dejó a la tablet sin listar en el servidor ADB (el dispositivo sigue presente en Windows); pendiente de un desenchufado/enchufado físico del cable para completar la comprobación.
- OBS 33.0.3 instalado pero no abierto y con el WebSocket no escuchando (4455). No se ha tocado su configuración ni la del agente (`obs`).

## 07 · Centro multimedia de JARVIS (2026-12-09)
- **Commit** `139f0319` (local, sin push). APK `07-139f0319` (SHA-256 6FD691BA…2C929), agente `07A-139f0319` (PhoneBoxAgent.exe SHA-256 F8A30DC9…2DEA), ambos en `%USERPROFILE%\PhoneBox-pilot-artifacts\`. Gradle test+lint OK. Instalados con el procedimiento del piloto (agente parado por PID tras comprobar su ruta, reverse viejo 8765→53777 retirado tras verificar el destino, agente nuevo con reverse 8765→52397, listeners solo loopback, 8766 cerrado). Reversión: `PhoneBoxAgent.06A-682b1a4f.exe.bak` en `%LOCALAPPDATA%\PhoneBoxPilot` y el APK `06-682b1a4f`.
- **Tarea 1 (Juegos)**: el 1 % bajo válido <10 FPS muestra un decimal; `null` = «—», el cero real se ve como «0.0»; el retorno automático a Inicio queda suspendido mientras Juegos informa de una captura/espera con juego (`gamingBusy`, 8 s de frescura) y se restablece solo al terminar; la navegación manual no se toca.
- **Multimedia**: GSMTC (`MediaMonitor`) + Core Audio (`ControlDeck`) + obs-websocket 5 (`ObsMonitor`, solo lectura), servidos por DTO explícitos `/api/media`, `/api/media/art`, `/api/audio`, `/api/obs`. Detalle, límites y seguridad en [MULTIMEDIA.md](../custom/MULTIMEDIA.md).
- **Controles**: seis operaciones, **desactivadas por defecto**; se activan solo en el `config.json` del PC (`"pilotControls": {"mediaControls": true}`). Program.cs, RequestGate y Lan sin cambios; `PilotProfile.PhoneAllowed` abre exactamente 3 POST y 4 GET más. Una llamada nueva del puente Android (`pilotMedia`) transporta las escrituras porque el WebView no puede enviar cuerpos por el proxy.
- **Pruebas**: 52 en `PilotMediaTests` (límites de permisos, validación, ids opacos, throttle, rutas/métodos) más PilotProfile/Wiring/Gaming; Playwright jarvis.spec Multimedia+Juegos 8/8.
- **Verificación real**: Multimedia con Spotify (carátula, título, estado), salida «Altavoces (JBL Go 3)», mezclador (Cities2, Spotify, System sounds) y OBS «no activado». Captura: `screenshots/jarvis/5-media-tablet.png`. Con controles desactivados la tablet los muestra deshabilitados con aviso.
- **Pendiente / no probado**: las escrituras reales (play/pausa/volumen) requieren activar `mediaControls` en tu config; OBS real no probado (no está activado) y no se inicia ninguna emisión ni grabación.

## 06C · Gaming Center cerrado: telemetría real con PresentMon (2026-12-09)

- Tras añadir el usuario al grupo S-1-5-32-559 y reiniciar Windows: servidor ADB 37.0.3 reiniciado (PID 2780, sin reverse previo), agente `5c12d3a5…10c0` arrancado como **usuario estándar** (PID 15452; reverse `tcp:8765→53777`, solo loopback). PresentMon 2.6.1 (verificado) sin cambios de código.
- **Prueba con Cities: Skylines II: OK.** La tablet muestra Capturando, FPS actuales, medios, 1 % bajo, frametime + p99 e historial reales. Capturas: `screenshots/jarvis/4-gaming-tablet-live.png` (y `…-idle-return.png`).
- **Consumo:** PresentMon ≈ 0,16 % de un núcleo y 12 MB; agente ≈ 3–4,5 % y ~171 MB. Impacto en FPS del juego: no medido.
- **Pendientes menores (no bloquean):** «1 % bajo» con un decimal si < 10; la vuelta automática a Inicio ("Nadie cerca") saca a la tablet de Juegos y para PresentMon; parada al cerrar el juego sin probar.
- **Estado:** JARVIS operativo con agente 06A y APK 06; sin push, merge ni despliegue.

---

## 06B · PresentMon integrado, a falta de permiso ETW (2026-12-09)

- Descargado `PresentMon-2.6.1-x64.exe` de las releases oficiales (980 320 B; SHA-256 `809c3396…42845a` = digest de GitHub; firma Intel válida) e instalado solo en `%LOCALAPPDATA%\PhoneBoxPilot\tools\PresentMon\PresentMon.exe`. Sin cambios de código ni de agente (sigue PID 24328).
- **Captura real con Cities2: NO conseguida.** Con mis permisos PresentMon da `failed to start trace session: access denied` (prueba manual de 5 s contra el PID de Cities2, código 6): el usuario no es administrador ni está en «Usuarios del registro de rendimiento». No se modificó ningún permiso. Comando exacto y detalles en `GAMING.md`.
- Verificado: PresentMon se lanza al detectar el juego con la página Juegos a la vista y **se detiene al salir de la página** (27 s). Detección: requiere el juego **en primer plano**; con el escritorio delante la tablet muestra «Ningún juego en ejecución» aunque el juego siga abierto.
- Pendiente tras añadirte al grupo + cerrar/abrir sesión + reiniciar el agente (con la limpieza manual del reverse): comprobar FPS/medios/1 % bajo/frametime/historial y el consumo de PresentMon capturando.

---

## 06 · Centro de juegos de JARVIS (2026-12-09)

**Commit `682b1a4f`** (frontend + agente + docs; antes `d0f5da60`). Detalle técnico y definiciones en `docs/custom/GAMING.md`.

- **Artefactos** (`%USERPROFILE%\PhoneBox-pilot-artifacts\`): `06-682b1a4f\android\app-debug.apk` SHA-256 `d45cd840b2b6d3be73de69be480e993629f5a2057128ca2ff06d6d4119005b62` (gradle test+lint OK, clon limpio); `06A-682b1a4f\agent\PhoneBoxAgent.exe` SHA-256 `5c12d3a54e7a2decdcfe631486b683072edad1755cf0aff3db4ad62b3fac10c0`. Rollback: APK `06-682b1a4f\backup-installed\previous-05-7c944c13.apk`; agente `PhoneBoxAgent.04A-8d512ff7.exe.bak` (en `%LOCALAPPDATA%\PhoneBoxPilot`).
- **Agente.** `GamingMonitor` (solo trabaja mientras la tablet pregunta; detecta el juego a pantalla completa en primer plano; con PresentMon instalado agrega frames **presentados** a 1 Hz con ventana de 60 s, historial de 90 s) y `GET /api/gaming` (`PilotGamingDto`, solo agregados + nombre del proceso, sin rutas/eventos). Perfil piloto: ruta añadida a la lista exacta de GET. Sin cambios en RequestGate ni en ADB.
- **Fuente de FPS: PresentMon (MIT, ETW pasivo) integrado pero NO instalado.** Descargarlo y ejecutarlo requiere tu OK; además abrir la sesión ETW exige administrador o el grupo «Performance Log Users» (no se eleva el agente). Sin él: estado «Telemetría de frames no instalada» (juego y sesión sí).
- **Frontend.** Página Juegos = widget `jv-game`: juego + estado + sesión; FPS / FPS medios / 1 % bajo / tiempo de frame (+p99) grandes; historial de tiempo de frame 90 s (canvas, ejes y unidades); CPU/GPU/RAM/VRAM compactos; temp. GPU, temp. CPU, potencia y frecuencia GPU con «N/D» explícito (CPU: «requiere LibreHardwareMonitor»). Estados vacíos: sin juego, sin colector, sin permiso, esperando frames, agente antiguo.
- **Pequeñas correcciones.** «hace ahora» → «ahora» (IA); «Up » y rótulos GPU/CPU TEMP/POTENCIA/FRECUENCIA traducidos al español en `i18n.js`.
- **Pruebas.** .NET dirigidas (GamingTests 9, PilotProfile, PilotApiWiring): 108 ok; `jarvis.spec.js` 16 ok (3 nuevas de Gaming). Sin suite completa.
- **Instalación.** APK `install -r` (datos conservados). Agente: parado el PID verificado, **reverse `tcp:8765→62335` retirado a mano** (paso 3–4 de PILOT-PROCEDURE: pilot parado, puerto = el del listener, sin otra actividad ADB; solo ese mapeo), exe nuevo arrancado (PID 24328), reverse nuevo `tcp:8765→51374` creado por el agente (norebind), listeners solo loopback. Servidor ADB 37.0.3 (PID 15548) sin reiniciar. **Nota:** cada reinicio del agente cambia el puerto USB, por lo que la regla previa queda obsoleta y exige esa limpieza manual.
- **Prueba en vivo.** En el portátil (RTX 3050) había **Cities: Skylines II** abierto: la tablet mostró «Cities2 · Juego detectado · Sesión», recursos reales y «Telemetría de frames no instalada» (captura `screenshots/jarvis/4-gaming-tablet-real.png`). **FPS, 1 % bajo y frametime reales siguen SIN probar** (falta PresentMon + permisos). Impacto en FPS: no medido, no se afirma nulo.
- **Limitaciones.** Juegos en ventana no detectados; «presentados» ≠ «mostrados» (VRR/frame generation); temperatura de CPU depende de LibreHardwareMonitor.

---

## 05 · Centro de IA de JARVIS (2026-12-09)

**Frontend `7c944c132fe7d3297268649c930bbd5a2ad329b6`** (sobre `705e60ea`), APK `c3edaeb94494707f2f1bd963b031f8e0fbf236649ea81265fffaa43e9ff56b7d`, compilado desde clon limpio en `%USERPROFILE%\PhoneBox-pilot-artifacts\05-7c944c13\` (gradle test+lint OK). Instalado con `install -r` (datos conservados, `firstInstallTime` intacto); respaldo del APK anterior (04, ddb8eb61) en `backup-installed\`. El **agente 8d512ff7 no cambia** y no hizo falta ampliar el DTO: `/api/work` ya trae alias, estado, `since`, `startedAt`, `turnStartedAt` y `outcome`.

- **Qué hay.** Página «IA» = un widget propio `jv-ai` (`widgets/jarvis.js`): cabecera con CPU/GPU/RAM compactas; banner de atención; maestro (secciones **Claude Code** y **Codex**, contadores activas/trabajando/en espera, filas por estado y tiempo) y detalle de la sesión seleccionada (estado, inicio, abierta desde hace, turno actual si trabaja, último cambio) con la **línea de tiempo** debajo. Estados vacíos por agente.
- **Línea de tiempo.** `sessionLog` en `main.js`, alimentado en `notifyTransitions` (corre aunque la página no esté a la vista): solo cambios **observados** por la tablet desde que se conectó (apareció, trabajando, te necesita, inactiva, completó un turno, interrumpida, terminó). En memoria: se pierde al reiniciar la app; no se inventa lo ocurrido antes.
- **Notificaciones.** Se reutilizan las existentes (vibración + toast al pasar a «en espera» y al terminar); sin nuevas.
- **Atención.** Banner cuando una sesión está `waiting` (solo lo informa Claude Code); texto fijo «las aprobaciones y rechazos se hacen solo en el PC»; sin botones.
- **Honestidad.** «Completada» solo con `outcome=completed` del propio agente; inactividad = «Inactiva». Sin tokens, progreso, descripciones de tarea ni estados de aprobación. Alias genéricos («Project n»), sin rutas ni prompts.
- **Límites documentados.** Codex no informa «en espera»; «último cambio» es el cambio de estado, no actividad fina; menor: con un cambio de hace <1 min el detalle dice «hace ahora» (cosmético, pendiente).
- **Pruebas.** `jarvis.spec.js` (13 tests, 4 nuevos del centro de IA: contadores/estados/detalle, vacíos, banner+timeline, español). Sin auditoría completa ni benchmark.
- **Estado en la tablet.** Agente PID 25048 y reverse `tcp:8765→62335` sin tocar; verificado en la tablet con datos reales (CPU/GPU/RAM, sesión de Claude Code «Trabajando», estado vacío de Codex y de la actividad). Captura: `screenshots/jarvis/3-ai-tablet-real.png`.

---

## 04A · JARVIS funcionando en la tablet con datos reales (2026-12-09)

**Agente `8d512ff7be415ce814016353464956ebd1f4163d`**, exe SHA-256 `b017aa3f218a7e66471d0319e3bd87443f3fff471746353b2e28fd33bf8f5961` (`%USERPROFILE%\PhoneBox-pilot-artifacts\04A-8d512ff7\`, MANIFEST y logs). Corrección autorizada: `WindowsAdbInterfaces.IsChild` trata `&ADB` como hijo (como `&MI_nn`); se conservan padre USB, serial único, `-d`, `-t` y estado `device`. Prueba nueva con las formas del nodo (positivas y negativas: serial con sufijo, otro bus, ruta con cuatro partes). Pruebas dirigidas (PilotUsbTransport, AdbServerLink, PilotApi + identificación en vivo de solo lectura): 74/74; la identificación en vivo ya devuelve la tablet (`windows=04E8:6860`). Sin suite .NET completa.

- **Estado en marcha.** Agente PID 25048 (`%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe --config %LOCALAPPDATA%\PhoneBoxPilot\config.json`; listeners solo `127.0.0.1:8765` y `127.0.0.1:62335`, 8766 cerrado). Servidor ADB platform-tools 37.0.3 PID 15548 (sin reiniciar). Reverse creado por el agente con `norebind` en el transporte 1: `UsbFfs tcp:8765 tcp:62335`. APK `ddb8eb61` (JARVIS) sin reinstalar.
- **Verificación en la tablet** (capturas reales): Inicio, Sistema, IA, Juegos y Multimedia navegan; riel «En línea»; CPU 60–79 %, GPU 0 % (59 °C · 7 W), RAM 14.7/16 GB, VRAM 0.1/4 GB, red, discos C:/D:, procesos reales y gráficos que avanzan. La temperatura de CPU muestra «—» (el portátil no la expone). Sesiones: aparece la sesión de Claude Code en curso con alias genérico («Project 1», estado «Trabajando»); no había sesión de Codex abierta en ese momento.
- **Operación.** Si el agente se para, el reverse queda huérfano (limitación documentada); relanzarlo con el mismo comando reutiliza la regla o la trata como ajena (ver `PILOT-PROCEDURE.md`). Para volver al agente anterior: restaurar `PhoneBoxAgent.02B5.exe.bak`; el APK anterior está respaldado en `04-ddb8eb61\backup-installed\`.

---

## 04 · Instalación física de JARVIS (2026-12-09) — APP INSTALADA, AGENTE BLOQUEADO

- **Hecho.** SM-T580 identificada (serial `<serial>`, USB físico, `transport_id:1` en el servidor ADB de esta sesión; `-d get-serialno`, `-t 1 get-serialno/get-state` y PnP `USB\VID_04E8&PID_6860\5200401AF4D2B465` coinciden). Reverse de la tablet: vacío antes y después. APK anterior respaldado en `04-ddb8eb61\backup-installed\previous-installed-base.apk` (SHA-256 `ab4f2145…e218` = APK aprobado 02B5). Instalado `04-ddb8eb61\android\app-debug.apk` (`7208782090b3844b…ba6a`) con `adb -t 1 install -r`: `Success`, `firstInstallTime` intacto (datos conservados). App abierta en horizontal (1920×1200): riel JARVIS en español, «Sin PC» en rojo (sin agente).
- **Bloqueo: el agente 02B5 no identifica la tablet.** `AdbReverse` informa «no phone connected»: `PilotUsbTransport.IdentifyAsync` rechaza el dispositivo en la evidencia de Windows (`WindowsAdbInterfaces.Present()` devuelve lista vacía; reproducido con el test `LiveIdentificationOfTheConnectedTablet` y un diagnóstico temporal, ya retirado). ADB sí lista el dispositivo y las tres comprobaciones de adb pasan (`-d get-serialno`, `-t 1 get-serialno`, `get-state`). Causa: ahora la función ADB se enumera como un devnode hijo `USB\VID_04E8&PID_6860&ADB\6&1B5FF153&0&0000` (driver «SAMSUNG Android ADB Interface», clase `AndroidUsbDeviceClass`, WinUSB), y `WindowsAdbInterfaces` solo resuelve al padre los hijos `&MI_nn`; `ParseUsbInstanceId` rechaza `…&ADB\…`. Cambiar el servidor ADB (scrcpy 37.0.1 y platform-tools 37.0.3, con `ADB_LIBUSB=0`) tampoco hace que adb imprima el campo `usb:`. No se modificó ningún control de seguridad ni la arquitectura ADB.
- **Arreglo propuesto (pendiente de autorización, es un cambio en la identificación USB):** tratar `&ADB` como hijo igual que `&MI_` en `WindowsAdbInterfaces.IsChild` (resolver al padre `USB\VID&PID\<serial>`, que sigue exigiéndose) + prueba unitaria; el resto de condiciones (serial único, `-d`, `-t`, estado `device`) no cambian. Requiere un exe nuevo del agente (el aprobado 02B5 no lo trae).
- **Estado actual.** Servidor ADB en marcha: platform-tools 37.0.3 (PID 15548), arrancado por esta sesión (los servidores previos de esta sesión se pararon: eran propios). Agente parado (PID 5080, copia en `%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe`, hash aprobado `5ab4e10f…f194`, se lanza con `--config %LOCALAPPDATA%\PhoneBoxPilot\config.json`). Un primer arranque sin `--config` creó ficheros por defecto en `%APPDATA%\PhoneBox`: se retiraron (no existían antes). Sin reverse, sin cambios en la tablet salvo el APK y la apertura de la app.

---

## 04 · Panel JARVIS (desarrollo del dashboard personal)

**Implementación: `ddb8eb61c26ced5245a842dc9252bbc937b107e6`** · APK `7208782090b3844be769076e8750bfe4c3cec755d1abd1f45bc5ba6662c3ba6a` (4442425 B) en `%USERPROFILE%\PhoneBox-pilot-artifacts\04-ddb8eb61\` (MANIFEST, SHA256, logs). Base de desarrollo `5c78c1b8`; la base física aprobada `8277b95f` y sus artefactos 02B5 se conservan para revertir. Agente sin cambios.

- **Qué es.** Un dashboard integrado en el panel (`www/jarvis.js`, `jarvis.css`, `widgets/jarvis.js`, `build-flags.js`): cinco secciones (Inicio, Sistema, IA, Juegos, Multimedia) tras un riel izquierdo con el nombre (configurable), las secciones y el estado de la conexión. Se compone solo de widgets que el piloto ya sirve (clock, stat, gauge, chart, meters, topprocs, sessions) sobre la rejilla 12×8 de la tablet; no pide nada más que `state/work/procs/config`. Una prueba comprueba que ningún tipo de widget queda fuera del esquema del piloto.
- **Activación.** `build-flags.js` abre el APK con `jarvis`; `display.dashboard` (agente), `?dashboard=` o `localStorage pb-dashboard` lo cambian (`custom` = las páginas diseñadas en el agente). `tools/pages/build.py` escribe `custom` en la demo web, por eso la suite existente sigue viendo las páginas diseñadas. Nombre: `display.productName` o `localStorage pb-product-name`, por defecto `JARVIS`.
- **Secciones.** Inicio: reloj/fecha/estado, gauges CPU·GPU·RAM, sesiones activas, histórico. Sistema: CPU/GPU/RAM/VRAM, histórico de carga, temperaturas, red, memoria+discos, procesos por CPU y memoria. IA: lista completa de sesiones Claude Code/Codex (el detalle se abre al tocar) con CPU/GPU/RAM. Juegos: gauges GPU/CPU/VRAM/RAM, temperaturas, potencia y reloj de GPU, histórico; **sin FPS ni frametime** (el backend no los da). Multimedia: cimientos visuales con tres integraciones previstas marcadas «No disponible»; ningún control ni dato de reproducción.
- **Diseño.** Oscuro, superficies planas, un acento (el del tema), sin degradados de fondo, sin brillo en los diales, sin blur ni animaciones nuevas. Objetivos táctiles del riel 72 px de alto; texto del riel 13 px. Capturas (demo, 1280×800 a 1,5× = 1920×1200): `docs/custom/screenshots/jarvis/1-home.png … 5-multimedia.png` (regenerar: `node tools/ui-tests/jarvis-shots.js <dir>`).
- **Rendimiento.** Se conservan las optimizaciones 03B. Además, los widgets de procesos ya no reescriben nodos sin cambios (mutaciones en Sistema 164→103/s; escrituras de texto de `topprocs` 59→7/s) [P, Chromium de escritorio con datos de demo que cambian cada segundo, no la tablet]. Sin medición en la tablet: coste real (PSS, CPU, fotogramas) pendiente; la página Sistema es la más cara (dos listas de procesos + 3 gráficos).
- **Pruebas.** Suite UI completa **1557/1557** (incluye `jarvis.spec.js`, 9: navegación y ids, español y nombre configurable, objetivos táctiles ≥48 px y sin desbordes en cada sección, sesiones en Inicio/IA y detalle, métricas reales sin FPS, Multimedia sin controles, indicador de conexión y recuperación, demo sin bandera intacta, esquema del piloto). Android `testDebugUnitTest` y `lintDebug` OK en el clon limpio. .NET no repetido (agente sin cambios).
- **Instalación física: bloqueada.** La tablet está presente en Windows (`VID_04E8&PID_6860`, interfaz ADB OK), pero no había servidor ADB ni agente en marcha; arranqué el servidor con `adb start-server` (el de scrcpy 5.0.1) y `adb devices -l` sigue **vacío** (sin dispositivo ni «unauthorized»): depuración USB desactivada/revocada o la tablet bloqueada. No se instaló nada ni se tocó ningún reverse. Para continuar: desbloquear la tablet, activar Depuración USB y aceptar la huella RSA; después seguir `PILOT-PROCEDURE.md` (`adb -t <id> install -r` con este APK; guardar antes el APK instalado para revertir). Queda **el servidor ADB en marcha** que arranqué.
- **Limitaciones.** Sin FPS/frametime (no hay fuente); Multimedia solo es una base; el nombre no viaja por el DTO del piloto (se fija por dispositivo/build); topprocs y los gráficos se actualizan a la cadencia del piloto; la tablet no validada físicamente con este diseño (legibilidad real a 1920×1200, coste del WebView).
- **Integraciones pendientes.** Reproducción multimedia y volumen (requieren endpoints de solo lectura nuevos en el piloto), FPS/frametime (requiere fuente en el agente), temperaturas adicionales, selector de sección persistente.

---

## 03B.1 · Corrección de la regresión de recuperación (sustituye a `bd3844b4` como candidato)

**SHA de implementación: `5c78c1b8f594839b9bd30be4715665cc6ebb8e59`** (local, sin push). APK `75b935baacca79023898a13ece57ac99803232e4473c5bf64e9722abe7b431d0` (4437063 B), en `%USERPROFILE%\PhoneBox-pilot-artifacts\03B1-5c78c1b8\` con `MANIFEST.md`, `SHA256.txt` y logs. Agente sin cambios (se usa el de 02B5). No se inició ADB ni el agente, no se instaló APK, no se tocó ningún reverse.

- **Causa raíz.** La retención de lecturas con 403 (`refusedUntil/refusedTimes` en `main.js`) solo se vaciaba con una respuesta no-403 a esa misma ruta; como la retención impide pedirla, ni una reconexión ni un cambio de configuración podían liberarla (hasta 600 s).
- **Corrección** (`main.js`): `resetBackoff()` vacía ambos mapas y sube un contador de generación. Se llama (1) en `setOnline` solo cuando `online` cambia de verdad, antes de las cargas de reconexión; (2) en `loadConfig` solo cuando se aplica una configuración distinta (no en la primera carga ni en sondeos idénticos; una respuesta de config obsoleta ya se descartaba antes). `api()` captura la generación al empezar y no escribe entradas si cambió: una respuesta 403 en vuelo del contexto anterior no recrea el bloqueo. Dentro de un contexto, el doble 60 s→600 s, las rutas esenciales y las escrituras no cambian. Memoria acotada: un mapa por ruta GET distinta, que se vacía en cada cambio. No se resetea por telemetría, sondeos de config idénticos ni eventos online repetidos. Límite conocido: un cambio de transporte USB↔Wi-Fi sin pasar por `setOnline(false)` no invalida (el perfil piloto es solo USB).
- **Test de sesiones intermitente.** Mutación localizada con un observador temporal: no era una fila, sino el atributo `style` del propio `#pager` (`scrollSnapType` se desactiva y se restaura a los 120 ms tras posicionarlo; bajo carga caía en la ventana): 5/8 ejecuciones en paralelo lo mostraban. El test ahora espera a que ese temporizador termine y observa solo la lista de sesiones (más la comprobación de que la fila sigue conectada); la aserción de 0 mutaciones no se relajó.
- **Pruebas nuevas** (`tools/ui-tests/refusal-backoff.spec.js`, 7; `idle-churn.spec.js`, +1): 403→reconexión→200; 403→cambio de config; 403 en vuelo tras reconexión; 403 en vuelo tras cambio de config; sondeos de config idénticos y `setOnline(true)` repetidos conservan la retención; escalado 60/120/240/480/600/600 s con reloj controlado y `state`/POST nunca retenidos; una respuesta no-403 reinicia la cuenta; sesiones sin filas obsoletas al quitar/volver a poner el widget.
- **Evidencia antes/después.** Sobre `bd3844b4` (main.js original): los 4 tests de recuperación **fallan** y los 3 de conservación pasan; sobre `5c78c1b8`: **7/7**. Repetición de `idle-churn` + `refusal-backoff` ×12 con 8 workers: **156/156**. Conjunto enfocado (media-demand, rotation, white-theme, sessions-layout, api-timeout, config-*, demo-config-race, offline-*, push-events, session-*, workbuddy-sessions, idle-churn, refusal-backoff): **169/169**. Android `testDebugUnitTest` y `lintDebug`: OK en el clon limpio. No se repitió la suite .NET (agente sin cambios) ni la suite UI completa.
- **Limitaciones.** Sin medición física: la mejora de rendimiento sigue sin medirse en la tablet y la recuperación solo se probó en Chromium con `fetch` simulado. Las optimizaciones de 03B se conservan sin cambios.

---

## 03C · Validación independiente del candidato de rendimiento

**NO-GO para instalar `bd3844b40d6e8a51814270834383365e9721dfce`.** Revisión del cambio de producción desde `8277b95fd0ae4d5990c0b240b0fb88d5b82e382d`. HEAD documental `a8138547`. Sin cambio de APK ni de ADB.

- **Regresión reproducida en reconexión.** Con el código real de `api` y `setOnline` extraído de ambos SHA, una respuesta 403 seguida de desconexión y reconexión a un servicio que ya responde 200 da 200 inmediato en el baseline. El candidato devuelve `held` sin consultar la API y obtiene 200 al vencer la primera espera de 60 s. La retención puede alcanzar 600 s y carece de invalidación por cambio de conexión/configuración. Evidencia: `main.js:191–218,4006–4029,4141–4153`. Invalidar al cambiar el contexto de conexión o configuración, evitar que una respuesta en vuelo del contexto anterior reactive el bloqueo y probar recuperación 403 → 200 antes del vencimiento. Limitar o purgar entradas de la retención cuando cambie el contexto.
- Deduplación revisada: las claves de DOM se asocian al elemento, el canvas incluye dimensiones, DPR, tema, grid y series, y las filas de sesiones usan una firma de los datos y consultan los detalles actuales. Las rutas esenciales state/config/work/procs no se retienen. Sin cambios en el código del agente, Android nativo o manifiesto. La revisión no acredita una mejora de memoria física.
- Playwright en Chromium de escritorio: **34/35** en idle-churn, sessions-layout, chart-sensors, white-theme, media-demand y rotation. Media-demand, rotation y white-theme no reprodujeron fallos en este subconjunto. La primera prueba de idle-churn observó 1 mutación en vez de 0. En tres repeticiones seriales del fichero, **14/15** y el mismo caso falló una vez. El observador abarca todo #pager; la mutación no se atribuyó a una fila concreta. Aislar el observador en la lista y fijar factores de tiempo al retestar. Sin suite .NET completa.
- Artefactos 03B: **12/12** hashes y tamaños verificados, checkout de build limpio y logs de compilación coherentes. EXE PE x64: `d7563834107f4bea0faad38130b163731c9bb79bcb2cb047ca8bddd5f170020e`. APK: `a42c6054224b882cd624b2799ca6c96b37cbd70bfe68c96faa38b6f604908cbd`, firma v1/v2 Android Debug con huella `74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8`. Los tres DEX son idénticos al APK aprobado. Solo difieren dos JS, coincidentes con Git salvo normalización CRLF, y tres entradas de firma. La copia del agente 02B5 en disco conserva el hash aprobado y es compatible por código y contrato; no se verificó la combinación en vivo.
- Sin medición A/B física en 03C. Windows enumera la interfaz ADB y el dispositivo USB Samsung, pero faltaban el proceso y listener de ADB y el proceso del agente. Sin iniciar ADB no se pudo consultar identidad autorizada, hash instalado ni reverse. No se inició ni reinició el servidor, no se tocó el reverse ni se sustituyó el APK. El estado del APK instalado no se pudo releer; el último hash verificado previamente para el baseline es `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218`.
- PSS de app/renderer/total, CPU por proceso y global, RAM disponible, DOM, 403, navegación, actualizaciones de sesiones y telemetría, suspensión, SSE y estabilidad 30 min quedan sin datos físicos nuevos para ambos lados. No hay deltas absolutos ni porcentuales 03C. Las cifras de fases anteriores se conservan como históricas y Chromium de escritorio sigue siendo un proxy.

---


# Handoff — Fase 03A/03B (perfilado y optimización) → puerta de revisión independiente

**SHA de implementación: `bd3844b40d6e8a51814270834383365e9721dfce`** (rama `develop`, sobre la base aprobada `8277b95f`). Los commits posteriores solo tocan `docs/`. Artefactos: `%USERPROFILE%\PhoneBox-pilot-artifactsB-bd3844b4\` (clon limpio del SHA exacto, `MANIFEST.md`, `SHA256.txt`, logs); `02B5-8277b95f` se conserva intacto. **El candidato 02B5 sigue en ejecución en la tablet: no se paró, no se instaló APK, no se tocó el reverse `tcp:8765 → tcp:60546` ni el servidor ADB (PID 4748)**; solo hubo un `adb forward` temporal para el depurador del WebView, retirado (`forward --list` vacío).

Detalle: `PERFORMANCE.md` (hallazgos, optimizaciones, rechazos, resultados, verificación) y `PERFORMANCE-BASELINE.md` (cifras crudas). Se conserva el informe físico de Codex (sección 02B.5/02C, más abajo).

## Hallazgos [medidos]
- Agente: 0,18–0,37 % de CPU (16 lógicos), 62 MiB propios; el working set de 166 MiB es 69 % páginas compartibles. Un `nvidia-smi -lms 1000` permanente (CPU despreciable). Sin cuello de botella: **no se cambia el agente**.
- Tablet en reposo: app 17,8 % + renderer 15,6 % de un núcleo; PSS app 233 MiB, **suma de procesos del panel ≈ 436 MiB** (el PSS de 02C no incluye el renderer del WebView); Gráficos = 104 MiB (19 capas).
- Página: 5 layouts/s y ≈ 52 nodos/s de DOM idéntico reconstruido; ≈ 1,2 peticiones/s rechazadas con 403 (`/push`, `/approvals`) por el perfil piloto.

## Cambios (solo código del panel, `android/app/src/main/assets/www`)
`rebuild()`/`setText()`; tiles, indicadores, gráficos, **lista de sesiones** y línea de estado no se reconstruyen si no cambió lo que muestran; `chart()` no redibuja un canvas idéntico; `api()` retiene 60 s (hasta 10 min) las lecturas no esenciales que reciben 403. 5 pruebas nuevas (`idle-churn.spec.js`), 3 de ellas fallan sobre el código anterior. Sin cambios en agente, ADB, USB API, DTO ni aspecto.

## Resultados
- **Proxy de escritorio** [P] (no es la tablet): layouts −20 %, recálculos de estilo −32 %, nodos añadidos −62 %, tiempo de tarea ≈ −24 % (2 ejecuciones por lado).
- **Tablet: sin medir con el candidato.** Se mide tras la sustitución física, con el flujo de 02C.
- Peticiones 403: 36 en 30 s → estimado ≈ 3 (cálculo [E]).

## Verificación
UI completa 1505/1540 en la primera pasada con carga paralela; los 35 fallos son de temporización y sus 333 pruebas pasan al repetir con 3 workers (no se repitió la suite completa ni se comparó contra la base). Android `testDebugUnitTest lintDebug` OK, .NET 5959/5959, `check-release.py` PASS.

## Límites
Mejora en la tablet no verificada; objetivos de PSS < 200 MiB y de arranque < 2 s impracticables o no medidos sin rediseño/reinicio (ver `PERFORMANCE.md` §6); sin perfilador del agente (sin `dotnet-counters`); suspensión/reanudación y arranque no medidos.

## Siguiente
Revisión independiente; después sustitución física del APK/agente y comparación con las 61 muestras de 02C.

---

## 02B.5 · Verificación independiente y piloto físico 02C

**GO. Piloto de 30 minutos completado el 7 de diciembre de 2026. PhoneBox queda en ejecución.**

- Implementación `8277b95fd0ae4d5990c0b240b0fb88d5b82e382d`; HEAD documental verificado `4ad48af9921b060c869dc3a65dc35afa16a66e1c`. Solo se revisó el incremento desde 25fbbe38. Pasaron **119/119** pruebas dirigidas de ciclo de vida ADB, transporte y PhoneMic, sin repetir la suite completa.
- La ruta piloto elimina el borrado automático de reverse y lo excluye de la lista del protocolo. Cada socket de operación se verifica con la tabla TCP de Windows antes de enviar servicios. La comprobación no es una transacción con adbd. Bajo el modelo local y las limitaciones aceptadas, una sustitución con un PID distinto se rechaza antes del servicio y la carrera de borrado anterior queda eliminada. Norebind preserva los mappings existentes. El watchdog destructivo, el arranque de ADB y PhoneMic permanecen desactivados.
- Artefactos 02B5: **12/12** hashes y tamaños comprobados. EXE PE x64 sin Authenticode, SHA-256 `5ab4e10f84109063022736381de9541e6c96a7186e53a618892586840b06f194`. APK SHA-256 `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218`, firmas v1/v2 verificadas, certificado Android Debug `74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8`. Checkout limpio del SHA y logs de restore/publish/assembleDebug comprobados; sin reconstrucción independiente. Los hashes de la copia lanzada y el APK instalado también coinciden.
- Estado inicial: cuenta estándar sin elevar, SM-T580 autorizado con correlación PnP, sin APK ni mapping previos, ni agente ni listeners 8765/8766. Sin %APPDATA%/PhoneBox ni carpeta PhoneBoxPilot. El archivo previo %LOCALAPPDATA%/PhoneBox/claude-quota-schedule.json conserva el SHA-256 `d0a7fdaa821b2ec38c11ac3d8c69fe5d4a7029382e5f3d6d50bcf64938cdf33b`. Servidor ADB compartido PID 4748 preservado.
- Estado de entrega: PID **2076**, copia verificada en %LOCALAPPDATA%/PhoneBoxPilot/PhoneBoxAgent.exe, config propia mediante --config. Listeners **127.0.0.1:8765** y **127.0.0.1:60546**. Paquete net.oxog.phonebox.deskpanel instalado y enfocado. Mapping propio **Android tcp:8765 → PC tcp:60546**, transporte final 7 descubierto en vivo. Si el agente se detiene, seguir la limpieza manual del procedimiento para el mapping demostrado. No tocar otras reglas ni el servidor ADB.
- Verificación en vivo: la colisión norebind contra el mapping propio devolvió error y lo dejó igual. Los transportes 5 → 6 → 7 se observaron en dos desconexiones físicas. El SSE de diagnóstico cerró durante la desconexión y al reconectar entregó state/work con el esquema previsto. La tablet pasó por Dozing → Awake y volvió a la app. Sin conceder permisos opcionales de micrófono o contactos.
- USB autenticado: state, config, work y procs devolvieron 200; anónimo 401. Nueve peticiones prohibidas devolvieron 403, incluidos ejecutar, aprobar, trackpad, instalación, update, GitHub Stars, PhoneMic y emparejamiento Wi-Fi. Actualizaciones desactivadas y PhoneMic inactivo en la API local. No se observaron conexiones TCP externas en 52 instantáneas; no se trazaron lecturas de archivos de credenciales. Telemetría CPU/GPU/RAM y navegación en paisaje comprobadas. Dos sesiones Claude Code y una sesión real de prueba Codex con alias genéricos. Hooks locales de ambos proveedores devolvieron 200 vacío con una solicitud controlada y la cola quedó vacía; no se observaron diálogos nativos de CLI.
- MSI Thin 15 B12UC, i7-12650H, RTX 3050 Laptop, y SM-T580. **1802,11 s / 61 muestras**, sin reinicios observados ni cambios de PID, transporte o listeners y sin entradas de crash de la app. Pantalla despierta en las 61 muestras. Medias en reposo/navegación: CPU agente **0,125% / 0,115%** de 16 lógicos; working set **165,1 / 165,2 MiB**; CPU global tablet **5,82% / 6,63%**; PSS paquete **226,1 / 235,5 MiB**; RAM disponible tablet **599,2 / 587,0 MiB**. PSS máximo 244,4 MiB. Temperatura de batería **21,9–23,4 °C**, 100% con cable. No se midió autonomía ni se aisló el renderer WebView.
- Arranque en frío de Activity según Android: **2564 ms**. En la repetición sin gestos simultáneos se verificaron 3/3 cambios de página, observados por captura ADB en **3066–3112 ms** desde el envío del gesto. Incluye ADB, animación y captura; no es una medida de latencia táctil. Un intento anterior coincidió con la navegación del muestreador.
- Artefactos de evidencia: CSV de 61 muestras y capturas del panel y de sesiones en los outputs del chat. No se forzó reinicio ADB, reinicio del agente ni suspensión del MSI. Para Fase 03, medir rendimiento y estabilidad de jornada en el MSI, separar PSS de WebView y latencia de render, y completar la observación de prompts nativos si pasan a ser un requisito.

---


# Handoff — Fase 02B.5 (sin borrado de reverse; socket de operación atado al servidor) → puerta de revisión independiente

**SHA de implementación: `8277b95fd0ae4d5990c0b240b0fb88d5b82e382d`** (rama `develop`; el anterior `25fbbe38` queda superado, no usar). Los commits posteriores solo tocan `docs/`. Sin instalación de APK, sin ejecutar el agente, sin crear ni quitar reverse reales, sin tocar el servidor ADB compartido, sin push. Piloto físico **no iniciado**.

## Qué cambia
1. **Ningún borrado de reverse en el piloto.** Eliminados `RemoveOwnedPilotAsync`/`RemoveOwnedPilotRuleAsync`, la retirada al ignorar un teléfono y la entrada `reverse --remove` de `AdbOn`. `RemoveOwnRulesAsync` en el piloto solo registra que la regla se queda. `AdbServerLink` aplica además una **lista cerrada** (host: `devices-l`, `host-usb:get-serialno`, `host-transport-id:N:get-serialno|get-state`; dispositivo: `reverse:list-forward`, `reverse:forward:norebind:tcp:P;tcp:P`, `getprop sdk`, `pm path`, `dumpsys package`, `content query` de la clave, `content insert` del pin con patrón) y un `transport_id` numérico: `killforward`, `killforward-all` y cualquier otro servicio ni salen del proceso. Fuera del piloto no cambia nada.
2. **Asociación socket de operación ↔ instancia del servidor (viable y pequeña).** Nuevo `LoopbackTcpOwner.ServerPid` (~50 líneas, `GetExtendedTcpTable`, sin administrador): PID que posee el extremo *servidor* de una conexión loopback. `ConnectAsync` lo registra para la conexión `track-devices-l`; **cada socket de operación se comprueba tras conectar y antes de enviar `host:transport-id` o cualquier servicio**; si el PID difiere, o no se puede determinar, no se envía nada y el enlace queda invalidado para siempre (se exige un enlace nuevo con verificación completa). El par de una conexión TCP establecida es fijo, así que lo verificado es lo que recibe el servicio. `transport_id` y la correlación USB física se conservan.
3. Docs: `PILOT-PROCEDURE.md` (el piloto deja su regla; limpieza manual con condiciones), `SECURITY.md`, `DECISIONS.md`.

## Servicios mutantes que quedan (exactos)
Solo dos, ambos con el socket ya atado y precedidos de identificación USB nueva: `reverse:forward:norebind:tcp:8765;tcp:8765` y `shell:content insert --uri <pin> --bind fp:s:…` (pin del certificado en la app). No hay ninguna otra escritura.

## Limitaciones declaradas (no se afirma más)
- **No es una transacción con adbd.** Se verifica el proceso que acepta el socket, no el estado de la tablet entre pasos; `norebind` es la defensa en el lado dispositivo, y su semántica real en adbd no se ejerció en la tablet.
- El PID viene de una instantánea de la tabla TCP del SO; no cubre un proceso hostil que herede el mismo PID ni un cliente ADB local malicioso. Solo Windows; en otro SO el piloto rechaza usar el servidor (fail-closed).
- **Reverse huérfano al parar**: aceptado. Apunta a `127.0.0.1:<puerto-túnel>` del PC; sin agente no hay listener y sin la clave del túnel no hay acceso. El siguiente arranque la trata como ajena (no la reclama). Limpieza manual no atómica documentada (`--list` y `--remove` no son compare-and-delete).
- Creación con respuesta perdida: no se reclama la propiedad (queda como ajena).

## Verificación
- Pruebas dirigidas (ciclo de vida ADB + transporte): 98/98. Suite .NET completa (una vez): **5959/5959**. Python (`check-release.py`, `test-winget-manifests.py`): PASS; `test-bridge-checks.py` falla por un ejecutable ausente del entorno (WinError 2), ajeno a ADB. Sin repetir Android ni frontend.
- Pruebas nuevas: no-borrado en 10 condiciones de ciclo de vida (parada, parada cancelada, USB desconectado, transporte cambiado, servidor sustituido/perdido, teléfono ignorado, aprovisionamiento fallido, mapeo sustituido concurrentemente, excepción); lista cerrada del protocolo (8 servicios + id no numérico); sustitución antes de abrir el socket, entre conectar y enviar, `transport_id` reutilizado, observador perdido, escrituras rechazadas tras invalidación, PID no atribuible, mapeos ajenos intactos, consulta real de la tabla TCP del SO.
- **Mutaciones detectadas**: (M1) permitir `killforward` en el protocolo → 2 fallos; (M2) saltar la comprobación de PID → 4 fallos; (M3) reintroducir el borrado en la parada → 8 fallos.
- Lectura real, solo lectura, contra el servidor ADB en uso (PID 4748) con la SM-T580: `LiveIdentificationOfTheConnectedTablet` pasa (resolución del PID y servicios de solo lectura sobre el mismo enlace; sin reverse creado ni quitado).
- Artefactos: `%USERPROFILE%\PhoneBox-pilot-artifactsB5-8277b95f\` (reconstruidos desde clon limpio del SHA exacto; `MANIFEST.md`, `SHA256.txt`, logs). Los candidatos 02B1–02B4 se conservan.

## Siguiente
Revisión independiente de 02B.5. Fase 02C (instalación física) sigue bloqueada hasta entonces.

---

## 02B.4 · Verificación independiente y decisión de 02C

**NO-GO para instalar 25fbbe3884d5096949ded3a9e4b11809a0f1fde9.** El problema material pendiente es la eliminación de un reverse ajeno, no la ausencia de atomicidad por sí sola.

- Se verificaron 90/90 pruebas dirigidas de ciclo de vida ADB, transporte y PhoneMic. No se repitió la suite completa. HEAD a9e565cc solo añade documentación.
- Watchdog destructivo y arranque implícito eliminados en la ruta piloto; PhoneMic permanece inactivo incluso con Enabled=true. El enlace solo abre TCP local, usa un servidor existente y el llamador limita los servicios y exige un transport_id verificado. La salida USB, credenciales y aprobaciones conservan sus límites.
- Creación: norebind protege la regla existente del dispositivo que recibe la petición. La pérdida de track-devices-l invalida el enlace observado. AdbServerLink.cs:106–129 abre un socket nuevo y comprueba la pérdida después del servicio, que ya pudo surtir efecto. Si un servidor de reemplazo reutiliza el ID antes de que el observador procese el cierre, el servicio puede alcanzar otro dispositivo. El efecto más serio es killforward:tcp:8765, que elimina por puerto sin comprobar destino. La lista se consultó en el dispositivo y servidor anteriores. El fallo posterior no restaura el mapping ajeno. Incluso en el mismo servidor, una sustitución del mapping entre list y killforward puede producir la misma pérdida. Ver AdbReverse.cs:63–68,1155–1165.
- Para desbloquear: retirar el borrado automático del perfil y mantener la retirada manual con comprobación de propiedad, o garantizar identidad y propiedad antes del efecto. Validar también la identidad de la instancia para el socket de cada escritura antes de enviar el servicio, y conservar la lista cerrada y norebind. Probar en fixture el reemplazo en el límite de la operación. No forzar un reinicio físico del servidor compartido.
- Coinciden los 12 hashes y tamaños del paquete y los dos hashes esperados. PE x64. apksig valida v1/v2 con Android Debug y huella 74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8. Checkout de build limpio y SHA exacto comprobados con logs de restore/publish/assembleDebug. Sin rebuild independiente.
- Preflight de solo lectura: SM-T580, transport_id 3 descubierto en la sesión, coincidencia entre selector USB y selector por ID, mismo servidor antes y después, sin APK ni reverse. No se instaló, no se lanzó el agente, ni se cambió ADB. No hubo rollback, capturas, mediciones ni prueba de 30 minutos. Mantener el MSI Thin 15 B12UC como referencia del futuro piloto.

---


# Handoff — Fase 02B.4 (ciclo de vida mínimo y seguro de ADB) → puerta de revisión independiente

**SHA de implementación: `25fbbe3884d5096949ded3a9e4b11809a0f1fde9`** (rama `develop`; rechazado `116601c5`). Los commits posteriores solo tocan `docs/`. Sin instalación de APK, sin ejecutar el agente, sin reverse en la tablet, sin tocar el servidor ADB compartido, sin push. Piloto físico **no iniciado**.

## Enfoque: simplificar, no apilar capas
En el perfil piloto el agente **ya no ejecuta el programa `adb`**. Habla el protocolo de host de ADB (`AdbServerLink.cs`, ~200 líneas, sin implementar ADB completo) con el servidor local existente: una conexión `host:track-devices-l` abierta mientras viva esa instancia de servidor y una conexión corta por operación (`host:transport-id:N` + un servicio). Protocolo verificado contra el servidor real en solo lectura (formatos de `host:devices-l`, `host-usb:get-serialno`, `host-transport-id:N:…`, `reverse:list-forward`, `shell:getprop`). Funciones fuera de alcance desactivadas: despertar, abrir panel, app de inicio, mantener pantalla, standby, suspensión, PhoneMic.

## Los cuatro defectos
1. **Recuperación destructiva (cerrado).** `RestartAdbServerAsync` y `RestartDue` devuelven sin hacer nada en piloto; la ronda del piloto no ejecuta nunca `adb` (ni siquiera puede arrancar un servidor automáticamente, que es lo que hace el cliente de línea de comandos si no hay ninguno). Si no hay servidor: diagnóstico claro, reintento con espera creciente (4, 8 … 60 s), sin iniciarlo. Fuera del piloto el watchdog sigue igual. Tests: servidor que acepta y nunca responde, 4 rondas con el minuto de silencio simulado → 0 búsquedas de PID del servidor, ningún `adb` ejecutado (fake de línea de comandos que registra llamadas); servidor perdido y reiniciado a mano → se recoge de nuevo; fuera del piloto el `kill-server` sigue ocurriendo.
2. **Reglas reverse ajenas (cerrado).** Antes de crear: identidad verificada, `reverse:list-forward`, y solo si la tablet no tiene regla para `tcp:8765`. Se crea con `reverse:forward:norebind:` (equivalente de `adb reverse --no-rebind`: adbd responde FAIL "cannot rebind existing socket" si existe; su tabla de listeners lo decide de forma atómica en el lado de la tablet). Propiedad = la regla que adb aceptó a esta sesión, con (serial, transport_id, instancia de servidor); el puerto igual **no** implica propiedad. Solo se retira una regla propia, y solo si servidor, transporte y la regla listada siguen siendo exactamente los creados. Tests: regla en conflicto, regla ajena con el mismo destino, regla creada entre la comprobación y la creación (FAIL, no se reclama ni se retira), regla propia correcta, servidor reiniciado, transporte cambiado, limpieza segura.
3. **Identidad del servidor (cerrado con límite documentado).** Cada binding lleva la `Generation` del enlace; sin `transport_id` no hay binding (retirado el respaldo por serial); cualquier escritura repite la identificación sobre el mismo enlace y solo se envía una lista corta permitida de llamadas; pérdida o sustitución del servidor ⇒ enlace muerto ⇒ selección y propiedad descartadas; un servidor nuevo se verifica desde cero y un `transport_id` reutilizado no autoriza nada. Tests: servidor sustituido con el mismo id, id cambiado, desconexión, escritura tras invalidación (ni siquiera lecturas), llamadas no permitidas, filas sin id. **No es atómico**: un servidor sustituido en los milisegundos entre la comprobación de enlace vivo y la conexión de la operación se detecta justo después (la operación falla y se descarta la selección), no antes.
4. **PhoneMic (cerrado).** Con perfil piloto: `Enabled` falso, `PhoneState()` nulo, `ExecuteAsync` termina en estado `off` sin crear salida de audio ni ejecutar `adb`, y `/api/phone-mic/setup` y `/api/phone/open` quedan bloqueados en todos los canales. Fuera del piloto sin cambios.

## Mutaciones comprobadas
Watchdog activado en piloto → 1 fallo; `norebind` quitado → 4 fallos; propiedad inferida por puerto → 2 fallos; sin identificación nueva antes de escribir → 1 fallo; PhoneMic sin guarda → 1 fallo.

## Pruebas
`AdbLifecycleTests` (18, servidor ADB falso por TCP) + `PilotUsbTransportTests` + PhoneMic: 90/90 dirigidas; los tests heredados del flujo por línea de comandos declaran ahora `Pilot = false`. Suite .NET completa (una vez): **5930/5930**. Python: `check-release`, `test-agent-stream`, `test-bridge-checks` OK. Frontend/Android sin cambios.

## Evidencia en la SM-T580 (solo lectura)
Por el nuevo enlace: `serial=<serial> transport=3 fallback=True sdk=32 reverseRules=[] windows=04E8:6860`. Servidor ADB (PID 4748) y autorización intactos; ninguna regla creada.

## Límites aceptados y riesgos residuales
- `norebind` real de adbd no ejercitado en la tablet (restricción de la fase); formato de respuesta de `reverse:forward` tomado de la fuente de adbd y probado contra un servidor falso.
- Si el agente muere sin parada normal, su regla queda en la tablet y el siguiente arranque la trata como ajena y no crea otra: hay que quitarla a mano (`PILOT-PROCEDURE.md`). Una creación con respuesta perdida (timeout) tampoco se reclama.
- El servidor tiene que estar ya en marcha antes de lanzar el agente (o en menos de 60 s después).
- Tablets con Android 6 o anterior no se usan en el piloto. La ruta `&MI_` de Windows sigue sin probar en hardware. USB virtual presentado como USB real cumpliría la evidencia.

## Artefactos
`%USERPROFILE%\PhoneBox-pilot-artifacts\02B4-25fbbe38\` (`MANIFEST.md`, `SHA256.txt`, `logs\`; checkout limpio del SHA exacto, `git status` vacío; 02B1, 02B2 y 02B3 intactos).
- `agent\PhoneBoxAgent.exe`: SHA-256 `2CBD3A7B8040ED08B49515C85D352AC1E9DDBD50C0320CDA7BE43F2737AB9066`, 182 614 564 B, PE x64, sin Authenticode.
- `android\app-debug.apk`: SHA-256 `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218`, 4 434 994 B, v1+v2 debug (`74e7c3f0…b3d3b2a8`), idéntico a los anteriores.

## Pendiente
Revisión independiente de `116601c5..25fbbe38`; después piloto físico 02C con el paquete 02B4 y `PILOT-PROCEDURE.md` (sección «Comportamiento de ADB en el piloto»). Sin mediciones de rendimiento aún.

---


## 02B.3 · Verificación independiente y decisión de 02C

**NO-GO para instalar el candidato 116601c5.** La identificación USB de solo lectura del SM-T580 funciona, pero el código puede reiniciar el servidor ADB compartido y no mantiene una identidad de servidor estable entre la validación y la operación. También queda abierta una vía ADB fuera del perfil mediante PhoneMic.

- El servidor local existente identificó la misma tablet mediante el selector USB y el transport_id 3 descubierto en esta ejecución; estado device, modelo SM-T580, una coincidencia PnP presente, sin campo usb:. El dueño del listener 5037 permaneció igual. Sin APK ni reverse de PhoneBox, sin agente ni listeners 8765/8766. No se instaló ni arrancó el candidato. El archivo previo claude-quota-schedule.json conserva los 205 bytes y hash registrados en 02B.2.
- Pasaron **168/168** tests dirigidos de transporte, autorización, reverse y UsbLink, incluidas las **69/69** de PilotUsbTransportTests y PilotApiWiringTests que se confirmaron también por separado. El test en hardware se contrastó además mediante consultas ADB de solo lectura; no se repitió la suite completa.
- Coinciden los 12 hashes y tamaños del paquete, incluidos los binarios del manifiesto. Confirmados PE x64 sin Authenticode y firmas APK v1/v2 con Android Debug y huella 74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8. Checkout de build limpio en el SHA; logs de restauración, publish y assembleDebug comprobados; sin rebuild independiente.
- Bloqueo de preservación: AdbReverse.cs:290–325,393–403,739–745 conserva el watchdog con kill-server y terminación del PID incluso en piloto. Además, el flujo de AdbReverse.cs:851–875 sigue reemplazando un reverse ajeno en el mismo extremo Android. En piloto, desactivar el reinicio automático y rechazar un reverse preexistente ajeno con una operación que no permita sustitución.
- Bloqueo de identidad: PilotUsbTransport.cs:7–9,90–99 compara serial, id y modo. No identifica la instancia del servidor. AdbReverse.cs:34–48 valida mediante un proceso y ejecuta mediante otro; conserva -s si falta id y no revalida esas escrituras. La clasificación USB y el id deben quedar vinculados a una sesión del mismo servidor; perderla debe abortar la operación. Rechazar escrituras sin id. Probar reemplazo de servidor con id reutilizado y sin evidencias ambiguas. El test actual de reinicio con el mismo id acepta expresamente la vinculación.
- PhoneMic.cs:135–171,287–300 conserva el acceso por serial y arranca si la configuración lo habilita. Deshabilitar el servicio en el límite del perfil, también con Enabled=true. UpdateService conserva la salida de piloto antes de efectos.
- Sin pruebas runtime del agente, capturas ni mediciones de 30 minutos. No hubo rollback. Mantener el candidato sin instalar hasta corregir y verificar estos límites.

---


# Handoff — Fase 02B.3 (identificación USB física en Windows) → puerta de revisión independiente

**SHA de implementación: `116601c5c2afbab8f36cae258ce5879033d23e12`** (rama `develop`; aprobado anterior `74bb46e3`). Los commits posteriores solo tocan `docs/`. Sin instalación, sin ejecutar el agente, sin push. Piloto físico **no iniciado**.

## Causa raíz confirmada
El agente exigía el campo `usb:` de `adb devices -l`. adb 37.0.1 con backend LIBADBUSB en Windows no lo imprime (`get-devpath` = `unknown`), aunque el servidor clasifica el transporte como USB (`adb -d get-state` = `device`, `-d get-serialno` = serial de la tablet). La implementación NATIVE de AOSP tampoco garantiza devpath, así que cambiar de backend no era una solución.

## Implementación
- `PilotUsbTransport.cs` (nuevo): identificación pura y testeable. Primario: campo `usb:` (sin cambios). Respaldo **solo en Windows, servidor ADB local y solo si falta `usb:`**, exige todo: (a) fila `device` con `transport_id` y serial único, no de red ni `emulator-*`; (b) `adb -d get-serialno` devuelve ese serial (`-d` es el selector de transporte USB de adb: no elige emuladores, TCP ni mDNS y falla con varios USB); (c) `adb -t <id> get-serialno` y `get-state` coinciden; (d) Windows lista exactamente un dispositivo USB presente con interfaz ADB cuyo ID de instancia es `USB\VID_xxxx&PID_xxxx\<serial>` (mismo serial, sin distinguir mayúsculas). Cualquier fallo, error de enumeración o ambigüedad rechaza el dispositivo. No hay VID/PID/modelo/fabricante fijados ni anulación.
- `WindowsAdbInterfaces.cs` (nuevo): enumeración con la API documentada CfgMgr32 (`CM_Get_Device_Interface_List`, GUID de interfaz ADB, solo presentes); resuelve interfaces `&MI_nn` a su dispositivo padre. Sin dependencias nuevas.
- `AdbReverse.cs`: la selección del piloto se reconstruye cada ronda (`_bound`); toda orden sobre una tableta pasa por `AdbOn`: debe estar verificada en la ronda, se dirige con `-t <transport_id>` (con `-s` solo si adb no imprime id y el campo `usb:` está presente) y, si modifica la tableta, va precedida de una identificación nueva completa. Se descarta la selección ante desconexión, reinicio del servidor, id distinto, pérdida de autorización o de evidencia USB. No se modifica ni se desconecta ningún otro dispositivo; no se reinicia ADB.

## Evidencia en la SM-T580 (solo lectura)
Prueba en vivo (`PHONEBOX_LIVE_ADB`, solo `devices -l`, `-d get-serialno`, `-t get-serialno/get-state` y la lista de Windows): `serial=<serial> transport=3 fallback=True windows=04E8:6860`. El servidor ADB (PID 4748), el dispositivo y su autorización quedaron intactos; no se instaló, lanzó ni se creó reverse. Nota: el `transport_id` pasó de 2 a 3 entre dos consultas (reconexión) con el mismo servidor: confirma que el id no es estable y que la revalidación es necesaria.

## Análisis de seguridad del respaldo
- Autoridad: la clasificación USB es de adb (`-d`), no un heurístico de nombre; Windows aporta la presencia física y la correlación exacta por serial. Ninguna de las dos señales basta sola (serial, modelo, fabricante, autorización o presencia en Windows no aceptan por sí solos).
- Excluidos: red (`ip:puerto`, mDNS), emuladores, no autorizados, offline, sin `transport_id`, serial duplicado, `-d` ambiguo, enumeración fallida, dos dispositivos Windows con el mismo serial y distinto VID/PID.
- TOCTOU: ventana mínima (identificación inmediatamente antes de cada orden que modifica; `-t` fija la conexión). Las órdenes de solo lectura no revalidan.
- Límites aceptados: USB virtual que Windows presente como dispositivo USB real (p. ej. USB/IP) cumpliría la evidencia; con dos dispositivos USB conectados `-d` falla y el respaldo no acepta ninguno (falla cerrado); la ruta `&MI_` y la enumeración con interfaz distinta de GUID ADB no se han probado en hardware (solo lógica con fixtures; falla cerrado); `PhoneMic` (desactivado por defecto) y `UpdateService` (inactivo en el piloto) siguen usando `-s`; el `adb` de scrcpy 37.0.1 y no el SDK 37.0.3 es el servidor en uso.

## Pruebas
- `PilotUsbTransportTests`: **53/53** (metadatos `usb:`, respaldo válido, interfaz Windows ausente, serial distinto, correlación ambigua, red con serial coincidente, emulador, mDNS, no autorizado, offline, sin id, `transport_id` cambiado, reinicio del servidor, desconexión USB, fallo de enumeración, dispositivos ajenos intactos, orden con `-t`, orden rechazada si la identidad cambió, ronda sin evidencia). Mutaciones comprobadas: sin correlación Windows → 6 fallos; sin comprobación de `-d` → 1; sin revalidación antes de modificar → 1.
- Regresión dirigida (AdbReverse, Pilot*, UsbLink, AdbWake, PhoneLink): 339/339. Suite .NET completa (una vez): **5914/5914**. Python: `check-release`, `test-agent-stream`, `test-bridge-checks` OK. Frontend/Android sin cambios (APK idéntico al de 02B.2).

## Artefactos nuevos
`%USERPROFILE%\PhoneBox-pilot-artifacts\02B3-116601c5\` (`MANIFEST.md`, `SHA256.txt`, `logs\`; construido desde un checkout limpio del SHA exacto, `git status` vacío; 02B1 y 02B2 intactos).
- `agent\PhoneBoxAgent.exe`: SHA-256 `0FC67C2110C162862792F9A16D1BAE01C641382D8EAC7801768FDBFD5C39E2C3`, 182 585 892 B, PE x64, sin Authenticode.
- `android\app-debug.apk`: SHA-256 `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218`, 4 434 994 B, firma v1+v2 debug (`74e7c3f0…b3d3b2a8`).

## Pendiente
Revisión independiente de `74bb46e3..116601c5`; después el piloto físico (02C) con la tablet conectada, usando el paquete 02B3 y `PILOT-PROCEDURE.md` actualizado (selección `-t`). Sin bloqueos técnicos conocidos. Sin mediciones de rendimiento todavía.

---


## 02C · Compatibilidad ADB en Windows

**GO de seguridad previo vigente. Piloto físico sin iniciar.** El SM-T580 está autorizado y conectado físicamente. El servidor principal confirma el transporte con `adb -P 5037 -d get-state` y la selección USB `-d` devuelve un serial que coincide exactamente con la instancia PnP presente `USB\VID_04E8&PID_6860`. La fila de `devices -l` carece de `usb:`; `get-devpath` devuelve `unknown`. El binario aprobado exige ese campo.

- Servidor principal: PID 4748, puerto 5037, ADB 37.0.1 de scrcpy v5.0.1 en WinGet, backend LIBADBUSB. Sin scrcpy/Studio activos ni clientes TCP persistentes observados en la instantánea. Al terminar seguía el mismo PID, dispositivo autorizado y cero reverse.
- Inventario: WinGet scrcpy 37.0.1; Android SDK dentro de LocalCache de Claude 37.0.3; Google Play Games 33.0.3 en el directorio versionado y en `current`; OBS DroidCam 33.0.1. El ANDROID_HOME de usuario apunta a una ruta distinta de la copia encontrada. Sin overrides ADB relevantes iniciales.
- Aislamiento: `adb -P <puerto> --one-device <serial-verificado> nodaemon server`, sin `-a`, ligado solo a 127.0.0.1. Se probaron 37.0.1 NATIVE en 15037 y 37.0.3 LIBADBUSB/NATIVE en 15140/15141. NATIVE se seleccionó con `ADB_USB_LEGACY=1` y `ADB_LIBUSB=0` solo en el proceso, con `ADB_MDNS_AUTO_CONNECT=0`. Los tres servidores temporales devolvieron una lista vacía mientras el servidor principal conservaba la tablet. Se cerraron solo sus propios PID. El intento anterior con `-L tcp:127.0.0.1:15037` falló porque la versión no admite hostname explícito en el listener.
- Causa confirmada del bloqueo: el filtro usa la ruta de dispositivo visible en la salida de ADB como requisito. La ruta falta aunque el servidor clasifica el transporte como USB. La implementación NATIVE de AOSP registra USB con devpath nulo, por lo que cambiar a NATIVE no garantiza esa metadata. La lista vacía de los servidores aislados es compatible con el servidor principal reteniendo la interfaz; no se verificó la exclusividad de la interfaz ni la salida 37.0.3 con posesión efectiva del dispositivo.
- Alternativa para revisión, sin implementar: correlacionar el/los transportes reportados por el selector USB del servidor ADB con una instancia ADB presente bajo un padre USB en Windows, comprobar coincidencia exacta del serial de hardware de la instancia y fijar las operaciones al transport ID del mismo servidor. Fallar si hay ambigüedad, si el servidor reinicia o si se pierde la correlación. Mantener el requisito actual para otros entornos.
- Se recalcularon los hashes del EXE y APK aprobados. No se instaló, no se lanzó el agente, ni se cambió PATH, binarios o autorizaciones. No se ejecutó la matriz en vivo ni la prueba de 30 minutos. No hay mediciones de rendimiento.

---


## Verificación independiente de 02B.2 y preflight de 02C

**GO de seguridad para `74bb46e302221f7cfd5f87a8e64b93bac84f3da5`. Piloto físico bloqueado antes de la instalación por la identificación del transporte ADB.**

- F02-01 cerrado. `UpdateService.ExecuteAsync` devuelve antes de la limpieza, y las entradas de red y aplicación conservan sus guardas. Las pruebas de ficheros centinela pasaron.
- F02-03 cerrado. La proyección USB aplica claves por widget, tipos JSON estrictos, enumeraciones y rangos. Pasaron los controles del JSON serializado con centinelas cortos y configuraciones válidas. Las etiquetas libres siguen vacías según el alcance aceptado. Las funciones de renderizado de metadatos de página insertan texto o iconos del catálogo.
- Reejecución independiente dirigida en .NET 10: **55/55** en `PilotApiWiringTests` y `PilotRemediationTests`. No se repitieron la suite completa, Python ni Playwright. Las cifras del handoff previo siguen siendo evidencia de implementación.
- Los **12 hashes y tamaños** listados en `SHA256.txt` coinciden. El EXE es PE x64 sin Authenticode. `apksig` verificó v1 y v2 del APK con el certificado Android Debug y huella SHA-256 `74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8`. Checkout de build comprobado limpio en el SHA y logs de restauración, publish y assembleDebug comprobados. Sin rebuild independiente.
- Preflight del MSI Thin 15 B12UC, Intel Core i7-12650H. ADB 37.0.1, backend LIBADBUSB, devuelve `device` y la consulta de modelo confirma SM-T580. La fila carece de `usb:` y `get-devpath` devuelve `unknown`. Windows enumera SAMSUNG_Android como dispositivo USB. El candidato exige `usb:` y descartaría esa fila, por lo que no se inició el piloto. No se modificó ni reinició el servidor ADB.
- Estado inicial: sin agente ni listeners en 8765/8766, sin APK de PhoneBox ni reverse en la tablet. `%APPDATA%/PhoneBox` y `%LOCALAPPDATA%/PhoneBoxPilot` ausentes. `%LOCALAPPDATA%/PhoneBox` contiene únicamente el archivo preexistente `claude-quota-schedule.json` de 205 bytes, SHA-256 `d0a7fdaa821b2ec38c11ac3d8c69fe5d4a7029382e5f3d6d50bcf64938cdf33b`. No se lanzó el agente, no se instaló nada y no hubo rollback.
- El procedimiento corregido limita la reversión al PID verificado y al extremo Android `tcp:8765` si apunta al puerto dinámico del piloto. Para la ejecución, usar el paquete 02B2 verificado aunque la cabecera y un ejemplo del procedimiento aún hagan referencia a 02B1. Si existe una instalación o un reverse en ese extremo durante el siguiente preflight, detenerse antes de reemplazarlos para preservar el estado inicial.
- Pendiente para 02C: conseguir evidencia de transporte físico aceptada por el candidato sin relajar el filtro ni reiniciar ADB ajeno. Luego validar listeners y autorización, arranque y navegación, telemetría y sesiones, aprobaciones locales, desconexión, SSE, suspensión y estabilidad de 30 minutos. No hay medidas de rendimiento del piloto ni capturas físicas. Fase 03 debe usar las cifras de este portátil una vez medidas.

---


# Handoff — Fase 02B.2 (remediación final dirigida) → Codex (puerta de revisión independiente)

**SHA de implementación: `74bb46e302221f7cfd5f87a8e64b93bac84f3da5`** (rama `develop`; anterior `c67dbc46`). Commits: `UpdateService` F02‑01, esquemas de widgets F02‑03 y tests. Los commits posteriores solo tocan `docs/`.
No se instaló ningún APK ni se ejecutó el agente físico; el piloto sigue pendiente de la revisión.

## F02‑01 cerrado: `UpdateService` sin efectos en el sistema de ficheros
- `ExecuteAsync` devuelve **antes** de `CleanupOldFiles`, de `CleanupBundleLeftovers` y de `RemoveFrameworkDependentLeftovers` si `Pilot` está activo (no limpia, no borra, no crea carpetas, no comprueba, no descarga, no instala). Fuera del piloto el comportamiento no cambia (sujeto a la política de repos de confianza: un repo no confiable sigue limpiando sus propios restos pero no usa la red).
- `CleanupOldFiles(installDir, downloads)` recibe las carpetas por parámetro y el servicio tiene `InstallDirectory` (init, por defecto la real) para que las pruebas usen carpetas temporales.
- Pruebas (`PilotRemediationTests`): ficheros `.old`, descargas en caché antiguas y una subcarpeta centinela en carpetas temporales; tras arrancar el servicio, `Check`, `Apply`, `InstallApp` y `Prefetch` bajo el piloto, rutas, contenidos SHA‑256 y marcas de tiempo son idénticos y una carpeta de descargas inexistente sigue sin existir (con repo propio y con repo upstream). Control: sin piloto y repo de confianza, la limpieza sí borra. **Comprobación de mutación**: con la limpieza antes del `return` las 2 pruebas del piloto fallan.

## F02‑03 cerrado: esquemas estrictos de opciones de widget
`PilotWidgetOptions.cs` sustituye a `SafeOptions`. Esquemas explícitos según lo que leen `android/app/src/main/assets/www/widgets/*.js`:
| Widget | Opciones permitidas |
|---|---|
| clock | `status`, `date` (bool), `align` ∈ {center}; `weather=false` fijo |
| analog | `seconds`, `numbers` (bool) (sin `zone` ni `label`: cadenas libres) |
| stat, gauge | `metric` ∈ tabla METRICS sin `ping` |
| chart | `metrics`: 1–4 elementos de esa tabla (un elemento inválido rechaza la lista) |
| gpu | `adapter` entero 0–3 |
| topprocs | `sort` ∈ {cpu, mem} |
| processes | ninguna; `allowKill=false` fijo |
| sessions | `layout` ∈ {list} |
| meters, label | ninguna (el texto de `label` es texto libre: por defecto vacío) |
Claves desconocidas, cadenas fuera de la enumeración, tipos erróneos y números fuera de rango se omiten y el panel usa su valor por defecto. Ya no hay umbral de longitud ni detección por patrón. Pruebas contra el `/api/config` serializado real (`WidgetOptionsFollowTheExplicitPerWidgetSchemas`): centinelas de credencial, URL privada, ruta, clave desconocida, cadena inesperada en clave conocida, tipos inválidos y fuera de rango; ninguno aparece en el cuerpo y las opciones válidas siguen llegando.
Límite conocido (no ampliado): `Title`/`Icon`/`Id` de páginas y widgets son texto del propio usuario y siguen viajando.

## Rollback corregido (`PILOT-PROCEDURE.md`)
Se registra el estado inicial antes de instalar; el reverse a quitar es el extremo Android `tcp:8765`, solo tras verificar el dispositivo USB autorizado y que `reverse --list` apunta al puerto dinámico del listener del piloto; `--remove tcp:8765` (nunca `--remove-all` ni `kill-server`); solo se para el PID verificado por ruta exacta; no se borran carpetas de `APPDATA`/`LOCALAPPDATA` ni `claude-quota-schedule.json`; no se revocan autorizaciones ADB ajenas.

## Verificación
.NET completo **5861/5861** (una vez); Python (`check-release`, `test-agent-stream`, `test-bridge-checks`) OK; Playwright dirigido (clock‑colon, sessions‑layout, widgets‑clock‑refresh, night‑clock‑fit) 10/10, sin repetir la suite. Código Android y frontend sin cambios.

## Artefactos nuevos (checkout limpio de `74bb46e3`, `git status` vacío; no sobrescriben `02B1-c67dbc46`)
`%USERPROFILE%\PhoneBox-pilot-artifacts\02B2-74bb46e3\` (logs, `SHA256.txt`, `MANIFEST.md`).
| Archivo | Bytes | SHA-256 |
|---|---|---|
| `agent\PhoneBoxAgent.exe` (PE x64, self-contained, sin firmar) | 182 565 412 | `AECAF4BF45690854B0E3DBCF82C5079C015F9F6EFB98C8959AE64B9D2AC59F67` |
| `android\app-debug.apk` (v1+v2, `CN=Android Debug`, cert SHA‑256 `74e7c3f0…b3d3b2a8`) | 4 434 994 | `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218` |
El APK es idéntico al anterior porque Android no cambió.

## Bloqueos concretos restantes
Ninguno conocido. Pendiente: revisión independiente y validación física (02C).

---

# Handoff — Fase 02B.1 (remediación) → Codex (puerta de revisión independiente)

**SHA de implementación: `c67dbc467a3f0dbfd9e88eda2118256b98d954d0`** (rama `develop`, base revisada `12b007c6`, upstream `1b43c8c9`). Los commits posteriores solo tocan `docs/`.
Commits: `1c1f35da` F02‑01/02 · `557b4ea4` F02‑04/05 · `8416fb79` F02‑06 · `7f76889f` F02‑03 · `c67dbc46` F02‑07 (tests).

## Matriz de remediación
| Hallazgo | Corrección | Prueba |
|---|---|---|
| F02‑01 updates | `UpdateService` rechaza check/descarga/prefetch/aplicación/endpoint local dentro del servicio bajo el piloto; `Auto=true` y config no lo anulan; solo repos de `PilotProfile.TrustedUpdateRepos` (`AVL05/phonebox`), upstream nunca; `GhTokenAsync` nulo bajo piloto | `PilotRemediationTests` (release upstream simulado, contador de red/descargas/ejecución = 0; control con piloto off y repo confiable) |
| F02‑02 GitHub | `GitHubMonitor`/`GitHubStars` no arrancan ni invocan `gh` (runner falso con contador); `WorkFeed.Build(redact)` omite `github` | `PilotRemediationTests`, `PilotApiWiringTests` (respuesta serializada sin datos GitHub) |
| F02‑03 DTO USB | `PilotApi.cs`: middleware terminal tras `RequestGate` que responde `/api/state|stream|config|work|procs` solo con DTOs tipados mínimos; ids opacos y alias genéricos; solo Claude Code y Codex; sin títulos, prompts, aprobaciones, PIDs, rutas, repos, WorkBuddy/GitHub, fondos/medios; ruta GET exacta (`PilotProfile.PhoneAllowed`), `/api/adb` bloqueado en local; ningún handler upstream alcanzable | `PilotApiWiringTests` con centinelas en sockets reales (HTTP y SSE completos) y controles |
| F02‑04 RuleEngine | `Shortcuts.Run` y la costura `RuleEngine.RunShortcut` rechazan bajo piloto (activar y deshacer) en el límite de ejecución | ejecutor centinela = 0 llamadas; control con piloto off |
| F02‑05 USB físico | `WifiAdb` rechaza pair/connect; `AdbReverse.Ensure` filtra por `PilotProfile.PhysicalUsbSerials` (`adb devices -l`, campo `usb:`, estado `device`, no serial de red) y valida la selección efectiva antes de `adb reverse`; no desconecta ni modifica otros dispositivos | serial de red guardado/seleccionado, mDNS, USB autorizado, USB no autorizado |
| F02‑06 listeners | `tools/pilot-listeners-check.ps1` exige `-ProcessId` exacto, proceso existente (y ruta exacta opcional), exactamente dos listeners 127.0.0.1 (8765 + túnel), rechaza otras direcciones, 8766 abierto, evidencia ausente/ambigua; salida ≠0 en fallo; eliminada la comprobación de prefijos shortcuts/icon | pruebas con powershell.exe real: 0 sockets, faltante, inesperado, válido |
| F02‑07 integración | Tests de producción: activación por defecto, registro de servicios, serialización real HTTP/SSE, autorización, monitores con credenciales inactivos, SSE termina al revocar la clave o perder el transporte | `PilotApiWiringTests` (15), `PilotRemediationTests`, `PilotProfileTests` |

## Verificación (sobre el árbol de `c67dbc46`)
- .NET: `dotnet test agent/PhoneBox.Agent.Tests` → **5857/5857** (baseline 5723; +134 nuevas). Tests de upstream ejecutados con el perfil desactivado por el inicializador del ensamblado de pruebas; los del piloto con el perfil explícito.
- Android (`ANDROID_HOME`/`JAVA_HOME` definidos): `lintDebug testDebugUnitTest assembleDebug` OK. Código Android sin cambios.
- Python: `check-release.py`, `test-agent-stream.py`, `test-bridge-checks.py` OK.
- Playwright (suite completa, Node 24.22.2): 1510 pasan / 25 fallan, mismos totales que el baseline. El conjunto exacto de fallos varía entre ejecuciones (fallos de carga/temporización; las specs son de UI con servidor simulado y no ejercitan el agente C#). Las 9 specs que fallaron ahora y no en el baseline (chart-sensors, i18n, media-demand, pet-sound, phoneapps, rotation, settings-photos, update-changelog, white-theme) se reejecutaron aisladas: 177/177 pasan. Los fallos históricos no se investigaron.
- Problema del SDK de Android que halló Codex: `android/local.properties` está ignorado y no hay `sdk.dir`; se resuelve definiendo `ANDROID_HOME` (documentado en `PILOT-PROCEDURE.md`), sin tocar el repo.

## Artefactos nuevos (checkout limpio de `c67dbc46`, `git status` vacío; fuera del repo)
Ruta: `%USERPROFILE%\PhoneBox-pilot-artifacts\02B1-c67dbc46\` (logs, `SHA256.txt`, `MANIFEST.md`).
| Archivo | Bytes | SHA-256 |
|---|---|---|
| `agent\PhoneBoxAgent.exe` (win-x64 / PE x64, self-contained, single-file, sin firmar) | 182 561 316 | `3572013B60D9FCE9DBC7F850B14B03F337E2A645F8DBBC5B62A9631A133E514E` |
| `android\app-debug.apk` | 4 434 994 | `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218` |
APK: firma v1+v2, certificado `CN=Android Debug`, SHA‑256 `74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8`. El hash del APK coincide con el de 02B porque no hay cambios Android; se recompiló desde cero.

## Riesgos restantes
- La app Android conserva permisos/servicios opcionales y puede reintentar rutas ahora denegadas; degradación esperada, sin verificar en dispositivo (02C).
- Exe sin firma Authenticode, APK con clave debug; sin lockfile NuGet (restauración resuelve versiones por `.csproj`).
- Tablet userdebug con parche 2025‑03‑05: dispositivo de baja confianza.
- Hooks de Claude/Codex del PC dependen del comportamiento upstream «sin teléfono».
- Perfil desactivable con `PHONEBOX_PILOT=off` en el entorno del propio proceso (por diseño; no accesible desde red/config).
- No se ha probado nada en hardware real ni con el agente lanzado fuera de fixtures.

## Recomendación: **CONDITIONAL GO** para 02C, condicionado a que Codex revise el diff `12b007c6..c67dbc46` y confirme los puntos anteriores; las pruebas físicas siguen en `PILOT-PROCEDURE.md`.


---

# Handoff — Fase 02A/02B → Codex (puerta de revisión independiente)

**Estado: DETENIDO en la puerta de revisión.** No se ha instalado ni ejecutado nada en la tablet ni se ha lanzado el agente. Fase 02C no empieza hasta que Codex apruebe el SHA exacto y su procedencia.

## SHAs
| Rol | SHA |
|---|---|
| Baseline upstream auditado | `1b43c8c964b8b2c0b2f66446c93876688a2990db` |
| Docs Fase 01 (sin código) | `436c2038` |
| **Implementación (revisar este)** | `7796ac7547ea9fecbea06ceb6254921e21cd3622` |
| HEAD de `develop` | el commit de docs posterior (solo `docs/custom/`, sin cambios de código; `git diff 7796ac75 HEAD --stat` debe listar solo `docs/custom/*`) |

Nada publicado (sin push). `main` == upstream/main == baseline.

## Diff (1b43c8c9..7796ac75): 19 archivos, +563 −13 (incluye docs Fase 01)
Código: `PilotProfile.cs` (nuevo, 47 líneas), cambios de 4–22 líneas en `RequestGate`, `UsbLink`, `Lan`, `ApprovalStore`, `QuotaMonitor`, `CommandRunner`, `SessionMonitor`, `Program`; `PilotProfileTests.cs` (80 tests); `tools/pilot-listeners-check.ps1`.

## Cambios de arquitectura de seguridad
1. **`PilotProfile`** activo por defecto; solo `PHONEBOX_PILOT=off` en el entorno del proceso del agente lo desactiva (ni config, ni API, ni tablet).
2. **USB** (`UsbLink.Authorize` + `RequestGate`, doble comprobación): solo `GET` y ruta exacta ∈ {`/api/state`, `/api/stream`, `/api/config`, `/api/art`, `/api/media`, `/api/work`, `/api/procs`, `/api/wallpaper`, `/api/shortcuts/icon…`}. Todo lo demás → 403 (tras 401 si la clave es inválida). `RequestGate.PhoneAllowed` (revalidación de streams abiertos) aplica lo mismo.
3. **Wi-Fi**: `Program.cs` no abre el listener (`lanCert = null`) aunque `lan.enabled=true`; el gate devuelve 403 en ese puerto; `Lan.AuthorizeRequest(pilot:true)` → `Denied`. Webhooks/pairing-claim/Copilot, al estar en la misma lista, quedan denegados.
4. **Puerto local**: sigue siendo del PC (hooks, ajustes, `/api/approvals`), pero 403 en `/api/run`, `/api/controls/command`, `/api/trackpad`, `/api/widget`, `/api/shortcuts/test`, `/api/phone/install`, `/api/procs/kill`, `/api/apps/open`, `/api/docker`, `/api/ha/toggle`, `/api/mqtt/action`, `/api/steam/launch`, `/api/rules/test`, `/api/charge/test`, `/api/clipboard`.
5. **Aprobaciones**: `ApprovalStore.AskAsync` devuelve `null` de inmediato (la CLI pregunta en el PC); el gate y el stream dejan de actualizar `PhoneLastSeen`. Ninguna decisión remota es posible por ruta (403) ni por diseño.
6. **Credenciales**: `QuotaMonitor.ExecuteAsync` sale al inicio (no lee `~/.claude/.credentials.json` ni llama a proveedores). `/api/quotas` no está en la lista.
7. **Comandos**: `CommandRunner.Get` nunca ejecuta (defensa en profundidad además del gate).
8. **Sesiones**: `WorkFeed.Build(redact: true)` elimina `WaitingFor`, `Title`, `Pid` de cada fila; `/api/work/conversation` no está en la lista.

## Pruebas
- Baseline upstream (1b43c8c9 + docs): dotnet **5723/5723** OK (274 s); Gradle `lintDebug assembleDebug testDebugUnitTest` OK (259 s); `check-release.py`, `test-agent-stream.py`, `test-bridge-checks.py` OK; Playwright **1510 OK / 25 FALLAN en baseline** (lista en el informe; flaky/temporización, sin relación con cambios nuestros; 13,5 min).
- Con cambios: dotnet **5803/5803** OK (5723 + 80 nuevas, 238 s); `check-release`, `test-agent-stream`, `test-bridge-checks` OK. Mutación de control: con el perfil desactivado en la fixture fallan 51/80 (las pruebas detectan la regresión).
- No reejecutados tras el cambio (no tocamos Android ni JS): Gradle y Playwright. Codex puede reejecutarlos.
- Cobertura nueva: telemetría/sesiones permitidas; approve/reject denegados (GET/POST, mayúsculas, `%61`, barra final); `/api/run`, comandos, trackpad (WebSocket) denegados; métodos PUT/DELETE/PATCH/HEAD/POST sobre ruta permitida; rutas extra/trailing slash/`//`; 401 sin clave/clave errónea/clave Wi-Fi o webhook en USB; Origin web → 403; puerto Wi-Fi 403 con cualquier clave y `?token=`; revalidación de stream; redacción; cuotas; command widgets.
- Pendiente de medir en 02C (no es test unitario): listeners reales con `tools/pilot-listeners-check.ps1`.

## Riesgos restantes
- `/api/config` (GET) se sirve a la tablet: Codex debe confirmar que el JSON saneado no contiene secretos, comandos de widgets ni tokens.
- `/api/stream` envía el estado completo (`pc`, `toggles`, `events`, `host`) y el feed `work` (Project/Name sin redactar). Revisar si `Project`/`Name` pueden contener rutas sensibles.
- El puerto local sigue de confianza para cualquier proceso del usuario (S01 no resuelto; solo se bloquean rutas de ejecución).
- Monitores opt-in que leen credenciales (GitHub vía `gh`, Slack, Discord, Spotify, MQTT) siguen existiendo si se configuran: el perfil piloto no los desactiva. Mantener la config sin ellos.
- La app Android no se modificó: puede reintentar rutas ahora denegadas (`/api/pair`, `/api/bridge/stream`, `/api/phone/battery`); se espera degradación silenciosa, **no verificado** hasta 02C.
- La app Android sigue incluyendo permisos y servicios opcionales; no se restringió el manifiesto.
- APK debug firmado con clave debug local; sin procedencia upstream (por diseño).
- Hooks de Claude/Codex instalados en el PC dependen de que la CLI muestre su prompt tras recibir `null` (comportamiento upstream "sin teléfono").

## Instrucciones de build (reproducir)
Entorno: .NET SDK 10.0.404 (winget), Temurin 17.0.21.1 (ZIP Adoptium, SHA-256 verificado), Android cmdline-tools 24.0.0 (SHA-1 contra repository2-3.xml), platform-35, build-tools 35.0.0, platform-tools 37.0.3; `JAVA_HOME`/`ANDROID_HOME` en variables de usuario.
```powershell
git checkout 7796ac75
dotnet test agent/PhoneBox.Agent.Tests
dotnet publish agent/PhoneBox.Agent -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:PublishSingleFile=true -o <fuera-del-repo>\agent
cd android; .\gradlew.bat assembleDebug
```

## Hashes de artefactos (construidos desde 7796ac75; fuera del repo)
| Archivo | Tamaño | SHA-256 |
|---|---|---|
| `PhoneBoxAgent.exe` (win-x64, self-contained, single-file, sin firmar) | 182 499 876 | `53f8de9848d1ba5a5af4754db09e4674984d4f5afc3f062a178263811d0915ac` |
| `app-debug.apk` (firma debug) | 4 434 994 | `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218` |

Los binarios están en `%TEMP%\claude\s\…\scratchpad\artifacts\` de esta sesión (temporales). El APK es idéntico en tamaño al del baseline (código Android sin cambios). Codex debe recompilar y comparar hashes: la compilación .NET puede no ser bit a bit reproducible; si difiere, validar por contenido del commit.

## Qué debe aprobar Codex antes de 02C
1. Revisión independiente de `git diff 1b43c8c9 7796ac75 -- agent tools`.
2. Pruebas propias de bypass (normalización, mayúsculas, `;`, doble codificación, HTTP/2, WebSocket upgrade en ruta permitida).
3. Confirmación del contenido de `/api/config` y de los frames de `/api/stream`.
4. Aprobación del SHA y de la procedencia del build.

## Anexo: 25 fallos de Playwright en el baseline upstream (1b43c8c9, Node 24.22.2 en lugar de 22 del CI)

```
bridge-settings.spec.js:65:1
claude-question-card.spec.js:62:1
deck-meter-scale.spec.js:29:1
discord-focus.spec.js:121:1
discord.spec.js:209:1
ha-dashboard.spec.js:270:1
html-run-value.spec.js:69:1
integration.spec.js:420:1
integration.spec.js:442:1
media-demand.spec.js:164:3
media-demand.spec.js:164:3
mqtt-settings.spec.js:206:1
mqtt-settings.spec.js:85:1
opencode-settings.spec.js:45:1
panel.spec.js:432:1
rotation.spec.js:40:1
rotation.spec.js:61:1
rotation.spec.js:83:1
settings-photos.spec.js:116:1
settings-photos.spec.js:129:1
settings-photos.spec.js:180:1
settings-photos.spec.js:38:1
settings-photos.spec.js:53:1
settings-save.spec.js:101:1
white-theme.spec.js:108:1
```
Causa no investigada; Node 24 vs 22 y carga de la máquina son sospechosos. Mantener separados de regresiones propias.

---

## ORVEX · Road to 1.0 — sesión autónoma (2026-12-29)

**Hecho:** fase 00C (correcciones de la auditoría), 02A y 02B (rendimiento), variante Android de mínimo privilegio, paquete Windows ORVEX y documentación ([INSTALL.md](../custom/INSTALL.md), [PERFORMANCE-1.0.md](PERFORMANCE-1.0.md), [PORTFOLIO.md](PORTFOLIO.md), trazabilidad en [SECURITY.md](../custom/SECURITY.md)).

**Candidatos (fuera del repo, en `%USERPROFILE%\PhoneBox-pilot-artifacts\`):**

| Componente | Ubicación | Estado |
| --- | --- | --- |
| APK mínima, `693ff360…` | `10-02c\apk\app-debug.apk` | Instalada en la SM-T580 |
| APK anterior, `109258e4…` | `10-01-91b779a\apk\app-debug.apk` | Vuelta atrás: `adb install -r` |
| Paquete Windows | `10-02c\windows-final\ORVEX-0.10.14-win-x64.zip` | **Sin instalar**: en ejecución sigue el agente `676df914…` |

Informe final y veredictos: [REPORT-1.0.md](REPORT-1.0.md).

**Pendiente del propietario:** instalar el agente nuevo, revisión independiente de Codex, matriz física de [VALIDATION-1.0.md](../custom/VALIDATION-1.0.md), clave de firma Android, decisión sobre Inno Setup y firma de código.

**Sin comprobar:** `/jarvis` en tu navegador con el agente nuevo instalado (verificado con `curl` en una instancia aislada), transporte USB de la tablet (usa Wi-Fi en «Automático»), gaming con un juego, OBS, sesiones prolongadas y energía.
