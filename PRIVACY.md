# Privacidad de ORVEX

ORVEX no tiene cuentas, servidores propios, telemetría, analítica ni informes de errores. El proyecto no recibe ningún dato tuyo.

## Con la configuración por defecto

| Comunicación | Para qué |
| --- | --- |
| Tablet ↔ PC por USB (`adb`) | El panel |
| Tablet ↔ PC por Wi-Fi local, solo si lo activas y emparejas | El panel sin cable |
| PC → `1.1.1.1` (ping) | Medir la latencia; el destino se cambia o se vacía en la configuración |

No hay actualizaciones automáticas. ORVEX lee localmente las sesiones de Claude Code y Codex para mostrar su estado; no envía su contenido a ningún sitio y los títulos solo llegan a la tablet si lo activas en el PC.

## Integraciones opcionales

El código conserva integraciones heredadas (calendarios, cotizaciones, Steam, Spotify, Slack, Discord, Home Assistant, impresoras y otras). Cada una se conecta a su propio servicio cuando la configuras o la usas. Sus destinos y datos están detallados en la [política del proyecto original](upstream/PRIVACY-phonebox.md); lo relativo a sus descargas y actualizaciones no se aplica a ORVEX.

## Qué se guarda en tu PC

La configuración, las claves de emparejamiento y los registros, en las carpetas `PhoneBox` y `PhoneBoxPilot` de tu perfil. La desinstalación los conserva; bórralos a mano si no los quieres.
