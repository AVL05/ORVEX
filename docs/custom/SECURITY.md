# Controles de seguridad de ORVEX

Reglas normativas en [AGENTS.md](../../AGENTS.md). Las secciones «Estado Fase …» registran cuándo se implantó cada control y las pruebas de entonces.

## Cómo se aplica cada restricción (en el agente, no en la interfaz)

| Restricción | Mecanismo |
| --- | --- |
| Lista cerrada para la tablet | `PilotProfile` y `RequestGate`: por USB y Wi-Fi solo las rutas enumeradas |
| Sin comandos arbitrarios | Ninguna ruta de la tablet ejecuta órdenes; el Deck solo envía pulsaciones fijas definidas en el agente |
| Aprobación remota | Desactivada por defecto; ver la sección de la fase 13B |
| Sesiones de IA en solo lectura | El agente solo lee sus ficheros |
| Administración local | Solo loopback y el mismo usuario de Windows |
| Actualizaciones | Ningún repositorio de confianza en las compilaciones publicables |
| Procedencia | Compilar desde el código o verificar `SHA256SUMS.txt` |

## Notas
- Android: tablet con build `userdebug` y parche de seguridad 2025-03-05 (ver `HARDWARE.md`); tratarla como dispositivo de menor confianza.

## Estado Fase 02B
Perfil piloto implementado en `agent/ORVEX.Agent/PilotProfile.cs`; detalle, pruebas y riesgos restantes en [el relevo histórico](../history/HANDOFF.md). Verificación de listeners reales: `tools/pilot-listeners-check.ps1`.

## Estado Fase 02B.1
F02‑01..07 remediados (matriz en [el relevo histórico](../history/HANDOFF.md)). Procedimiento operativo y reversión: [PILOT-PROCEDURE.md](../history/PILOT-PROCEDURE.md). Los DTO USB están en `agent/ORVEX.Agent/PilotApi.cs`: cualquier campo nuevo exige añadirlo ahí a propósito y ampliar los centinelas de `PilotApiWiringTests`.

## Estado Fase 02B.3 — identificación USB física en Windows
`adb` 37 con backend LIBADBUSB no imprime `usb:` en `adb devices -l`. Mecanismo primario sin cambios (campo `usb:`). Respaldo, solo en Windows con servidor ADB local y solo si falta ese campo; exige **todo**: fila `device` con `transport_id` y serial único; `adb -d get-serialno` (selector de transporte USB propio de adb: no selecciona emuladores, TCP ni mDNS y falla si hay varios USB) devuelve ese serial; `adb -t <id> get-serialno`/`get-state` coinciden; y `CM_Get_Device_Interface_List` (solo dispositivos presentes, clase de interfaz ADB) lista exactamente un dispositivo USB con ese serial en su ID de instancia (`USB\VID_xxxx&PID_xxxx\<serial>`; las interfaces `&MI_` se resuelven a su padre). Sin VID/PID/modelo/fabricante fijados. Cualquier fallo o ambigüedad → rechazado. Todas las órdenes del piloto a la tablet pasan por `AdbReverse.AdbOn`: solo tabletas verificadas en la ronda, dirigidas con `-t <id>`, y las que modifican el teléfono van precedidas de una identificación nueva (desconexión, reinicio del servidor, id cambiado, autorización o evidencia USB perdidas ⇒ se rechaza y se descarta la selección). Límites: un USB virtual que Windows presente como dispositivo USB real (p. ej. USB/IP) cumpliría la evidencia; con dos dispositivos USB conectados `-d` falla y el respaldo no acepta ninguno; `PhoneMic` queda desactivado en el piloto (02B.4).

## Estado Fase 02B.4 — ciclo de vida mínimo de ADB

