# Centro multimedia de ORVEX (Fase 07)

Página **Multimedia** del dashboard de ORVEX: reproducción actual, volumen general y salida, mezclador por aplicación y estado de OBS.

## Qué datos usa

| Dato | Origen en el PC | Ruta USB (solo con clave de la app) |
|---|---|---|
| Reproducción (app, título, artista, álbum, estado, posición/duración, carátula) | GSMTC (`Windows.Media.Control`), ya existente en `MediaMonitor`; se reacciona a eventos, sin OAuth de Spotify | `GET /api/media`, `GET /api/media/art?id=N` |
| Volumen general, silencio, salida activa, sesiones por app | Core Audio (`ControlDeck` ya existente) | `GET /api/audio` |
| OBS (conexión, escena activa, escenas, directo, grabación y duraciones) | obs-websocket 5.x (`ObsMonitor`, solo lectura) | `GET /api/obs` |

Todos son DTO explícitos (`PilotMedia.cs`): sin rutas de ejecutables, líneas de comandos, ids de dispositivo ni ajustes de OBS.
Los ids de sesión de audio son opacos (`a` + 12 hex, derivados de una sal que cambia en cada arranque del agente).
La carátula solo se sirve para la pista actual (id vigente), ≤ 512 KiB y con tipo `image/*`; el navegador la cachea por id.

## Controles (desactivados por defecto)

Solo seis operaciones, y solo si el PC las activa **localmente**:

- `POST /api/media/control` `{"action":"play|pause|next|previous"}`
- `POST /api/audio/master` `{"volume":0-100}` y/o `{"muted":true|false}` (siempre la salida predeterminada)
- `POST /api/audio/session` `{"id":"a…","volume":0-100}` y/o `{"muted":…}`

Interruptor: en el `config.json` del agente (el del PC, nunca accesible desde la tablet):

```json
"pilotControls": { "mediaControls": true }
```

El agente relee el fichero al cambiar; no hay que reiniciarlo. Sin el interruptor, las tres rutas de escritura responden `403 controls-disabled`
y la tablet muestra los controles deshabilitados con un aviso. Medidas: cuerpo JSON ≤ 512 B, `application/json`, miembros desconocidos
rechazados, rangos estrictos, 60 ms mínimos entre escrituras al mismo destino (429), id de sesión solo si el agente lo emitió
(404 si la app ya cerró), nada de teclas multimedia ni búsqueda (`seek`), nada de elegir otro dispositivo.

La tablet no puede cambiar el interruptor: `/api/config` y `/api/settings` no se sirven por USB en el perfil piloto.

## OBS

Solo lectura. El agente se conecta a obs-websocket 5.x por `ws://127.0.0.1:4455` (`obs.url` del `config.json` del PC), nunca viaja
nada de OBS a la tablet salvo: estado (`connected`/`auth`/`disconnected`/`disabled`), escena activa, lista de escenas y estado y
duración de directo y grabación. No existe ninguna ruta para iniciar o parar emisión o grabación ni para reenviar peticiones a OBS.

Configuración (la hace el usuario en el PC; el agente no activa el WebSocket de OBS ni toca su configuración):

1. OBS › Herramientas › Ajustes del servidor WebSocket: activar el servidor, puerto 4455, activar autenticación y poner una contraseña.
2. `obs.enabled: true` en el `config.json` del agente (ya activado en esta instalación).
3. Contraseña sin exponerla: ejecutar en una ventana normal de PowerShell `powershell -File tools\set-obs-password.ps1`. Pide la contraseña con
   entrada oculta, hace copia de `config.json` (`config.json.bak-obs-password`), cambia solo `obs.password`, valida el JSON (y restaura la copia
   si falla). La contraseña no pasa por el chat, la línea de comandos, el historial ni el repositorio. El agente relee el fichero solo.

Estados en la tablet: «OBS no está activado en el PC», «OBS no está abierto o su WebSocket está desactivado», «OBS pide una contraseña en el PC»
(contraseña ausente o incorrecta), o el panel con escena activa, escenas y estados.

Aviso: OBS escucha en `::` (todas las interfaces) por defecto. El agente solo usa 127.0.0.1; mantén la contraseña activada y no abras el puerto 4455
en el cortafuegos.

## Tablet

Las escrituras no pueden pasar por el proxy del WebView (no transporta cuerpos), por lo que el panel usa `Android.pilotMedia(id, ruta, json)`:
solo tres rutas fijas, cuerpo ≤ 512 caracteres, cola de un hilo y respuesta con `window.onPilotMedia(id, status)`.
Los deslizadores envían como mucho un valor cada 120 ms y siempre el último al soltar. Sondeo: reproducción 1 s, audio 2 s, OBS 3 s,
solo con la página activa.

## Limitaciones

- GSMTC ofrece lo que cada app publica: algunas no dan carátula, duración o botones siguiente/anterior (se muestran deshabilitados, nunca inventados).
- Los reproductores sin sesión GSMTC no aparecen. La búsqueda (seek) no se ofrece.
- El mezclador lista las sesiones de la salida predeterminada; máximo 12.
- Los nombres de aplicación vienen del mezclador de Windows (descripción del producto).

## Fase 09 · OBS: escena y micrófonos (desactivado por defecto)

Con `pilotControls.obsControls: true` (interruptor propio en `/jarvis`, independiente de los controles multimedia) la tablet puede:
- **cambiar la escena de programa** (`POST /api/obs/scene {"scene":"…"}`; solo un nombre de escena que OBS acaba de listar);
- **silenciar o activar de forma explícita** un micrófono aprobado (`POST /api/obs/mic {"name":"…","muted":true|false}`; nunca un conmutador).

Los micrófonos se **eligen en `/jarvis` entre las entradas de audio que lista OBS** (botón «Leer de OBS»; no se escriben a mano) y se guardan en
`pilotControls.obsMics` (máximo 8). La tablet recibe solo los de esa lista que OBS conoce, con su estado de silencio. `GET /api/obs` añade
`controlsEnabled`, `studioMode` (null si OBS no lo informa) y `mics`; sigue mostrando escena activa, escenas, emisión y grabación con su duración.

- **No existe** ninguna ruta para iniciar o detener emisión o grabación, ni para peticiones arbitrarias de OBS; la contraseña de OBS no sale del PC.
- Se reutiliza la conexión autenticada que ya existía. Los cambios hechos directamente en OBS se reflejan en la siguiente lectura: cada 2 s mientras la
  tablet consulta (y 20 s después de la última consulta) y cada 8 s si nadie mira. Con OBS cerrado se reintenta a los 5 s y se espacia hasta 30 s.
- Límites: cuerpo ≤ 1024 bytes, campos desconocidos rechazados, un cambio cada 60 ms como mucho; errores claros (`controls-disabled`, `unknown-target`,
  `unavailable`, `failed`, `too-fast`, `invalid`).
- Las escrituras desde la tablet solo funcionan con la regla del puente nativo `/api/obs/scene`, `/api/obs/mic` (cuerpo ≤ 512 caracteres).
