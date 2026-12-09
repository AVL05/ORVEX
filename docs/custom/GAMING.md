# Gaming Center — telemetría de juego (Fase 06)

## Decisión
- **FPS / frametime:** Intel **PresentMon** (consola), licencia **MIT** (© Intel). Fuente oficial: <https://github.com/GameTechDev/PresentMon> (releases; última vista: v2.6.1). Pasivo: lee eventos **ETW** de Windows (`Present`/DXGI/D3D), sin inyección, sin overlay, sin leer memoria, sin driver propio. **No se descarga ni se instala automáticamente.**
- **Instalación (manual, opcional):** copiar `PresentMon-<versión>-x64.exe` como `…\PhoneBoxPilot\tools\PresentMon\PresentMon.exe` (junto al agente), tras verificar su origen/firma. Sin él, el agente detecta el juego y la sesión pero **no hay FPS** (estado «Telemetría de frames no instalada»).
- **Permisos:** abrir la sesión ETW requiere **administrador** o ser miembro de **«Usuarios del registro de rendimiento»** (*Performance Log Users*). Sin ello el estado es «Sin permiso». El agente **no se eleva** ni exige administrador permanente; añadir al grupo es decisión del dueño.
- **Anti-cheat:** PresentMon solo consume ETW; el agente no inyecta ni interactúa con el juego. Algunos anti-cheat pueden bloquear o marcar herramientas de captura ETW: no se hace nada para eludirlos (en tal caso el estado quedará «Esperando frames»).

## Ciclo de vida del colector
- `GamingMonitor` solo trabaja mientras la tablet **pregunta** `/api/gaming` (la página Juegos a la vista) y expira a los 15 s. Cada 2 s mira si hay una aplicación a **pantalla completa** en primer plano (`SHQueryUserNotificationState` = ocupado / D3D pantalla completa / presentación) que no esté en una lista de no‑juegos (navegadores, reproductores, explorer…). **Un juego en ventana no se detecta.**
- Con juego: lanza `PresentMon --process_id <pid> --output_stdout --no_console_stats --stop_existing_session --session_name PhoneBoxGaming --terminate_on_proc_exit`, lee el CSV por nombre de columna (`MsBetweenPresents`) y **agrega en memoria**; sin juego (o sin tablet) el proceso se mata. No se escribe nada a disco. Se muestra solo el nombre del proceso (sin ruta ni línea de comandos), recortado a 48 caracteres.

## Definiciones (frames **presentados**, no mostrados)
- **FPS ahora:** frames presentados en el último segundo.
- **FPS medios:** frames de la ventana (60 s) ÷ tiempo que abarcan (mín. 1 s).
- **1 % bajo:** 1000 ÷ media del tiempo de frame del 1 % más lento de la ventana de 60 s; solo desde 100 frames.
- **Tiempo de frame:** media del último segundo; **p99** de la ventana (rango por posición).
- **Historial:** 90 s, un punto por segundo (frames, media y peor frame en ms); los segundos sin frames son huecos, no ceros.
- `MsBetweenDisplayChange` (frames realmente mostrados) no se usa; con VRR/frame generation puede diferir del ritmo presentado.

## API (solo lectura, USB)
`GET /api/gaming` → `PilotGamingDto { state, game, sessionStartedAt, fps, fpsAvg, fps1Low, frameMs, frameP99Ms, metric:"presented", windowSec, history[{fps,avgMs,maxMs}] }`. Estados: `idle`, `no-collector`, `denied`, `waiting`, `capturing`, `error`, `unsupported`. No viajan eventos de frame individuales ni rutas. ~1 Hz.

## Sensores
CPU/GPU/RAM/VRAM, temperatura/potencia/frecuencia de GPU salen de la telemetría existente. La **temperatura de CPU** depende de la API web de LibreHardwareMonitor (`data.json`, puerto configurable); si no corre, la tablet muestra «N/D · requiere LibreHardwareMonitor». No se instala ningún driver para ello (LHM necesita su propio driver de kernel y administrador: decisión del dueño).

