# Línea base de rendimiento ORVEX 1.0 (fase 01)

**Veredicto: CONDITIONAL GO.** Hay línea base del agente (sin tablet y por USB) y de la tablet por USB, sin bloqueos. Quedan sin medir Wi-Fi, energía, sesiones prolongadas, otras configuraciones de widgets y juegos, y la matriz física está casi entera pendiente ([VALIDATION-1.0.md](VALIDATION-1.0.md)).

Candidato `91b779a` (CI en verde). Agente publicado como en producción (Release, autocontenido, un fichero). Datos brutos en [benchmarks/1.0-phase01/](benchmarks/1.0-phase01/). No se cambió código del producto.

## Condiciones

i7-12650H (16 lógicos), 15,7 GiB, Windows 11 26300, plan Equilibrado, con corriente. Instancia aislada (puerto 18765, config por defecto, tablet ignorada, perfil piloto) **con 20 procesos `claude` y 2 `codex` abiertos**: las cifras incluyen el coste de vigilar esas sesiones. CPU global del PC 9–16 %. 60 s de calentamiento, 3 repeticiones de 120 s por escenario, muestreo cada 2 s. «stream» es un cliente SSE local (`curl`), **no** la tablet por USB ni Wi-Fi.

## Agente (medianas de 3 repeticiones; CPU en % de los 16 lógicos)

| Métrica | Reposo | Stream | Stream + procesos |
|---|---|---|---|
| CPU media | 0,31 | 0,34 | 0,38 |
| CPU p95 | 0,78 | 0,82 | 0,83 |
| CPU máxima (3 reps) | 1,84 | 2,43 | 1,58 |
| Memoria privada (MiB) | 54,7 | 55,4 | 56,0 |
| Working set (MiB) | 155 | 156 | 156 |
| Hilos / handles (máx.) | 29 / 998 | 29 / 994 | 30 / 992 |
| Lectura de disco | 3,0 KB/s, 10 ops/s | 3,1 | 3,1 |
| Escritura de disco | 0 | 0 | 0 |
| Tráfico SSE | — | 2,0 KB/s | 2,0 KB/s |
| Cambios de contexto/s (pasada de atribución, 2 reps) | 435–442 | 429–444 | 402–415 |

- **Procesos secundarios:** solo `nvidia-smi.exe`, permanente.
- **Arranque** hasta el primer `/api/state` (5 veces): 868–949 ms, con el ejecutable ya en caché de disco. No mide el arranque tras reiniciar Windows.
- **Runtime:** ≈ 0,5 MB/s de asignaciones, una GC gen0 cada ≈ 27 s, pausa despreciable, heap comprometido 30 MiB.
- **Latencia en loopback** (1000 peticiones espaciadas 15 ms; incluye el cliente de PowerShell):

| Ruta | Bytes | p50 ms | p95 ms | p99 ms |
|---|---|---|---|---|
| `/api/state` | 1934 | 5,1 | 7,0 | 8,8 |
| `/api/config` | 8835 | 10,8 | 15,7 | 18,7 |
| `/api/work` | 3814 | 2,9 | 3,8 | 4,2 |
| `/api/procs` | 4367 | 2,6 | 3,4 | 3,9 |

### Frecuencia de sondeos

Intervalos declarados en el código (no todos activos; varios dependen de configuración): 250 ms (`ControlDeck`); 500 ms (`ClipboardHistory`); 1 s (`SystemMonitor`, `MediaMonitor`, `RuleEngine`, `SessionLockMonitor`, SSE piloto); 2 s (`SessionMonitor`, `ProcessMonitor` bajo demanda, GPU, `PrivacyMonitor`); 4 s (`AdbReverse`); 5 s (`SteamMonitor`, `FeedMonitor`, `PingMonitor`); `nvidia-smi` cada 1 s en proceso propio. En ejecución hay 38 temporizadores .NET.

## Comparación histórica

| Métrica | 02C / 03A (`8277b95f`) | Ahora (`91b779a`) |
|---|---|---|
| CPU agente en reposo | 0,125 / ≈ 0,30 % | 0,31 % |
| Working set / privada (MiB) | 166 / 62,5 | 155 / 55 |
| Hilos / handles | 26 / 914 | 29 / 998 |

