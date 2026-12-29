# JARVIS: operación diaria

Guía para usar JARVIS sin Claude Code, Codex ni comandos manuales. Todo corre como **usuario estándar**; no hay servicio de Windows,
ni administrador, ni Electron.

## Arranque y parada

- **Arrancar**: ejecuta `PhoneBoxAgent.exe --config %LOCALAPPDATA%\PhoneBoxPilot\config.json` (o activa el inicio con Windows, más abajo).
  Aparece el icono **JARVIS** (anillo turquesa con una J) junto al reloj. Solo puede haber una instancia (mutex); un segundo arranque abre la página local.
- **Parar**: icono JARVIS › **Salir de JARVIS**. La regla USB de la tablet no se borra (se reutiliza al volver a arrancar).
- **Reiniciar**: Salir y volver a arrancar. La tablet recupera la conexión sola (ver «Puerto USB estable»).

## Icono de la bandeja

| Entrada | Qué hace |
|---|---|
| Estado del agente / de la tablet | Informativo (la tablet figura conectada cuando hay una tablet USB verificada) |
| Abrir configuración de JARVIS | `http://127.0.0.1:8765/jarvis` (también doble clic en el icono) |
| Reconectar la tablet | Pide una nueva comprobación inmediata (no reinicia nada) |
| Diagnóstico | Abre la sección de diagnóstico de la página local |
| Ayuda: conexión USB atascada… | Explica el procedimiento guiado de recuperación (nada se borra solo) |
| Editar config.json / Abrir el registro | Bloc de notas |
| Iniciar con Windows | Activa o desactiva el atajo en tu carpeta Inicio |
| Salir de JARVIS | Para el agente |

La página `/jarvis` solo existe en el puerto local (127.0.0.1:8765). El túnel USB sirve una lista cerrada de rutas de solo lectura más los
seis controles multimedia: la tablet no puede alcanzar ninguna función de administración.

## Configuración local (`/jarvis`)

Producto y versión · **Inicio con Windows** · **Conexión USB** (estado, puerto del túnel, reconectar) · **Controles multimedia** (activar o
desactivar) · **PresentMon** (instalado o no) · **OBS** (activar, URL y contraseña) · **Diagnóstico** (texto sin secretos).

- La contraseña de OBS es de solo escritura: se guarda en `config.json` del PC y nunca se muestra, ni en la página, ni en el registro, ni por USB.
  La URL de OBS solo admite `ws://127.0.0.1`, `localhost` o `[::1]`. OBS se consulta en solo lectura; no hay forma de emitir ni grabar desde JARVIS.
- `tools\set-obs-password.ps1` sigue funcionando como alternativa por consola.

## Inicio con Windows (activado el 2026-12-09 por el usuario)

Icono › **Iniciar con Windows** (o el botón en `/jarvis`). Crea un atajo en `shell:startup` con el mismo `--config` con el que corre el agente,
minimizado. Sin servicio, sin administrador, sin tareas programadas. Para quitarlo, el mismo interruptor. No se activa nunca solo.

Estado actual: **activado** (atajo `PhoneBox.lnk` en `shell:startup`). Primera comprobación pendiente en el próximo reinicio normal: icono JARVIS en la bandeja, tablet «En línea», una sola instancia.

## Puerto USB estable y recuperación del reverse

El túnel USB escucha en un puerto de loopback que el agente **guarda** en `%LOCALAPPDATA%\PhoneBoxPilot\usb-port.txt`. Al reiniciar el agente usa el
mismo puerto, así que la regla `tcp:8765 → tcp:<puerto>` que ya existe en la tablet sigue siendo válida: el agente la **adopta** sin crear, reemplazar
ni borrar nada. Solo se adopta una regla **idéntica** a la suya; una regla con otro destino sigue siendo ajena y no se toca (decisión 02B.5 intacta).

Cuándo puede quedar una regla huérfana: si otro programa ocupa el puerto guardado cuando arranca el agente, este elige otro puerto, lo guarda y la regla
antigua queda sin uso (la tablet muestra «sin conexión»). Recuperación guiada, siempre manual y con el agente parado:

1. Icono › Salir de JARVIS (nadie más debe estar usando ADB).
2. `adb devices -l` y anota el `transport_id` de tu tablet (serial físico conocido, estado `device`).
3. `adb -t <id> reverse --list`: debe mostrar `tcp:8765 tcp:<puerto-viejo>`; si muestra otro destino o varias reglas, no sigas.
4. `adb -t <id> reverse --remove tcp:8765` (nunca `--remove-all`, nunca `adb kill-server`).
5. Arranca JARVIS de nuevo.

Por qué es seguro reutilizar el puerto: quien ocupe ese puerto no puede leer nada, porque la tablet comprueba la huella TLS fijada del agente antes de enviar
su clave. No es un borrado automático: no existe `compare-and-delete` en ADB y por eso JARVIS nunca borra.

## Ciclo de vida de la conexión

