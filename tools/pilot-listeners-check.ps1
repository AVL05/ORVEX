# Pilot profile listener check (docs/custom/SECURITY.md). Read-only; needs no administrator.
# Verifies ONE exact process (the candidate agent), never "any process with that name":
#   - the process exists (and, with -ExecutablePath, is that exact file);
#   - it has exactly two TCP listeners, both on 127.0.0.1: the local port (-LocalPort, 8765 by default) and the USB
#     tunnel's port (any other loopback port);
#   - it has no other listener of any kind (no 0.0.0.0, no ::, no other address) and none on the LAN port (-LanPort, 8766).
# Missing or ambiguous evidence is a failure. Exit code 0 only when every check passes; 1 on any failure.
# Usage: powershell -File tools/pilot-listeners-check.ps1 -ProcessId <pid> [-ExecutablePath <exe>] [-LocalPort 8765] [-LanPort 8766]
# -ListenersJson is for the automated tests only: a JSON array of {LocalAddress, LocalPort} used instead of the system's table.
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [string]$ExecutablePath,
    [int]$LocalPort = 8765,
    [int]$LanPort = 8766,
    [string]$ListenersJson
)
$ErrorActionPreference = 'Stop'
function Fail([string]$message) { [Console]::Error.WriteLine("FAIL: $message"); exit 1 }

try {
    $proc = Get-Process -Id $ProcessId -ErrorAction Stop
} catch { Fail "no process with id $ProcessId" }
if ($ExecutablePath) {
    $actual = $null
    try { $actual = $proc.Path } catch { }
    if (-not $actual) { Fail "cannot read the executable path of process $ProcessId (evidence missing)" }
    if ([System.IO.Path]::GetFullPath($actual) -ne [System.IO.Path]::GetFullPath($ExecutablePath)) { Fail "process $ProcessId runs '$actual', not the candidate '$ExecutablePath'" }
}

if ($ListenersJson) {
    $listeners = @(ConvertFrom-Json -InputObject $ListenersJson | ForEach-Object { $_ })
} else {
    try { $listeners = @(Get-NetTCPConnection -State Listen -OwningProcess $ProcessId -ErrorAction Stop) }
    catch { $listeners = @() }
}
if ($listeners.Count -eq 0) { Fail "process $ProcessId has no TCP listener (evidence missing: the agent may not be up yet)" }

$rows = $listeners | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" } | Sort-Object
Write-Host "Listeners of process ${ProcessId}: $($rows -join ', ')"

$unexpected = @($listeners | Where-Object { $_.LocalAddress -ne '127.0.0.1' })
if ($unexpected.Count -gt 0) { Fail "listener(s) not on 127.0.0.1: $(($unexpected | ForEach-Object { "$($_.LocalAddress):$($_.LocalPort)" }) -join ', ')" }
if (@($listeners | Where-Object { [int]$_.LocalPort -eq $LanPort }).Count -gt 0) { Fail "the LAN/Wi-Fi port $LanPort is listening" }
$local = @($listeners | Where-Object { [int]$_.LocalPort -eq $LocalPort })
if ($local.Count -ne 1) { Fail "expected exactly one loopback listener on the local port $LocalPort, found $($local.Count)" }
$others = @($listeners | Where-Object { [int]$_.LocalPort -ne $LocalPort })
if ($others.Count -ne 1) { Fail "expected exactly one other loopback listener (the USB tunnel), found $($others.Count)" }
Write-Host "OK: process $ProcessId listens only on 127.0.0.1:$LocalPort and the USB tunnel 127.0.0.1:$($others[0].LocalPort); LAN port $LanPort is closed"
exit 0
