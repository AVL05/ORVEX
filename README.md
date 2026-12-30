# ORVEX

**Your desktop. Under control.** Convierte una tablet Android antigua en el panel de tu PC con Windows.

![Inicio de ORVEX con datos de demostración](docs/custom/screenshots/1.0/1-home.png)

ORVEX muestra en una segunda pantalla el estado del equipo, las sesiones de Claude Code y Codex, el juego en curso, el audio y OBS. La conexión es exclusivamente local: cable USB o, si lo activas, tu red Wi-Fi emparejada. Sin cuentas, sin servidores propios y sin telemetría.

*English: ORVEX turns an old Android tablet into a local-only control panel for a Windows PC: hardware, Claude Code and Codex sessions (read-only), gaming, audio and OBS. It is a hardened, rebranded fork of PhoneBox. The interface is translated; this documentation is in Spanish.*

## Qué hace

| Vista | Contenido |
| --- | --- |
| Inicio | Reloj, conexión, red, sesiones, reproducción y hardware; calendario propio de la tablet |
| Sistema | CPU, GPU, memoria, discos, temperaturas disponibles y procesos |
| Agentes | Sesiones de Claude Code y Codex en solo lectura, con aviso sonoro cuando terminan o te necesitan; aprobaciones de Claude Code opcionales |
| Gaming | Juego detectado, FPS y tiempo de frame (con PresentMon) |
| Multimedia | Reproducción, volumen, salida de audio y OBS, con controles que activas en el PC |
| Deck | Botones de atajos para Photoshop, Premiere Pro, VS Code, navegador, Discord y juego (opcional) |

| ![Sistema](docs/custom/screenshots/1.0/2-system.png) | ![Agentes](docs/custom/screenshots/1.0/3-ai.png) |
| --- | --- |
| ![Gaming](docs/custom/screenshots/1.0/4-gaming.png) | ![Multimedia](docs/custom/screenshots/1.0/5-multimedia.png) |

Capturas de la versión web de demostración, con datos inventados.

## Instalación

Necesitas Windows 10 2004 o posterior (x64), una tablet con Android 5 o posterior y `adb` (Android platform-tools) en el PC.

1. Todavía no hay ninguna release publicada: compila el paquete de Windows y el APK desde el código, como indica la [guía de instalación](docs/custom/INSTALL.md).
2. Ejecuta el instalador. No pide administrador ni toca el firewall. No está firmado, así que SmartScreen avisará.
3. Activa la depuración USB en la tablet, conéctala y ejecuta `adb install` con el APK compilado.
4. Abre ORVEX en la tablet. En el PC, el icono de la bandeja abre la configuración.

Actualización, vuelta atrás, Wi-Fi y compilación desde el código: [guía de instalación](docs/custom/INSTALL.md).

## Seguridad

El agente aplica un perfil restringido, activo por defecto: la tablet solo alcanza una lista cerrada de rutas y no puede enviar comandos al PC. Vienen desactivados el Deck (solo pulsaciones fijas definidas en el agente) y las aprobaciones de Claude Code; si activas estas últimas, la tablet puede aprobar el comando que Claude Code esté pidiendo, así que trátala como el propio teclado del PC. Los límites se aplican en el agente, no ocultando botones. Detalle en [controles de seguridad](docs/custom/SECURITY.md); para informar de un problema, [SECURITY.md](SECURITY.md).

## Límites conocidos

- Probado físicamente solo en una Samsung SM-T580 con Windows 11. La [matriz de validación](docs/custom/VALIDATION-1.0.md) indica qué está comprobado y qué no.
- El instalador de Windows no está firmado.
- El Deck y las aprobaciones de Claude Code tienen pruebas automáticas, pero aún no se han validado de extremo a extremo en uso real.
- La auditoría de seguridad no tiene todavía una segunda revisión independiente.
- Sin actualizaciones automáticas.

## Arquitectura

```text
Tablet Android (WebView) ── USB (adb reverse, TLS) ─────────┐
                         └─ Wi-Fi local (TLS, emparejado) ──┤
                                                            ▼
                              Agente Windows (.NET 10, Kestrel)
                              ├─ administración solo local
                              ├─ lista cerrada de rutas para la tablet
                              └─ sistema, GPU, sesiones, audio, OBS
```

Kotlin en Android, C# en Windows y HTML, CSS y JavaScript sin framework en el panel. Cifras de rendimiento medidas en [PERFORMANCE-1.0.md](docs/custom/PERFORMANCE-1.0.md).

## Procedencia y licencia

ORVEX deriva de [PhoneBox, de Ersin KOÇ](https://github.com/ersinkoc/phonebox): el agente, la app y el catálogo de widgets originales son suyos. Conserva la [licencia MIT original](LICENSE) y los [avisos de terceros](agent/PhoneBox.Agent/THIRD-PARTY-NOTICES.txt). La marca y la tipografía tienen sus [avisos propios](assets/brand/LICENSES.md).

Aportaciones de ORVEX: perfil de mínimo privilegio, transporte Wi-Fi emparejado, endurecimiento de la administración local, panel y marca propios, optimización medida, instalador y variante Android sin permisos opcionales.

El código conserva un catálogo heredado de **155 widgets** y **31 templates** que el panel ORVEX no usa por defecto. Los instaladores y guías del proyecto original están en [upstream/](upstream/README.md) y en `docs/README.*.md`: instalan y describen PhoneBox, no ORVEX.

Desarrollo: trabajo nuevo en `develop`; `main` es el canal estable. [Hoja de ruta](docs/custom/ROADMAP.md) · [Historial de cambios](CHANGELOG.md) · [Privacidad](PRIVACY.md) · [Contribuir](CONTRIBUTING.md)
