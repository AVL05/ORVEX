# Instalación de ORVEX

Guía de instalación, actualización y retirada de ORVEX 1.0.0.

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

- Instala el programa en `%LOCALAPPDATA%\ORVEX` y crea el acceso directo **ORVEX** en el menú Inicio. La configuración y las claves están en `%APPDATA%\ORVEX`; las crea el agente, no el instalador.
- Si vienes de una instalación anterior, lee antes [Identidad y migración](IDENTITY.md): el agente copia la configuración en el primer arranque y el instalador sustituye su inicio automático.
- Comprueba cada fichero contra `SHA256SUMS.txt` antes de escribir.
- Si ORVEX o el agente anterior están en ejecución, se detiene sin cambiar nada: ciérralos desde la bandeja.
- **Actualizar**: repetir con el paquete nuevo. La configuración y las claves no se sobrescriben.
- **Volver atrás**: `.\Install-Orvex.ps1 -Rollback`.
- **Desinstalar**: `.\Install-Orvex.ps1 -Uninstall`. Conserva configuración, claves y registros; bórralos a mano si no los quieres.
- La actualización automática está desactivada en el perfil piloto.
- `-Rollback` restaura solo el agente, no `config.json`. Guarda la carpeta del paquete: el script no se copia a la instalación.
- Antes de actualizar, copia la configuración: `Copy-Item "$env:APPDATA\ORVEX\config.json" "$env:USERPROFILE\config.orvex.bak.json"`.

Wi-Fi opcional: dos reglas de firewall (perfil Privado, solo subred local) con `tools\orvex-wireless-firewall.ps1`, desde PowerShell elevado. Ver [WIRELESS.md](WIRELESS.md).

### Instalador (.exe)

`ORVEX-Setup.exe` instala en la misma carpeta que el script, por usuario y sin administrador. Se desinstala desde «Aplicaciones instaladas» y conserva la configuración. Para compilarlo hace falta Inno Setup 6: añadir `-Installer` a `make-orvex-package.ps1`. La CI lo compila, instala y desinstala en cada cambio.

El instalador **no guarda** el agente anterior. Para poder volver atrás, copia antes `ORVEX.exe` o conserva el instalador de la versión previa.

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

La clave es del propietario y no se guarda en el repositorio. Creación, custodia, recuperación y limitaciones de SmartScreen en Windows: [SIGNING.md](SIGNING.md). Una vez, para crearla:

```powershell
powershell -ExecutionPolicy Bypass -File tools\new-android-release-key.ps1
```

Para compilar el APK firmado y comprobar su firma:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-android-release.ps1 -OutDir $env:USERPROFILE\ORVEX-release
```

Pasar de la firma debug a la de release exige desinstalar la app de la tablet: se pierden el emparejamiento y la disposición.

## Actualizar y volver atrás en la tablet

| Situación | Cómo volver |
| --- | --- |
| APK `debug` | `adb install -r -d <apk-anterior>`: conserva los datos |
| APK `release` | Android no admite bajar de versión: desinstalar e instalar la anterior (se pierden emparejamiento y disposición) |

Guarda siempre el APK instalado y su SHA-256 antes de actualizar.

## Verificar los artefactos

El ZIP de Windows lleva `SHA256SUMS.txt`, que `Install-Orvex.ps1` comprueba antes de escribir. Para un fichero descargado, compara con la suma publicada:

```powershell
(Get-FileHash .\ORVEX-1.0.0-win-x64.zip -Algorithm SHA256).Hash.ToLower()
```

Para un APK firmado, comprueba además el certificado con `apksigner verify --print-certs`.

## Recuperación

| Síntoma | Qué hacer |
| --- | --- |
| El agente no arranca tras actualizar | `Install-Orvex.ps1 -Rollback` |
| La configuración quedó mal | Con el agente cerrado, restaurar la copia de `config.json` |
| La tablet muestra «sin conexión» por USB | [Puerto USB estable y recuperación](OPERATIONS.md) |
| Problemas por Wi-Fi o hay que desactivarlo | [Conexión inalámbrica](WIRELESS.md) |
| Tablet perdida o ajena | `/orvex` › revocar el dispositivo y apagar Aprobaciones y Deck |
| Quitar los ganchos de aprobación | `/orvex` › aprobaciones › retirar el gancho |

## Lista de comprobación antes de una release

- [ ] CI verde en el commit exacto.
- [ ] [Sesión de validación física](PHYSICAL-VALIDATION.md) superada.
- [ ] Revisión independiente de seguridad cerrada.
- [ ] Clave de firma Android creada y con la [copia de recuperación comprobada](SIGNING.md).
- [ ] Versión y [CHANGELOG](../../CHANGELOG.md) actualizados.
- [ ] Sumas SHA-256 publicadas junto a los artefactos.
