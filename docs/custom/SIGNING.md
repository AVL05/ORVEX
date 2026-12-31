# Firma y distribución

Procedimiento definitivo. Ninguna clave está creada todavía: la crea el propietario en su PC. El repositorio, la CI y los agentes nunca la ven.

## Android

Android identifica al autor de una app por su clave. **Si se pierde, ninguna instalación podrá actualizarse**; si se filtra, otro puede firmar actualizaciones válidas. No hay forma de sustituirla en las tablets ya instaladas con la firma actual del proyecto.

### 1. Crear la clave (una sola vez)

1. En el gestor de contraseñas, generar una contraseña única de 20 caracteres o más, solo letras y números, y guardarla antes de seguir.
2. Con `JAVA_HOME` apuntando al JDK 17:

```powershell
powershell -ExecutionPolicy Bypass -File tools\new-android-release-key.ps1
```

Crea `%USERPROFILE%\.orvex\orvex-release.jks` (PKCS#12, RSA de 4096 bits, unos 27 años). `keytool` pide la contraseña; el script no la guarda ni sobrescribe una clave existente.

3. Anotar en el gestor la huella SHA-256 del certificado. Es pública y sirve para reconocer la clave:

```powershell
& "$env:JAVA_HOME\bin\keytool.exe" -list -v -keystore "$env:USERPROFILE\.orvex\orvex-release.jks" -alias orvex
```

### 2. Guardarla

| Copia | Dónde | Contraseña |
| --- | --- | --- |
| De trabajo | `%USERPROFILE%\.orvex\`, fuera del repositorio y de carpetas sincronizadas; disco con BitLocker | Gestor de contraseñas |
| De recuperación 1 | Soporte externo cifrado, desconectado | Gestor de contraseñas, nunca en el mismo soporte |
| De recuperación 2 | Adjunto cifrado del gestor, u otro soporte en otro lugar | Accesible sin este PC |

No guardar la clave ni la contraseña en Git, en secretos de GitHub, en `gradle.properties`, en correo ni en un chat. `.gitignore` y `tools/check-secrets.py` son la última barrera, no el procedimiento.

### 3. Comprobar la recuperación

Antes de instalar la primera APK firmada, y una vez al año: copiar el `.jks` desde la copia de recuperación a una carpeta temporal, ejecutar el `keytool -list` anterior sobre él y comparar la huella con la anotada. Después, borrar la copia temporal. Una copia sin comprobar no cuenta como copia.

### 4. Compilar y firmar

Desde un árbol limpio en el commit validado por la CI:

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-android-release.ps1 -OutDir $env:USERPROFILE\ORVEX-release
```

Pide la contraseña, la pasa a Gradle solo por el entorno del proceso y la retira al terminar. Usa `--no-daemon`, así que no queda un proceso con ella. Genera `ORVEX-<versión>.apk` y muestra la huella del certificado y el SHA-256 del fichero.

**No instalar ni distribuir** la APK si «Signer #1 certificate SHA-256 digest» no es la huella anotada.

### Si algo falla

- **Clave perdida:** nueva clave, desinstalar la app, instalar y emparejar de nuevo. No hay otra vía.
- **Clave filtrada:** dejar de distribuir con ella, crear otra y reinstalar como en el caso anterior.

## Windows

`ORVEX.exe` y `ORVEX-Setup.exe` se distribuyen **sin firma Authenticode**: hacerlo exige un certificado o servicio de pago y no se contrata ninguno.

- SmartScreen puede mostrar «Windows protegió su PC», sobre todo en ficheros descargados. Se continúa con **Más información › Ejecutar de todas formas**, solo después de comprobar el SHA-256.
- El editor aparece como «Editor desconocido». La reputación de SmartScreen de un fichero sin firmar va ligada a su hash, así que cada versión empieza de cero.
- **Control inteligente de aplicaciones**, si está activo en Windows 11, puede bloquear el programa sin opción de continuar. ORVEX no pide desactivarlo.
- Un antivirus puede analizar o retener el instalador. No hay que añadir exclusiones: comprobar el hash y la procedencia.
- `SHA256SUMS.txt` detecta un paquete dañado o incompleto. **No autentica al autor**: quien pueda cambiar el paquete puede cambiar las sumas. La procedencia es la ejecución de CI del repositorio en el commit exacto.
- Un certificado autofirmado no mejora SmartScreen y obliga a instalar una raíz de confianza: descartado.

La actualización automática sigue desactivada y sin repositorio de confianza mientras no haya releases firmadas.
