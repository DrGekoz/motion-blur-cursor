# Builds Blurr.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No SDK or Visual Studio needed. Usage:  powershell -ExecutionPolicy Bypass -File .\build.ps1
#                                            -UiAccess   (signed + installed build only, see below)
#
# The default build is the portable one: no manifest, runs from any folder, no privileges.
# -UiAccess embeds Blurr.exe.manifest with uiAccess="true". Windows will then REFUSE to start the exe
# until it is Authenticode-signed AND launched from a secure location (e.g. %ProgramFiles%), so that
# output goes to dist\uiaccess\Blurr.exe for the sign + install step and is never shipped as the zip.
param([switch]$UiAccess)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
$out = if ($UiAccess) { Join-Path $PSScriptRoot 'dist\uiaccess' } else { Join-Path $PSScriptRoot 'dist' }
New-Item -ItemType Directory -Force $out | Out-Null
$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
    "/win32icon:$(Join-Path $PSScriptRoot 'assets\Blurr.ico')",
    "/out:$out\Blurr.exe",
    (Join-Path $PSScriptRoot 'MotionBlurCursor.cs'),
    (Join-Path $PSScriptRoot 'UI.cs')
)
if ($UiAccess) { $cscArgs += "/win32manifest:$(Join-Path $PSScriptRoot 'Blurr.exe.manifest')" }
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Host "Built $out\Blurr.exe"
if ($UiAccess) { Write-Host "UIAccess build: sign it, install under Program Files, then run it from there." }
