## 03B.1 · Corrección de la regresión de recuperación (sustituye a `bd3844b4` como candidato)

**SHA de implementación: `5c78c1b8f594839b9bd30be4715665cc6ebb8e59`** (local, sin push). APK `75b935baacca79023898a13ece57ac99803232e4473c5bf64e9722abe7b431d0` (4437063 B), en `%USERPROFILE%\PhoneBox-pilot-artifacts\03B1-5c78c1b8\` con `MANIFEST.md`, `SHA256.txt` y logs. Agente sin cambios (se usa el de 02B5). No se inició ADB ni el agente, no se instaló APK, no se tocó ningún reverse.

- **Causa raíz.** La retención de lecturas con 403 (`refusedUntil/refusedTimes` en `main.js`) solo se vaciaba con una respuesta no-403 a esa misma ruta; como la retención impide pedirla, ni una reconexión ni un cambio de configuración podían liberarla (hasta 600 s).
- **Corrección** (`main.js`): `resetBackoff()` vacía ambos mapas y sube un contador de generación. Se llama (1) en `setOnline` solo cuando `online` cambia de verdad, antes de las cargas de reconexión; (2) en `loadConfig` solo cuando se aplica una configuración distinta (no en la primera carga ni en sondeos idénticos; una respuesta de config obsoleta ya se descartaba antes). `api()` captura la generación al empezar y no escribe entradas si cambió: una respuesta 403 en vuelo del contexto anterior no recrea el bloqueo. Dentro de un contexto, el doble 60 s→600 s, las rutas esenciales y las escrituras no cambian. Memoria acotada: un mapa por ruta GET distinta, que se vacía en cada cambio. No se resetea por telemetría, sondeos de config idénticos ni eventos online repetidos. Límite conocido: un cambio de transporte USB↔Wi-Fi sin pasar por `setOnline(false)` no invalida (el perfil piloto es solo USB).
- **Test de sesiones intermitente.** Mutación localizada con un observador temporal: no era una fila, sino el atributo `style` del propio `#pager` (`scrollSnapType` se desactiva y se restaura a los 120 ms tras posicionarlo; bajo carga caía en la ventana): 5/8 ejecuciones en paralelo lo mostraban. El test ahora espera a que ese temporizador termine y observa solo la lista de sesiones (más la comprobación de que la fila sigue conectada); la aserción de 0 mutaciones no se relajó.
- **Pruebas nuevas** (`tools/ui-tests/refusal-backoff.spec.js`, 7; `idle-churn.spec.js`, +1): 403→reconexión→200; 403→cambio de config; 403 en vuelo tras reconexión; 403 en vuelo tras cambio de config; sondeos de config idénticos y `setOnline(true)` repetidos conservan la retención; escalado 60/120/240/480/600/600 s con reloj controlado y `state`/POST nunca retenidos; una respuesta no-403 reinicia la cuenta; sesiones sin filas obsoletas al quitar/volver a poner el widget.
- **Evidencia antes/después.** Sobre `bd3844b4` (main.js original): los 4 tests de recuperación **fallan** y los 3 de conservación pasan; sobre `5c78c1b8`: **7/7**. Repetición de `idle-churn` + `refusal-backoff` ×12 con 8 workers: **156/156**. Conjunto enfocado (media-demand, rotation, white-theme, sessions-layout, api-timeout, config-*, demo-config-race, offline-*, push-events, session-*, workbuddy-sessions, idle-churn, refusal-backoff): **169/169**. Android `testDebugUnitTest` y `lintDebug`: OK en el clon limpio. No se repitió la suite .NET (agente sin cambios) ni la suite UI completa.
- **Limitaciones.** Sin medición física: la mejora de rendimiento sigue sin medirse en la tablet y la recuperación solo se probó en Chromium con `fetch` simulado. Las optimizaciones de 03B se conservan sin cambios.

---

## 03C · Validación independiente del candidato de rendimiento

**NO-GO para instalar `bd3844b40d6e8a51814270834383365e9721dfce`.** Revisión del cambio de producción desde `8277b95fd0ae4d5990c0b240b0fb88d5b82e382d`. HEAD documental `a8138547`. Sin cambio de APK ni de ADB.

