<#
Stores the OBS WebSocket password in the pilot agent's config.json without it ever appearing on screen, in the shell history,
in a command line or in the repository. Run it yourself in a normal (non-administrator) PowerShell window:

    powershell -File tools\set-obs-password.ps1

It asks for the password with hidden input, makes a copy of config.json first (config.json.bak-obs-password), changes only
obs.password, checks that the file is still valid JSON (and restores the copy if not). The agent re-reads the file by itself.
#>
param([string]$ConfigPath = "$env:LOCALAPPDATA\PhoneBoxPilot\config.json")
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $ConfigPath)) { throw "No config at $ConfigPath" }
$secure = Read-Host 'OBS WebSocket password (hidden)' -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try { $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
if ([string]::IsNullOrEmpty($plain)) { throw 'Empty password: nothing changed.' }
$json = ($plain | ConvertTo-Json -Compress)          # a correctly escaped JSON string
$text = [IO.File]::ReadAllText($ConfigPath)
$backup = "$ConfigPath.bak-obs-password"
Copy-Item $ConfigPath $backup -Force
$block = [regex]'("obs"\s*:\s*\{)([^{}]*)(\})'
$m = $block.Match($text)
if (-not $m.Success) { throw 'No "obs" section in the config.' }
$inner = $m.Groups[2].Value
$pw = [regex]'("password"\s*:\s*)(null|"(?:[^"\\]|\\.)*")'
if ($pw.IsMatch($inner)) { $inner = $pw.Replace($inner, { param($x) $x.Groups[1].Value + $json }, 1) }
else { $inner = "`r`n    `"password`": $json," + $inner }
$new = $text.Substring(0, $m.Index) + $m.Groups[1].Value + $inner + $m.Groups[3].Value + $text.Substring($m.Index + $m.Length)
[IO.File]::WriteAllText($ConfigPath, $new, (New-Object Text.UTF8Encoding $false))
try { $null = [IO.File]::ReadAllText($ConfigPath) | ConvertFrom-Json } catch { Copy-Item $backup $ConfigPath -Force; throw 'The result was not valid JSON; the original was restored.' }
$plain = $null; $json = $null
'Done. The agent picks it up on its own; JARVIS will show OBS within a few seconds.'