No es un A/B: las referencias eran el piloto en vivo con tablet y otra carga de sesiones; la actual no tiene tablet. No se concluye mejora ni regresión.

Tablet: ver abajo.

## Agente con la tablet por USB

Agente instalado (mismo binario) con la configuración real del usuario, panel en la página Inicio; 3 × 120 s observando el proceso sin consultarlo.

| Métrica | Sin tablet (aislado) | Con tablet USB |
|---|---|---|
| CPU media | 0,31 % | 0,54 % (0,49–0,58) |
| CPU p95 | 0,78 % | 1,07 % |
| Memoria privada / working set (MiB) | 55 / 155 | 60 / 159 |
| Cambios de contexto/s | ≈ 440 | ≈ 960 |

La diferencia incluye el túnel, `AdbReverse`, el listener inalámbrico activado (8767) y la configuración real (por ejemplo, OBS): no es solo el coste de la tablet.

## Tablet por USB (SM-T580, Android 12L, WebView 133)

Panel en Inicio con seis widgets, brillo 57, cargando. 5 arranques en frío y 5 ventanas de 60 s tras 60 s de calentamiento.

| Métrica | Mediana (rango) | Referencia anterior |
|---|---|---|
| Arranque en frío (`TotalTime`) | 1461 ms (1194–1511) | 2564 ms (02C) |
| PSS app (MiB) | 204 (201–208) | 226–234 |
| PSS renderer / `webview_apk` / `webview_service` (MiB) | 139 / 38 / 22 | 142 / 39 / 22 |
| PSS total del panel (MiB) | ≈ 403 | ≈ 436 |
| Gráficos de la app (MiB) | 85,5 | 104 |
| CPU app + renderer (% de un núcleo) | 21,5 + 22,8 | 17,8 + 15,6 |
| CPU `surfaceflinger` | 4,7 % | 4,7 % |
| Fotogramas/s en reposo | 1,3 | 1,3 |
| Tiempo de fotograma hasta `SwapBuffers` p50 / p95 / p99 (391 fotogramas) | 15,6 / 26,7 / 33,1 ms; 43 % > 16,7 ms | — |
| Temperatura de batería / RAM disponible | 20,9–21,8 °C / ≈ 730 MB | — |

Las referencias son de otra página, otra carga y otro método de arranque: **no son un A/B** y no acreditan mejora ni regresión.

- **Jank de `gfxinfo` no válido:** el controlador no registra `FrameCompleted`, así que `jankyPct` y los percentiles de `frames-usb.csv` se deben ignorar.
- **Página** (CDP, 120 s): ≈ 6 layouts/s, ≈ 10 recálculos de estilo/s, 160 ms de tarea por segundo; nodos DOM en sierra de 1400 a 4400 (≈ +100/s), heap JS plano (8,7–9,6 MiB).
- **CPU por hilo** (30 s): `CrRendererMain` 17,8 %, `Chrome_InProcGpu` 4,9 %, principal de la app 4,2 %, `Compositor` 3,9 %, `Chrome_IOThread` 3,4 %.
- **Red** (30 s): `state` 1 Hz, `media` 0,5 Hz, `work` y `audio` 0,3 Hz; un solo 403 (`phone/battery`): la retención de 403 de 03B funciona.

## Cuellos de botella

Agente: 60 s de `dotnet-trace` y `dotnet-counters` (11.0, instalados solo en la carpeta de artefactos). Los porcentajes son del tiempo gestionado activo muestreado (≈ 2 s por minuto, sin esperas ni bucle de mensajes): indican orden de magnitud, no CPU exacta.

**Panel (tablet)**

| # | Hallazgo (medido) | Impacto | Esfuerzo | Riesgo |
|---|---|---|---|---|
| T1 | `meter` (`widgets/basic.js:683`, `:634`) y `widgets/pc.js:2392` reconstruyen el DOM en cada `state` | ≈ 100 nodos/s; alimenta `CrRendererMain`, el mayor consumidor | Bajo-medio (mismo patrón `rebuild` de 03B) | Bajo |
| T2 | `spectrum.js keepAlive`: 4 temporizadores/s sin reproducción | Muy pequeño | Bajo | Bajo |
| T3 | Capas de composición del WebView (85 MiB de gráficos) | Mayor partida de memoria de la app | Alto | Alto (diseño) |