## Sobrecarga
Sin medición de impacto en FPS: **no se afirma coste cero**. PresentMon consume ETW en un proceso aparte; coste previsto bajo, sin medir.

## PresentMon instalado (2026-12-09)
- **Binario:** `PresentMon-2.6.1-x64.exe` (release v2.6.1 de GameTechDev/PresentMon, publicada 2026-12-04), 980 320 B, SHA-256 `809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a` (**coincide** con el digest que publica GitHub). Firma Authenticode **válida**: `CN=Intel Corporation`. Copia de origen en `PhoneBox-pilot-artifacts\06B-presentmon-2.6.1\`; instalado solo en `%LOCALAPPDATA%\PhoneBoxPilot\tools\PresentMon\PresentMon.exe`. Sin MSI, sin servicio, sin driver, sin símbolos.
- **Ciclo de vida:** lo lanza el agente (proceso hijo, sin ventana) solo con juego a pantalla completa detectado y la página Juegos a la vista; verificado que **se detiene al salir de la página** (≈15 s de caducidad + hasta 12 s del ciclo del agente; medido 27 s). Al cerrar el juego, el cambio de primer plano lo mata en el siguiente ciclo (2 s).
- **Permisos (estado real):** con el usuario actual (sin administrador, fuera del grupo) PresentMon falla con `failed to start trace session: access denied` (código 6). El agente lo interpreta como «Sin permiso», reintenta cada 15 s y no se eleva.
- **Para dar permiso (acción tuya, no automática)** — PowerShell **como administrador**, una vez; después cierra sesión de Windows y vuelve a entrar (el grupo se aplica al iniciar sesión) y reinicia el agente:
  ```powershell
  Add-LocalGroupMember -SID S-1-5-32-559 -Member (whoami)
  ```
  (`S-1-5-32-559` = «Usuarios del registro de rendimiento» / *Performance Log Users*, con independencia del idioma.) Para revertir: `Remove-LocalGroupMember -SID S-1-5-32-559 -Member (whoami)`. Si `whoami` devuelve una cuenta de Microsoft y falla, usa `net localgroup "Usuarios del registro de rendimiento" <usuario> /add`.
- **Consumo medido (breve, sin FPS reales):** agente con la página Juegos abierta y el juego detectado: ≈4,5 % de un núcleo, 173 MB. El coste de PresentMon capturando **no está medido** (aún sin permiso).

## Prueba real con Cities: Skylines II (2026-12-09, portátil MSI Thin 15 / RTX 3050 Laptop 4 GB)
- Usuario estándar, dentro de «Usuarios del registro de rendimiento» (S-1-5-32-559) tras reiniciar Windows; agente sin elevar. PresentMon lanzado por el agente: `PresentMon.exe --process_id <pid> --output_stdout --no_console_stats --stop_existing_session --session_name PhoneBoxGaming --terminate_on_proc_exit`.
- La tablet mostró **Capturando** con FPS actuales (41→50), FPS medios, 1 % bajo, tiempo de frame (+p99) e historial de 90 s con datos reales (capturas `screenshots/jarvis/4-gaming-tablet-live.png`). Los valores bajos coinciden con una partida recién cargada en una GPU de 4 GB con VRAM al límite (3,7/4 GB): no son una medida de rendimiento representativa.
- **Consumo de PresentMon capturando** (muestra de 20 s): ≈ **0,16 % de un núcleo**, **12 MB**; agente ≈ 2,8–4,5 % de un núcleo, ~171 MB. **Impacto en los FPS del juego: no medido** (no hay A/B); no se afirma que sea nulo.
- **Observaciones de diseño:** (1) el «1 % bajo» se muestra sin decimales: con picos grandes sale «0»/«1» (valores < 10 merecen un decimal); (2) la función de la tablet «Nadie cerca → volver a Inicio» sacó la pantalla de Juegos tras ~90 s sin interacción (captura `…idle-return.png`), lo que detiene PresentMon; conviene desactivar `idleReturnSec` o excluir la página Juegos mientras haya juego.
- No probado: parada al **cerrar** el juego (sí verificada la parada al salir de la página, 27 s).
