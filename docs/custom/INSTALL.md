# Instalación de ORVEX

Guía de instalación, actualización y retirada. ORVEX **no publica todavía ninguna release**: los artefactos se construyen desde el código.

## Requisitos

| Componente | Requisito |
| --- | --- |
| PC | Windows 10 2004 o posterior (x64); probado en Windows 11 |
| Tablet | Android 5.0 o posterior; referencia: Samsung SM-T580 |
| Conexión | USB con depuración USB (`adb` instalado en el PC). Wi-Fi opcional y desactivado por defecto |
| Compilar | .NET SDK 10; JDK 17 y Android SDK 35 |

El agente corre como usuario estándar. No instala servicios ni cambia el firewall.

## Windows

Construir el paquete (autocontenido, **sin firmar**: SmartScreen avisará):

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-orvex-package.ps1 -OutDir $env:TEMP\orvex
```

Descomprimir `ORVEX-<versión>-win-x64.zip` y, desde esa carpeta:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-Orvex.ps1 -Autostart
```

- Instala en `%LOCALAPPDATA%\PhoneBoxPilot` (la carpeta del piloto) y crea el acceso directo **ORVEX** en el menú Inicio.
- Comprueba cada fichero contra `SHA256SUMS.txt` antes de escribir.
- Si el agente está en ejecución desde esa carpeta, se detiene sin cambiar nada: ciérralo desde la bandeja.
- **Actualizar**: repetir con el paquete nuevo. La configuración y las claves no se sobrescriben.
- **Volver atrás**: `.\Install-Orvex.ps1 -Rollback`.
- **Desinstalar**: `.\Install-Orvex.ps1 -Uninstall`. Conserva configuración, claves y registros; bórralos a mano si no los quieres.
- El autoactualizador heredado de PhoneBox está desactivado en el perfil piloto.

Wi-Fi opcional: dos reglas de firewall (perfil Privado, solo subred local) con `tools\orvex-wireless-firewall.ps1`, desde PowerShell elevado. Ver [WIRELESS.md](WIRELESS.md).

## Android

| Variante | Firma | Permisos opcionales | Uso |
| --- | --- | --- | --- |
| `debug` | clave debug local | Declarados, ninguno concedido por ORVEX | Desarrollo |
| `debug` con `-Porvex.minimal=true` | clave debug local | No declarados | Piloto con mínimo privilegio |
| `release` | tu clave; sin clave queda **sin firmar** | No declarados | Distribución |

La variante de mínimo privilegio no declara contactos, micrófono, instalación de APK, notificaciones, servicio en primer plano, arranque automático ni los componentes del puente del teléfono.

```powershell
cd android
```

```powershell
.\gradlew assembleDebug -Porvex.minimal=true
```

```powershell
adb install -r app\build\outputs\apk\debug\app-debug.apk
```

`adb install -r` conserva los datos si la firma coincide. **No desinstales** para resolver un conflicto de firma sin asumir que se pierde el emparejamiento.

### Firma de release

La clave es del propietario y no se guarda en el repositorio. Definir en `%USERPROFILE%\.gradle\gradle.properties` las propiedades `PHONEBOX_STORE_FILE`, `PHONEBOX_STORE_PASSWORD`, `PHONEBOX_KEY_ALIAS` y `PHONEBOX_KEY_PASSWORD`, y ejecutar `.\gradlew assembleRelease`. Cambiar de la firma debug a la de release exige reinstalar la app en la tablet.

## Lista de comprobación antes de una release

- [ ] CI verde en el commit exacto.
- [ ] Pruebas físicas de [VALIDATION-1.0.md](VALIDATION-1.0.md) superadas.
- [ ] Revisión independiente de seguridad cerrada.
- [ ] Clave de firma Android creada y respaldada por el propietario.
- [ ] Decisión sobre firma de código en Windows.
- [ ] Versión y [CHANGELOG](../../CHANGELOG.md) actualizados.
- [ ] Sumas SHA-256 publicadas junto a los artefactos.
