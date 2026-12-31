<#
.SYNOPSIS
  End to end: a previous install, ORVEX-Setup.exe over it, the first start, a restart, a reset and the uninstall.
.DESCRIPTION
  It writes to the real per-user folders and starts the real agent, so it only runs on a disposable CI runner.
  Synthetic data only.
#>
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Solo en un runner desechable de GitHub Actions: escribe en las carpetas reales del usuario.' }

$old = Join-Path $env:LOCALAPPDATA 'PhoneBoxPilot'
$app = Join-Path $env:LOCALAPPDATA 'ORVEX'
$settings = Join-Path $env:APPDATA 'ORVEX'
$startup = [Environment]::GetFolderPath('Startup')
$exe = Join-Path $app 'ORVEX.exe'
$marker = Join-Path $app 'migrated-from-previous.txt'
foreach ($path in $old, $settings, $app, (Join-Path $env:APPDATA 'PhoneBox'), (Join-Path $startup 'ORVEX.lnk')) {
    if (Test-Path $path) { throw "$path ya existe: el runner no está limpio." }
}

function Assert([bool]$ok, [string]$what) { if (-not $ok) { throw "FALLO: $what" }; Write-Host "ok: $what" }
function Agents { @(Get-Process ORVEX -ErrorAction SilentlyContinue) }
function Wait-Until([scriptblock]$ready, [string]$what, [int]$seconds = 60) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { if (& $ready) { return }; Start-Sleep -Milliseconds 500 }
    throw "FALLO: tiempo agotado esperando $what"
}
function Up { try { $null = Invoke-RestMethod 'http://127.0.0.1:8765/api/info' -TimeoutSec 2; $true } catch { $false } }
function Stop-Agents { Agents | ForEach-Object { Stop-Process -Id $_.Id -Force }; Wait-Until { -not (Agents).Count } 'the agent to stop' }
function Snapshot([string]$dir) {
    (Get-ChildItem $dir -Recurse -File | Sort-Object FullName | ForEach-Object { '{0} {1}' -f (Get-FileHash $_.FullName).Hash, $_.FullName }) -join "`n"
}

# the previous install: settings, a tunnel port, a certificate the agent can load, data, and a program that must not travel
New-Item -ItemType Directory -Force -Path (Join-Path $old 'icons'), $startup | Out-Null
$config = '{"deviceSerial":"__no_device__","updates":{"auto":false},"pilotControls":{"startAdbServer":false}}'
Set-Content (Join-Path $old 'config.json') $config -Encoding ascii
Set-Content (Join-Path $old 'usb-port.txt') '51515' -Encoding ascii
Set-Content (Join-Path $old 'data.json') '{}' -Encoding ascii
Set-Content (Join-Path $old 'wireless-devices.dat') 'paired tablets of the previous app'
Set-Content (Join-Path $old 'icons\a.png') 'icon'
Set-Content (Join-Path $old 'PhoneBoxAgent.exe') 'previous program'
$rsa = [Security.Cryptography.RSA]::Create(2048)
$request = New-Object Security.Cryptography.X509Certificates.CertificateRequest('CN=migration test', $rsa, 'SHA256', [Security.Cryptography.RSASignaturePadding]::Pkcs1)
$cert = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(1))
[IO.File]::WriteAllBytes((Join-Path $old 'lan-cert.pfx'), $cert.Export('Pfx'))
$lnk = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $startup 'PhoneBox.lnk'))
$lnk.TargetPath = Join-Path $old 'PhoneBoxAgent.exe'; $lnk.Save()
$before = Snapshot $old

