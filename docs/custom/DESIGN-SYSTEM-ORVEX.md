# ORVEX · sistema de diseño (Fase 10 + refinamiento 10B)

Prototipo: `design/orvex/` (ver su `README.md`). **Es una propuesta visual**: no sustituye nada de lo instalado y todo el estado es de demostración. ORVEX es un centro de control de escritorio local, no un asistente de IA.

## Lenguaje (aprobado en la Fase 10, sin rediseño)
Oscuro, premium, orientado a desarrollo, con JetBrains Mono en toda la interfaz. Tres enfoques con un solo lenguaje: **minimalista** (dock, ajustes, notificaciones, diálogos, reloj), **developer** (agentes, telemetría, gaming, gráficos) y **modular** (Inicio y editor de widgets, rejilla 12 × 6 sin solapes). Sin degradados decorativos, blur, animaciones pesadas ni frameworks.

## Tokens (`css/tokens.css`)
Fondo `#09090B` · superficie `#141417` · elevada `#18181B` · borde `#27272A` · texto `#FAFAFA` / `#A1A1AA` · acento `#3B82F6` (solo foco, selección y acción primaria).
Cambio justificado en 10B: **texto atenuado `#71717A` → `#8B8B95`** (contraste sobre `#141417` de ≈ 3,8:1 a ≈ 5,4:1) para etiquetas, ejes y notas. Los semánticos no cambian: éxito `#22C55E`, aviso/pendiente `#F59E0B`, error `#EF4444`, trabajando `#A78BFA`, interrumpida `#F97316`, inactivo `#52525B`.
Regla de color (10B): **los avisos ámbar/rojo solo se usan cuando la métrica y el contexto lo justifican** (aprobación pendiente, disco D: al 94 %, micrófono silenciado…). Un uso alto de CPU, GPU o RAM no se pinta como aviso; en juego, GPU al 97 % es normal.

## Pantalla de referencia y accesibilidad
Viewport 1280 × 800 CSS (1920 × 1200 a 1,5×, Galaxy Tab A). Objetivos táctiles ≥ 44 px (los chips de filtro y botones `sm` miden 34–36 px y están separados ≥ 6 px; no son acciones críticas). Texto ≥ 12 px, foco visible (`:focus-visible`), `aria-pressed`/`aria-expanded`/`role=meter` en los controles nuevos, `prefers-reduced-motion` respetado. Sin desbordamiento horizontal (comprobado en cada pantalla). Sin red: todo local.

## Identidad ORVEX (temporal)
Rótulo tipográfico `ORVE`**`X`** (JetBrains Mono, espaciado amplio, la `X` en acento) y monograma «O» en las marcas de ORVEX. **No es un logotipo definitivo**: el definitivo lo aportará el propietario. Sustituidos en el prototipo todos los textos del nombre en clave anterior por ORVEX (cabecera, ajustes, acerca de, notificaciones, título del navegador, reloj, claves `orvex.proto.*`). No se renombra nada de producción (espacios de nombres, paquete Android, ejecutables, directorios de configuración).

## Inicio (widgets)
Distribución por defecto intacta: reloj, aprobaciones, red (izquierda) · agentes (centro) · Spotify, hardware (derecha). Todos los widgets **adaptan su contenido a su tamaño** (S/M/L y tamaños libres):
- **Aprobaciones** más compacta (cifra + «Revisar» en una línea, comando resumido en una línea).
- **Agentes**: proyecto + título completo a dos líneas, estado, actividad reciente cuando hay altura.
- **Spotify**: controles bajo el título, carátula mayor, progreso abajo.
- **Hardware** y **Red**: gráficos con leyenda, unidades (`%`, `MB/s`) y rango temporal (`-60 s … ahora`); la red separa **«Enlace PC↔tablet»** (latencia del transporte ORVEX) de **«Internet»** (ping).
- **Nuevos, opcionales (no están en el diseño por defecto)**: Micrófono, Volumen general, Batería de la tablet, Resumen de gaming; Accesos rápidos y OBS ya existían como opcionales.
Barra superior: indicador **«1 pendiente»** (clic abre la solicitud) y chip **No molestar** cuando está activo.

## Editor de widgets (misma arquitectura)
Arrastrar con ajuste a rejilla, redimensionar por la esquina (asa azul de 48 px), presets S/M/L con **vista previa de tamaño** (`S 3×2`), sin solapes. Mejoras 10B: widgets más visibles durante la edición, etiqueta con nombre y tamaño, fantasma con tamaño y estado («no cabe», «sin hueco», «intercambiar»), **intercambio** de widgets del mismo tamaño, aviso claro si no hay espacio al añadir o cambiar tamaño, catálogo con tamaños por widget. **Nunca se descarta un widget guardado**: al cargar, lo que no cabe se recoloca en el hueco más cercano o se aparca y se avisa. Guardar / cancelar / restaurar y persistencia `localStorage["orvex.proto.home.v1"]` (se lee la clave antigua de la Fase 10 solo como migración).

## Agentes
Maestro-detalle conservado. 10B: filtros por agente (Claude Code / Codex) y por estado, con contadores; sesiones con agente, proyecto, **título completo (2 líneas en la lista, completo en el detalle)**, duración e inicio; las que esperan permiso se destacan y suben arriba; estados vacíos (sin sesiones / ningún resultado con «Quitar filtros»); actividad reciente con hora y antigüedad relativa. Aprobación **simulada** (Aprobar una vez / Rechazar); sin aprobación permanente ni ejecución real.

