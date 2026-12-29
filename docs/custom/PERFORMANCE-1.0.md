# Línea base de rendimiento ORVEX 1.0 (fase 01)

**Veredicto: CONDITIONAL GO.** El agente tiene línea base reproducible y ningún bloqueo. La tablet y la validación física **no están medidas** con el candidato: no se puede optimizar su lado hasta completar [VALIDATION-1.0.md](VALIDATION-1.0.md).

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

Tablet: sin datos nuevos. Referencias vigentes, anteriores a las optimizaciones de 03B (que siguen sin medirse en físico): PSS de la app 226–234 MiB, ≈ 436 MiB con los procesos WebView, app 17,8 % + renderer 15,6 % de un núcleo en reposo, arranque en frío 2564 ms.

## Cuellos de botella

Atribución: 60 s de `dotnet-trace` y `dotnet-counters` (11.0, instalados solo en la carpeta de artefactos). Los porcentajes son del tiempo gestionado activo muestreado (≈ 2 s por minuto, sin esperas ni bucle de mensajes): indican orden de magnitud, no CPU exacta.

| # | Hallazgo (medido) | Impacto | Esfuerzo | Riesgo |
|---|---|---|---|---|
| 1 | `SystemMonitor.NetBytes` enumera todas las interfaces cada segundo | ≈ 40 % del tiempo activo | Bajo | Bajo-medio (adaptadores que aparecen y desaparecen) |
| 2 | `ConfigStore.Get()` consulta la fecha del fichero en cada llamada | ≈ 18 % | Bajo | **Medio**: revocaciones e interruptores deben aplicarse al instante |
| 3 | `ProcessMonitor` intenta leer `StartTime` de procesos protegidos: ≈ 60 `Win32Exception`/s mientras se piden procesos | Excepciones continuas con el widget activo | Bajo | Bajo (no tocar la comprobación previa a finalizar procesos) |
| 4 | `SessionMonitor.Alive` reintenta PID muertos: 30 `ArgumentException`/min | Pequeño | Bajo | Bajo |
| 5 | Sensores y productos ausentes: LibreHardwareMonitor (`:8085`, timeouts de 2 s) y `~/.workbuddy/settings.json` (10 excepciones/min) | Pequeño | Bajo | Bajo |
| 6 | `nvidia-smi` residente | CPU despreciable en 03A; energía sin medir | Medio | Medio (telemetría de GPU) |
| 7 | Monitores heredados de PhoneBox registrados siempre (más de 30) | No atribuible por separado: casi no aparecen en las muestras | Medio | Medio |
| 8 | Capas de composición del WebView (104 MiB de gráficos, 03A) | El mayor en tablet | Alto | Alto (diseño) |

Descartados con evidencia: serialización, asignaciones y GC del agente no destacan. Renderizado, DOM, canvas y temporizadores del panel: pendientes de medición física.

## No medido

- Todo lo de la tablet (PSS, CPU, gráficos, FPS, jank, energía, arranque, widgets, sesiones prolongadas). Perfetto **no sirve** en este kernel (3.18): no registra datos de ftrace; `Measure-Tablet.ps1 -TraceSec` usa `atrace`.
- Consumo del agente con tablet por USB y por Wi-Fi, y con widgets activos (salvo el de procesos, simulado).
- Impacto en juegos.
- ETW con `wpr` (necesita elevación) y tráfico de red fuera de loopback.
- Cada escenario tiene 3 × 120 s: no cubre deriva de memoria de horas.

## Objetivos propuestos para 1.0

Mismas condiciones y script; los de tablet son provisionales hasta medir.

| Métrica | Base | Objetivo |
|---|---|---|
| CPU agente media en reposo | 0,31 % | ≤ 0,20 % |
| CPU agente p95 | 0,8 % | ≤ 0,8 % (sin regresión) |
| Memoria privada | 55 MiB | ≤ 60 MiB, plana en 8 h |
| Arranque hasta `/api/state` | 0,9 s | ≤ 1,0 s |
| `/api/state` p99 | 8,8 ms | ≤ 10 ms |
| Excepciones en régimen estable | hasta 60/s | < 1/min |
| PSS app / total (provisional) | 234 / 436 MiB | sin regresión |
| CPU app + renderer en reposo (provisional) | 33 % de un núcleo | ≤ 25 % |

## Plan de la fase 02

1. **Bloqueante:** completar la matriz física y la línea base de la tablet (USB, Wi-Fi, pocos y muchos widgets, 30 min, energía, juego).
2. Cachear la lista de interfaces y refrescarla con `NetworkChange`; leer solo contadores en cada tick (#1).
3. Evitar excepciones repetidas: recordar procesos ilegibles y PID muertos (#3, #4) y espaciar reintentos de productos ausentes (#5).
4. `ConfigStore.Get()`: solo con diseño que conserve la aplicación inmediata de cambios de seguridad, con pruebas negativas (#2).
5. Repetir `Measure-Agent.ps1` y comparar; después decidir sobre la tablet (#8) y `nvidia-smi` (#6) con datos.

## Reproducir

Ver `tools/perf/README.md`.
