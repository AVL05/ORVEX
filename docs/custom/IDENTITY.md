# Identidad de ORVEX y migración

ORVEX deriva de PhoneBox (Ersin KOÇ, MIT). Esta página recoge la separación de identidad: qué se renombra, qué se migra y qué referencias quedan a propósito.

## Clasificación

| Clase | Ejemplos | Tratamiento |
| --- | --- | --- |
| Identidad visible | textos, bandeja, panel, traducciones, iconos | ORVEX |
| Identidad técnica | namespaces, proyectos, ejecutable, package ID, cabeceras, variables de entorno, rutas | ORVEX |
| Identidad de distribución | WinGet, instaladores y empaquetado del upstream, app iOS | Retirada (queda en el historial de Git) |
| Documentación heredada | guías y README del upstream | Retirada, o reescrita si la interfaz la enlaza |
| Atribución y licencias | `LICENSE`, avisos de terceros, procedencia | Se conserva |
| Referencias históricas | changelog del upstream, informes de fases anteriores | `docs/history/` |

## Nueva identidad técnica

| Elemento | Valor |
| --- | --- |
| Proyecto y namespace | `ORVEX.Agent`, `ORVEX.Agent.Tests` |
| Ejecutable (nombre de ensamblado) | `ORVEX.exe` |
| Programa en Windows | `%LOCALAPPDATA%\ORVEX` |
| Configuración, claves y emparejamientos | `%APPDATA%\ORVEX` |
| Registros | `%LOCALAPPDATA%\ORVEX\agent.log` |
| Package ID de Android | `io.github.avl05.orvex` |
| Cabeceras | `X-Orvex-*` |
| Variables de entorno | `ORVEX_*` |

## Migración en Windows

La hace el agente al arrancar sin `--config`, una sola vez, si `%APPDATA%\ORVEX\config.json` no existe.

- **Origen:** `%LOCALAPPDATA%\PhoneBoxPilot` (piloto). Si no existe, `%APPDATA%\PhoneBox`. De esta última se toma además `data.json` si falta.
- **Se copia** una lista fija: configuración (y su copia y la sesión de Spotify), puerto USB, certificados, auditoría de aprobaciones, datos, sesiones de Discord, ecualizador, iconos, sonidos, imágenes de página y fondo.
- **No se copian las tablets Wi-Fi:** la app nueva empareja de cero y la anterior no debe conservar un acceso que nadie ha concedido en ORVEX.
- **Tampoco se copia** ningún programa (tampoco `PresentMon.exe`: se vuelve a colocar a mano, ver [GAMING.md](GAMING.md)), ni registros ni desinstaladores.
- **Garantías:** copia a una carpeta temporal, volcado a disco, verificación por SHA-256 y renombrado. Nunca sobrescribe ni borra el origen. No lee ni escribe a través de enlaces. El registro nombra ficheros y tipos de error, no rutas ni contenidos.
- **Una sola vez:** queda la marca `%LOCALAPPDATA%\ORVEX\migrated-from-previous.txt`. Vaciar `%APPDATA%\ORVEX` no vuelve a importar claves; para importar otra vez hay que borrar también la marca.
- Un `data.json` suelto en el destino (escrito por una ejecución con `--config`) no se borra: su carpeta se renombra a `%APPDATA%\ORVEX.before-migration` (con un número detrás si ya existe). El estado transitorio (`usb-handoff.json`) no se copia.
- **Se detiene** (sin crear configuración) si el agente antiguo está en ejecución o si algo no se puede copiar o verificar.

El agente nuevo ocupa además el mutex del anterior mientras corre, así que no pueden ejecutarse a la vez.

Instaladores (`Install-Orvex.ps1` y `ORVEX-Setup.exe`): se detienen si el agente anterior está en ejecución, sustituyen su inicio automático por el de ORVEX (conservando la elección) y no tocan su carpeta. `ORVEX-Setup.exe` tiene un `AppId` nuevo: una instalación hecha con el instalador anterior sigue apareciendo en «Aplicaciones instaladas». Su desinstalador borra accesos directos llamados `ORVEX`, así que, si lo usas, hazlo **antes** de instalar la versión nueva o vuelve a ejecutar el instalador después.

Manual tras migrar: repetir la regla de firewall con la ruta nueva. Si el agente anterior tenía instalado su gancho de aprobaciones, quitarlo a mano de `~/.claude/settings.json` (ORVEX solo retira el suyo) y, si se van a usar, instalar el de ORVEX.

### Volver al agente anterior

El origen queda intacto, pero no basta con abrirlo:

1. Cerrar ORVEX y desactivar su inicio con Windows.
2. Abrir el agente anterior y activar de nuevo su inicio automático desde su bandeja.
3. Revisar sus tablets Wi-Fi: son independientes de las de ORVEX, así que revocar en uno no revoca en el otro.
4. Si usabas el gancho de aprobaciones, reinstalarlo desde el agente que vaya a quedar.

`Install-Orvex.ps1 -Rollback` vuelve a la versión anterior de ORVEX, no al agente anterior.

macOS y Linux no son plataformas distribuidas por ORVEX: su código se renombra, sin migración.

## Migración en Android

Cambiar el package ID crea una app distinta. Android no permite a una app leer los datos de otra, así que **no se migran** el emparejamiento Wi-Fi ni la disposición de widgets:

1. Instalar la APK nueva. La antigua sigue instalada como vuelta atrás; no puede recibir el enlace de emparejamiento nuevo, que usa el esquema `io.github.avl05.orvex`.
2. Por USB la clave se crea sola. Por Wi-Fi hay que volver a emparejar.
3. Comprobado el funcionamiento, desinstalar la app antigua (`net.oxog.phonebox.deskpanel`).

La APK antigua no conecta con el agente nuevo: por USB cambia el paquete y por Wi-Fi su emparejamiento no se migra. Se actualizan juntos.

## Nombres internos

El nombre de trabajo «Jarvis» y las abreviaturas heredadas usadas como prefijo han dejado paso a ORVEX en clases, ficheros, rutas, CSS, claves de almacenamiento y pruebas.

- La administración local es `/orvex` y su API, `/api/orvex/*`. `/jarvis` redirige, solo en el puerto local, para no romper marcadores; la API antigua no tiene alias porque solo la usaba esa página, que va en el mismo ejecutable.
- El valor antiguo de `display.dashboard` deja de reconocerse y se aplica el panel por defecto, que es el mismo.
- Las preferencias de la página de ajustes guardadas en el navegador (idioma, vista y grupos plegados) vuelven a su valor inicial una vez.

`tools/check-identity.py` falla si reaparece cualquiera de estos nombres fuera de sus excepciones.