> Actualización posterior: con `pilotControls.startAdbServer` (activo por defecto) el piloto ejecuta `adb start-server` cuando no hay ningún servidor. La afirmación «ningún programa `adb` se ejecuta» queda limitada a ese caso; sigue sin parar, reiniciar ni sustituir un servidor existente. El mensaje de log «The pilot never starts…» del agente tampoco refleja esta opción.
En el piloto: (1) ningún programa `adb` se ejecuta; `AdbServerLink` usa el protocolo de host sobre un servidor local existente y una conexión `track-devices-l` que dura lo que la instancia del servidor: si muere o se sustituye, el enlace queda muerto, se descartan selección y propiedad y se verifica desde cero. El vigilante (watchdog), `kill-server`, terminación del proceso del servidor y arranque automático de servidor desactivados; reconexión acotada con espera creciente. (2) Toda escritura exige `transport_id` verificado en el enlace vivo (sin respaldo por serial), una lista corta de llamadas permitidas, e identificación nueva antes de escribir. (3) `reverse:forward:norebind` solo si la tablet no tiene regla para el puerto (la retirada automática se eliminó en 02B.5, ver abajo). (4) Despertar, panel, inicio, mantener pantalla, standby, suspensión y PhoneMic desactivados. Residual: no es atómico — un servidor sustituido en los milisegundos entre la comprobación y la conexión de la operación se detecta justo después, no antes; la semántica de `norebind` en adbd (rechazo atómico en su tabla de listeners) no se ejercitó en la tablet por restricción de la fase.

## Estado Fase 02B.5 — sin borrado de reverse y socket de operación atado al proceso del servidor
(1) El piloto **nunca** envía `reverse:killforward`, `killforward-all` ni equivalente, en ninguna condición; está impedido en dos capas: `AdbReverse.AdbOn` ya no lo traduce y `AdbServerLink` aplica una lista cerrada de servicios de host y de dispositivo (regex cerradas; id de transporte numérico) antes de abrir ningún socket. Los comportamientos fuera del piloto no cambian. La regla creada por el piloto queda huérfana al parar: limitación aceptada (solo apunta a un loopback del PC; sin agente no hay listener; sin la clave del túnel no se obtiene nada). La limpieza es manual (ver [PILOT-PROCEDURE.md](../history/PILOT-PROCEDURE.md)). El motivo: adb no tiene compare-and-delete, así que cualquier borrado automático puede eliminar el mapeo de otro.
(2) Cada socket de operación se atribuye al proceso del servidor: la tabla TCP del sistema (`GetExtendedTcpTable`, sin administrador) da el PID que posee el extremo servidor de la conexión loopback; debe igualar al de la conexión `track-devices-l` verificada **antes de enviar** `host:transport-id` o cualquier servicio. El par de una conexión TCP establecida no cambia, por lo que lo comprobado es lo que recibe el servicio. Un servidor sustituido (aunque reutilice puerto, serial y `transport_id`) no recibe nada y el enlace se invalida de forma permanente. Falla cerrado si no se puede determinar (no Windows). Residual: instantánea de la tabla del SO; un proceso malicioso con el mismo PID; `norebind` real en adbd no ejercitado en la tablet; la creación con respuesta perdida no se reclama.

## Estado Fase 11 — conexión inalámbrica acotada (opcional, desactivada por defecto)
Detalle completo en [WIRELESS.md](WIRELESS.md). El perfil piloto no se desactiva y la API Wi-Fi heredada (puerto 8766) sigue sin abrirse. Se añade un **listener dedicado** (puerto propio, TLS con certificado propio fijado por huella) que existe solo si el propietario lo activa en el PC, permite explícitamente un adaptador y reinicia el agente.
- **Superficie:** lista cerrada = la de USB (`PilotProfile.PhoneAllowed`) + `POST /api/pair/claim`. Escrituras (multimedia, OBS, accesos) exigen **permiso por dispositivo** concedido en el PC; USB no se hereda. Sin shell, procesos, ficheros, administración local, transcripciones, aprobaciones de agentes ni actualizaciones.
- **Autenticación:** token `id.secreto` de 256 bits por dispositivo, solo hash en disco (DPAPI del usuario); comparación en tiempo constante; revocación inmediata (cierra streams); rate limit 10 fallos/min por IP; `Origin`/`Sec-Fetch-*` ⇒ 403; sin token en URL.
- **Emparejamiento:** inicio explícito local, código de 128 bits, 3 min, un solo uso, 5 fallos matan la sesión, aprobación del propietario en el PC; la identidad del certificado viaja en el QR/enlace (nunca TOFU).
- **Red:** filtro de conexión previo a TLS (subred del adaptador permitido; privadas/link-local/ULA); firewall propuesto limitado a Privado + LocalSubnet + exe + puertos (aplicación solo con autorización, script `tools/orvex-wireless-firewall.ps1`).
- **Anti-repetición:** `X-Orvex-Req` único por escritura, caché acotada por dispositivo; una repetición ⇒ 409.
- **Una suscripción SSE por dispositivo**: la nueva sustituye a la anterior.
- Pruebas: `WirelessTests.cs` (59, incluidas negativas: no autenticado, revocado, ruta fuera de lista con todos los permisos, origen de navegador, administración local inaccesible, certificado distinto, repetición, código caducado/reutilizado/erróneo).
- Residual: un agente sin firewall acotado depende de la subred; el aislamiento de redes Públicas lo da el firewall (no el agente); mDNS anuncia la huella parcial (16 hex) y el puerto a la subred permitida; certificado de 10 años sin rotación automática.

