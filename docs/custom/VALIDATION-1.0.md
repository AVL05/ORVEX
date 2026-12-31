# Validación física (ORVEX 1.0, fase 01)

Candidato: `91b779a`. Artefactos y hashes: `%USERPROFILE%\ORVEX-pilot-artifacts\10-01-91b779a\`. Las aprobaciones remotas permanecen **desactivadas**, salvo durante la prueba V23 (auditoría de Codex pendiente).

Estados: ✅ superada · ❌ fallida · ⏳ pendiente · ⛔ bloqueada.

## Sesión con ORVEX 1.0.0 (2026-12-31)

APK firmada y agente de `62a2b91`. Los defectos hallados se corrigen en el PR #2 y se vuelven a comprobar con la versión final.

- V23, aprobaciones de Claude Code por Wi-Fi, en un repositorio de prueba. Hora y resultado según `agent.log`, `approvals-audit.jsonl` y el registro de cada sesión:
  - Aprobar una vez: cinco órdenes `mkdir` aprobadas desde la tablet entre las 12:01:33 y las 12:03:31; las cinco se ejecutaron.
  - Rechazar (toque enviado por ADB): 12:05:38; Claude Code recibió «Denied from the ORVEX tablet» y la orden no se ejecutó.
  - Apagar «Ofrecer comandos» con una orden en espera: cancelada a las 12:04:11; una respuesta de la tablet posterior se descartó (`Gone`) y decidió el PC.
  - Retirar el permiso de la tablet con una orden en espera: cancelada a las 12:04:55; la siguiente se dejó al PC (`no authorized tablet`).
  - La orden se ve entera, con carpeta y aviso de que puede cambiar el PC.
  - Al terminar: aprobaciones apagadas, permiso retirado y gancho desinstalado; el resto de `~/.claude/settings.json` queda idéntico a la copia previa.
  - Defecto corregido: «Run a command» y «sent-deny» salían sin traducir.
  - Sin probar: aprobaciones por USB y Codex.

## Candidato en curso (2026-12-30)

- Agente `bddcfeb9…` (paquete `10-02c`), instalado y con rollback probado por el propietario.
- APK `18a80938…` (`10-03`, desde `428daa3`): variante mínima, firma debug, 4 permisos normales.
- V03 por USB: `adb reverse` `tcp:8765→tcp:52397` en la SM-T580 esperada, 4 conexiones de `adb` al puerto USB del agente y 0 al puerto Wi-Fi tras 2 minutos; sin errores en el log.
- Defectos hallados y corregidos al preparar V06: la cabecera tapaba el botón de conexión y la actividad reciente salía sin traducir.
- V05 y V06 («USB preferido»), muestreo cada 2 s en el PC: cable fuera hacia las 10:58:02, conexiones Wi-Fi activas a las 10:58:09; cable dentro a las 10:58:25, conexiones USB a las 10:58:32. En pantalla, el propietario vio el cambio casi al instante al quitar y unos 2 s al poner, sin «Sin PC». Sin errores en el log. Las conexiones Wi-Fi antiguas se cierran en los minutos siguientes.
- V06 («Wi-Fi preferido»): conexiones al puerto Wi-Fi desde las 11:01:33 y tarjeta en «Wi-Fi». El historial del servicio Wi-Fi de la tablet no registra ningún apagado ni reconexión entre las 10:06 y las 11:02, así que no hay tiempos medidos del respaldo ni de la recuperación. Repetir ese paso.
- V06 («Wi-Fi preferido»), repetición 3B:
  - Observación del propietario: sin Wi-Fi la tarjeta pasó rápido a «USB» y al encenderlo volvió rápido a «Wi-Fi», sin tocar el transporte.
  - Evidencia de la tablet (historial del servicio Wi-Fi): interruptor a las 11:05:18-19, radio parada a las 11:05:20, habilitada a las 11:05:25 y con IP a las 11:05:32. El Wi-Fi estuvo unos 5 s apagado y unos 12 s sin red.
  - Evidencia del PC: 4 conexiones al puerto Wi-Fi a las 11:06, ya recuperado. No hay registro del paso a USB: el agente no anota peticiones y no había muestreo en marcha.
  - No cubierto: una caída prolongada del Wi-Fi.
- Defecto corregido: en Inicio, la última fila de «Agentes» salía cortada cuando la actividad reciente ocupaba dos líneas por entrada. Pendiente de comprobar en la tablet.

## Instalar y revertir

Los ejecuta el propietario, como usuario estándar, siguiendo la [guía de instalación](INSTALL.md). Antes: cerrar el agente desde la bandeja.

## Matriz

| ID | Prueba | Pasos | Resultado esperado | Estado |
|---|---|---|---|---|
| V01 | Instalación y primer arranque | Instalar; abrir la app | Panel visible, sin errores; una sola instancia del agente | ✅ 2026-12-29 |
| V02 | Permisos | `adb shell dumpsys package io.github.avl05.orvex` | `RECORD_AUDIO` y `READ_CONTACTS` sin conceder | ✅ 2026-12-29 |
| V03 | Conexión USB | Cable conectado, agente en marcha | «En línea» en ≤ 15 s; `adb reverse --list` con una sola regla `tcp:8765` | ✅ 2026-12-29; repetida el 2026-12-30 con «USB preferido» (ruta verificada desde el PC) |
| V04 | Emparejamiento Wi-Fi | `/orvex` › Conexión inalámbrica › emparejar; comparar huella | Exige aprobación en el PC; permisos de escritura desmarcados | ⏳ |
| V05 | Wi-Fi segura | Quitar el cable | Sigue «En línea» por Wi-Fi | ✅ 2026-12-30 (con «USB preferido»; unos 20 s sin cable, no es una prueba prolongada) |
| V06 | Conmutación | Poner y quitar el cable con «Automático», «Wi-Fi preferido» y «USB preferido» | Cambia de ruta sin oscilar ni duplicar datos | ⏳ parcial 2026-12-30: «USB preferido» y «Wi-Fi preferido» superados; «Automático» pendiente |
| V07 | Reconexión automática | Cerrar y abrir el agente; apagar y encender el Wi-Fi de la tablet | Vuelve sola sin tocar la tablet | ⏳ |
| V08 | Suspensión y reanudación | Suspender el PC 5 min; aparte, apagar la pantalla de la tablet 30 min | Reconecta sola; sin procesos duplicados | ⏳ |
| V09 | Revocación | Revocar la tablet en `/orvex` con el panel abierto por Wi-Fi | Pierde acceso al instante («autenticación necesaria»); volver a emparejar | ⏳ |
| V10 | Certificado incorrecto | Con el agente parado, renombrar `wireless-cert.pfx`; arrancar (genera otro) | La tablet rechaza el nuevo certificado y no envía su token. Restaurar el fichero después | ⏳ |
| V11 | Dashboard y widgets | Recorrer páginas; añadir, mover y quitar widgets; reiniciar la app | La disposición persiste; sin solapamientos | ⏳ |
| V12 | Hardware | Comparar CPU, GPU, RAM y red con el Administrador de tareas | Coincidencia razonable; sensores no disponibles marcados como tales | ⏳ |
| V13 | Claude Code y Codex | Abrir una sesión de cada; provocar una petición de permiso | La tablet muestra estado, y nombres o títulos solo si se activaron en el PC; el permiso se decide **solo en el PC** | ⏳ |
| V14 | Multimedia | Reproducir audio; probar controles si están activados | Estado correcto; con controles desactivados, ningún botón actúa | ⏳ |
| V15 | OBS | Abrir OBS con WebSocket; cambiar de escena | Refleja escena, directo y grabación | ⏳ |
| V16 | Gaming | Abrir un juego 10 min | Detecta el juego; FPS si PresentMon tiene permiso | ⏳ |
| V17 | Notificaciones | Generar avisos de sesión y del sistema | Aparecen en el panel; sin permiso de escucha de notificaciones | ⏳ |
| V18 | Reinicio del PC | Reiniciar Windows | El agente arranca solo (si el inicio automático está activo) y la tablet vuelve | ⏳ |
| V19 | Reinicio de la tablet | Reiniciar; abrir la app si no es la de inicio | Reconecta sola | ⏳ |
| V20 | Deck | Activar el Deck; pulsar en Photoshop, Premiere, VS Code, navegador, Discord y juego | Cada botón hace lo esperado; fuera de su aplicación no actúa | ⏳ |
| V21 | Salida de audio | Con controles multimedia activos, cambiar de salida | Windows cambia a la salida elegida | ⏳ |
| V22 | Avisos sonoros | Terminar una sesión de agente; calentar la GPU | Suena en la SM-T580 | ⏳ |
| V23 | Aprobación de comandos | **Solo tras la revisión de Codex**: activar, instalar el gancho, aprobar y rechazar; apagar «comandos» con una orden esperando | Claude Code respeta la respuesta; al apagar, decide el PC | ✅ 2026-12-31 por Wi-Fi (USB sin probar); no sustituye a la revisión de Codex |
| V24 | APK `release` firmada | Instalar desde cero y emparejar | Cuatro permisos normales; panel operativo | ⛔ sin clave de firma |
| V25 | Instalador y vuelta atrás | Actualizar el agente y ejecutar `-Rollback` en el PC | Vuelve la versión anterior con la configuración intacta | ⏳ |

## Sesión única de identidad y migración

Pendiente. El recorrido completo, con copia de seguridad, comandos y vuelta atrás, está en [PHYSICAL-VALIDATION.md](PHYSICAL-VALIDATION.md); aquí solo se anotan los resultados.

| ID | Prueba | Resultado esperado | Estado |
|---|---|---|---|
| V26 | Cerrar el agente anterior, instalar `ORVEX-Setup.exe` y abrir ORVEX | Arranca con la configuración anterior; `%LOCALAPPDATA%\ORVEX\agent.log` registra `migration Migrated` | ⏳ |
| V27 | Menú Inicio, bandeja, Administrador de tareas y Aplicaciones instaladas | Solo nombre e icono ORVEX | ⏳ |
| V28 | Instalar la APK nueva y conectar por USB | Panel «En línea»; icono y nombre ORVEX en el lanzador y en Ajustes rápidos | ⏳ |
| V29 | Emparejar por Wi-Fi escaneando el QR, con la APK anterior aún instalada | Solo se ofrece ORVEX | ⏳ |
| V30 | Reiniciar Windows | Arranca un solo agente, ORVEX | ⏳ |

V09 y V10 modifican estado de emparejamiento: hacerlos al final. Las negativas de autorización (rutas prohibidas, tokens, repetición de peticiones) están cubiertas por `agent/ORVEX.Agent.Tests` y por [PILOT-PROCEDURE.md](../history/PILOT-PROCEDURE.md) §6.

## Mediciones en la tablet

Con el panel conectado y visible; no usar la tablet durante la medición.

```powershell
powershell -ExecutionPolicy Bypass -File tools\perf\Measure-Tablet.ps1 -OutDir "$env:USERPROFILE\ORVEX-pilot-artifacts\10-01-91b779a\logs\tablet-usb" -Label usb -ColdStarts 5 -TraceSec 10
```

Repetir con `-Label wifi` (sin cable de datos requiere ADB, así que se mide con el cable puesto y «Wi-Fi preferido»), `-Label few-widgets` y `-Label many-widgets`. Sesión prolongada: `-Label soak -Reps 30 -WindowSec 60`.

**Energía:** con USB la tablet carga y la corriente no es significativa. Medir aparte: `adb shell dumpsys batterystats --reset`, desenchufar, 60 min con el panel por Wi-Fi, reconectar y guardar `adb shell dumpsys batterystats io.github.avl05.orvex` junto con el nivel inicial y final.

**Impacto en juegos:** mismo escenario reproducible (benchmark integrado), 3 pasadas sin agente y 3 con agente y tablet conectada, FPS medio, 1 % low y frametimes con PresentMon.

## Comprobaciones de la fase 02 (2026-12-29, automáticas)

No sustituyen a la matriz anterior, que requiere una persona.

- APK de mínimo privilegio instalada sobre la anterior con `adb install -r`: datos y conexión conservados.
- Inicio, Sistema, Agentes, Gaming y Multimedia cargan sin errores en logcat.
- La app conecta por **Wi-Fi** con el cable puesto (comportamiento de «Automático»). El transporte USB queda por verificar con «USB preferido».
