<#
.SYNOPSIS
  Tests packaging\orvex\Install-Orvex.ps1 with a stand-in package in a temporary folder. Touches no real install.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('orvex-install-test-' + [Guid]::NewGuid().ToString('N'))
$pkg = Join-Path $root 'pkg'
$target = @{ InstallDir = (Join-Path $root 'install'); ProgramsDir = (Join-Path $root 'programs'); StartupDir = (Join-Path $root 'startup'); LegacyProcess = 'orvex-test-no-such-process' }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null
Copy-Item (Join-Path $repo 'packaging\orvex\Install-Orvex.ps1') $pkg

function Write-Package([string]$agent) {
    Set-Content -LiteralPath (Join-Path $pkg 'ORVEX.exe') -Value $agent -NoNewline
    Set-Content -LiteralPath (Join-Path $pkg 'THIRD-PARTY-NOTICES.txt') -Value 'notices'
    Set-Content -LiteralPath (Join-Path $pkg 'LICENSE') -Value 'license'
    $sums = 'ORVEX.exe', 'THIRD-PARTY-NOTICES.txt', 'LICENSE' |
        ForEach-Object { '{0} *{1}' -f (Get-FileHash -LiteralPath (Join-Path $pkg $_) -Algorithm SHA256).Hash.ToLower(), $_ }
    Set-Content -LiteralPath (Join-Path $pkg 'SHA256SUMS.txt') -Value $sums
}
function Assert([bool]$ok, [string]$what) { if (-not $ok) { throw "FALLO: $what" }; Write-Host "ok: $what" }
$install = Join-Path $pkg 'Install-Orvex.ps1'
$exe = Join-Path $target.InstallDir 'ORVEX.exe'
$startupLink = Join-Path $target.StartupDir 'ORVEX.lnk'

try {
    Write-Package 'v1'
    & $install @target
    Assert ((Get-Content $exe -Raw) -eq 'v1') 'install copies the agent'
    Assert (-not (Test-Path $startupLink)) 'autostart is off unless asked'
    Assert (-not (Test-Path (Join-Path $target.InstallDir 'config.json'))) 'the installer writes no settings: the agent creates or migrates them'

    $config = Join-Path $target.InstallDir 'agent.log'
    Set-Content -LiteralPath $config -Value 'mine'
    Write-Package 'v2'
    & $install @target -Autostart
    Assert ((Get-Content $exe -Raw) -eq 'v2') 'update replaces the agent'
    Assert (Test-Path $startupLink) 'autostart creates the shortcut'
    Assert ((Get-Content $config -Raw).Trim() -eq 'mine') 'update keeps the files of the agent'
    & $install @target -Autostart
    Assert ((Get-Content (Join-Path $target.InstallDir 'ORVEX.previous.exe') -Raw) -eq 'v1') 'reinstalling the same version keeps the one to go back to'

    Set-Content -LiteralPath (Join-Path $pkg 'ORVEX.exe') -Value 'tampered' -NoNewline
    $refused = $false
    try { & $install @target } catch { $refused = $true }
    Assert ($refused -and (Get-Content $exe -Raw) -eq 'v2') 'a file that does not match its sum is refused and nothing changes'

    & $install @target -Rollback
    Assert ((Get-Content $exe -Raw) -eq 'v1') 'rollback restores the previous agent'

    # the previous agent's autostart is replaced by ours, keeping the choice; its folder is not this script's to touch
    Remove-Item -LiteralPath $startupLink -Force
    $legacyLink = Join-Path $target.StartupDir 'PhoneBox.lnk'
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($legacyLink); $lnk.TargetPath = Join-Path $root 'old\PhoneBoxAgent.exe'; $lnk.Save()
    Write-Package 'v3'
    & $install @target
    Assert ((Test-Path $startupLink) -and -not (Test-Path $legacyLink)) 'the previous autostart is replaced, not doubled'

    # the pilot's own case: the earlier installer's ORVEX.lnk, starting the previous agent with its --config
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($startupLink); $lnk.TargetPath = Join-Path $root 'old\PhoneBoxAgent.exe'
    $lnk.Arguments = '--config "C:\old\config.json"'; $lnk.Save()
    & $install @target
    $now = (New-Object -ComObject WScript.Shell).CreateShortcut($startupLink)
    Assert ($now.TargetPath -eq $exe -and -not $now.Arguments) 'an autostart of the previous agent is repointed, without its --config'
    $now.Arguments = '--config "C:\mine\config.json"'; $now.Save()
    & $install @target
    $kept = (New-Object -ComObject WScript.Shell).CreateShortcut($startupLink)
    Assert ($kept.TargetPath -eq $exe -and $kept.Arguments -eq '--config "C:\mine\config.json"') 'an update keeps the arguments of our own autostart'
    Assert (-not (Get-ChildItem $target.InstallDir -Filter '*.new')) 'no half-copied file is left'

    Write-Package 'v4'
    $running = $target.Clone(); $running.LegacyProcess = (Get-Process -Id $PID).ProcessName
    $refused = $false
    try { & $install @running } catch { $refused = $true }
    Assert ($refused -and (Get-Content $exe -Raw) -eq 'v3') 'a running previous agent stops the install'

    & $install @target -Uninstall
    Assert (-not (Test-Path $exe) -and -not (Test-Path $startupLink)) 'uninstall removes the program and shortcuts'
    Assert (Test-Path $config) 'uninstall keeps the files of the agent'
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host 'test-orvex-install: PASS'