- **Regresión reproducida en reconexión.** Con el código real de `api` y `setOnline` extraído de ambos SHA, una respuesta 403 seguida de desconexión y reconexión a un servicio que ya responde 200 da 200 inmediato en el baseline. El candidato devuelve `held` sin consultar la API y obtiene 200 al vencer la primera espera de 60 s. La retención puede alcanzar 600 s y carece de invalidación por cambio de conexión/configuración. Evidencia: `main.js:191–218,4006–4029,4141–4153`. Invalidar al cambiar el contexto de conexión o configuración, evitar que una respuesta en vuelo del contexto anterior reactive el bloqueo y probar recuperación 403 → 200 antes del vencimiento. Limitar o purgar entradas de la retención cuando cambie el contexto.
- Deduplación revisada: las claves de DOM se asocian al elemento, el canvas incluye dimensiones, DPR, tema, grid y series, y las filas de sesiones usan una firma de los datos y consultan los detalles actuales. Las rutas esenciales state/config/work/procs no se retienen. Sin cambios en el código del agente, Android nativo o manifiesto. La revisión no acredita una mejora de memoria física.
- Playwright en Chromium de escritorio: **34/35** en idle-churn, sessions-layout, chart-sensors, white-theme, media-demand y rotation. Media-demand, rotation y white-theme no reprodujeron fallos en este subconjunto. La primera prueba de idle-churn observó 1 mutación en vez de 0. En tres repeticiones seriales del fichero, **14/15** y el mismo caso falló una vez. El observador abarca todo #pager; la mutación no se atribuyó a una fila concreta. Aislar el observador en la lista y fijar factores de tiempo al retestar. Sin suite .NET completa.
- Artefactos 03B: **12/12** hashes y tamaños verificados, checkout de build limpio y logs de compilación coherentes. EXE PE x64: `d7563834107f4bea0faad38130b163731c9bb79bcb2cb047ca8bddd5f170020e`. APK: `a42c6054224b882cd624b2799ca6c96b37cbd70bfe68c96faa38b6f604908cbd`, firma v1/v2 Android Debug con huella `74e7c3f057a4a8c7d3944691df984a1d56d520fed670465750b7368fb7d3b2a8`. Los tres DEX son idénticos al APK aprobado. Solo difieren dos JS, coincidentes con Git salvo normalización CRLF, y tres entradas de firma. La copia del agente 02B5 en disco conserva el hash aprobado y es compatible por código y contrato; no se verificó la combinación en vivo.
- Sin medición A/B física en 03C. Windows enumera la interfaz ADB y el dispositivo USB Samsung, pero faltaban el proceso y listener de ADB y el proceso del agente. Sin iniciar ADB no se pudo consultar identidad autorizada, hash instalado ni reverse. No se inició ni reinició el servidor, no se tocó el reverse ni se sustituyó el APK. El estado del APK instalado no se pudo releer; el último hash verificado previamente para el baseline es `ab4f21459af943ffea7e27fba561d13185c44c13bf1ef6eee12daf432276e218`.
- PSS de app/renderer/total, CPU por proceso y global, RAM disponible, DOM, 403, navegación, actualizaciones de sesiones y telemetría, suspensión, SSE y estabilidad 30 min quedan sin datos físicos nuevos para ambos lados. No hay deltas absolutos ni porcentuales 03C. Las cifras de fases anteriores se conservan como históricas y Chromium de escritorio sigue siendo un proxy.

---


# Rendimiento — Fase 03A (perfilado) y 03B (optimización basada en evidencia)

Línea base y todas las cifras crudas: `PERFORMANCE-BASELINE.md`. Convención: **[M]** medido; **[P]** medido en un *proxy* (navegador de escritorio con la demo del panel, **no** el WebView de la tablet); **[E]** estimado por cálculo; **[A]** suposición sin verificar.

**Estado: ningún candidato optimizado se ha medido todavía en la tablet.** El sustituto físico y la comparación se harán tras la revisión independiente. Todo número «después» de abajo es [P] o [E] y así se rotula.

## 1. Conclusión corta

