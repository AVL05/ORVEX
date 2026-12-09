# Hoja de ruta de ORVEX

ORVEX es un panel personal para monitorizar y controlar funciones acotadas de Windows desde una tablet Android. Claude Code y Codex figuran como fuentes de estados y avisos en solo lectura.

## Entregas realizadas

- **00–03**. Base, perfil piloto local por USB, build reproducible, instalación y recuperación.
- **04–07**. Inicio, Sistema, Agentes, Gaming con PresentMon y centro multimedia con GSMTC, mezclador y OBS.
- **08**. Operación diaria con bandeja, gestión local, inicio con Windows y reconexión USB.
- **09**. Controles rápidos de Inicio, OBS y accesos a aplicaciones, autorizados desde el PC. Última referencia funcional del piloto. Ver [Controles rápidos](QUICK-CONTROLS.md).
- **10B**. Prototipo ORVEX con editor de widgets, refinamiento visual, navegación y estados simulados. Ver [Sistema de diseño](DESIGN-SYSTEM-ORVEX.md).
- **11**. Conexión inalámbrica segura y opcional (código y pruebas; ver HANDOFF para el estado de la validación física).
- **Migración**. Base local independiente, historial filtrado, identidad gráfica preparada y automatizaciones heredadas archivadas. Ver [Migración e integración](MIGRATION-ORVEX.md).

## Fase 11 · Conexión inalámbrica segura

Listener inalámbrico dedicado y opcional (TLS fijado por huella, emparejamiento con aprobación en el PC, credenciales y permisos por dispositivo, mDNS, selección de transporte con USB de respaldo y firewall acotado). El USB se conserva. Ver [WIRELESS.md](WIRELESS.md). La validación física completa depende de la autorización del firewall (ver HANDOFF).

## Fase 12 · Instalación final

Instalar en el PC definitivo con usuario estándar. Verificar inicio con Windows, USB, Wi-Fi, telemetría, OBS, configuración y recuperación. Planificar la migración reversible de los identificadores internos y del canal de distribución por separado.

## Fase 13 · Migración visual y personalización del panel

Definir qué tarjetas aparecen, su orden, densidad y ajustes visuales del panel real. Usar 10B como referencia visual y mantener el alcance del piloto. El editor de rejilla y los controles simulados son material de diseño, con su adopción pendiente de una decisión de fase. La activación de los recursos de marca requiere revisión visual.
