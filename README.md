# ORVEX

**Your desktop. Under control.**

ORVEX es un panel personal de escritorio para tablets Android. Permite supervisar un ordenador Windows y controlar funciones concretas desde una segunda pantalla, con conectividad local. El piloto utiliza un enlace USB.

ORVEX no es un asistente de inteligencia artificial ni integra modelos de lenguaje propios. El seguimiento de Claude Code y Codex muestra sesiones y avisos en modo de solo lectura.

## Estado del proyecto

Piloto en desarrollo hacia la 1.0; todavía **no hay ninguna release publicada**. El panel real funciona en una SM-T580 con un PC Windows 11. La fase 10B es un prototipo de diseño con datos sintéticos.

| Área | Estado |
| --- | --- |
| Sistema | Lecturas de hardware, consumo de recursos y estado del equipo. Las métricas dependen del hardware y de los recolectores disponibles. |
| Agentes | Seguimiento de Claude Code y Codex en solo lectura. Las decisiones de permisos se toman en el PC. |
| Gaming | Detección del juego y telemetría de FPS y tiempo de frame con PresentMon, cuando está configurado. |
| Multimedia y audio | Lectura y controles acotados de reproducción, volumen general y sesiones de audio del PC. El selector de salida y el micrófono de la fase 10B son demostraciones. |
| OBS Studio | Estado y controles autorizados de escena y mute de las entradas seleccionadas. |
| Accesos rápidos | Lanzamiento de las aplicaciones autorizadas en el PC. |
| Panel | Vistas de Inicio, Sistema, Agentes, Gaming y Multimedia en el piloto. El editor de widgets de 10B funciona con datos simulados. La personalización del panel real corresponde a la fase 11. |
| Conectividad | USB y, opcionalmente, Wi-Fi local emparejado (desactivado por defecto). El indicador de Internet de 10B forma parte de la demostración. |

## Catálogo heredado

El editor de páginas heredado de PhoneBox incluye **155 widgets** y **31 templates** (plantillas). El panel ORVEX por defecto usa solo las vistas descritas arriba.

## Prototipo e identidad

Abre [el prototipo de la fase 10B](design/orvex/index.html) en Chrome o Edge. La referencia de diseño es una ventana de 1280 × 800. La [documentación del sistema de diseño](docs/custom/DESIGN-SYSTEM-ORVEX.md) detalla los estados simulados.

La identidad utiliza un monograma O + X y JetBrains Mono. El [paquete de marca](assets/brand/BRAND-GUIDELINES.md) incluye SVG editables, recursos Android y Windows y gráficos web y de documentación. La composición siguiente es la propuesta de marca para revisión visual.

[![Vista previa de la marca ORVEX](assets/brand/social/orvex-readme-header.png)](assets/brand/previews/orvex-brand-preview.png)

## Continuar el desarrollo

- [Instalación, actualización y vuelta atrás](docs/custom/INSTALL.md)
- [Rendimiento medido](docs/custom/PERFORMANCE-1.0.md)
- [Handoff](docs/custom/HANDOFF.md)
- [Hoja de ruta](docs/custom/ROADMAP.md)
- [Migración e integración gráfica](docs/custom/MIGRATION-ORVEX.md)
- [Límites del piloto](docs/custom/SECURITY.md)

Usa `develop` para trabajo nuevo. `main` queda reservada al canal estable. ORVEX aún carece de un canal de instalaciones o actualizaciones propio.

## Procedencia y licencia

ORVEX deriva de [PhoneBox, de Ersin KOÇ](https://github.com/ersinkoc/phonebox). Conserva la [licencia MIT original](LICENSE) y los [avisos de terceros del agente](agent/PhoneBox.Agent/THIRD-PARTY-NOTICES.txt). La tipografía y los demás recursos de marca se rigen por sus [avisos correspondientes](assets/brand/LICENSES.md).
