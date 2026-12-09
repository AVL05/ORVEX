# Conexión inalámbrica segura (Fase 11)

ORVEX puede hablar con la tablet por la red doméstica sin cable USB. Es una función **opcional y desactivada por defecto**: el USB sigue siendo el transporte verificado y el respaldo. No hay nube, relés, servidores externos, reenvío de puertos, UPnP ni ADB inalámbrico.

## Arquitectura

```
Tablet (app) ──TLS fijado por huella──▶ listener inalámbrico ORVEX (puerto propio, 8767 por defecto)
                                         │ 1. filtro de conexión: subred del adaptador permitido (antes de TLS)
                                         │ 2. WirelessLink: Origin, rate limit, lista de rutas, token de dispositivo,
                                         │    permiso por dispositivo, id de petición anti-repetición
                                         │ 3. RequestGate (rama inalámbrica) → PilotApi (los mismos DTO mínimos que USB)
                                         └ 4. valla final: todo lo demás → 404 (no se enruta jamás)
```

- **No es la API Wi-Fi heredada.** El listener `lan` de PhoneBox (puerto 8766) sigue sin abrirse con el perfil piloto activo. El listener nuevo es otro `Listen` de Kestrel, con otro certificado (`wireless-cert.pfx`, ECDSA P-256) y su propia cadena de middleware (`WirelessLink`).
- **Reutiliza lo seguro:** `PilotApi` (proyecciones DTO minimizadas, SSE de 1 s), `PilotProfile.PhoneAllowed` (lista cerrada de rutas), `RequestGate.PhoneAllowed` (revalidación de streams cada segundo), `PilotMedia`/`PilotQuick` (validación de esquemas, tamaños y rangos), `PairingCodes.Svg` (QR) y el modelo de enlace de emparejamiento de la app (`PairLink`/`claim`), cuya fuente de confianza es la huella del certificado.
- **Estado en disco** (carpeta de la configuración del agente): `wireless.json` (interruptores, sin secretos), `wireless-cert.pfx` (clave privada, solo propietario), `wireless-devices.dat` (dispositivos, cifrado con DPAPI del usuario de Windows).
- **Administración local:** `/jarvis` y `/api/jarvis/wireless/*` existen solo en el puerto local 8765 (loopback). `WirelessLink` termina toda petición del puerto inalámbrico antes del enrutado y la valla final devuelve 404 a lo que no atendió `PilotApi`.

## Modelo de amenazas

| Amenaza | Mitigación |
|---|---|
| Otro equipo de la LAN intenta usar la API | Sin token de dispositivo → 401 y rate limit (10 fallos/min por IP → 429). Solo se aceptan conexiones de la subred de un adaptador permitido (descartadas antes del handshake). |
| Suplantar al PC (MITM / servidor falso) | La app fija el certificado por su huella SHA-256, que viaja en el enlace/QR de emparejamiento (canal local de confianza). Sin confianza en el primer uso, sin aceptación incondicional. |
| Adivinar el código de emparejamiento | 128 bits aleatorios, vigencia 3 min, un solo uso, 5 intentos fallidos matan la sesión, y además el propietario debe aprobar al dispositivo en el PC. |
| Página web maliciosa en un navegador de la LAN | Cualquier `Origin` o `Sec-Fetch-*` → 403; el certificado autofirmado no es de confianza para navegadores; token en cabecera, nunca en URL. |
| Robo del token de la tablet | Cifrado con Android Keystore (AES-GCM, clave no exportable). Revocable al instante desde el PC. |
| Robo de `wireless-devices.dat` | Solo hashes SHA-256 de secretos de 256 bits, cifrados con DPAPI del usuario. |
| Repetición de escrituras (reintento, cambio de transporte, captura) | Cada POST lleva `X-Orvex-Req` único; el agente rechaza una repetición (409). El cliente no reintenta una escritura de resultado incierto. |
| Escalada a administración | Lista cerrada: GET de telemetría + 6 POST de control; todo lo demás → 403/404. Sin shell, procesos, ficheros, transcripciones, aprobaciones de agentes ni actualizaciones. |
| Descubrimiento que filtra datos | mDNS anuncia solo `_orvex._tcp`, nombre genérico `ORVEX-<6 hex>`, puerto, IPv4 y `v=1`, `fp=` (16 hex de la huella). Sin nombre de equipo, usuario, proyectos ni hardware. No establece confianza. |

