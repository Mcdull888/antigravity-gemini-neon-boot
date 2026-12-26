param(
  [switch]$KeepPlugin
)

$ErrorActionPreference = 'Stop'
$installDir = Join-Path $env:LOCALAPPDATA 'AntigravityNeonBoot'

Write-Host '=== Uninstalling Antigravity Gemini-chan Neon Live ===' -ForegroundColor Yellow

# 1. Stop overlay if running
Get-Process -Name 'AntigravityWall' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 150
Write-Host '[OK] Stopped AntigravityWall overlay.' -ForegroundColor Green

# 2. Remove Desktop shortcut
$desktop = [Environment]::GetFolderPath('Desktop')
$lnkPath = Join-Path $desktop 'Antigravity Boot.lnk'
if (Test-Path $lnkPath) {
  Remove-Item -LiteralPath $lnkPath -Force
  Write-Host "[OK] Removed Desktop shortcut -> $lnkPath" -ForegroundColor Green
}

# 3. Remove installed theme plugin unless -KeepPlugin specified
if (-not $KeepPlugin) {
  $pluginDst = Join-Path $env:USERPROFILE '.gemini\config\plugins\gemini-neon-boot'
  if (Test-Path $pluginDst) {
    Remove-Item -LiteralPath $pluginDst -Recurse -Force
    Write-Host "[OK] Removed theme plugin -> $pluginDst" -ForegroundColor Green
  }
}

# 4. Remove permanent install folder (%LOCALAPPDATA%\AntigravityNeonBoot)
if (Test-Path $installDir) {
  # Avoid locking if uninstall.ps1 is running from inside $installDir itself
  $selfDir = Split-Path -Parent $MyInvocation.MyCommand.Path
  if ($selfDir.TrimEnd('\') -ieq $installDir.TrimEnd('\')) {
    Write-Host "[INFO] You can delete $installDir after closing this window." -ForegroundColor Cyan
  } else {
    Remove-Item -LiteralPath $installDir -Recurse -Force
    Write-Host "[OK] Removed install folder -> $installDir" -ForegroundColor Green
  }
}

Write-Host ''
Write-Host 'Uninstall complete! Switch back to Default theme in Antigravity under Settings > Appearance > Preset.' -ForegroundColor Yellow