## Aprobaciones remotas (fases 13B y 13B.1)

**Estado:** desactivadas por defecto y pendientes de revisión independiente y validación física. No hay GO.

### Modelo de amenazas (qué se defiende y qué no)
- *Se defiende:* que una solicitud falsa, ajena, de otra sesión o antigua llegue a la tablet; que la tablet apruebe algo distinto de lo que se le mostró; que una autorización revocada, una tablet desconectada o una solicitud caducada completen una decisión; que se repita, duplique o cruce una respuesta; que la instalación del gancho dañe la configuración ajena.
- *No se defiende (límite real):* un proceso hostil **del mismo usuario de Windows**. Ese proceso puede leer lo que el usuario lee, lanzar procesos hijos y manipular los ficheros de usuario. Por eso **ni un secreto compartido ni una ACL por usuario se consideran prueba de identidad de proceso**: no se usan como tal. Quien ya controla al usuario puede además ejecutar directamente lo que la tablet aprobaría.
- Lo que sí se verifica, con el sistema operativo y no con lo que dice el mensaje: (1) el emisor es *este mismo ejecutable* del agente (ruta de imagen del cliente de la tubería = la del servidor, y a la inversa); (2) ese proceso desciende, por una cadena de procesos de tiempos de inicio coherentes (sin reutilización de PID), del proceso del producto; (3) la sesión indicada existe, está activa (trabajando/esperando) y corresponde a ese proceso. Límite residual: el ejecutable del agente reside en una ruta que el usuario puede escribir; quien lo sustituya ya es el usuario.

### Canal del gancho
- Ya no hay endpoint HTTP, `curl.exe`, proxy ni PATH: el gancho es `"<ruta>\ORVEX.exe" --orvex-hook permission`, que habla con el agente por una **tubería con nombre de usuario actual** (`orvex-hook-v1-<hash usuario+ruta>`, `CurrentUserOnly`, primera instancia exclusiva: si el nombre está ocupado, no hay canal). El cliente reduce el evento a los campos necesarios (los demás, incluidas transcripciones, se descartan y nunca se reenvían ni se escriben en logs, ficheros temporales o historial), y sin agente, sin respuesta o ante cualquier anomalía no imprime nada: el aviso original del producto sigue disponible.
- Una conexión = una invocación del gancho: su cierre cancela **esa** solicitud y ninguna otra (dos órdenes idénticas e independientes son dos invocaciones). Los ganchos HTTP del upstream no alimentan la tablet.
- **Claude Code:** la sesión se liga al PID del propio proceso de la sesión (ancestro verificado). El `PermissionRequest` oficial no trae `tool_use_id`, de modo que no se puede ligar al uso de herramienta concreto: la invocación es el proceso del gancho. **Codex:** el proceso debe ser `codex.exe` del paquete de la Tienda (`Program Files\WindowsApps\OpenAI.Codex_*`, no escribible por el usuario) y el `session_id` debe ser exactamente el hilo de una sesión activa (sin coincidencias parciales); Codex no da PID por hilo, así que ahí la sesión se liga por id exacto, no por proceso. Un Codex CLI fuera del paquete queda informativo.

