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
- **Se copia:** configuración, puerto USB, certificados, tablets Wi-Fi (cifradas con DPAPI del mismo usuario), auditoría de aprobaciones, datos, iconos, sonidos y fondos.
- **No se copia:** binarios, registros ni desinstaladores.
- **Garantías:** copia a una carpeta temporal, verificación por SHA-256 y renombrado atómico. Nunca sobrescribe ni borra el origen. Los registros solo nombran ficheros.
- **Se detiene** (sin crear configuración) si el agente antiguo está en ejecución o si algo no se puede copiar o verificar.
- **Rollback:** el origen queda intacto; basta con cerrar ORVEX y volver a abrir el agente antiguo.

El agente nuevo ocupa además el mutex del anterior mientras corre, así que no pueden ejecutarse a la vez.

Instaladores (`Install-Orvex.ps1` y `ORVEX-Setup.exe`): se detienen si el agente anterior está en ejecución, sustituyen su inicio automático por el de ORVEX (conservando la elección) y no tocan su carpeta. `ORVEX-Setup.exe` tiene un `AppId` nuevo: una instalación hecha con el instalador anterior sigue apareciendo en «Aplicaciones instaladas». Su desinstalador borra accesos directos llamados `ORVEX`, así que, si lo usas, hazlo **antes** de instalar la versión nueva o vuelve a ejecutar el instalador después.

Manual tras migrar: repetir la regla de firewall con la ruta nueva y reinstalar el gancho de aprobaciones si estaba instalado.

macOS y Linux no son plataformas distribuidas por ORVEX: su código se renombra, sin migración.

## Migración en Android

Cambiar el package ID crea una app distinta. Android no permite a una app leer los datos de otra, así que **no se migran** el emparejamiento Wi-Fi ni la disposición de widgets:

1. Instalar la APK nueva. La antigua sigue instalada como vuelta atrás.
2. Por USB la clave se crea sola. Por Wi-Fi hay que volver a emparejar y revocar la tablet antigua en `/jarvis`.
3. Comprobado el funcionamiento, desinstalar la app antigua (`net.oxog.phonebox.deskpanel`).

El agente nuevo no habla con la APK antigua: se actualizan juntos.
