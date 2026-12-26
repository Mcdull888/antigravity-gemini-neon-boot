$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$xaml = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll'

if (-not (Test-Path $csc)) {
  throw "Built-in .NET Framework 4.x compiler not found at: $csc"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

# Stop running overlay before overwriting binary
Get-Process -Name 'AntigravityWall' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 150

$bootOut = Join-Path $dist 'AntigravityBoot.exe'
$bootSrc = Join-Path $root 'launcher\AntigravityBoot.cs'
Write-Host '[1/3] Compiling AntigravityBoot.exe...' -ForegroundColor Cyan
& $csc /nologo /optimize+ /target:winexe "/out:$bootOut" `
  "/r:$wpf\PresentationCore.dll" `
  "/r:$wpf\PresentationFramework.dll" `
  "/r:$wpf\WindowsBase.dll" `
  "/r:$xaml" `
  $bootSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile AntigravityBoot.exe" }

$wallOut = Join-Path $dist 'AntigravityWall.exe'
$wallSrc = Join-Path $root 'launcher\AntigravityWall.cs'
Write-Host '[2/3] Compiling AntigravityWall.exe...' -ForegroundColor Cyan
& $csc /nologo /optimize+ /target:winexe "/out:$wallOut" `
  /r:System.Drawing.dll `
  /r:System.Windows.Forms.dll `
  $wallSrc
if ($LASTEXITCODE -ne 0) { throw "Failed to compile AntigravityWall.exe" }

Write-Host '[3/3] Copying media assets into dist/...' -ForegroundColor Cyan
Copy-Item -LiteralPath (Join-Path $root 'launcher\assets\boot.mp4') -Destination (Join-Path $dist 'boot.mp4') -Force
Copy-Item -LiteralPath (Join-Path $root 'launcher\assets\wall.png') -Destination (Join-Path $dist 'wall.png') -Force

# Remove any leftover csc temporary files
Get-ChildItem -Path $dist -Filter 'CSC*.TMP' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "Build complete -> $dist" -ForegroundColor Green