### Qué se puede aprobar (lista cerrada) y qué se delega
- **13B.2 — lista cerrada de operaciones inocuas.** Solo `Bash` de **Claude Code**, y solo si la orden completa coincide con un patrón de `PilotApprovalPolicy.Harmless` (sin argumentos libres, rutas, scripts ni intérpretes): `git status` (con `-s/--short/-b/--branch/-sb/--porcelain`), `git log` (con `--oneline/--graph/--decorate/--stat/-n N`), `git branch --show-current`, `git rev-parse HEAD|--abbrev-ref HEAD|--show-toplevel`, `git|node|dotnet|python|npm --version`, `pwd`, `whoami`, `hostname`, `ls`, `dir`. El filtro de caracteres del shell ya no decide nada: es solo un prefiltro; ante la menor duda, se delega. **Todas las lecturas (`Read`) se delegan** por ahora. **Codex es informativo**: su entrada de `PermissionRequest` no distingue una ejecución de terminal de una autorización de red y no hay otra evidencia fiable, así que no se aprueba nada de Codex desde la tablet. Límite: `git` puede ejecutar programas definidos en la configuración del propio repositorio (p. ej. `fsmonitor`); se acepta para `status/log`, que son de solo lectura en el uso normal.
- Además se delega: herramientas MCP, acceso de red, WebFetch/WebSearch, cambios de archivos, preguntas, esquemas desconocidos, parámetros ausentes o no representables y todo lo que no cabe entero. En la tablet solo queda un registro genérico «Delegada al mecanismo original» sin contenido.
- Lo mostrado (directorio de trabajo, orden o ruta completos, descripción, tiempo límite, segundo plano) y el digest salen de **la misma estructura inmutable** (`ApprovalSpec.Show()` / `PilotApprovals.Digest`); el digest incluye además id, invocación, producto y sesión. Se muestran rutas absolutas: son parte de la acción efectiva.

### Autorización, revocación y concurrencia
- Tres puertas, todas por defecto cerradas: interruptor global, interruptor USB y permiso `approvals` por dispositivo Wi-Fi (también para ver la lista).
- `PilotApprovals.Decide` comprueba, **en una sola sección crítica que además consume la solicitud**: que sigue vigente, el digest, la caducidad y la autorización (se vuelve a leer en ese instante). Revocación, desconexión, caducidad y respuesta compiten y gana exactamente una. Sin tablet autorizada (5 s sin consultar) o con el interruptor apagado, toda lectura y el barrido de 1 s cierran las pendientes. Memoria solo: un reinicio las invalida.
- Estados en la tablet: pendiente · **decisión enviada** (el cliente del gancho confirmó que entregó la decisión al producto) · decisión sin confirmar (entrega no confirmada) · caducada · cancelada · delegada. **«Confirmada por el producto» y «resuelta en el PC» no se muestran nunca**: las interfaces oficiales no dan evidencia que ligue un resultado a una invocación concreta (el `PostToolUse` sí lleva `tool_use_id`, pero el `PermissionRequest` no). Si el usuario responde en el PC, la tarjeta de la tablet caduca o se cancela, sin afirmar nada más.

### Instalación y retirada
- `PilotHooks`: solo el evento `PermissionRequest` (nada de Stop, PostToolUse…), entrada propia reconocida por su forma exacta (`"<ruta>.exe" --orvex-hook permission`), instalación idempotente, retirada selectiva, el resto del fichero intacto, copia previa `*.orvex-<fecha>.bak` (se conservan 5) y comparación del contenido justo antes de reemplazar: si otro programa lo cambió, no se escribe nada. Ventana residual: milisegundos entre esa comprobación y el reemplazo atómico.
- **Recuperación:** quitar desde `/orvex` (selectivo) o restaurar la copia: `Copy-Item "<fichero>.orvex-<fecha>.bak" "<fichero>" -Force`.

### Pruebas negativas
`PilotApprovalCoreTests` (atomicidad, revocación en vuelo, desconexión, réplica, concurrencia, dos invocaciones idénticas, enviada≠confirmada, esquemas, identidad por árbol de procesos), `PilotHookChannelTests` (tubería real: emisor ajeno, servidor impostor, sesión falsa/inactiva/ajena, parámetros no representados, desconexión, entrega sin ack), `PilotApprovalRoutesTests` (rutas reales USB y Wi-Fi con tokens de dispositivo) y `PilotHooksInstallTests`.

