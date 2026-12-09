# Hoja de ruta de ORVEX

ORVEX es un panel personal para monitorizar y controlar funciones acotadas de Windows desde una tablet Android. Claude Code y Codex figuran como fuentes de estados y avisos en solo lectura.

## Entregas realizadas

- **00–03**. Base, perfil piloto local por USB, build reproducible, instalación y recuperación.
- **04–07**. Inicio, Sistema, Agentes, Gaming con PresentMon y centro multimedia con GSMTC, mezclador y OBS.
- **08**. Operación diaria con bandeja, gestión local, inicio con Windows y reconexión USB.
- **09**. Controles rápidos de Inicio, OBS y accesos a aplicaciones, autorizados desde el PC. Última referencia funcional del piloto. Ver [Controles rápidos](QUICK-CONTROLS.md).
- **10B**. Prototipo ORVEX con editor de widgets, refinamiento visual, navegación y estados simulados. Ver [Sistema de diseño](DESIGN-SYSTEM-ORVEX.md).
- **Migración**. Base local independiente, historial filtrado, identidad gráfica preparada y automatizaciones heredadas archivadas. Ver [Migración e integración](MIGRATION-ORVEX.md).

## Orden de desarrollo

| Fase | Contenido | Estado |
| --- | --- | --- |
| 11 | Integración de la interfaz ORVEX en producción y flujo de agentes eficiente | Hecha (pendiente de instalación y validación física por el propietario) |
| 12 | Conectividad inalámbrica segura y reconexión | Código y pruebas hechos antes (listener TLS, emparejamiento, permisos por dispositivo, selección de transporte); pendiente validación física y reglas de firewall. Ver [WIRELESS.md](WIRELESS.md) |
| 13 | Integración avanzada de agentes, aprobaciones y entrada de texto controlada | Pendiente. Las aprobaciones remotas siguen **desactivadas** hasta esta fase |
| 14 | Audio avanzado, macros declarativas, alertas y OBS | Pendiente (selector de dispositivos, micrófono, seek, vista previa de OBS) |
| 15 | Integración Git y herramientas de desarrollo | Pendiente |
| 16 | Instalación final y optimización en el PC de juegos | Pendiente |
| 17 | ORVEX 1.0.0 | Pendiente |

## Fase 11 · Interfaz ORVEX en producción

La interfaz aprobada del prototipo 10B es el panel por defecto: dock inferior, cabecera con la marca, Inicio personalizable (rejilla 12 × 6, persistente en la tablet), Sistema, Agentes, Gaming y Multimedia con datos reales, notificaciones compactas con No molestar y reloj mínimo sin conexión. Conserva USB, autenticación y los límites de permisos. Lo que el prototipo simulaba y no tiene implementación autorizada (aprobaciones, micrófono, seek, cambio de dispositivo de audio, vista previa de OBS, ajustes de pantalla de la tablet) queda fuera. Ver [HANDOFF.md](HANDOFF.md).

## Fases 12 a 17

Ver la tabla anterior. Cada una requiere su propia autorización; no se adelantan. La migración reversible de identificadores internos (paquete Android, ejecutable, directorios) y del canal de distribución se planifica en la fase 16.
