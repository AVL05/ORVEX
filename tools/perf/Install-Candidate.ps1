# OWNER-RUN. Installs a test APK and replaces the installed agent in place (the firewall rule, autostart and PresentMon
# are tied to that path); -Rollback returns to the saved APK, settings and agent. See docs/custom/VALIDATION-1.0.md.
param(
    [Parameter(Mandatory)][string]$ArtifactDir,
    [string]$Serial,
    [switch]$Rollback
)
$ErrorActionPreference = 'Stop'
$package = 'net.oxog.phonebox.deskpanel'
$pilotDir = Join-Path $env:LOCALAPPDATA 'PhoneBoxPilot'
$config = Join-Path $pilotDir 'config.json'
$installed = Join-Path $pilotDir 'PhoneBoxAgent.exe'
$candidate = Join-Path $ArtifactDir 'agent\PhoneBoxAgent.exe'
$backup = Join-Path $ArtifactDir 'rollback\config.json.before'
$previous = 'rollback/PhoneBoxAgent.installed-7102f233.exe'
function Test-Hash([string]$relative) {
    $line = Get-Content (Join-Path $ArtifactDir 'SHA256.txt') | Where-Object { $_ -match [regex]::Escape("*$relative") + '$' }
    if (-not $line) { throw "No recorded hash for $relative" }
    if ((Get-FileHash (Join-Path $ArtifactDir $relative) -Algorithm SHA256).Hash.ToLower() -ne ($line -split ' ')[0]) { throw "Hash mismatch: $relative" }
}
if (-not $Serial) {
    $devices = @(adb devices | Select-String '^(\S+)\s+device$' | ForEach-Object { $_.Matches[0].Groups[1].Value })
    if ($devices.Count -ne 1) { throw "Expected exactly one device, found $($devices.Count): pass -Serial" }
    $Serial = $devices[0]
}
$model = (adb -s $Serial shell getprop ro.product.model).Trim()
if ($model -ne 'SM-T580') { throw "Unexpected device model: $model" }
if (@(Get-Process PhoneBoxAgent -ErrorAction SilentlyContinue).Count) { throw 'An agent is running: quit it from its tray icon first' }

if ($Rollback) {
    Test-Hash 'rollback/installed-0.10.14.apk'
    Test-Hash $previous
    adb -s $Serial install -r (Join-Path $ArtifactDir 'rollback\installed-0.10.14.apk')
    if ($LASTEXITCODE) { throw 'APK rollback failed' }
    Copy-Item (Join-Path $ArtifactDir $previous) $installed -Force
    if (Test-Path $backup) { Copy-Item $backup $config -Force }
    Start-Process $installed -ArgumentList '--config', "`"$config`""
    Write-Host 'Rolled back: previous APK, agent and settings restored, agent started.'
    return
}

Test-Hash 'agent/PhoneBoxAgent.exe'
Test-Hash 'apk/app-debug.apk'
Test-Hash $previous
# never overwrite a binary that has no verified copy
$known = @((Get-FileHash (Join-Path $ArtifactDir $previous)).Hash, (Get-FileHash $candidate).Hash)
if ((Get-FileHash $installed).Hash -notin $known) { throw 'The installed agent is neither the saved copy nor this candidate: save it first' }
# Checks one switch without printing the file: remote approvals must stay off during this phase.
if ((Get-Content $config -Raw) -match '"remoteApprovals(Usb)?"\s*:\s*true') { throw 'Remote approvals are enabled in your settings: turn them off first' }
if (-not (Test-Path $backup)) { Copy-Item $config $backup }
adb -s $Serial install -r (Join-Path $ArtifactDir 'apk\app-debug.apk')
if ($LASTEXITCODE) { throw 'APK install failed; nothing else was changed' }
Copy-Item $candidate $installed -Force
$p = Start-Process $installed -ArgumentList '--config', "`"$config`"" -PassThru
Start-Sleep -Seconds 5
if ($p.HasExited) { throw "Candidate agent exited with code $($p.ExitCode): run again with -Rollback" }
Write-Host "Candidate agent running (PID $($p.Id)). Open the panel app on the tablet."
