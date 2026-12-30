<#
.SYNOPSIS
  Tests packaging\orvex\Install-Orvex.ps1 with a stand-in package in a temporary folder. Touches no real install.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$root = Join-Path ([IO.Path]::GetTempPath()) ('orvex-install-test-' + [Guid]::NewGuid().ToString('N'))
$pkg = Join-Path $root 'pkg'
$target = @{ InstallDir = (Join-Path $root 'install'); ProgramsDir = (Join-Path $root 'programs'); StartupDir = (Join-Path $root 'startup') }
New-Item -ItemType Directory -Force -Path $pkg | Out-Null
Copy-Item (Join-Path $repo 'packaging\orvex\Install-Orvex.ps1') $pkg

function Write-Package([string]$agent) {
    Set-Content -LiteralPath (Join-Path $pkg 'PhoneBoxAgent.exe') -Value $agent -NoNewline
    Set-Content -LiteralPath (Join-Path $pkg 'THIRD-PARTY-NOTICES.txt') -Value 'notices'
    Set-Content -LiteralPath (Join-Path $pkg 'LICENSE') -Value 'license'
    Set-Content -LiteralPath (Join-Path $pkg 'config.default.json') -Value '{}'
    $sums = 'PhoneBoxAgent.exe', 'THIRD-PARTY-NOTICES.txt', 'LICENSE', 'config.default.json' |
        ForEach-Object { '{0} *{1}' -f (Get-FileHash -LiteralPath (Join-Path $pkg $_) -Algorithm SHA256).Hash.ToLower(), $_ }
    Set-Content -LiteralPath (Join-Path $pkg 'SHA256SUMS.txt') -Value $sums
}
function Assert([bool]$ok, [string]$what) { if (-not $ok) { throw "FALLO: $what" }; Write-Host "ok: $what" }
$install = Join-Path $pkg 'Install-Orvex.ps1'
$exe = Join-Path $target.InstallDir 'PhoneBoxAgent.exe'
$startupLink = Join-Path $target.StartupDir 'ORVEX.lnk'

try {
    Write-Package 'v1'
    & $install @target
    Assert ((Get-Content $exe -Raw) -eq 'v1') 'install copies the agent'
    Assert (-not (Test-Path $startupLink)) 'autostart is off unless asked'
    Assert ((Get-Content (Join-Path $target.InstallDir 'config.json') -Raw).Trim() -eq '{}') 'a first install gets the default settings'

    $config = Join-Path $target.InstallDir 'config.json'
    Set-Content -LiteralPath $config -Value 'mine'
    Write-Package 'v2'
    & $install @target -Autostart
    Assert ((Get-Content $exe -Raw) -eq 'v2') 'update replaces the agent'
    Assert (Test-Path $startupLink) 'autostart creates the shortcut'
    Assert ((Get-Content $config -Raw).Trim() -eq 'mine') 'update keeps the settings'
    & $install @target -Autostart
    Assert ((Get-Content (Join-Path $target.InstallDir 'PhoneBoxAgent.previous.exe') -Raw) -eq 'v1') 'reinstalling the same version keeps the one to go back to'

    Set-Content -LiteralPath (Join-Path $pkg 'PhoneBoxAgent.exe') -Value 'tampered' -NoNewline
    $refused = $false
    try { & $install @target } catch { $refused = $true }
    Assert ($refused -and (Get-Content $exe -Raw) -eq 'v2') 'a file that does not match its sum is refused and nothing changes'

    & $install @target -Rollback
    Assert ((Get-Content $exe -Raw) -eq 'v1') 'rollback restores the previous agent'

    # an autostart made by the tray menu for this install is not doubled, and goes with the program
    Remove-Item -LiteralPath $startupLink -Force
    $trayLink = Join-Path $target.StartupDir 'PhoneBox.lnk'
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($trayLink); $lnk.TargetPath = $exe; $lnk.Save()
    Write-Package 'v3'
    & $install @target -Autostart
    Assert (-not (Test-Path $startupLink)) 'the tray autostart is not doubled'

    & $install @target -Uninstall
    Assert (-not (Test-Path $exe) -and -not (Test-Path $trayLink)) 'uninstall removes the program and shortcuts'
    Assert (Test-Path $config) 'uninstall keeps the settings'
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host 'test-orvex-install: PASS'
