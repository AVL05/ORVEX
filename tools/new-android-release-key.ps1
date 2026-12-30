<#
.SYNOPSIS
  Creates the Android release signing key of ORVEX. Run it once, yourself: keytool asks for the password, nothing stores it.
.DESCRIPTION
  Keep the .jks and its password backed up outside this repository. Losing them means installed copies can never be updated.
#>
param([string]$Path = (Join-Path $env:USERPROFILE '.orvex\orvex-release.jks'), [string]$Alias = 'orvex')
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Path) { throw "$Path ya existe: no se sobrescribe una clave." }
$keytool = if ($env:JAVA_HOME) { Join-Path $env:JAVA_HOME 'bin\keytool.exe' } else { 'keytool' }
New-Item -ItemType Directory -Force -Path (Split-Path $Path) | Out-Null
& $keytool -genkeypair -keystore $Path -alias $Alias -keyalg RSA -keysize 4096 -validity 10000 -storetype PKCS12 -dname 'CN=ORVEX, O=AVL05'
if ($LASTEXITCODE) { throw "keytool falló ($LASTEXITCODE)" }
Write-Host "Clave creada en $Path. Haz una copia de seguridad."