Fuera de alcance: un atacante con control del PC del usuario o de la tablet desbloqueada; un adaptador que el propietario permita y esté en una red hostil (por eso solo se permite el adaptador de casa y el firewall se limita al perfil Privado y la subred local).

## Protocolo de emparejamiento

1. El propietario activa la conexión inalámbrica en `/jarvis › Conexión inalámbrica`, elige **adaptadores permitidos** y reinicia el agente (el listener solo existe tras reiniciar).
2. Pulsa **Iniciar emparejamiento**. El PC muestra un QR y el enlace `orvex://pair?v=1&pc=ORVEX&fp=<huella>&port=<puerto>&h=<IPv4,…>&c=<código>` y la comprobación de huella `AB12 CD34`.
3. En la tablet: escanear el QR con la app de cámara del sistema (abre el enlace) **o** pegarlo en *Conexión de ORVEX › Emparejar un equipo nuevo*. Sin permiso de cámara. La app muestra la comprobación de huella para comparar.
4. La app conecta con el certificado fijado por la huella del enlace y envía `POST /api/pair/claim {code}`. El agente valida el código (tiempo constante, un solo uso) y **espera la decisión del propietario** (hasta 60 s).
5. El PC muestra «“<modelo>” (<IP>) solicita emparejarse»; el propietario marca permisos de escritura opcionales (ninguno por defecto) y pulsa **Aprobar**.
6. El agente crea el dispositivo y responde con el token `id.secreto` (única vez). La app lo guarda sellado con el Keystore. Las conexiones siguientes se autentican solas.

Un código caducado, usado, erróneo o rechazado no crea nada. El enlace nunca contiene credenciales reutilizables.

## Validación del certificado

La app compara el SHA-256 del certificado presentado con la huella de emparejamiento (`pinnedFactory`); no usa autoridades del sistema ni nombres de host. Si el PC regenera su certificado, hay que volver a emparejar (la app lo muestra como «autenticación necesaria» o fallo de certificado, nunca lo acepta sola). El certificado inalámbrico es independiente del del túnel USB.

## Almacenamiento de credenciales

- Windows: `wireless-devices.dat` cifrado con DPAPI (usuario actual, entropía propia), guardado con permisos de propietario; solo hashes. `wireless-cert.pfx` con permisos de propietario (como el certificado USB existente).
- Android: token sellado con AES-256-GCM en Android Keystore (`SecretBox`, API 23+). Un token que no se puede abrir se trata como perdido (401 → «autenticación necesaria»).
- Nada de esto se registra en logs, capturas ni Git.

## Permisos por dispositivo

Lectura de telemetría (estado, sesiones de IA redactadas, procesos, gaming, multimedia y audio en lectura, listado de accesos rápidos): cualquier dispositivo emparejado. Escrituras, **desactivadas hasta que el propietario las concede por dispositivo** en el PC, aunque USB ya las tenga:

| Permiso | Rutas |
|---|---|
| Multimedia | `POST /api/media/control`, `/api/audio/master`, `/api/audio/session` |
| OBS | `POST /api/obs/scene`, `/api/obs/mic` |
| Accesos | `POST /api/quick/launch` |

Además se siguen exigiendo los interruptores globales del piloto (`pilotControls`) en el PC. Revocar o quitar permisos surte efecto de inmediato (también en streams abiertos, revalidados cada segundo).

## Descubrimiento

Responder mDNS/DNS-SD mínimo del agente (`WirelessMdns`): solo con el listener abierto, solo en adaptadores permitidos, anuncia al arrancar (dos veces) y responde a preguntas por `_orvex._tcp` (como máximo una respuesta por segundo y adaptador); despedida al parar. IPv4 (el listener acepta también IPv6; los registros AAAA no se anuncian todavía).

La tablet usa `NsdManager` (sin permisos extra): una búsqueda acotada de 4 s, **solo** cuando el equipo emparejado deja de responder (con backoff de 45 s a 10 min, y solo con el panel visible) o cuando el usuario pulsa *Buscar equipos ORVEX*. Una dirección anunciada solo se usa si completa el handshake TLS con el certificado fijado; no se envía token hasta entonces. Se retiró el barrido de direcciones /24 heredado. Alternativa manual: *Direcciones escritas*.

## Selección de transporte

Ajuste de la tablet: **Automático** (Wi-Fi si está sano, USB de respaldo), **Wi-Fi preferido**, **USB preferido** (`TransportPolicy`):

