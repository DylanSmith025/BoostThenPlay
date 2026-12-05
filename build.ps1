param([switch]$TestOnly)
$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'dist'
$executable = Join-Path $output 'BoostThenPlay.exe'
if (!$TestOnly) { New-Item -ItemType Directory -Path $output -Force | Out-Null }
& (Join-Path $PSScriptRoot 'src\build.ps1') -TestOnly:$TestOnly -OutputPath $executable
if ($TestOnly) { return }
$settingsFile = Join-Path $output 'GameBoostLauncher.settings.json'
if (!(Test-Path -LiteralPath $settingsFile)) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\GameBoostLauncher.settings.json') -Destination $settingsFile
}
Write-Output "Built: $executable"