| Situación | Comportamiento |
|---|---|
| Inicio de Windows / de sesión | Con el inicio automático activado, arranca el agente; si no hay servidor ADB y Windows ve un dispositivo ADB conectado, intenta **una** vez (como máximo 3 intentos por arranque, 30 s entre ellos) `adb start-server` con el `adb.exe` del SDK de tu usuario (o el de `pilotControls.adbPath`); nunca reinicia ni mata uno existente |
| Tablet desconectada y vuelta a conectar | Se identifica de nuevo por USB físico (serial único, `device`) y se adopta o crea la regla |
| Reinicio del agente | Mismo puerto: la regla existente se adopta, la tablet vuelve sola en unos segundos |
| Servidor ADB reiniciado por otra herramienta | El agente detecta la pérdida, descarta lo verificado y comprueba todo de nuevo con el servidor nuevo |
| App de la tablet reiniciada | Vuelve a leer la clave y sigue |
| Suspensión y reanudación de Windows | Al reanudar se salta la espera y se vuelve a mirar al instante |
| Sin ADB y sin SDK | La página indica «sin conexión»; no se instala nada |

Opciones en `config.json` (sección `pilotControls`): `mediaControls` (false por defecto), `startAdbServer` (true), `adbPath` (vacío = SDK del usuario).
El inicio automático del servidor se desactiva con `"startAdbServer": false`. El servidor `adb` es un demonio compartido: sigue en marcha al cerrar el agente, a propósito, porque pararlo cortaría a otras aplicaciones que usen ADB. Para pararlo a mano: `adb kill-server`.

## Tablet (Android 12L)

Lo que ya soporta la app, sin root ni permisos nuevos:
- **Recuperar el panel tras reiniciar la app**: el panel se reconstruye al abrir la app (PhoneBox/JARVIS) y se reconecta solo al túnel cuando el agente responde.
- **Pantalla encendida**: `FLAG_KEEP_SCREEN_ON` mientras el agente está vivo (modo de reposo de la app); apagado de pantalla/atenuación configurables en la app.
- **Brillo e inactividad**: ajustes de la app (brillo, modo nocturno, volver a Inicio tras inactividad). Volver a Inicio **no** interrumpe Juegos mientras hay captura.
- **Tras reiniciar la tablet**: Android 12 impide abrir actividades desde segundo plano. La forma admitida es fijar JARVIS como **app de inicio** (Ajustes de la app
  activa el alias `HomeAlias`; después eliges JARVIS en el selector de «App de inicio» de Android). Así arranca al encender y vuelve tras cualquier cierre. No hay
  arranque automático adicional ni se cambia ningún ajuste del sistema sin tu confirmación.
- El pairing/ADB inalámbrico sigue desactivado; el agente no abre la app en la tablet (en el piloto es manual).

## Eficiencia

Sin sondeos nuevos: el estado del icono se refresca con eventos de ADB y un temporizador de 5 s en el hilo del icono; el servidor ADB solo se intenta arrancar
cuando no hay ninguno, con reintentos acotados; PresentMon solo corre con Juegos abierto y un juego a pantalla completa; los recolectores no corren sin tablet
(la telemetría de juegos y multimedia solo trabaja cuando la tablet pregunta).

## Controles rápidos (Fase 09)

En `/jarvis › Controles rápidos de la tablet` (todo desactivado hasta que lo actives):
1. **OBS: escena y micrófonos**: interruptor, y «Leer de OBS» (con OBS abierto) para marcar los micrófonos aprobados.
2. **Lanzar aplicaciones aprobadas**: interruptor y lista de accesos (nombre, ruta del `.exe`, argumentos opcionales, activo, en Inicio, orden). Las
   sugerencias de un clic solo aparecen si el programa está en su ruta habitual; «Guardar accesos» valida cada ruta.
3. **Acciones rápidas de Inicio**: escenas de OBS, silencio de micrófonos de OBS y silencio general.
Se aplican sin reiniciar el agente (la configuración se relee sola). Detalles de seguridad y límites en `QUICK-CONTROLS.md`.

## Conexión inalámbrica (Fase 11)
Opcional y desactivada por defecto; el USB sigue igual. Guía completa, firewall, solución de problemas y reversión: [WIRELESS.md](WIRELESS.md).
1. `/jarvis › Conexión inalámbrica`: elegir el adaptador de casa, activar y **reiniciar el agente** (también desde la bandeja: «Conexión inalámbrica y dispositivos…»).
2. Reglas de firewall (PowerShell elevado, solo con tu autorización): `tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe"`; quitarlas con `-Action Remove`.
3. Emparejar: «Iniciar emparejamiento» → QR/enlace → tablet (*Conexión de ORVEX*, botón Wi-Fi del resumen de páginas) → aprobar en el PC.
4. Permisos de escritura por dispositivo y revocación en la misma sección. Diagnóstico inalámbrico en el cuadro de diagnóstico de `/jarvis`.
5. Reversión: restaurar la copia `.bak` del agente y de `config.json`; o simplemente desactivar la conexión inalámbrica.
Eficiencia: sin sondeos ni escaneos; mDNS solo anuncia al arrancar y responde a preguntas; la tablet reintenta con backoff exponencial con jitter (4 s a 2 min).