try {
    $p = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
    Assert ($p.ExitCode -eq 0 -and (Test-Path $exe)) 'the installer installs over a previous install'
    Assert ((Test-Path (Join-Path $startup 'ORVEX.lnk')) -and -not (Test-Path (Join-Path $startup 'PhoneBox.lnk'))) 'its autostart is replaced, not doubled'
    Assert (-not (Test-Path $settings)) 'the installer writes no settings'

    # the previous agent is running (its lock is held): the new one says so and writes nothing
    $lock = New-Object Threading.Mutex($false, 'Local\PhoneBox.Agent')
    Assert ($lock.WaitOne(0)) 'the test holds the previous agent''s lock'
    $blocked = Start-Process $exe -PassThru
    Start-Sleep -Seconds 10
    Assert (-not (Test-Path $settings) -and -not (Up)) 'a running previous agent stops the migration'
    Assert ((Get-Content (Join-Path $app 'agent.log') -Raw) -match 'migration Blocked') 'and says that this is why'
    if (-not $blocked.HasExited) { Stop-Process -Id $blocked.Id -Force; $blocked.WaitForExit() }
    $lock.ReleaseMutex(); $lock.Dispose()

    $first = Start-Process $exe -PassThru
    Wait-Until { Up } 'the migrated agent'
    foreach ($name in 'config.json', 'usb-port.txt', 'lan-cert.pfx', 'data.json', 'icons\a.png') {
        Assert (Test-Path (Join-Path $settings $name)) "migrated $name"
    }
    Assert ((Get-FileHash (Join-Path $settings 'lan-cert.pfx')).Hash -eq (Get-FileHash (Join-Path $old 'lan-cert.pfx')).Hash) 'the certificate is the same'
    Assert (-not (Test-Path (Join-Path $settings 'wireless-devices.dat'))) 'no tablet of the previous app keeps its access'
    Assert ((Get-Content (Join-Path $settings 'usb-port.txt') -Raw).Trim() -eq '51515') 'the tunnel port is kept'
    Assert (-not (Test-Path (Join-Path $settings 'PhoneBoxAgent.exe'))) 'no program is migrated'
    Assert ((Test-Path $marker) -and (Get-Content (Join-Path $app 'agent.log') -Raw) -match 'migration Migrated') 'the migration is recorded'
    Assert ((Snapshot $old) -eq $before) 'the originals are untouched'

    $second = Start-Process $exe -PassThru
    Assert ($second.WaitForExit(30000)) 'a second start leaves'
    Assert ((Agents).Count -eq 1) 'one agent runs'

    $null = Invoke-RestMethod 'http://127.0.0.1:8765/api/restart' -Method Post -TimeoutSec 10
    Wait-Until { $now = Agents; $now.Count -eq 1 -and $now[0].Id -ne $first.Id } 'the restarted agent'
    Wait-Until { Up } 'the restarted agent to answer'
    Assert $true 'a restart from settings comes back'
    Stop-Agents

    Remove-Item $settings -Recurse -Force
    $null = Start-Process $exe -PassThru
    Wait-Until { Up } 'the reset agent'
    Assert (-not (Test-Path (Join-Path $settings 'icons\a.png'))) 'emptying the settings does not import the previous install again'
    Stop-Agents

    # the uninstaller refuses while the program file is held (its test for a running agent): a killed process lets go late
    try {
        Wait-Until { try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'None').Close(); $true } catch { $script:held = $_.Exception.Message; $false } } 'the program file to be free'
    } catch {
        Write-Host $script:held
        Get-CimInstance Win32_Process | Where-Object { "$($_.ExecutablePath) $($_.CommandLine)" -like "*$app*" } | Format-List ProcessId, ParentProcessId, Name, CommandLine
        throw
    }
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $startup 'ORVEX.lnk'))
    $link.Arguments = '--config "C:\mine\config.json"'; $link.Save()
    $p = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $startup 'ORVEX.lnk'))
    Assert ($p.ExitCode -eq 0 -and $link.TargetPath -eq $exe -and $link.Arguments -eq '--config "C:\mine\config.json"') 'an update keeps the arguments of the autostart'

    $log = Join-Path ([IO.Path]::GetTempPath()) 'orvex-uninstall.log'
    $p = Start-Process (Join-Path $app 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', "/LOG=$log" -PassThru -Wait
    # the uninstaller hands over to a copy of itself and returns: wait for what it removes, not for a fixed time
    try {
        Wait-Until { -not (Test-Path $exe) } 'uninstall to remove the program'
        Wait-Until { -not (Test-Path (Join-Path $startup 'ORVEX.lnk')) } 'uninstall to remove the autostart'
    } catch { if (Test-Path $log) { Get-Content $log -Tail 60 }; throw }
    Assert $true 'uninstall removes the program and its autostart'
    Assert ((Test-Path (Join-Path $settings 'config.json')) -and (Snapshot $old) -eq $before) 'uninstall keeps the settings and the previous install'
} finally {
    Agents | ForEach-Object { Stop-Process -Id $_.Id -Force }
    if (Test-Path (Join-Path $app 'agent.log')) { Write-Host '--- agent.log'; Get-Content (Join-Path $app 'agent.log') -Tail 40 }
}
Write-Host 'test-orvex-migration: PASS'
