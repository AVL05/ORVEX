# Hoja de ruta de ORVEX

ORVEX es un panel personal para monitorizar y controlar funciones acotadas de Windows desde una tablet Android. Claude Code y Codex figuran como fuentes de estados y avisos en solo lectura.

## Entregas realizadas

- **00–03**. Base, perfil piloto local por USB, build reproducible, instalación y recuperación.
- **04–07**. Inicio, Sistema, Agentes, Gaming con PresentMon y centro multimedia con GSMTC, mezclador y OBS.
- **08**. Operación diaria con bandeja, gestión local, inicio con Windows y reconexión USB.
- **09**. Controles rápidos de Inicio, OBS y accesos a aplicaciones, autorizados desde el PC. Última referencia funcional del piloto. Ver [Controles rápidos](QUICK-CONTROLS.md).
- **10B**. Prototipo ORVEX con editor de widgets, refinamiento visual, navegación y estados simulados. Ver [Sistema de diseño](DESIGN-SYSTEM-ORVEX.md).
- **Migración**. Base local independiente, historial filtrado, identidad gráfica preparada y automatizaciones heredadas archivadas. Ver [Migración e integración](../history/MIGRATION-ORVEX.md).

## Estado a 2026-12-29

| Fase | Contenido | Estado |
| --- | --- | --- |
| 00 (limpieza) | Consolidación del repositorio y sincronización de `develop` | Hecha. Ver [HANDOFF.md](../history/HANDOFF.md) |
| 00B (endurecimiento y CI) | Validaciones, pruebas estables, auditoría de 13B.2 y dependencias, GitHub Actions | Hecha. Revisión independiente y validación física pendientes |
| 11 | Interfaz ORVEX en producción y flujo de agentes | Hecha; validación física parcial |
| 12 | Conectividad inalámbrica segura y reconexión | Implementada y activada; validación física incompleta. Ver [WIRELESS.md](WIRELESS.md) |
| 13A | Nombres reales de proyectos y sesiones | Hecha; pendiente de validación física |
| 13B–13B.2 | Aprobaciones remotas acotadas | Construidas, **sin instalar ni activar**; sin GO de seguridad |

## Prioridades hacia ORVEX 1.0

Cada una requiere su propia autorización; no se adelantan.

1. **Consolidación del dashboard**: una sola interfaz estable, sin estados simulados.
2. **Validación física de Wi-Fi y USB** en la SM-T580: conmutación, reconexión, suspensión.
3. **Seguridad y mínimo privilegio**: revisión independiente de 13B.2 y variante Android sin permisos opcionales.
4. **Optimización del agente Windows** (sin Native AOT del agente completo).
5. **Optimización del WebView Android**.
6. **Consolidación de las funciones principales** (audio, macros declarativas, alertas, OBS).
7. **Instalador Windows y APK firmada**. La [separación de identidad y la migración](IDENTITY.md) están implementadas; falta validarlas en el PC y la tablet.
8. **Distribución**: la CI ya valida `develop` y los PR a `main`; faltan releases firmadas. No hay paquete WinGet.
9. **Validación de ORVEX 1.0** y promoción de `develop` a `main`.
10. **Incorporación al portfolio**.

Decisiones que se mantienen: C#/.NET 10 con ASP.NET Core y Kestrel en el agente; Kotlin en Android; HTML, CSS y JavaScript en el dashboard; sin migración a Rust ni frameworks nuevos.

## Fase 11 · Interfaz ORVEX en producción

La interfaz aprobada del prototipo 10B es el panel por defecto: dock inferior, cabecera con la marca, Inicio personalizable (rejilla 12 × 6, persistente en la tablet), Sistema, Agentes, Gaming y Multimedia con datos reales, notificaciones compactas con No molestar y reloj mínimo sin conexión. Conserva USB, autenticación y los límites de permisos. Lo que el prototipo simulaba y no tiene implementación autorizada (aprobaciones, micrófono, seek, cambio de dispositivo de audio, vista previa de OBS, ajustes de pantalla de la tablet) queda fuera. Ver [HANDOFF.md](../history/HANDOFF.md).
