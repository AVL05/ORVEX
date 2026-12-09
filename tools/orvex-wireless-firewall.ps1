<#
.SYNOPSIS
  Adds, shows or removes the two ORVEX-specific Windows Firewall inbound rules of the wireless transport (Phase 11).
.DESCRIPTION
  Needs an elevated PowerShell for Add and Remove (the ORVEX agent itself never runs elevated). Nothing here touches other
  rules, the firewall's on/off state, or the network profile of any connection.
  Rules created (both inbound, allow, Private profile only, remote scope LocalSubnet, bound to the ORVEX executable):
    "ORVEX Wireless"       TCP <Port>  (default 8767)  the HTTPS listener
    "ORVEX Wireless mDNS"  UDP 5353                    answers to DNS-SD questions for _orvex._tcp
  Remove deletes exactly those two rules by name. Show prints them (no administrator needed).
.EXAMPLE
  powershell -File tools\orvex-wireless-firewall.ps1 -Action Show
  powershell -File tools\orvex-wireless-firewall.ps1 -Action Add -ProgramPath "C:\Users\me\AppData\Local\ORVEX\PhoneBoxAgent.exe"
  powershell -File tools\orvex-wireless-firewall.ps1 -Action Remove
#>
param(
  [Parameter(Mandatory)][ValidateSet('Add', 'Remove', 'Show')][string]$Action,
  [string]$ProgramPath,
  [ValidateRange(1024, 65535)][int]$Port = 8767
)
$ErrorActionPreference = 'Stop'
$names = @('ORVEX Wireless', 'ORVEX Wireless mDNS')

if ($Action -eq 'Show') {
  foreach ($n in $names) {
    $r = Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue
    if ($r) { $r | Format-List DisplayName, Enabled, Direction, Action, Profile; $r | Get-NetFirewallAddressFilter | Format-List RemoteAddress; $r | Get-NetFirewallPortFilter | Format-List Protocol, LocalPort; $r | Get-NetFirewallApplicationFilter | Format-List Program }
    else { Write-Host "No rule named '$n'." }
  }
  return
}

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw 'Run this from an elevated PowerShell (Add and Remove change the firewall).' }

if ($Action -eq 'Remove') {
  foreach ($n in $names) { Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue | Remove-NetFirewallRule; Write-Host "Removed '$n' (if it existed)." }
  return
}

if ($ProgramPath) { $ProgramPath = [Environment]::ExpandEnvironmentVariables($ProgramPath) }
if (-not $ProgramPath -or -not (Test-Path -LiteralPath $ProgramPath -PathType Leaf)) { throw '-ProgramPath must be the full path of the installed PhoneBoxAgent.exe.' }
foreach ($n in $names) { if (Get-NetFirewallRule -DisplayName $n -ErrorAction SilentlyContinue) { throw "A rule named '$n' already exists. Run -Action Remove first." } }
New-NetFirewallRule -DisplayName 'ORVEX Wireless' -Direction Inbound -Action Allow -Protocol TCP -LocalPort $Port -Program $ProgramPath -Profile Private -RemoteAddress LocalSubnet | Out-Null
New-NetFirewallRule -DisplayName 'ORVEX Wireless mDNS' -Direction Inbound -Action Allow -Protocol UDP -LocalPort 5353 -Program $ProgramPath -Profile Private -RemoteAddress LocalSubnet | Out-Null
Write-Host "Created 'ORVEX Wireless' (TCP $Port) and 'ORVEX Wireless mDNS' (UDP 5353): Private profile, LocalSubnet, program $ProgramPath"
