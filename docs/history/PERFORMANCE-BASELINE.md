# Línea base de rendimiento (Fase 03A)

Candidato medido: `8277b95fd0ae4d5990c0b240b0fb88d5b82e382d` (02B5), en ejecución en el piloto físico (agente PID 2076, SM-T580, transporte 7). **Solo lectura**: no se paró ni reemplazó nada, no se instaló APK, el reverse `tcp:8765 → tcp:60546` y el servidor ADB (PID 4748) quedaron como estaban (comprobado al terminar). La única modificación del servidor ADB compartido fue un `adb forward` temporal (`tcp:39222`) para el depurador del WebView, retirado al acabar (`forward --list` vacío).

Hardware: MSI Thin 15 B12UC (i7-12650H, 16 lógicos, RTX 3050 Laptop, 16 GB) y Galaxy Tab A SM-T580 (LineageOS 19.1, Android 12L / API 32, 2 GB, 1920×1200). **Ninguna cifra de este documento se atribuye al PC de juego futuro.**

Convención: **[M]** medido en esta sesión; **[C]** de la medición independiente 02C (`PhoneBox-02C-Rendimiento.csv`, 61 muestras/1802 s); **[A]** suposición no verificada.

## 1. Referencia independiente 02C [C]

| Métrica | Reposo | Navegación |
|---|---|---|
| CPU agente (% de 16 lógicos) | 0,125 | 0,115 |
| Working set agente (MiB) | 165,1 | 165,2 |
| CPU global tablet (%) | 5,82 | 6,63 |
| PSS del paquete (MiB) | 226,1 | 235,5 (máx. 244,4) |
| RAM disponible tablet (MiB) | 599,2 | 587,0 |
| Arranque en frío (Activity) | 2564 ms | |
| Temperatura de batería | 21,9–23,4 °C | |

Estable 30 min 2 s, sin reinicios. El CSV mide solo el PSS **del proceso de la app**; no incluye los procesos del WebView (ver 3.1).

## 2. Agente de Windows [M]

| Medida | Valor |
|---|---|
| Working set | 166 MiB |
| **Memoria privada (commit)** | **62,5 MiB** |
| Páginas del working set: privadas / compartibles (QueryWorkingSet) | **51,5 MiB / 113,9 MiB** |
| Hilos / handles | 26 / 914 |
| Conexiones TCP del proceso | 2 Listen, 3 Established, 1 Bound (solo loopback) |
| CPU, 4 ventanas de 30 s (% de 16 lógicos) | 0,36 · 0,37 · 0,29 · 0,18 (media ≈ 0,30) |
| CPU acumulada del proceso (3301 s de vida) | 92 s → 0,17 % de 16 lógicos |
| Proceso hijo | 1 × `nvidia-smi -lms 1000` permanente (13 MiB WS, 22 MiB privada, 16 ms de CPU en 30 s = 0,003 %) |
| Hijos de vida corta en 20 s | ninguno |

Lecturas: (1) el working set de 166 MiB es **69 % páginas compartibles** (el ejecutable de archivo único con el runtime incluido y DLL del sistema respaldadas por fichero); lo que el agente aporta de verdad es ≈ 62 MiB. (2) La CPU actual (0,18–0,37 %) es mayor que la de 02C (0,125 %) con el mismo agente: hay más sesiones de Claude Code abiertas en este PC ahora; la variabilidad entre ventanas de 30 s llega al 100 %. (3) El agente ya reduce trabajo bajo demanda (el muestreo de procesos solo corre mientras alguien pide `/api/procs`; los monitores no configurados duermen 2–5 s).

## 3. Tablet

### 3.1 Memoria [M] (`dumpsys meminfo`)

| Proceso | PSS (MiB) | Notas |
|---|---|---|
| App `net.oxog.phonebox.deskpanel` | 234,2 → 233,0 (6 min después) | Gráficos 104,4 · Código 61,6 · Heap nativo 20,6 · Java 10,6 · Otros privados 18,2 · Sistema 16,6 |
| WebView `sandboxed_process0` (renderer) | 141,8 | **no cuenta en el PSS del paquete de 02C** |
| WebView `webview_apk` | 38,5 | servicio del proveedor |
| WebView `webview_service` | 22,0 | servicio del proveedor |
| **Suma de los procesos del panel** | **≈ 436** | de 1995 MiB de RAM; 396 MiB en zram usados |

