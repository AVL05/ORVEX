# Seguridad del fork — línea base del piloto

Reglas normativas en `AGENTS.md`. Hallazgos de origen: auditoría Fase 00 (S01–S08, GHSA-j6qc-pm3p-fhg7 parcheado en 0.9.24).

## Cómo se aplica cada restricción (capa de autorización, no UI)
| Restricción | Mecanismo propuesto (Fase 02) | Estado |
|---|---|---|
| Sin aprobación remota | `/api/approvals/{id}` (POST) devuelve 403 para el canal panel/Wi-Fi/USB; GET sigue permitido solo lectura. Hoy `Lan.cs:182` permite `/api/approvals` completo al panel. Cambiar en `RequestGate`/`Lan` + prueba negativa en `BridgeGateTests`. | Implementado (7796ac75) |
| Sin comandos desde tablet | Excluir del perfil/ruta del panel las acciones de shell, `CommandRunner` y macros que los encadenen; allowlist de acciones. | Pendiente (requiere inventario de rutas) |
| Solo lectura de sesiones | Mantener `SessionMonitor` como lector de ficheros; no habilitar rutas de escritura de sesión. | Verificar |
| Local-only | Wi-Fi 8766 desactivado; firewall sin reglas de entrada; 8765 solo loopback. Prueba de listeners (`netstat`). | Implementado; medir en 02C |
| Sin credenciales innecesarias | Desactivar cuota Claude OAuth y similares en la config piloto. | Implementado (7796ac75) |
| Procedencia | Compilar desde fuente propia o verificar `SHA256SUMS` + `gh attestation verify`. No ejecutar `setup.ps1/setup.sh` upstream (descargan de `main` móvil y Platform Tools sin hash). | Regla vigente |

## Cambios necesarios para Fase 02 (resumen)
1. Modo "piloto solo lectura" configurable con denegación por defecto en `RequestGate`.
2. Lista de rutas del panel con ámbitos lectura/control/aprobación.
3. Pruebas negativas por canal (USB, Wi-Fi, webhook).
4. Perfil piloto sin tokens en Git; `.gitignore` revisado para configuraciones exportadas.

## Notas
- Android: tablet con build `userdebug` y parche de seguridad 2025-03-05 (ver `HARDWARE.md`); tratarla como dispositivo de menor confianza.

## Estado Fase 02B
Perfil piloto implementado en `agent/PhoneBox.Agent/PilotProfile.cs`; detalle, pruebas y riesgos restantes en `HANDOFF.md`. Verificación de listeners reales: `tools/pilot-listeners-check.ps1`.

## Estado Fase 02B.1
F02‑01..07 remediados (matriz en `HANDOFF.md`). Procedimiento operativo y reversión: `PILOT-PROCEDURE.md`. Los DTO USB están en `agent/PhoneBox.Agent/PilotApi.cs`: cualquier campo nuevo exige añadirlo ahí a propósito y ampliar los centinelas de `PilotApiWiringTests`.

## Estado Fase 02B.3 — identificación USB física en Windows
`adb` 37 con backend LIBADBUSB no imprime `usb:` en `adb devices -l`. Mecanismo primario sin cambios (campo `usb:`). Respaldo, solo en Windows con servidor ADB local y solo si falta ese campo; exige **todo**: fila `device` con `transport_id` y serial único; `adb -d get-serialno` (selector de transporte USB propio de adb: no selecciona emuladores, TCP ni mDNS y falla si hay varios USB) devuelve ese serial; `adb -t <id> get-serialno`/`get-state` coinciden; y `CM_Get_Device_Interface_List` (solo dispositivos presentes, clase de interfaz ADB) lista exactamente un dispositivo USB con ese serial en su ID de instancia (`USB\VID_xxxx&PID_xxxx\<serial>`; las interfaces `&MI_` se resuelven a su padre). Sin VID/PID/modelo/fabricante fijados. Cualquier fallo o ambigüedad → rechazado. Todas las órdenes del piloto a la tablet pasan por `AdbReverse.AdbOn`: solo tabletas verificadas en la ronda, dirigidas con `-t <id>`, y las que modifican el teléfono van precedidas de una identificación nueva (desconexión, reinicio del servidor, id cambiado, autorización o evidencia USB perdidas ⇒ se rechaza y se descarta la selección). Límites: un USB virtual que Windows presente como dispositivo USB real (p. ej. USB/IP) cumpliría la evidencia; con dos dispositivos USB conectados `-d` falla y el respaldo no acepta ninguno; `PhoneMic` queda desactivado en el piloto (02B.4).

