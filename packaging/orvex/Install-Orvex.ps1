<#
.SYNOPSIS
  Installs, updates or removes the ORVEX agent for the current user. No administrator, no firewall change, nothing downloaded.
.DESCRIPTION
  Run from the unpacked ORVEX package. Every file is checked against SHA256SUMS.txt before anything is written.
  The agent keeps its settings and keys in %APPDATA%\ORVEX, which this script never touches; on first start it copies there
  what an earlier install left (docs/custom/IDENTITY.md). The previous agent is kept as ORVEX.previous.exe: -Rollback puts it back.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-Orvex.ps1 -Autostart
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\Install-Orvex.ps1 -Uninstall
#>
param(
    [switch]$Autostart,
    [switch]$Uninstall,
    [switch]$Rollback,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'ORVEX'),
    [string]$ProgramsDir = [Environment]::GetFolderPath('Programs'),
    [string]$StartupDir = [Environment]::GetFolderPath('Startup'),
    [string]$LegacyProcess = 'PhoneBoxAgent' # the agent's name before ORVEX; a parameter so that the test can choose it
)
$ErrorActionPreference = 'Stop'
$exeName = 'ORVEX.exe'
$exe = Join-Path $InstallDir $exeName
$previous = Join-Path $InstallDir 'ORVEX.previous.exe'
$notices = Join-Path $InstallDir 'THIRD-PARTY-NOTICES.txt'
$license = Join-Path $InstallDir 'LICENSE'
$menu = Join-Path $ProgramsDir 'ORVEX.lnk'
$startup = Join-Path $StartupDir 'ORVEX.lnk'

# an agent running from the install folder holds the file; it is the owner's process, so it is never stopped from here
$running = Get-Process ORVEX -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { throw "ORVEX está en ejecución desde $InstallDir. Ciérralo (bandeja > Salir) y vuelve a ejecutar este script." }

# whole or not at all: an interrupted copy must never leave a cut program in place, or become the one to roll back to
function Install-File([string]$from, [string]$to, [string]$sum = '') {
    $new = "$to.new"
    Copy-Item -LiteralPath $from -Destination $new -Force
    # what is put in place is the copy, so the copy is what must match
    if ($sum -and (Get-FileHash -LiteralPath $new -Algorithm SHA256).Hash.ToLower() -ne $sum) {
        Remove-Item -LiteralPath $new -Force
        throw "$(Split-Path $to -Leaf) no coincide con SHA256SUMS.txt al copiarlo: paquete alterado."
    }
    if (Test-Path -LiteralPath $to) { [IO.File]::Replace($new, $to, [NullString]::Value) }
    else { Move-Item -LiteralPath $new -Destination $to }
}

function Get-Target([string]$path) { if (Test-Path -LiteralPath $path) { (New-Object -ComObject WScript.Shell).CreateShortcut($path).TargetPath } }

function New-Shortcut([string]$path, [string]$arguments = '') {
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
    $lnk.TargetPath = $exe
    $lnk.Arguments = $arguments
    $lnk.WorkingDirectory = $InstallDir
    $lnk.Description = 'ORVEX agent'
    $lnk.Save()
}

if ($Uninstall) {
    # the autostart goes only when it starts this install (this script and the tray menu make the same shortcut)
    if ((Get-Target $startup) -eq $exe) { Remove-Item -LiteralPath $startup -Force }
    foreach ($file in $menu, $exe, $previous, $notices, $license) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }
    Write-Host "ORVEX desinstalado. Se conservan la configuración y las claves en %APPDATA%\ORVEX y los registros en $InstallDir."
    return
}

if ($Rollback) {
    if (-not (Test-Path -LiteralPath $previous)) { throw "No hay una versión anterior en $InstallDir." }
    Install-File $previous $exe
    Write-Host 'Restaurada la versión anterior del agente.'
    return
}

# two agents would fight over the same port and tablet
if (Get-Process $LegacyProcess -ErrorAction SilentlyContinue) { throw "El agente anterior sigue en ejecución. Ciérralo (bandeja > Salir) y vuelve a ejecutar este script." }

$sums = Join-Path $PSScriptRoot 'SHA256SUMS.txt'
if (-not (Test-Path -LiteralPath $sums)) { throw 'Falta SHA256SUMS.txt: ejecuta el script desde el paquete descomprimido.' }
$listed = @{}
foreach ($line in Get-Content -LiteralPath $sums) {
    if ($line -notmatch '^([0-9a-f]{64}) \*([A-Za-z0-9._-]+)$') { throw "Línea no válida en SHA256SUMS.txt: $line" }
    $listed[$Matches[2]] = $Matches[1]
}
foreach ($name in $exeName, 'THIRD-PARTY-NOTICES.txt', 'LICENSE') {
    if (-not $listed.ContainsKey($name)) { throw "SHA256SUMS.txt no incluye $name." }
    $hash = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name) -Algorithm SHA256).Hash.ToLower()
    if ($hash -ne $listed[$name]) { throw "$name no coincide con SHA256SUMS.txt: paquete alterado o incompleto." }
}

New-Item -ItemType Directory -Force -Path $InstallDir, $ProgramsDir | Out-Null
# reinstalling the version already there must not replace the one a rollback would restore
if ((Test-Path -LiteralPath $exe) -and (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLower() -ne $listed[$exeName]) {
    Install-File $exe $previous
}
foreach ($name in $exeName, 'THIRD-PARTY-NOTICES.txt', 'LICENSE') {
    Install-File (Join-Path $PSScriptRoot $name) (Join-Path $InstallDir $name) $listed[$name]
}
New-Shortcut $menu
# an autostart chosen before stays, also one that started the previous agent: that one is replaced, never left beside ours
$legacyStartup = Join-Path $StartupDir 'PhoneBox.lnk'
$legacyLinks = @($legacyStartup, $startup | Where-Object { (Get-Target $_) -like '*\PhoneBoxAgent.exe' })
if ($Autostart -or $legacyLinks.Count -or (Test-Path -LiteralPath $startup)) {
    New-Item -ItemType Directory -Force -Path $StartupDir | Out-Null
    # the tray menu's own shortcut may carry --config: an update keeps it
    $arguments = if ((Get-Target $startup) -eq $exe) { (New-Object -ComObject WScript.Shell).CreateShortcut($startup).Arguments } else { '' }
    New-Shortcut $startup $arguments
}
if ($legacyLinks -contains $legacyStartup) { Remove-Item -LiteralPath $legacyStartup -Force }
Write-Host "ORVEX instalado en $InstallDir. Ábrelo desde el menú Inicio."