- El **agente de Windows ya cumple los objetivos** de CPU (0,12–0,37 % de 16 lógicos, objetivo < 0,5 %) y su memoria propia es 62 MiB; los 166 MiB del working set son 69 % páginas compartibles del ejecutable y del sistema. **No se cambia código del agente**: no hay evidencia de un cuello de botella y no hay perfilador de asignaciones autorizado.
- El coste real está en la **tablet**: ≈ 33 % de un núcleo entre la app (17,8 %) y el renderer (15,6 %) en reposo, y ≈ 436 MiB de PSS entre todos los procesos del panel (el PSS de 226 MiB de 02C es solo el de la app).
- La parte de ese coste que sale del **código del panel** tiene tres causas medidas: (1) reconstrucción de DOM idéntico en cada fotograma de estado, (2) redibujado de canvas idéntico, (3) ≈ 1,2 peticiones/s al agente que el perfil piloto rechaza siempre con 403. Se corrigen las tres (sin tocar el aspecto, el protocolo ni el agente).
- Objetivos aspiracionales: ver §6. Algunos son impracticables sin rediseñar el panel (memoria gráfica, arranque), y no se persiguen.

## 2. Cuellos de botella priorizados

| # | Hallazgo | Evidencia | Acción |
|---|---|---|---|
| 1 | Capas de composición: 19 capas ≈ 9,7 pantallas; Gráficos = 104 MiB del PSS de la app (45 %) | [M] `dumpsys meminfo`, `LayerTree` | **Rechazada** (§4): exige rediseñar el pager |
| 2 | DOM reconstruido por fotograma: ≈ 52 nodos/s creados y descartados, 5 layouts/s y 5 recálculos/s, 9,5 % de un núcleo en el hilo principal | [M] CDP, ganchos | **Hecha** (§3.1) |
| 3 | Peticiones rechazadas: 36 en 30 s (`push` 29, `approvals` 6, `phone/battery` 1), todas 403 | [M] CDP red | **Hecha** (§3.3) |
| 4 | Redibujado de `chart()` aunque la historia no cambie | [M] perfil de CPU (544 ms en 30 s, con sobrecarga del muestreo) | **Hecha** (§3.2) |
| 5 | `Chrome_InProcGpu`/Mali ≈ 7 % de un núcleo para 1,3 fps | [M] hilos | Se reduce solo si hay menos fotogramas (efecto de 2 y 4); no se toca directamente |
| 6 | `beat()` cada 250 ms con `querySelectorAll` (≈ 3 ms/s) | [M] ganchos | Rechazada: coste < 0,3 % de un núcleo |
| 7 | `nvidia-smi -lms 1000` permanente y duplicado con el contador de GPU de Windows (cada 2 s) | [M] hijo; [A] que mantenga la GPU del portátil despierta | **No se cambia**: CPU despreciable (0,003 %) y la telemetría de GPU es útil; el posible efecto de energía es una suposición |
| 8 | Memoria del renderer (142 MiB) y servicios del WebView (61 MiB) | [M] | Fuera de control del código del panel |

## 3. Optimizaciones implementadas (commit de implementación en `HANDOFF.md`)

Solo código del panel (`android/app/src/main/assets/www`); sin cambios en el agente, en ADB, en el APK de forma distinta a los activos, ni en el aspecto.

### 3.1 No reconstruir lo que no ha cambiado
- `main.js`: `rebuild(el, key, build)` y `setText(el, text)`. Una escritura de `textContent` con el mismo texto o un `replaceChildren` con los mismos hijos ensucian estilo y layout igualmente.
- `widgets/basic.js`: tile de métrica (`stat`), indicador (`gauge`), gráfico (`chart`, textos de cabecera) y **lista de sesiones**: la lista se reconstruye solo si cambia su firma (sesiones completas, lista de pasos de WorkBuddy, interruptor de detalle, idioma y la edad en minutos enteros, que es lo más fino que muestra `shortDur`). La fila conservada abre siempre los detalles de la sesión **actual** (`latest`).
- `renderStatus` (línea de estado): firma del HTML resultante + ancho (decide qué se recorta); sin cambios no se toca.
- Compatibilidad: no cambia ninguna salida visible ni accesibilidad; el foco del aviso de actualización se conserva porque la línea no se reemplaza.

