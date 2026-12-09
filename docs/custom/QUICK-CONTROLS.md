# Controles rápidos (Fase 09)

Todo lo nuevo está **desactivado por defecto** y se activa solo en el PC, en `http://127.0.0.1:8765/jarvis › Controles rápidos de la tablet`.
Esa página y su API (`/api/jarvis/*`) solo existen en el puerto local: el túnel USB no las sirve (probado en `QuickControlsTests`).

## Qué hay
| Función | Interruptor en el PC | Qué puede hacer la tablet |
|---|---|---|
| Sección **Agentes** (antes «IA») | — | Solo información y avisos de Claude Code y Codex. Aprobar o rechazar sigue siendo solo en el PC |
| OBS: escena y micrófonos | `pilotControls.obsControls` | Cambiar la escena de programa y silenciar/activar micrófonos aprobados. Nunca emitir ni grabar |
| Accesos rápidos | `pilotControls.quickLaunch` + lista aprobada | Pedir el arranque de un acceso aprobado por su identificador |
| Acciones de Inicio | `pilotControls.homeQuick` (escenas, micrófonos, silencio general) | Mostrar u ocultar esas acciones en Inicio |
| Controles multimedia | `pilotControls.mediaControls` (Fase 07) | Reproducción, volumen general y por aplicación |

## Accesos rápidos a aplicaciones
- Se añaden en `/jarvis` (nombre, ruta de un `.exe` local, argumentos opcionales, activo, en Inicio, orden). Hay sugerencias de un clic para VS Code, Spotify,
  OBS y Steam si están en su ruta habitual; **nada se añade ni se ejecuta solo**.
- La tablet recibe `{id, name, available, hasIcon, home}` por `GET /api/quick` y envía `POST /api/quick/launch {"id":"q…"}`. El identificador es opaco
  (`q` + 12 hex generados en el PC). **Nunca** viaja una ruta, un argumento, un comando ni un nombre de proceso (ni de ida ni de vuelta).
- Antes de cada arranque se valida de nuevo: ruta absoluta y local (no UNC, no relativa, sin `..`), existe, es `.exe`, no es un enlace y no es un
  intérprete o herramienta de sistema (`cmd`, `powershell`, `pwsh`, `wscript`, `cscript`, `mshta`, `rundll32`, `regsvr32`, `msiexec`, `wsl`, `bash`, `reg`,
  `schtasks`, `sc`, `net`, `certutil`, `taskkill`, `shutdown`…). Se lanza **directamente** (sin shell, `UseShellExecute=false`, carpeta de trabajo
  del programa) con los permisos del usuario estándar del agente.
- Límites: cuerpo ≤ 128 bytes, JSON estricto (campos desconocidos rechazados), 4 s entre dos arranques del mismo acceso y 0,4 s entre cualesquiera; máximo 12
  accesos. Ausente o inválido: `409 unavailable`; desactivado: `403 launch-disabled`; identificador desconocido: `404`.
- El icono es el propio del programa, 48 × 48 PNG (≤ 24 KB), en caché mientras el archivo no cambie; solo de accesos aprobados y activos.
- No hay: teclado, escritorio remoto, exploración de archivos, scripts, PowerShell, argumentos desde Android ni ejecución automática de aplicaciones descubiertas.

## Estado actual y duplicados
- Activados el 2026-12-09: OBS (escena y 4 micrófonos aprobados) y accesos a VS Code, Spotify, OBS Studio, Steam y Explorador de archivos (sin argumentos).
- **Sin duplicados:** si el mismo programa ya está abierto no se lanza otra copia (`202 {"running":true}`; la tablet muestra «ya está abierta»). Las apps de la Tienda se detectan por nombre; el Explorador de archivos abre siempre una ventana nueva (solo sin argumentos).
- En Modo estudio de OBS el cambio de escena cambia el programa real.

## Inicio de la tablet
Estado del sistema (CPU, GPU, RAM, VRAM, hora, conexión), resumen de agentes (Claude Code y Codex, sesiones que piden atención, actividad reciente),
reproducción actual con anterior/play/siguiente y volumen general, y una franja de **acciones rápidas** que solo muestra lo activado y soportado:
accesos (los marcados «en Inicio», hasta 6), escenas de OBS, silencio de micrófonos de OBS y silencio general. Sondeo solo con la página en pantalla:
reproducción 1,5 s, audio 3 s, OBS 3 s (10 s si no está conectado), accesos 8 s (10 s si están desactivados).

## Rendimiento
Sin procesos nuevos ni servicios. Con OBS cerrado no hay recolector: el reintento se espacia de 5 a 30 s. Con OBS abierto se consulta cada 2 s solo mientras
la tablet lo pide. PresentMon no cambia.

## Limitaciones
- Las herramientas de línea de órdenes (`claude`, `codex`) abren una consola propia al lanzarse; para un proyecto concreto hace falta un acceso con sus
  argumentos escritos en el PC.
- Un acceso que ya está en marcha se vuelve a lanzar si el programa lo permite (cada aplicación decide si abre otra ventana).
- El estado de silencio de un micrófono solo se refresca con las lecturas de OBS (2 s con la tablet mirando).
