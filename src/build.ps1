param([switch]$TestOnly,[string]$OutputName="GameBoostLauncher.exe")
$ErrorActionPreference = 'Stop'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = @('/r:System.dll','/r:System.Core.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.Net.Http.dll')
$core = @("$PSScriptRoot\Models.cs", "$PSScriptRoot\GameLibrary.cs", "$PSScriptRoot\ClientSettingsDialog.cs", "$PSScriptRoot\LeigodProvider.cs", "$PSScriptRoot\TotalTimePause.cs", "$PSScriptRoot\GameExitSupervisor.cs", "$PSScriptRoot\VisualRecognition.cs", "$PSScriptRoot\VisualTimePause.cs")
$core += "$PSScriptRoot\SetupWizard.cs", "$PSScriptRoot\AutoPausePrompt.cs", "$PSScriptRoot\StartupUpdate.cs"
$core += "$PSScriptRoot\LeiGodAd.cs", "$PSScriptRoot\UpdateDialog.cs", "$PSScriptRoot\LauncherAlert.cs"
$images = @("/resource:$PSScriptRoot\..\assets\pause-time.png,pause.png", "/resource:$PSScriptRoot\..\assets\resume-time.png,resume.png", "/resource:$PSScriptRoot\..\assets\launcher.ico,launcher.ico")
$images += "/resource:$PSScriptRoot\..\assets\ad-close.png,ad-close.png"
& $compiler /nologo /utf8output /target:exe /main:GameBoost.Tests "/out:$PSScriptRoot\Tests.exe" @refs @images @core "$PSScriptRoot\Program.cs" "$PSScriptRoot\MainForm.cs" "$PSScriptRoot\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& "$PSScriptRoot\Tests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
if ($TestOnly) { return }
& $compiler /nologo /utf8output /optimize+ /target:winexe /platform:anycpu /main:GameBoost.Program "/out:$PSScriptRoot\$OutputName" "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\..\assets\launcher.ico" @refs @images @core "$PSScriptRoot\Program.cs" "$PSScriptRoot\MainForm.cs" "$PSScriptRoot\AssemblyInfo.cs"
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