### 3.2 No redibujar un canvas idéntico
`chart()` guarda una clave (tamaño, dpr, tema, rejilla, color/máximo/serie de cada traza) y no redibuja si coincide. Un cambio de tamaño limpia el canvas y la clave incluye el tamaño, así que siempre se redibuja.

### 3.3 No pedir lo que el perfil rechaza
`api()` recuerda un 403 en lecturas `GET` que **no** son `/state`, `/config`, `/work`, `/procs` y no las repite durante 60 s (duplica hasta 10 min); la primera respuesta que no es 403 lo borra. Las lecturas esenciales y las escrituras nunca se retienen. No cambia el comportamiento fuera del piloto (allí no hay 403 en esas rutas) ni baja la frecuencia de nada que funcione.

### 3.4 Pruebas
`tools/ui-tests/idle-churn.spec.js` (5 pruebas): lista de sesiones sin mutaciones con tramas iguales y actualizada con tramas distintas, fila conservada que abre detalles actuales, tile y canvas sin redibujo con tramas iguales y con redibujo cuando la historia avanza, retención de 403 (y las lecturas esenciales sin retener, escrituras sin retener), recuperación al primer éxito. Las tres primeras **fallan** sobre el código anterior (comprobado) y pasan sobre el nuevo.

## 4. Ideas rechazadas

| Idea | Motivo |
|---|---|
| Reducir capas/memoria gráfica (pager de 3840×1200, páginas montadas en paralelo) | Requiere rediseñar la navegación y el montaje de páginas: fuera de alcance («sin rediseño de UI») y sin forma de validar el aspecto aquí |
| Bajar la frecuencia del SSE (1 Hz) o de `tick` | El panel es un dashboard en vivo; «no reducir el sondeo a ciegas». 1171 B/s no es un coste |
| `EmptyWorkingSet`/recorte periódico del agente para «bajar» los 166 MiB | Cosmético: las páginas vuelven por fallo de página; la memoria propia son 62 MiB |
| Desactivar `nvidia-smi` o el contador de GPU de Windows | Telemetría útil; CPU despreciable; el supuesto beneficio de energía no está medido |
| Cambiar ajustes de GC/JIT del agente (`TieredPGO`, `ConserveMemory`, …) | Sin perfilador de asignaciones autorizado ni segunda instancia para medir; sería teoría |
| Parar el temporizador de 250 ms de `spectrum` fuera de pantalla, o `beat()` | < 0,3 % de un núcleo cada uno; riesgo de regresión mayor que el beneficio |
| Desactivar más monitores del agente en el piloto | Ya duermen 2–5 s si no están configurados; sin medida por monitor no hay base |
| Cambiar el arranque del WebView | Sin medir arranque no se puede justificar (la app no se puede reiniciar en esta fase) |

## 5. Resultados antes/después

### 5.1 Proxy de escritorio [P] (Chromium de Playwright, 1280×800, demo del panel, 30 s en reposo; `tools/ui-tests/perf-idle.js`)

Misma página, mismos widgets (sesiones, 2 tiles, gráfico, estado), 2 ejecuciones por lado.

| Métrica por segundo | Antes (2 ejec.) | Después (2 ejec.) | Δ |
|---|---|---|---|
| Layouts | 4,80 · 4,77 | 3,80 · 3,87 | **−20 %** |
| Recálculos de estilo | 7,47 · 7,47 | 5,03 · 5,07 | **−32 %** |
| Mutaciones de DOM | 7,9 · 7,9 | 5,5 · 5,5 | −30 % |
| Nodos añadidos | 22,9 · 22,9 | 8,6 · 8,6 | **−62 %** |
| Nodos retirados | 22,5 · 22,5 | 8,2 · 8,3 | −63 % |
| Tiempo de tarea (ms/s) | 12,7 · 13,7 | 9,9 · 10,3 | ≈ −24 % |
| Script (ms/s) | 3,2 · 3,5 | 2,6 · 2,8 | ≈ −20 % |

