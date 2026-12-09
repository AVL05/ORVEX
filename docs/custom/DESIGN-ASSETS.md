# ORVEX · procedencia de recursos (Fase 10 + 10B)

Todo vive en `design/orvex/assets` y `design/orvex/js`; no hay peticiones a internet en tiempo de ejecución.

| Recurso | Origen | Licencia | Archivos |
|---|---|---|---|
| JetBrains Mono 400/500/600/700 (latin) | paquete npm `@fontsource/jetbrains-mono` 5.3.1 (distribución del proyecto JetBrains/JetBrainsMono) | SIL OFL 1.1 | `assets/fonts/*.woff2`, `OFL-LICENSE.txt` |
| Iconos genéricos (69, subconjunto) | `lucide-static` 1.89.0 | ISC | `js/icons.js`, `assets/LUCIDE-LICENSE.txt` |
| Logo Claude Code | `simple-icons` 16.40.0 (`claudecode.svg`) | Distribución CC0; la marca pertenece a Anthropic | `assets/brand/claudecode.svg`, `js/brand.js` |
| Logo Spotify | `simple-icons` 16.40.0 (`spotify.svg`) | Distribución CC0; marca de Spotify AB | `assets/brand/spotify.svg` |
| Logo OBS Studio | `simple-icons` 16.40.0 (`obsstudio.svg`) | Distribución CC0; marca del proyecto OBS | `assets/brand/obsstudio.svg` |
| Logo Codex | **no incluido** | — | — |

## Marca ORVEX (temporal)
Rótulo tipográfico `ORVEX` en JetBrains Mono (con la `X` en el color de acento) y monograma «O»: son texto, no un logotipo diseñado. **El logotipo definitivo lo suministrará el propietario**; no se ha inventado ninguna identidad permanente. Sin atribución de terceros adicional.

## Codex (investigación 10B)
Consultado el kit oficial de marca de OpenAI (<https://openai.com/brand/>, enlace `cdn.openai.com/brand/openai-logos.zip`, 70 KB, revisado el 2026-12-09). Contiene únicamente el **logo de OpenAI** (flor/«blossom» y wordmark, SVG y PNG, negro y blanco). **No incluye ningún logotipo de Codex**, y la guía de marca de OpenAI limita el uso de sus marcas, por lo que usar la flor de OpenAI como si fuera el icono de Codex sería tergiversar el producto. El repositorio `openai/codex` tampoco publica un logotipo de producto. Decisión: **no se descargó ni incorporó ningún activo de OpenAI**; Codex mantiene el icono neutro temporal (glifo `terminal` de Lucide con borde discontinuo y la leyenda «icono neutro temporal» en su `title`). Para cerrarlo hace falta que el propietario aporte un recurso autorizado de Codex.

## Limitaciones (a decidir por el propietario)
- **Codex:** ver arriba.
- **Marcas:** simple-icons redistribuye el dibujo de las marcas como CC0, pero las marcas registradas siguen siendo de sus dueños. Spotify y OBS tienen guías de uso propias; antes de publicar ORVEX fuera de uso personal conviene revisarlas (p. ej. no alterar el logo de Spotify ni sugerir patrocinio).
- El logo de Claude Code es la mascota pixelada del producto; el color de marca usado (`#D97757`) es el habitual de Claude, aplicado como tinte del icono.
- Lucide: el subconjunto incluido (82 iconos) se regeneró en 10B para añadir batería, micrófono, estrella, filtro, etc.