### 13B.2 · Revocación, presencia y consumo atómico
- **Punto de linearización:** `PilotApprovals.Decide` evalúa, dentro de su única sección crítica, vigencia, digest, `authorized()` (credencial y permisos releídos en ese instante) y caducidad, y cambia el estado a *decidida*. Todas las transiciones (decisión, cancelación, caducidad, barrido) toman ese mismo cerrojo, así que gana exactamente una. Una revocación **posterior** a ese instante encuentra una decisión ya consumida y no la deshace (se entrega al producto); una anterior la impide.
- `PilotApi.Decide` además revalida la credencial (clave USB o dispositivo Wi-Fi) **después de leer el cuerpo** y devuelve 403 si ya no vale; la decisión nunca llama a `Touch`.
- **Presencia por canal autenticado** (`usb` o `wifi:<id de dispositivo>`): solo las lecturas (lista, trama `work`, flujo) la marcan; caduca a los 5 s y se vuelve a comprobar con la credencial viva. Revocar un dispositivo o rotar la clave USB le quita la presencia; otro dispositivo autorizado **y presente** puede seguir resolviendo la solicitud vigente; uno autorizado pero que nunca consultó no cuenta.
- **Ganchos:** una entrada es de ORVEX solo si su comando es exactamente la ruta canónica de este ejecutable entre comillas más `--orvex-hook permission`. Tras mover el agente, quitar el gancho antes. Temporales exclusivos por operación, operaciones de ORVEX serializadas por fichero, copia previa y detección de cambios externos (los riesgos de escrituras concurrentes de terceros no se resuelven con más arquitectura).

### Fase 00B · Auditoría interna de 13B.2 (no es la revisión independiente)

**Revisado y sin cambios:** autenticación por canal y permiso por dispositivo; ligadura id–invocación–producto–sesión–contenido (digest); caducidad; un solo uso frente a réplica y carreras; revocación; desconexión; aislamiento Claude/Codex (Codex, solo informativo); lista cerrada sin argumentos libres; tubería de usuario actual con verificación de imagen en ambos extremos; la tablet pinta el contenido como nodos de texto. Las aprobaciones siguen desactivadas por defecto.

**Corregido, con pruebas negativas:**

| Hallazgo | Corrección |
| --- | --- |
| Caracteres Unicode de formato, bidireccionales, separadores, espacios no estándar o de uso privado en el directorio o la descripción podían alterar lo que se ve en la tablet | La solicitud se delega al PC. La descripción con cadenas opacas también |
| No quedaba rastro persistente de las decisiones | Log de cada respuesta (canal y resultado) y de cada desenlace; nunca la orden, el directorio ni el digest |
| La ruta del ejecutable podía contener caracteres que el shell expande dentro del comando del gancho | No se instala el gancho si la ruta contiene `$`, `` ` ``, `%` o `"` |

**Riesgo residual:**
- Un proceso hostil del mismo usuario no está cubierto: puede fabricar una solicitud ejecutando el cliente del gancho bajo una sesión de Claude (la decisión solo vuelve a quien la fabricó) u ocupar la tubería.
- `git status` y `git log` pueden ejecutar programas configurados en el repositorio.
- El ejecutable del agente está en una ruta que el usuario puede escribir.
- Codex se liga solo por id de sesión.
- No hay evidencia de que el producto haya aplicado la decisión.

Siguen pendientes la revisión independiente de Codex y la validación física; hasta entonces no se habilitan las aprobaciones.

## Dependencias y permisos (Fase 00B, 2026-12-29)

### Dependencias

| Ámbito | Resultado | Decisión |
| --- | --- | --- |
| NuGet (directas y transitivas) | Sin vulnerabilidades conocidas | xUnit 2.9.3 figura como «Legacy»: sin fallo de seguridad ni de compatibilidad, no se migra a v3. `Microsoft.NET.Test.Sdk` y `xunit.runner.visualstudio` tienen parches menores sin necesidad actual |
| npm (`tools/ui-tests`) | Sin vulnerabilidades | — |
| Android, ejecución (12 artefactos) | Sin vulnerabilidades conocidas (OSV) | — |
| Android, solo pruebas | `org.json` actualizado a 20260719. Quedan avisos en `guava` y `bcprov`, transitivos de las herramientas de prueba; no van en el APK | Revisar al actualizar Robolectric |
| Python (`assets/brand/tools`, solo genera la marca) | Pillow 13.0.0: CVE-2026-137940, sin versión corregida | No afecta al producto; análisis abajo |