## Estado Fase 02B.4 — ciclo de vida mínimo de ADB
En el piloto: (1) ningún programa `adb` se ejecuta; `AdbServerLink` usa el protocolo de host sobre un servidor local existente y una conexión `track-devices-l` que dura lo que la instancia del servidor: si muere o se sustituye, el enlace queda muerto, se descartan selección y propiedad y se verifica desde cero. El vigilante (watchdog), `kill-server`, terminación del proceso del servidor y arranque automático de servidor desactivados; reconexión acotada con espera creciente. (2) Toda escritura exige `transport_id` verificado en el enlace vivo (sin respaldo por serial), una lista corta de llamadas permitidas, e identificación nueva antes de escribir. (3) `reverse:forward:norebind` solo si la tablet no tiene regla para el puerto (la retirada automática se eliminó en 02B.5, ver abajo). (4) Despertar, panel, inicio, mantener pantalla, standby, suspensión y PhoneMic desactivados. Residual: no es atómico — un servidor sustituido en los milisegundos entre la comprobación y la conexión de la operación se detecta justo después, no antes; la semántica de `norebind` en adbd (rechazo atómico en su tabla de listeners) no se ejercitó en la tablet por restricción de la fase.

## Estado Fase 02B.5 — sin borrado de reverse y socket de operación atado al proceso del servidor
(1) El piloto **nunca** envía `reverse:killforward`, `killforward-all` ni equivalente, en ninguna condición; está impedido en dos capas: `AdbReverse.AdbOn` ya no lo traduce y `AdbServerLink` aplica una lista cerrada de servicios de host y de dispositivo (regex cerradas; id de transporte numérico) antes de abrir ningún socket. Los comportamientos fuera del piloto no cambian. La regla creada por el piloto queda huérfana al parar: limitación aceptada (solo apunta a un loopback del PC; sin agente no hay listener; sin la clave del túnel no se obtiene nada). La limpieza es manual (ver `PILOT-PROCEDURE.md`). El motivo: adb no tiene compare-and-delete, así que cualquier borrado automático puede eliminar el mapeo de otro.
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

## Aprobaciones remotas (fase 13B)
- Desactivadas por defecto. Tres puertas: interruptor global local (`remoteApprovals`), interruptor USB (`remoteApprovalsUsb`) y permiso `approvals` por dispositivo Wi-Fi (también para *leer* la lista: muestra la acción exacta). La API administrativa y los ganchos siguen solo en loopback.
- Solo `GET /api/approvals` y `POST /api/approvals/decide` (`allow`/`deny`, JSON ≤512 B). Sin «siempre», sin preguntas, sin otros orígenes (WorkBuddy, OpenCode…).
- Solicitud real: llega por el gancho oficial, hay una sesión viva del producto con ese `session_id`, y la tablet devuelve su id + digest. Repetición, duplicado, carrera, caducidad, resolución local y reinicio del agente la invalidan (`ApprovalStore`: un solo `TrySetResult`, memoria solo).
- Contexto mostrado: acción y detalle exactos solo si caben (≤800 caracteres, sin patrones de credenciales); cambios de archivos y todo lo demás exigen aprobación local. Nunca conversación, código ni rutas absolutas. Si la tablet se desconecta (5 s sin consultas) no se ofrecen solicitudes nuevas y el aviso original del producto sigue disponible.
- Pruebas negativas: `PilotApprovalTests` (cerrado por defecto en todas las rutas, USB sin interruptor, sin clave, digest/id/«always»/cuerpo grande, repetición, resolución local, caducidad, reinicio, no ofrecido sin tablet).
