$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$release = Join-Path $project 'release'
$page = Join-Path $release 'Yike-Focus-Desktop.html'
if (-not (Test-Path -LiteralPath $page)) { throw 'Build the self-contained desktop HTML first.' }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$launcher = Join-Path $release 'Yike-Focus.exe'
$icon = Join-Path $project 'assets/yike-icon.ico'
& $compiler /nologo /codepage:65001 /target:winexe /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.dll /reference:System.Web.Extensions.dll "/win32icon:$icon" "/out:$launcher" (Join-Path $PSScriptRoot 'Launcher.cs') (Join-Path $PSScriptRoot 'DeviceUsage.cs') (Join-Path $PSScriptRoot 'ClockAlarms.cs') (Join-Path $PSScriptRoot 'TrayMenu.cs')
if ($LASTEXITCODE -ne 0) { throw 'Failed to build the Windows launcher.' }
Compress-Archive -LiteralPath $launcher, $page, (Join-Path $project 'LICENSE') -DestinationPath (Join-Path $release 'Yike-Focus-Windows.zip') -Force
