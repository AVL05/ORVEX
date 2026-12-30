<#
.SYNOPSIS
  Builds the ORVEX Windows package: ORVEX-<version>-win-x64.zip with the agent, its install script and SHA256 sums.
.DESCRIPTION
  Needs the .NET SDK only; -Installer also builds ORVEX-<version>-win-x64-setup.exe and needs Inno Setup 6.
  Unsigned: Windows SmartScreen will warn. Publishes nothing.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\make-orvex-package.ps1 -OutDir C:\temp\orvex
#>
param([Parameter(Mandatory)][string]$OutDir, [switch]$Installer)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$project = Join-Path $repo 'agent\PhoneBox.Agent'
$version = ([xml](Get-Content (Join-Path $project 'PhoneBox.Agent.csproj') -Raw)).SelectSingleNode('//Version').InnerText
$stage = Join-Path $OutDir 'stage'
$publish = Join-Path $OutDir 'publish'
foreach ($dir in $stage, $publish) {
    if (Test-Path -LiteralPath $dir) { throw "$dir ya existe: usa una carpeta de salida vacía." }
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
}
dotnet publish $project -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:PublishSingleFile=true -p:ContinuousIntegrationBuild=true -o $publish
if ($LASTEXITCODE) { throw "dotnet publish falló ($LASTEXITCODE)" }

Copy-Item (Join-Path $publish 'PhoneBoxAgent.exe'), (Join-Path $publish 'THIRD-PARTY-NOTICES.txt') $stage
Copy-Item (Join-Path $repo 'LICENSE'), (Join-Path $repo 'packaging\orvex\Install-Orvex.ps1'), (Join-Path $project 'config.default.json') $stage
$sums = Get-ChildItem -LiteralPath $stage -File | Sort-Object Name |
    ForEach-Object { '{0} *{1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name }
[IO.File]::WriteAllLines((Join-Path $stage 'SHA256SUMS.txt'), [string[]]$sums, (New-Object Text.UTF8Encoding $false))

$zip = Join-Path $OutDir "ORVEX-$version-win-x64.zip"
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
'{0} *{1}' -f (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLower(), (Split-Path $zip -Leaf)
Write-Host $zip

if ($Installer) {
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Falta Inno Setup 6 (ISCC.exe).' }
    $full = (Resolve-Path -LiteralPath $OutDir).Path
    & $iscc /Qp "/DAppVersion=$version" "/DStageDir=$(Join-Path $full 'stage')" "/DOutDir=$full" (Join-Path $repo 'packaging\orvex\ORVEX.iss')
    if ($LASTEXITCODE) { throw "ISCC falló ($LASTEXITCODE)" }
    $setup = Join-Path $full "ORVEX-$version-win-x64-setup.exe"
    '{0} *{1}' -f (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLower(), (Split-Path $setup -Leaf)
}
