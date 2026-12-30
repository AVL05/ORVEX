<#
.SYNOPSIS
  Installs, updates or removes the ORVEX agent for the current user. No administrator, no firewall change, nothing downloaded.
.DESCRIPTION
  Run from the unpacked ORVEX package. Every file is checked against SHA256SUMS.txt before anything is written.
  Settings, keys and logs in the install folder are never overwritten or removed. The previous agent is kept as
  PhoneBoxAgent.previous.exe: -Rollback puts it back.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-Orvex.ps1 -Autostart
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-Orvex.ps1 -Uninstall
#>
param(
    [switch]$Autostart,
    [switch]$Uninstall,
    [switch]$Rollback,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'PhoneBoxPilot'),
    [string]$ProgramsDir = [Environment]::GetFolderPath('Programs'),
    [string]$StartupDir = [Environment]::GetFolderPath('Startup')
)
$ErrorActionPreference = 'Stop'
$exeName = 'PhoneBoxAgent.exe'
$exe = Join-Path $InstallDir $exeName
$previous = Join-Path $InstallDir 'PhoneBoxAgent.previous.exe'
$notices = Join-Path $InstallDir 'THIRD-PARTY-NOTICES.txt'
$license = Join-Path $InstallDir 'LICENSE'
$menu = Join-Path $ProgramsDir 'ORVEX.lnk'
$startup = Join-Path $StartupDir 'ORVEX.lnk'

# an agent running from the install folder holds the file; it is the owner's process, so it is never stopped from here
$running = Get-Process PhoneBoxAgent -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { throw "ORVEX está en ejecución desde $InstallDir. Ciérralo (bandeja > Salir) y vuelve a ejecutar este script." }

function New-Shortcut([string]$path) {
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
    $lnk.TargetPath = $exe
    $lnk.Arguments = '--config "{0}"' -f (Join-Path $InstallDir 'config.json')
    $lnk.WorkingDirectory = $InstallDir
    $lnk.Description = 'ORVEX agent'
    $lnk.Save()
}

# the autostart the agent's own tray menu makes: it counts as one when it starts this install
$trayStartup = Join-Path $StartupDir 'PhoneBox.lnk'
$trayStartsThis = (Test-Path -LiteralPath $trayStartup) -and (New-Object -ComObject WScript.Shell).CreateShortcut($trayStartup).TargetPath -eq $exe

if ($Uninstall) {
    if ($trayStartsThis) { Remove-Item -LiteralPath $trayStartup -Force }
    foreach ($file in $menu, $startup, $exe, $previous, $notices, $license) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    Write-Host "ORVEX desinstalado. Se conservan la configuración, las claves y los registros en $InstallDir."
    return
}

if ($Rollback) {
    if (-not (Test-Path -LiteralPath $previous)) { throw "No hay una versión anterior en $InstallDir." }
    Copy-Item -LiteralPath $previous -Destination $exe -Force
    Write-Host 'Restaurada la versión anterior del agente.'
    return
}

$sums = Join-Path $PSScriptRoot 'SHA256SUMS.txt'
if (-not (Test-Path -LiteralPath $sums)) { throw 'Falta SHA256SUMS.txt: ejecuta el script desde el paquete descomprimido.' }
$listed = @{}
foreach ($line in Get-Content -LiteralPath $sums) {
    if ($line -notmatch '^([0-9a-f]{64}) \*([A-Za-z0-9._-]+)$') { throw "Línea no válida en SHA256SUMS.txt: $line" }
    $listed[$Matches[2]] = $Matches[1]
}
foreach ($name in $exeName, 'THIRD-PARTY-NOTICES.txt', 'LICENSE', 'config.default.json') {
    if (-not $listed.ContainsKey($name)) { throw "SHA256SUMS.txt no incluye $name." }
    $hash = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name) -Algorithm SHA256).Hash.ToLower()
    if ($hash -ne $listed[$name]) { throw "$name no coincide con SHA256SUMS.txt: paquete alterado o incompleto." }
}

New-Item -ItemType Directory -Force -Path $InstallDir, $ProgramsDir | Out-Null
# reinstalling the version already there must not replace the one a rollback would restore
if ((Test-Path -LiteralPath $exe) -and (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLower() -ne $listed[$exeName]) {
    Copy-Item -LiteralPath $exe -Destination $previous -Force
}
foreach ($name in $exeName, 'THIRD-PARTY-NOTICES.txt', 'LICENSE') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $InstallDir $name) -Force
}
# the shortcuts name this config, so a first install needs one; an existing one is never touched
$config = Join-Path $InstallDir 'config.json'
if (-not (Test-Path -LiteralPath $config)) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'config.default.json') -Destination $config }
New-Shortcut $menu
if ($Autostart -and -not $trayStartsThis) {
    New-Item -ItemType Directory -Force -Path $StartupDir | Out-Null
    New-Shortcut $startup
} elseif (Test-Path -LiteralPath $startup) {
    New-Shortcut $startup # an autostart chosen before stays, pointing at this install
}
Write-Host "ORVEX instalado en $InstallDir. Ábrelo desde el menú Inicio."
