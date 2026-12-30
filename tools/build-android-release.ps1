<#
.SYNOPSIS
  Builds the signed, minimal-privilege ORVEX APK with your release key and checks its signature.
#>
param(
    [Parameter(Mandatory)][string]$OutDir,
    [string]$KeyStore = (Join-Path $env:USERPROFILE '.orvex\orvex-release.jks'),
    [string]$Alias = 'orvex'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
if (-not (Test-Path -LiteralPath $KeyStore)) { throw "No existe $KeyStore. Créala con tools\new-android-release-key.ps1." }
$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path $env:LOCALAPPDATA 'Android\Sdk' }
$signer = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object Name | Select-Object -Last 1 | ForEach-Object { Join-Path $_.FullName 'apksigner.bat' }
$secret = Read-Host 'Contraseña de la clave' -AsSecureString
$plain = (New-Object Net.NetworkCredential('', $secret)).Password
$version = [regex]::Match((Get-Content (Join-Path $repo 'android\app\build.gradle.kts') -Raw), 'versionName = "([^"]+)"').Groups[1].Value
try {
    $env:PHONEBOX_STORE_FILE = $KeyStore
    $env:PHONEBOX_KEY_ALIAS = $Alias
    $env:PHONEBOX_STORE_PASSWORD = $plain
    $env:PHONEBOX_KEY_PASSWORD = $plain
    Push-Location (Join-Path $repo 'android')
    try { & .\gradlew.bat --no-daemon -q assembleRelease; if ($LASTEXITCODE) { throw "Gradle falló ($LASTEXITCODE)" } } finally { Pop-Location }
} finally {
    Remove-Item Env:PHONEBOX_STORE_FILE, Env:PHONEBOX_KEY_ALIAS, Env:PHONEBOX_STORE_PASSWORD, Env:PHONEBOX_KEY_PASSWORD -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$apk = Join-Path $OutDir "ORVEX-$version.apk"
Copy-Item (Join-Path $repo 'android\app\build\outputs\apk\release\app-release.apk') $apk -Force
& $signer verify --print-certs $apk
if ($LASTEXITCODE) { throw 'La firma del APK no se verifica.' }
'{0} *{1}' -f (Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToLower(), (Split-Path $apk -Leaf)