## Sistema
Mismo diseño. 10B: modelo de hardware en cada tarjeta (Ryzen 7 5800X, RTX 3060 12 GB…), contraste, leyendas, unidades, caudal de red con bajada/subida, y dos tarjetas distintas: **Enlace ORVEX · PC↔tablet** (USB, latencia, jitter, pérdida) e **Internet · calidad** (latencia, jitter, pérdida). Sin avisos por uso alto; disco D: al 94 % sí (contexto: casi lleno).

## Gaming
FPS y frametime siguen siendo lo principal. Corregidos los gráficos inferiores: todos usan `J.chart`/`J.fit`, que dibuja el SVG con el tamaño real del contenedor (comprobado por test: 3 gráficos ocupan su hueco). **Referencia de frametime configurable** (60, 120, 144, 165, 180, 240 FPS → 16,7 / 8,3 / 6,9 / 6,1 / 5,6 / 4,2 ms) con línea rotulada y datos simulados coherentes con el objetivo; la línea es una referencia, no un umbral de fallo. Se mantienen FPS actual/media/1 % low, frametime e histórico, CPU/GPU, RAM/VRAM, temperaturas, consumo y reloj de GPU y duración de sesión. `N/D` ≠ 0.

## Multimedia · centro de audio (tres columnas, sin desplazamiento)
- **Spotify**: carátula, título, artista, álbum, estado, anterior/play/siguiente, progreso y duración, y **seek simulado** (deslizador).
- **Salida**: dispositivo en uso, lista de dispositivos con disponibilidad, **★ predeterminado**, volumen general y silencio general.
- **Mezclador por aplicación** (lista desplazable): volumen y silencio por aplicación.
- **Entrada · micrófono**: dispositivo en uso, lista con disponibilidad y predeterminado, volumen de entrada, silenciar/activar, **medidor de nivel simulado** (independiente del volumen, 0 % al silenciar, sin acceso al micrófono real) y estado silenciado inequívoco (borde rojo, banner, botón «Activar micrófono»).
- **OBS Studio plegable** (plegado por defecto si no está conectado): conexión, escena actual y disponibles, audio aprobado con silencio **solo en OBS** (rotulado como distinto del micrófono de Windows), emisión y grabación con duración. **Sin controles de emisión ni grabación.**

## Notificaciones
Compactas, **arriba a la derecha** (360 px, máx. 3): agente o producto, estado, descripción de 2 líneas, expandir (detalle y «Revisar solicitud»), descartar. Historial (campana) con estados; los avisos se ocultan mientras el historial, el diálogo de aprobación o el editor están abiertos (sin solapes). **No molestar** (simulado): suprime los avisos emergentes, conserva el historial y los indicadores de pendiente (barra superior, dock, widget) y **nunca aprueba ni rechaza nada**.

## Ajustes y tablet
Pestañas: Personalizar Inicio, Widgets, Pantalla, **Tablet** (brillo, mantener pantalla encendida, brillo del reloj sin conexión, batería y carga), Notificaciones (incluye No molestar), Conexión (preferir USB, USB de respaldo, emparejamiento Wi-Fi solo como concepto) y Acerca de. Todo simulado: no se piden permisos de Android ni se tocan ajustes del sistema. El reloj sin conexión sigue siendo minimalista (negro, hora grande, marca ORVEX discreta) y respeta el brillo configurado.

## Capacidades: producción hoy frente a integración futura
| Control del prototipo | Producción (instalado) | Necesita integración futura |
|---|---|---|
| Spotify: anterior/play/siguiente, estado, carátula | Sí (GSMTC, Fase 07) | — |
| Spotify: seek | No | Escritura de posición vía GSMTC |
| Volumen general y silencio de salida | Sí (Core Audio) | — |
| Volumen por aplicación | Sí (mezclador) | Silencio por aplicación: confirmar paridad |
| Salida: lista y dispositivo actual | Muestra la salida actual | Seleccionar dispositivo / fijar predeterminado (API de Windows, p. ej. PolicyConfig) |
| Entrada (micrófono): dispositivos, predeterminado, volumen, silencio, medidor | No | Core Audio de captura (endpoints de entrada, `IAudioMeterInformation`) |
| OBS: escena, silencio de fuentes aprobadas, estado de emisión/grabación | Sí (Fase 09, solo lectura de emisión/grabación) | — |
| Accesos rápidos | Sí (Fase 09) | — |
| Aprobaciones remotas | Solo en el PC | Decisión de seguridad explícita |
| No molestar, brillo, mantener pantalla, batería, reloj con brillo | No (Android) | App Android: ajustes propios y lectura de batería (sin permisos nuevos si es posible) |
| Wi-Fi / preferencias de transporte | Solo USB | Fase de transporte Wi-Fi |

## Limitaciones restantes
Logo de Codex no verificado (icono neutro, ver `DESIGN-ASSETS.md`) · carátula de Spotify y series de gráficos sintéticas · el diseño por defecto llena la rejilla (hay que quitar o reducir antes de añadir) · medidor de micrófono animado de forma sintética (solo con la pantalla visible) · la lista de aplicaciones del mezclador se desplaza dentro de su tarjeta.

## Decisiones que requieren al propietario
1. Aprobar o ajustar este diseño como base visual definitiva.
2. Suministrar el logotipo definitivo de ORVEX (hoy: rótulo tipográfico temporal).
3. Decidir cómo resolver el logo de Codex (descarga autorizada de OpenAI, otro recurso o mantener el icono neutro).
4. Confirmar el alcance de las integraciones de audio de Windows (entrada, selección de dispositivos) antes de pasarlas a producción.
5. Confirmar que Multimedia pase a tres columnas frente a las dos anteriores.