Gráficos (104 MiB) = EGL 27 + GL mtrack 77: 19 capas de composición, ≈ 22,4 Mpíxeles ≈ 9,7 pantallas de 1920×1200 (pager de 3840×1200 con dos páginas montadas, capas de página completa). Heap de JS 9,1–9,6 MiB, plano.

### 3.2 CPU en reposo (30 s, `/proc/<pid>/stat`, 100 ticks/s) [M]

| Proceso | % de un núcleo (de 8) |
|---|---|
| App | 17,8 |
| Renderer WebView | 15,6 |
| surfaceflinger | 4,7 |
| system_server | 3,2 |
| `webview_apk`, `webview_service` | 0 |

CPU global del dispositivo con `top`: 29 % user + 12 % sys sobre 800 % → 5,1 % (02C: 5,82 %).
Hilos de la app (media 30 s): `Chrome_InProcGpu` 4,7 · hilo principal 3,2 · `Chrome_IOThread` 2,3 · Mali backend 2,1 · ThreadPool 1,2 · RenderThread 0,8 · `agent-stream` (SSE) 0,3.

### 3.3 Fotogramas [M]

40 fotogramas en 30 s en reposo (1,3 fps; el resto de `gfxinfo` es acumulado desde el arranque: 4725 fotogramas, 90,6 % «janky», histograma centrado en 25–38 ms con GPU de 15–20 ms por fotograma; no es una medida de reposo). Pantalla a 60 Hz.

### 3.4 Página (CDP, 120 s de reposo en la página activa) [M]

| Métrica | Valor por segundo |
|---|---|
| Diseños (layouts) | 5,0 |
| Recálculos de estilo | 5,0 |
| Tiempo de tarea del hilo principal | 95 ms/s (9,5 % de un núcleo) |
| Script | 31 ms/s |
| Tiempo de proceso del renderer | 145 ms/s |
| Nodos DOM | sierra de 470 a 3500 (≈ +52 nodos/s, recogidos por el GC cada ≈ 60 s) |
| Escuchas de eventos | sierra de 67 a 250 |
| Heap de JS | 8,7–9,6 MiB, **sin crecimiento** |

Fuentes, contando llamadas durante 20 s (ganchos temporales, retirados):
- `state` por SSE: 20 mensajes/20 s (1 Hz), 1171 caracteres cada uno.
- Reconstrucciones de DOM por fotograma de estado: widget de sesiones (`basic.js` ≈ 1260–1276, ≈ 12 `append`/s), tiles/gráficos (`basic.js` 551 y 627–630, 3/s), cada uno con contenido idéntico.
- `chart()` (canvas): ≈ 18 ms/s de CPU de script en un perfil de 30 s (el muestreo a 1 ms añade sobrecarga).
- `beat()` cada 250 ms (`querySelectorAll` de elementos que pulsan): ≈ 3 ms/s.
- `spectrum.js keepAlive`: 4 temporizadores/s aunque el widget no se vea (coste despreciable).
- Capas con `backdrop-filter`/`filter`: 0; animaciones CSS: 0; 274 elementos, 20 SVG, 4 canvas (los animados están ya sustituidos por pasos de 250 ms en el propio código).

### 3.5 Red de la página (30 s) [M]

| Petición | Respuesta |
|---|---|
| `GET /agent/api/push` | **29 × 403** |
| `GET /agent/api/approvals` | **6 × 403** |
| `/agent/api/phone/battery` | 1 × 403 |
| `/agent/api/config` | 1 × 200 |

≈ 1,2 peticiones/s **que el perfil piloto rechaza siempre** (solo `state`, `stream`, `config`, `work`, `procs` se sirven por USB), cada una por la pila de red del WebView y el túnel.

## 4. No medido (y por qué)

- Arranque en frío/templado y comportamiento al suspender/reanudar: exigirían parar o reiniciar la app o el agente en ejecución (prohibido en esta fase). Solo se conserva la cifra independiente de 02C (2564 ms).
- Latencia táctil real y fotogramas perdidos *durante* la navegación: no se pueden medir de forma fiable por ADB (02C: 3066–3112 ms incluyen ADB y animación).
- Asignaciones y recolecciones de GC del agente: no hay `dotnet-counters`/`dotnet-trace` instalados y no se instalan sin autorización; solo se midió CPU, memoria y tipos de página del proceso.
- Coste por monitor del agente: sin un perfilador no se puede atribuir la CPU a monitores concretos. Ver `PERFORMANCE.md` («Ideas pendientes de medir»).
- Consumo de batería/autonomía: la tablet está con cable al 100 %.