**Agente**

| # | Hallazgo (medido) | Impacto | Esfuerzo | Riesgo |
|---|---|---|---|---|
| 1 | `SystemMonitor.NetBytes` enumera todas las interfaces cada segundo | ≈ 40 % del tiempo activo | Bajo | Bajo-medio (adaptadores que aparecen y desaparecen) |
| 2 | `ConfigStore.Get()` consulta la fecha del fichero en cada llamada | ≈ 18 % | Bajo | **Medio**: revocaciones e interruptores deben aplicarse al instante |
| 3 | `ProcessMonitor` intenta leer `StartTime` de procesos protegidos: ≈ 60 `Win32Exception`/s mientras se piden procesos | Excepciones continuas con el widget activo | Bajo | Bajo (no tocar la comprobación previa a finalizar procesos) |
| 4 | `SessionMonitor.Alive` reintenta PID muertos: 30 `ArgumentException`/min | Pequeño | Bajo | Bajo |
| 5 | Sensores y productos ausentes: LibreHardwareMonitor (`:8085`, timeouts de 2 s) y `~/.workbuddy/settings.json` (10 excepciones/min) | Pequeño | Bajo | Bajo |
| 6 | `nvidia-smi` residente | CPU despreciable en 03A; energía sin medir | Medio | Medio (telemetría de GPU) |
| 7 | Monitores heredados de PhoneBox registrados siempre (más de 30) | No atribuible por separado: casi no aparecen en las muestras | Medio | Medio |

Descartados con evidencia: serialización, asignaciones y GC del agente no destacan; el canvas no aparece entre las reconstrucciones.

## No medido

- Por Wi-Fi (agente y tablet), otras configuraciones de widgets, sesiones prolongadas, energía y actividad de la app en segundo plano.
- Impacto en juegos.
- Perfetto: **no sirve** en este kernel (3.18), no registra datos de ftrace. La traza de `atrace` pierde cambios de contexto y no se usa para atribuir CPU.
- ETW con `wpr` (necesita elevación) y tráfico de red fuera de loopback.
- Cada escenario tiene 3 × 120 s: no cubre deriva de memoria de horas.

## Objetivos propuestos para 1.0

Mismo script, configuración y página que la base.

| Métrica | Base | Objetivo |
|---|---|---|
| CPU agente media, sin tablet / USB | 0,31 / 0,54 % | ≤ 0,20 / ≤ 0,35 % |
| CPU agente p95 | 0,8 / 1,1 % | sin regresión |
| Memoria privada del agente | 55–60 MiB | ≤ 60 MiB, plana en 8 h |
| Arranque del agente / `/api/state` p99 | 0,9 s / 8,8 ms | ≤ 1,0 s / ≤ 10 ms |
| Excepciones en régimen estable | hasta 60/s | < 1/min |
| CPU app + renderer en reposo | 44 % de un núcleo | ≤ 30 % |
| Nodos DOM creados en reposo | ≈ 100/s | ≤ 20/s |
| PSS app / total | 204 / 403 MiB | sin regresión |
| Arranque en frío de la app | 1461 ms | ≤ 1500 ms |

## Plan de la fase 02

1. Completar la matriz física y lo no medido (Wi-Fi, widgets, 8 h, energía, juego).
2. **Panel:** no reconstruir `meter` ni el widget de `pc.js` si los datos no cambian (T1).
3. **Agente:** cachear la lista de interfaces y refrescarla con `NetworkChange` (#1).
4. Recordar procesos ilegibles y PID muertos y espaciar reintentos de productos ausentes (#3–#5).
5. `ConfigStore.Get()`: solo con un diseño que conserve la aplicación inmediata de cambios de seguridad y con pruebas negativas (#2).
6. Repetir las mediciones; decidir con datos sobre capas (T3) y `nvidia-smi` (#6).

## Reproducir

Ver `tools/perf/README.md`.
