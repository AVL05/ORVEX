# ORVEX · prototipo interactivo (Fase 10 + refinamiento 10B)

**Demostración de diseño.** No es la aplicación instalada, no toca el agente ni la tablet y todos los datos son ficticios. El rótulo «ORVEX» del prototipo es tipográfico. El [paquete de marca](../../assets/brand/BRAND-GUIDELINES.md) está preparado para la revisión visual.

## Abrirlo
- Directamente: abre `design/orvex/index.html` en Chrome/Edge (funciona con `file://`, sin internet ni servidor).
- O por HTTP local: `powershell -File design/orvex/serve.ps1` → <http://127.0.0.1:8790/>.
- Tamaño de referencia: ventana de 1280 × 800 px (Galaxy Tab A: 1920 × 1200 físicos a 1,5×). Con DevTools: modo dispositivo 1280 × 800.

## Modo desarrollo
Botón **DEV** (arriba a la derecha): conectado/desconectado, agentes activos/inactivos, aprobación pendiente, gaming activo/inactivo/sin colector, Spotify reproduciendo/pausado, OBS conectado/desconectado, tablet cargando y nivel de batería, y simuladores de notificación (Claude Code, Codex, ORVEX, solicitud nueva, caducada).

## Qué se puede probar
Dock inferior · Inicio modular (lápiz: mover, redimensionar, S/M/L con vista previa, añadir desde el catálogo, quitar, restaurar, guardar) · Agentes (filtros por agente y estado, detalle, aprobación simulada) · Sistema (enlace ORVEX frente a Internet) · Gaming (referencia de frametime 60–240 FPS) · Multimedia (Spotify con seek, salida, micrófono con medidor simulado, mezclador, OBS plegable) · Ajustes (Tablet, No molestar, Conexión) · notificaciones compactas e historial · reloj sin conexión.

Todo es simulado: **no se accede al micrófono ni al audio reales**, no hay red y no se pide ningún permiso. La persistencia usa solo `localStorage["orvex.proto.home.v1"]`.

## Capturas y pruebas
`node design/orvex/tests/shots.cjs` genera las 12 capturas a 1920 × 1200 en `docs/custom/screenshots/orvex/` y ejecuta las comprobaciones (navegación, editor y persistencia, notificaciones, No molestar, micrófono y dispositivos, OBS, gráficos de Gaming, reloj, sin errores de consola ni desbordamiento horizontal). Usa Playwright de `tools/ui-tests`.

Documentación: `docs/custom/DESIGN-SYSTEM-ORVEX.md` y `docs/custom/DESIGN-ASSETS.md`.
