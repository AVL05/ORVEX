# Validación física: sesión única

Todo lo que falta por comprobar con la tablet en la mano, en un solo recorrido. Cada bloque deja preparado el siguiente; **si uno falla, parar e ir a [Vuelta atrás](#11-vuelta-atrás)**. Los comandos son de PowerShell normal salvo donde se indica. Los resultados se anotan en [VALIDATION-1.0.md](VALIDATION-1.0.md).

Duración orientativa: medio día, porque incluye reposo de 30 minutos, dos reinicios y un juego.

## Retomar la validación

Detenida el 2026-12-31. Lo hecho, lo parcial y los defectos por comprobar están en [VALIDATION-1.0.md](VALIDATION-1.0.md). No repetir la copia de seguridad ni la migración.

1. `develop` limpio y sincronizado. Instalar el paquete de Windows de la CI de ese commit y comprobar su SHA-256.
2. Firmar la APK definitiva desde ese mismo commit ([SIGNING.md](SIGNING.md)); la contraseña solo la escribe el propietario. Comparar la huella del certificado e instalar con `adb install -r`.
3. Comprobar los defectos corregidos.
4. Con registro en marcha: cable tres veces en «Automático»; Wi-Fi sin cable; grabación de OBS; pincel en Photoshop y el resto de programas del Deck; juego a pantalla completa 10 minutos.
5. Salida de audio, avisos sonoros, comparación de hardware, bandeja, Ajustes rápidos y pantalla de arranque.
6. Suspensión del PC, pantalla de la tablet apagada 30 minutos, reinicio de Windows y de la tablet.
7. Que la app anterior no conecte por Wi-Fi; revocación, certificado incorrecto y vuelta atrás (bloques 10 y 11).
8. Informe definitivo. Release, tag, `main` y limpieza de la app anterior, solo con autorización.

## 0. Preparar sin la tablet

- [ ] Clave de firma creada y copia de recuperación comprobada: [SIGNING.md](SIGNING.md). Hacerlo **antes**: pasar después de una APK `debug` a la firmada obliga a desinstalar y emparejar otra vez.
- [ ] Repositorio en `develop`, limpio, en un commit con la CI en verde.
- [ ] Artefacto `orvex-windows` de esa ejecución de CI, descargado y descomprimido en `$env:USERPROFILE\ORVEX-release`. Caduca a los 30 días; si ya no está, relanzar la CI o generar el paquete con `tools\make-orvex-package.ps1 -Installer`.
- [ ] APK firmada en la misma carpeta (`tools\build-android-release.ps1`), con la huella comprobada.
- [ ] La APK anterior y su SHA-256, guardadas: son la vuelta atrás.

```powershell
$rel = "$env:USERPROFILE\ORVEX-release"; Get-FileHash $rel\* -Algorithm SHA256 | Format-Table Hash, Path
```

## 1. Copia de seguridad

1. Cerrar el agente anterior: bandeja › Salir.
2. Copiar sus carpetas (contienen claves: no compartirlas ni subirlas). Las del [origen de la migración](IDENTITY.md#migración-en-windows):

```powershell
$bak = "$env:USERPROFILE\ORVEX-backup-$(Get-Date -Format yyyyMMdd-HHmm)"; New-Item -ItemType Directory $bak | Out-Null
```

```powershell
Get-ChildItem $env:LOCALAPPDATA, $env:APPDATA -Directory | Where-Object Name -match '^(ORVEX|Phone.?Box)' | ForEach-Object { Copy-Item $_.FullName (Join-Path $bak "$($_.Parent.Name)-$($_.Name)") -Recurse }
```

```powershell
Get-ChildItem ([Environment]::GetFolderPath('Startup')) -Filter *.lnk | Copy-Item -Destination $bak; Get-ChildItem $bak
```

- [ ] La copia contiene la carpeta anterior con su `config.json`.

## 2. Migrar Windows (V25, V26, V27)

1. Ejecutar `ORVEX-Setup.exe`. SmartScreen avisará: ver [SIGNING.md](SIGNING.md#windows).
2. Marcar «Iniciar ORVEX con Windows» si se quiere. Un inicio automático anterior se conserva solo.
3. Abrir ORVEX.

```powershell
Select-String 'migration' "$env:LOCALAPPDATA\ORVEX\agent.log"; Test-Path "$env:APPDATA\ORVEX\config.json"; (Get-Process ORVEX).Count
```

- [ ] `migration Migrated`, `True` y `1`.
- [ ] La configuración anterior sigue ahí (ajustes desde la bandeja).
- [ ] `http://127.0.0.1:8765/orvex` abre la administración. **Dispositivos de confianza** está vacío: las tablets de la app anterior no se migran.
- [ ] Menú Inicio, bandeja, Administrador de tareas y Aplicaciones instaladas muestran nombre e icono ORVEX.
- [ ] Aprobaciones remotas y Deck están como se dejaron. Si estaban activos, **apagarlos** hasta los bloques 8 y 9.

Regla de firewall para la ruta nueva, en PowerShell **como administrador**, desde el repositorio:

```powershell
powershell -ExecutionPolicy Bypass -File tools\orvex-wireless-firewall.ps1 -Action Remove; powershell -ExecutionPolicy Bypass -File tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "$env:LOCALAPPDATA\ORVEX\ORVEX.exe"
```

Si la elevación usa otra cuenta, escribir la ruta completa de `ORVEX.exe`.

La red de casa debe estar como **Privada** en Windows. Si el firewall pregunta al abrir ORVEX, no permitir redes públicas; si ya se creó una regla automática `orvex.exe` para redes públicas, borrarla.

PresentMon no se migra. Copiarlo de la carpeta anterior o de su origen verificado a `%LOCALAPPDATA%\ORVEX\tools\PresentMon\PresentMon.exe` y comprobar el SHA-256 de [GAMING.md](GAMING.md).

## 3. Instalar la APK (V24, V28)

No desinstalar todavía la app anterior.

```powershell
adb devices -l; adb install (Get-Item "$rel\ORVEX-*.apk").FullName
```

```powershell
adb shell dumpsys package io.github.avl05.orvex | Select-String 'versionName|permission\.'
```

- [ ] Instala como app nueva, junto a la anterior.
- [ ] No aparecen `RECORD_AUDIO`, `READ_CONTACTS`, `REQUEST_INSTALL_PACKAGES`, `POST_NOTIFICATIONS` ni `RECEIVE_BOOT_COMPLETED`.

## 4. USB (V28)

Con el cable puesto, cerrar la app anterior y abrir ORVEX.

- [ ] «En línea» en 15 segundos o menos.
- [ ] `adb reverse --list` muestra una sola regla `tcp:8765`.
- [ ] Al quitar y poner el cable vuelve sola.

## 5. Emparejar por Wi-Fi (V04, V29)

`/orvex` › Conexión inalámbrica: activada, solo el adaptador de casa y agente reiniciado. Después, **Iniciar emparejamiento** y escanear el QR con la tablet.

- [ ] Android ofrece solo ORVEX, no la app anterior.
- [ ] El código de comprobación coincide en los dos lados.
- [ ] El PC pide aprobación, con **todos** los permisos de escritura desmarcados. Aprobar sin marcar ninguno.
- [ ] Sin cable, el panel sigue «En línea».
- [ ] La app anterior, abierta por Wi-Fi, **no** conecta (autenticación necesaria).

## 6. Reconexión y reinicio (V06, V07, V08, V18, V19, V30)

- [ ] En «Automático», poner y quitar el cable tres veces: cambia de ruta sin oscilar.
- [ ] Salir y volver a abrir el agente; apagar y encender el Wi-Fi de la tablet: vuelve sola en ambos casos.
- [ ] Suspender el PC 5 minutos; aparte, apagar la pantalla de la tablet 30 minutos: vuelve sola.
- [ ] Reiniciar Windows: arranca **un** solo agente, ORVEX, y la tablet vuelve.
- [ ] Reiniciar la tablet y abrir la app (o tenerla como app de inicio): vuelve sola.

```powershell
Get-Process | Where-Object Name -match 'ORVEX|Phone.?Box' | Format-Table Name, Id, Path
```

## 7. Identidad visual y panel (V11, V12, V14, V15, V17, V21, V22)

- [ ] Icono y nombre ORVEX en el lanzador, recientes, Ajustes rápidos y pantalla de arranque. Ningún otro nombre en ninguna pantalla.
- [ ] Inicio, Sistema, Agentes, Gaming, Multimedia y Deck: sin solapes ni textos cortados. En Inicio, la última fila de «Agentes» se ve entera.
- [ ] Mover, añadir y quitar un widget; cerrar y abrir la app: la disposición se conserva.
- [ ] CPU, GPU, RAM y red coinciden de forma razonable con el Administrador de tareas.
- [ ] Multimedia: con los controles apagados en el PC ningún botón actúa; encendidos y con el permiso «Multimedia», sí, incluida la salida de audio.
- [ ] OBS refleja escena, directo y grabación.
- [ ] Un aviso de sesión aparece en el panel y suena.

## 8. PresentMon y Deck (V16, V20)

PresentMon necesita que el usuario esté en «Usuarios del registro de rendimiento» ([GAMING.md](GAMING.md)).

- [ ] Con un juego a pantalla completa y la página Gaming abierta 10 minutos: «Capturando», con FPS.
- [ ] Al cerrar el juego, `Get-Process PresentMon` deja de mostrarlo en menos de 30 segundos.

Deck: activarlo en `/orvex` y dar a la tablet el permiso «Deck».

- [ ] En Photoshop, Premiere, VS Code, navegador, Discord y juego, cada botón hace lo esperado.
- [ ] Con otra aplicación delante, los botones de una aplicación no actúan.
- [ ] Al apagar el Deck en el PC, la tablet deja de poder usarlo.

## 9. Opcional: aprobaciones de Claude Code (V13, V23)

Solo si se decide usarlas. La puerta sigue siendo la del [modelo de seguridad](SECURITY.md): desactivadas por defecto y con riesgo residual aceptado por el propietario. Usar un repositorio de prueba.

1. `/orvex` › Aprobaciones remotas: activar 1 y 2, instalar el gancho (3) y dar a la tablet el permiso «Aprobaciones».
2. Pedir a Claude Code `git status` y, después, una orden compuesta inocua.

- [ ] La orden se ve entera. «Aprobar una vez» la ejecuta y «Rechazar» la rechaza.
- [ ] Con una orden esperando, apagar «Ofrecer comandos»: desaparece de la tablet y decide el PC.
- [ ] Con una orden esperando, revocar el permiso de la tablet: no puede responder.
- [ ] Codex sigue decidiéndose en el PC.

Si no se van a usar, retirar el gancho y apagar los interruptores.

## 10. Revocación y certificado (V09, V10)

Al final, porque deshacen el emparejamiento.

- [ ] Con el panel abierto por Wi-Fi y sin cable, revocar la tablet en `/orvex`: pierde el acceso al instante. Reiniciar el agente: sigue sin acceso. Emparejar de nuevo.
- [ ] Salir del agente, renombrar `%APPDATA%\ORVEX\wireless-cert.pfx` y abrirlo: la tablet rechaza el certificado nuevo. Salir, borrar el nuevo, restaurar el nombre y abrir: vuelve.

## 11. Vuelta atrás

**Probarla una vez** aunque todo vaya bien (V25). El paquete ZIP trae `Install-Orvex.ps1`, que guarda la versión anterior de ORVEX; `ORVEX-Setup.exe` no la guarda.

| Qué deshacer | Cómo |
| --- | --- |
| Una versión de ORVEX por la anterior de ORVEX | Cerrar ORVEX y `.\Install-Orvex.ps1 -Rollback`. Solo existe si se actualizó antes con ese script y una versión distinta |
| ORVEX por el agente anterior | [IDENTITY.md](IDENTITY.md#volver-al-agente-anterior). Su carpeta sigue intacta |
| La app de la tablet | Abrir la app anterior, que sigue instalada; exige el agente anterior |
| La configuración | Con el agente cerrado, restaurar la carpeta desde `$bak` |
| El firewall | `tools\orvex-wireless-firewall.ps1 -Action Remove`, como administrador |

- [ ] Volver al agente anterior: arranca con su configuración. Cerrarlo, desactivar su inicio automático y volver a abrir ORVEX: conserva la suya y no repite la migración.

## 12. Cierre

Solo con todo lo anterior superado:

1. Desinstalar la app anterior. Es irreversible: borra su emparejamiento.

```powershell
adb uninstall ((adb shell pm list packages | Select-String 'deskpanel') -replace '^package:', '').Trim()
```

2. Conservar `$bak` y la carpeta del agente anterior al menos dos semanas.
3. Anotar los resultados en la matriz, con fecha, commit y SHA-256 de los artefactos.
4. Entonces se puede decidir sobre `main` y la release: [lista de comprobación](INSTALL.md#lista-de-comprobación-antes-de-una-release).
