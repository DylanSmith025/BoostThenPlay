param([switch]$TestOnly)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'src\build.ps1') -TestOnly:$TestOnly
if ($TestOnly) { return }
$output = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $output -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\GameBoostLauncher.exe') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\GameBoostLauncher.exe') -Destination (Join-Path $output 'BoostThenPlay.exe') -Force
$settingsFile = Join-Path $output 'GameBoostLauncher.settings.json'
if (!(Test-Path -LiteralPath $settingsFile)) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\GameBoostLauncher.settings.json') -Destination $settingsFile
}
Write-Output "Built: $output\BoostThenPlay.exe"