Las alertas de Dependabot sobre Pillow se evalúan contra la rama por defecto, `main`, que conserva 12.1.1. `develop` ya usa 13.0.0; las alertas se cerrarán al promocionar, salvo la que no tiene parche.

**Pillow, CVE-2026-137940 (GHSA-rr9w-vmjp-9cg9, media, solo disponibilidad).** La división o el módulo de `ImageMath` sobre una imagen de enteros de 32 bits manipulada detiene el proceso.

- *Distribución:* Pillow no va en el agente, el instalador ni la APK. Solo lo usan `generate.py` y `verify.py`, en desarrollo y en la CI.
- *Alcance:* ninguno de los dos usa `ImageMath`, y solo abren imágenes versionadas en el repositorio o generadas por ellos. No hay entrada no confiable; en una PR ajena, lo peor sería una CI fallida, sin secretos y con permiso de solo lectura.
- *Mitigación:* la CI ignora **solo** ese identificador y falla si algún Python del repositorio menciona `ImageMath`. Cualquier otra vulnerabilidad sigue rompiéndola.
- *Alternativa:* bajar de versión no sirve (afecta a todas) y sustituir Pillow no reduce un riesgo que no es alcanzable. Se actualizará al publicarse el parche.

### Permisos Android

El manifiesto es el heredado de ORVEX. Que un permiso esté declarado no significa que esté concedido.

| Permiso | Uso | ¿Necesario en el piloto? |
| --- | --- | --- |
| `INTERNET` | Conexión con el agente | Sí |
| `VIBRATE` | Respuesta háptica | No imprescindible; normal, sin aviso |
| `ACCESS_NETWORK_STATE` | Botón Wake-on-LAN | No imprescindible; normal |
| `SET_ALARM` | Widget de próxima alarma | No; normal |
| `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_SPECIAL_USE`, `POST_NOTIFICATIONS`, `RECEIVE_BOOT_COMPLETED` | Puente de portapapeles (desactivado; el receptor de arranque está deshabilitado) | No |
| `READ_CONTACTS` | Nombre del contacto en llamadas | No; no conceder |
| `RECORD_AUDIO` | Widget de dictado | No; no conceder |
| `REQUEST_INSTALL_PACKAGES` | Autoactualización del APK | No; no autorizar |
| `BIND_NOTIFICATION_LISTENER_SERVICE` (servicio) | Reenvío de notificaciones | No; no activar el acceso en Ajustes |

No se ha retirado ninguno: exigiría quitar funciones heredadas sin validación física. Para ORVEX 1.0 se recomienda una variante de compilación mínima que no declare los permisos marcados como «No».

## Fase 00C · Correcciones tras la auditoría independiente de `91b779a` (2026-12-29)

Las aprobaciones remotas **siguen desactivadas** y la auditoría **no se da por cerrada**: Codex debe revisar estos cambios. El informe original no está en el repositorio; la tabla parte del resumen del propietario.