Variabilidad: los conteos son casi deterministas (±1 %); los tiempos varían ±5–8 % entre ejecuciones. Los valores demo cambian cada segundo, así que lo que queda (tiles con cifras nuevas, reloj, pulsos de sesiones activas) es cambio legítimo. El ratio de layouts del proxy en la base (4,8/s) coincide con el de la tablet (5,0/s), lo que apoya que el proxy refleja la misma fuente, **pero no que la mejora en la tablet sea la misma**.

### 5.2 Peticiones rechazadas [E]
Antes [M]: 36 en 30 s (1,2/s). Después: la primera de cada ruta y luego una por 1, 2, 4, … hasta 10 min: ≈ 3 en 30 s al arrancar y ≈ 0,3/min en régimen (−97 %). Cálculo, no medición.

### 5.3 Tablet
**Sin medir.** Hipótesis a comprobar tras sustituir la app: menos layouts y fotogramas → menos CPU de `Chrome_InProcGpu`/hilo principal; la memoria (≈ 436 MiB) no debería cambiar de forma apreciable. Las cifras del §1 de la línea base (02C) son la referencia para esa comparación, con el mismo flujo (30 min, 61 muestras) y el mismo estado de sesiones.

## 6. Objetivos aspiracionales

| Objetivo | Estado en 02B5 | Veredicto |
|---|---|---|
| CPU agente reposo < 0,5 % | 0,12–0,37 % [M] | cumplido, sin cambios |
| Memoria residente agente < 150 MiB | 166 MiB WS (62 MiB propios) [M] | no alcanzable sin recortar el runtime incluido (R2R/trim = riesgo y fuera de alcance); la cifra es sobre todo código compartible |
| PSS de la app < 200 MiB | 233 MiB [M] | **improbable**: 104 MiB son gráficos (capas) y 62 MiB código; no se alcanza sin rediseñar el pager |
| CPU global tablet reposo < 5 % | 5,1 % [M] (5,82 % en 02C) | al borde; se espera una bajada pequeña (≈ 1 pp) [A], a confirmar |
| Arranque en frío < 2 s | 2564 ms (02C) | no tocado: no medido ni modificable sin reiniciar |
| Sin crecimiento de memoria | heap JS plano, PSS 234,2 → 233,0 [M] | cumplido |

## 7. Limitaciones y riesgos

- Mejora en la tablet **no verificada**; el proxy es de escritorio. El tablet tiene un solo cuerpo de datos antes de la optimización.
- `rebuild`/firmas asumen que ningún otro código modifica los hijos de esos elementos (comprobado en `basic.js` y `main.js` para los tocados); una futura modificación externa de esos contenedores debe actualizar la clave.
- La retención de 403 puede retrasar hasta 10 min la aparición de aprobaciones/push si un perfil que los rechazaba pasara a permitirlos sin recargar el panel. El piloto no lo hace; recargar el panel reinicia la retención.
- No se probó suspensión/reanudación, arranque, ni toque real.
- Ideas pendientes de medir, con autorización: `dotnet-counters`/`dotnet-trace` sobre el agente (asignaciones, GC, coste por monitor); una instancia de agente aislada sin ADB; medir `nvidia-smi` vs. contadores de Windows en energía del portátil.

## 8. Verificación independiente

1. Código: `git diff 8277b95f..<SHA de implementación> -- android/app/src/main/assets/www tools/ui-tests/idle-churn.spec.js`.
2. Pruebas del panel: `python tools/pages/build.py .ui-site; cd tools/ui-tests; npx playwright test idle-churn.spec.js` y la suite completa `npx playwright test`.
3. Proxy: `python tools/ui-tests/serve.py .ui-site 8781` y `node tools/ui-tests/perf-idle.js 30` en el SHA base y en el nuevo.
4. Tablet (tras instalar el candidato, mismo flujo que 02C): `tools/perf/README.md` — `tablet-metrics.mjs` (layouts/s, tarea/s), `tablet-network.mjs` (debe verse una sola petición 403 por ruta en 30 s), `dumpsys meminfo` de la app **y** de los procesos `com.android.webview:*`, y las 61 muestras de 02C. Retirar el `adb forward` al terminar.