- Un fallo de Wi-Fi lo bloquea 4 s, duplicando hasta 2 min (15 s si no hay USB), con jitter ±20 %. Los reintentos son acotados y no hay sondeo constante.
- Tras cambiar de ruta se mantiene 10 s (sin oscilación); el contador de fallos solo se limpia tras 20 s de Wi-Fi estable.
- Una sola suscripción SSE por dispositivo: la nueva sustituye a la anterior en el agente; en la app hay un único stream por generación. El stream deja de “rotar” hacia USB salvo con USB preferido.
- Las escrituras de resultado incierto no se reintentan en otra ruta.

Estados: Wi-Fi, USB, conectando, reconectando, desconectado, autenticación necesaria (401 con Wi-Fi), emparejamiento necesario. El USB conserva todas sus restricciones: sin borrar reversas ajenas, sin `kill-server`, sin ADB inalámbrico.

El PC puede dar un consejo de transporte (`wireless.json › preferredTransport`, se entrega al emparejar); el ajuste de la tablet manda.

## Firewall de Windows

El agente **no** modifica el firewall ni se ejecuta como administrador. Reglas propuestas (dos, entrantes, solo el exe de ORVEX, perfil **Privado**, remoto **LocalSubnet**):

- `ORVEX Wireless`: TCP 8767.
- `ORVEX Wireless mDNS`: UDP 5353.

Aplicación (PowerShell **elevado**, con tu autorización): `tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "<ruta\PhoneBoxAgent.exe>"`. Consulta sin privilegios: `-Action Show` o el panel `/jarvis`. **Eliminación:** `tools\orvex-wireless-firewall.ps1 -Action Remove` (borra solo esas dos reglas por nombre). No cambia el perfil de red de ninguna conexión: si tu Wi-Fi está como Pública, la regla no se aplica (no se expone en Pública).

## Instalación (resumen)

1. Verifica SHA-256 de los artefactos de la fase y haz copia del agente y de `config.json`.
2. Instala el agente sobre `%LOCALAPPDATA%\PhoneBoxPilot\PhoneBoxAgent.exe` (procedimiento del piloto) y la APK con `adb install -r` (misma firma).
3. `/jarvis › Conexión inalámbrica`: activa, elige el adaptador de casa, reinicia el agente.
4. Con tu autorización, crea las reglas de firewall.
5. Empareja la tablet (arriba) y concede permisos de escritura si los quieres.

## Solución de problemas

| Síntoma | Causa probable |
|---|---|
| La tablet no encuentra el PC | Regla de firewall ausente; Wi-Fi en perfil Público; adaptador no permitido; el listener no está abierto (reinicia el agente); aislamiento de clientes del router. Usa *Direcciones escritas*. |
| «Autenticación necesaria» | Dispositivo revocado o credencial perdida: empareja de nuevo. |
| «Certificado incorrecto» al emparejar | El enlace es de otro PC o caducó el certificado: genera uno nuevo en el PC. |
| El emparejamiento caduca | 3 min de vigencia y 60 s para aprobar en el PC. |
| 429 | Demasiados intentos fallidos desde esa IP; espera un minuto. |
| El stream se reinicia a menudo | Wi-Fi inestable: el backoff crece; usa «USB preferido» si juegas. |

## Revocación

`/jarvis › Dispositivos de confianza › Revocar`: elimina el dispositivo, cierra sus streams y rechaza su token. En la tablet, *Olvidar* quita el equipo. Para revocar todo: desactiva la conexión inalámbrica (el listener se rechaza al instante y desaparece al reiniciar) o borra `wireless-devices.dat` con el agente parado.

## Reversión

Agente: restaurar `PhoneBoxAgent.09C-febd4ce7.exe.bak` y la copia de `config.json`. Sin activar la conexión inalámbrica, el comportamiento es el de la fase 09. APK: reinstalar la anterior con `adb install -r` (misma firma; los emparejamientos Wi-Fi quedan en la tablet pero inertes). Firewall: `-Action Remove`.

## Límites conocidos

- Activar o cambiar de puerto exige reiniciar el agente. Adaptadores y dispositivos se aplican sin reiniciar.
- mDNS solo IPv4; las direcciones de emparejamiento son IPv4 (la app valida IPv4). El listener acepta también IPv6 de la subred permitida.
- Sin cámara en la app: el QR se lee con la app de cámara del sistema o se pega el enlace.
- La comprobación de perfil de red (Privado) la aplica el firewall, no el agente.
- Gaming: el SSE es el mismo de 1 Hz que USB; no se midió en juego (ver validación física).
- Sin aprobaciones remotas de Claude Code/Codex, sin actualizaciones automáticas, sin acceso desde Internet.