| Id | Hallazgo | Corrección | Pruebas | Riesgo residual |
|---|---|---|---|---|
| H1 | Ejecución indirecta (`git status/log`, resolución por `PATH`/`cwd`) | `PilotApprovalPolicy.Decidable` está **vacía**: todo se delega al aviso nativo. El mecanismo se conserva y se prueba con una lista inyectada | `ProductionOffersNoOperationAtAll` | Ninguno para la ejecución remota mientras la lista siga vacía |
| H2 | Administración local sin autenticar | El puerto local solo atiende conexiones cuyo proceso cliente tiene el SID del usuario del agente (`LocalCaller`, `GetExtendedTcpTable` + token). Si no se puede saber, 403. Cubre activación, hooks, emparejamiento, permisos, revocación y configuración | `AuditFixesTests` | Un proceso hostil **del mismo usuario** no está cubierto. Solo se aplica con el perfil piloto |
| M1 | Identidad del dispositivo | USB nunca decide (clave compartida del túnel). La identidad Wi-Fi incluye la versión de permisos y solo se acepta respuesta a lo que ese canal tiene ofrecido | `PilotApprovalRoutesTests` | El token Wi-Fi identifica la instalación de la app, no a la persona |
| M2 | Concurrencia | Punto de no retorno: el consumo bajo el único cerrojo de `PilotApprovals`, después de comprobar autorización y caducidad y de escribir el registro | pruebas de carrera existentes y nuevas | Una revocación posterior a ese punto no deshace la decisión |
| M3 | Persistencia de `WirelessStore` | Las restricciones se aplican en memoria y se anuncian en disco (`*.restricting`) antes de escribirse; si algo falla, al reiniciar no se confía en ningún dispositivo. Las concesiones que no se guardan no se aplican. El error llega a `/orvex` | `AuditFixesTests` | Ante un fallo de disco hay que volver a emparejar |
| Visual | Contenido engañoso | Sin operaciones decidibles no se muestra ninguna tarjeta accionable. Se conserva la delegación de caracteres bidireccionales, de formato y truncados | existentes | **Antes de admitir una operación** hay que resolver la inspección completa y el aislamiento de direccionalidad en la tarjeta |
| Auditoría | Sin registro persistente | `approvals-audit.jsonl` junto a la configuración: identificadores, canal y resultado, nunca orden, ruta ni digest; 2 × 512 KiB; sin registro no hay decisión | `ADecisionIsOnDisk…` | Un proceso del mismo usuario puede editarlo |
| Credenciales | `SecretBox` guardaba en claro si fallaba el Keystore | Sin sellado no se guarda (se vuelve a emparejar); un token antiguo en claro se sella al cargar. Windows: DPAPI de usuario | `SecretBoxTest` | Android 5 (sin Keystore AES) debe emparejar tras cada arranque |

**Hooks.** Versiones presentes en este PC: Claude Code 2.1.358 y Codex CLI 0.179.0. No hay ningún hook de ORVEX instalado: el de la prueba V23 (2026-12-31) se retiró al terminar. Sus capacidades reales frente a una aprobación **no se han vuelto a verificar**: con la lista vacía no hay nada que un hook pueda conseguir, y `/orvex` ya no ofrece instalarlos.

## Variante Android de mínimo privilegio (2026-12-29)

`release`, o cualquier compilación con `-Porvex.minimal=true`, fusiona `android/app/src/minimal/AndroidManifest.xml`. La APK resultante declara solo `INTERNET`, `VIBRATE`, `ACCESS_NETWORK_STATE` y `SET_ALARM` (verificado con `aapt2 dump permissions` y en la SM-T580).

- Se retiran: contactos, micrófono, instalación de APK, notificaciones, servicio en primer plano, arranque automático y los componentes del puente del teléfono, escucha de notificaciones y autoactualización.
- El código correspondiente queda inerte con `BuildConfig.MINIMAL`. El límite es el manifiesto: sin declaración, Android no concede el permiso.
- Componentes exportados restantes: `MainActivity` (lanzador y enlaces de emparejado), `HomeAlias` (desactivado por defecto), `PanelTile` (protegido por `BIND_QUICK_SETTINGS_TILE`) y `UsbKeyProvider` (protegido por `DUMP`).
- `release` ya no se firma con la clave debug: sin clave propia queda sin firmar.
- Revisado el 2026-12-30: un enlace `io.github.avl05.orvex://pair` (el esquema es el package ID, para que la app anterior no reciba el código) de otra app siempre pide confirmación (`MainActivity.askToPair`) y solo admite direcciones locales. Riesgo residual: el nombre del PC del cuadro lo pone el enlace; hay que comprobar el código con el del PC.

## D-14 · Deck, salida de audio y aprobación de comandos (2026-12-30)

Sustituye, solo cuando el propietario lo activa, a «no hay aprobación remota» y «la tablet no provoca pulsaciones». Decisión en [DECISIONS.md](../history/DECISIONS.md) (14). **Sin revisión independiente.**

| Capacidad | Límite aplicado en el agente |
| --- | --- |
| Deck | `pilotControls.deck` apagado; `GET /api/deck` y `POST /api/deck/press` (cuerpo ≤128, sin campos extra); combinaciones compiladas; botones de una aplicación solo con ella en primer plano; ≥80 ms entre pulsaciones; permiso «Deck» por Wi-Fi |
| Salida de audio | Mismo interruptor y permiso que multimedia; solo un identificador opaco de una salida ya listada |
| Comandos de Claude Code | `remoteApprovals` + `approveCommands` + gancho instalado + permiso por dispositivo; una línea ≤400 visible entera, sin caracteres invisibles o bidireccionales, credenciales ni ficheros sensibles; una vez o rechazar |

**Riesgos residuales**

- Con los comandos activados, quien controle la tablet (o su clave) puede aprobar una orden destructiva que Claude Code haya pedido. No se analiza qué hace la orden: la auditoría H1 sigue siendo cierta. Los filtros de credenciales son heurísticos.
- La tablet no puede crear solicitudes: solo responder a una real y vigente.
- El Deck escribe en la ventana activa. Entre la comprobación de primer plano y `SendInput` cabe un cambio de ventana. Los perfiles Discord y «Juego y Windows» son globales; incluyen «Escritorio» y «Vista de tareas».
- Las combinaciones de Discord dependen de que se asignen en Discord; sin asignar, llegan a la aplicación activa.
- Se consultan nombres de proceso de la ventana activa (no títulos ni rutas) y no salen del PC.

## Fase 14 · Auditoría de cierre sin tablet (2026-12-30)

Revisión del agente principal sobre `c294d29`. **No sustituye a la revisión independiente de Codex.**

| Área | Evidencia | Resultado |
| --- | --- | --- |
| Autenticación y emparejamiento | Código de un solo uso, comparación en tiempo constante, aprobación en el PC; secreto guardado como hash con DPAPI | Sin hallazgos |
| Transporte y TLS | USB y Wi-Fi con huella fijada; filtro de subred antes del handshake | Sin hallazgos; certificado incorrecto sin probar físicamente (V10) |
| Revocación | Cierra streams y olvida la caché de repetición; escritura fallida no devuelve permisos | Sin hallazgos; V09 pendiente |
| Acceso a rutas | Lista cerrada en `PilotProfile.PhoneAllowed`; lo no atendido no se enruta | Sin hallazgos |
| Aprobaciones | Desactivadas por defecto (`RemoteApprovals`, `ApproveCommands`); la lista de operaciones sigue vacía | **Corregido:** apagar «comandos» no cancelaba la orden ya ofrecida |
| Deck | Combinaciones compiladas; apagado por defecto | Sin hallazgos nuevos |
| Permisos Android | El manifiesto `release` deja cuatro permisos normales | Sin hallazgos |
| Secretos y logs | `check-secrets.py` limpio; secret scanning sin alertas; los registros de aprobación no llevan la orden | Sin hallazgos |

**Análisis estático (CodeQL, 14 alertas abiertas en GitHub).** Valoración por lectura del código, pendiente de confirmar por la revisión independiente:

| Alertas | Valoración |
| --- | --- |
| `user-controlled-bypass` en `RequestGate`, `WirelessLink`, `PilotApi` | La decisión depende de método, ruta y clave por diseño y falla cerrada |
| `log-forging` en `RequestGate` y `AdbReverse` | Texto de cabeceras o de `adb`; riesgo bajo, sin efecto en autorización |
| `cleartext-storage` en `AppPaths` | Ficheros privados del perfil. `wireless-cert.pfx` no lleva contraseña: un proceso del mismo usuario puede leerlo |
| `xss-through-dom` en `settings.html`, `incomplete-url-substring` en `controls.js` y una prueba | Importación OPML local y trackpad bloqueado por el piloto |

**Otros riesgos residuales**

- El WebView admite HTTP sin cifrar para el widget heredado Custom HTML (`network_security_config.xml`). La conexión con el agente no depende de ello.
- La APK `debug` permite depurar el WebView por `adb`. Para uso diario, la APK `release` firmada.
- No hay repositorio de actualizaciones de confianza (`ShippedUpdateRepos` vacío): la autoactualización queda inerte hasta que existan releases firmadas.
- Pillow (CVE-2026-137940) en las herramientas de marca: no se distribuye ni es alcanzable; ver «Dependencias».
