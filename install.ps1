param(
  [switch]$NoDesktopShortcut,
  [switch]$ForceRebuild,
  [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$installDir = Join-Path $env:LOCALAPPDATA 'AntigravityNeonBoot'
$pluginDst  = Join-Path $env:USERPROFILE '.gemini\config\plugins\gemini-neon-boot'

Write-Host ''
Write-Host '================================================================' -ForegroundColor Magenta
Write-Host '  Antigravity Gemini-chan Neon Live - One-Click Installer' -ForegroundColor Magenta
Write-Host '  (Zero-Invasion Theme + 75fps Boot Splash + DWM Full Wallpaper)' -ForegroundColor Cyan
Write-Host '================================================================' -ForegroundColor Magenta
Write-Host ''

# 1. Auto-detect user's Antigravity.exe path across standard locations, shortcuts & running processes
function Find-AntigravityExe {
  $running = Get-Process -Name 'Antigravity' -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($running) {
    try {
      $p = $running.MainModule.FileName
      if ($p -and (Test-Path $p)) { return $p }
    } catch {}
  }

  $standard = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\antigravity\Antigravity.exe'),
    (Join-Path $env:ProgramFiles 'Antigravity\Antigravity.exe'),
    "${env:ProgramFiles(x86)}\Antigravity\Antigravity.exe"
  )
  foreach ($p in $standard) {
    if ($p -and (Test-Path $p)) { return $p }
  }

  $shell = New-Object -ComObject WScript.Shell
  $lnkDirs = @(
    (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'),
    [Environment]::GetFolderPath('Desktop')
  )
  foreach ($d in $lnkDirs) {
    if (-not (Test-Path $d)) { continue }
    $lnks = Get-ChildItem -Path $d -Filter '*Antigravity*.lnk' -Recurse -ErrorAction SilentlyContinue
    foreach ($l in $lnks) {
      try {
        $sc = $shell.CreateShortcut($l.FullName)
        if ($sc.TargetPath -and ($sc.TargetPath -like '*Antigravity.exe') -and (Test-Path $sc.TargetPath)) {
          return $sc.TargetPath
        }
      } catch {}
    }
  }
  return $null
}

$agyExe = Find-AntigravityExe
if ($agyExe) {
  Write-Host "[1/4] Detected Antigravity: $agyExe" -ForegroundColor Green
} else {
  Write-Host '[1/4] Could not auto-detect Antigravity.exe in default folders.' -ForegroundColor Yellow
  if (-not $Quiet) {
    $manual = Read-Host 'Please paste full path to Antigravity.exe (or press Enter to use default path)'
    if ($manual) {
      $manual = $manual.Trim().Trim('"')
      if (Test-Path $manual) { $agyExe = $manual }
    }
  }
  if (-not $agyExe) {
    $agyExe = Join-Path $env:LOCALAPPDATA 'Programs\antigravity\Antigravity.exe'
  }
}

# 2. Install official Antigravity UI Theme Plugin (both Standard & Overlay presets)
New-Item -ItemType Directory -Force -Path $pluginDst | Out-Null
Copy-Item -Path (Join-Path $root 'plugin\gemini-neon-boot\*') -Destination $pluginDst -Recurse -Force
Write-Host "[2/4] Installed theme plugin -> $pluginDst" -ForegroundColor Green

# 3. Prepare binaries (use prebuilt dist/ if present, otherwise compile from source using built-in .NET 4.x)
$dist = Join-Path $root 'dist'
$needBuild = $ForceRebuild -or -not (Test-Path (Join-Path $dist 'AntigravityBoot.exe')) -or -not (Test-Path (Join-Path $dist 'AntigravityWall.exe'))
if ($needBuild) {
  Write-Host '[3/4] Compiling native Windows executables from source...' -ForegroundColor Cyan
  & (Join-Path $root 'build.ps1')
} else {
  Write-Host '[3/4] Using prebuilt native executables from dist/' -ForegroundColor Green
}

# Copy into permanent install directory (%LOCALAPPDATA%\AntigravityNeonBoot) so deleting Downloads never breaks shortcuts!
Get-Process -Name 'AntigravityWall' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 150
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

Copy-Item -LiteralPath (Join-Path $dist 'AntigravityBoot.exe') -Destination (Join-Path $installDir 'AntigravityBoot.exe') -Force
Copy-Item -LiteralPath (Join-Path $dist 'AntigravityWall.exe') -Destination (Join-Path $installDir 'AntigravityWall.exe') -Force
Copy-Item -LiteralPath (Join-Path $root 'launcher\assets\boot.mp4') -Destination (Join-Path $installDir 'boot.mp4') -Force
if (-not (Test-Path (Join-Path $installDir 'wall.png'))) {
  Copy-Item -LiteralPath (Join-Path $root 'launcher\assets\wall.png') -Destination (Join-Path $installDir 'wall.png') -Force
}
Copy-Item -LiteralPath (Join-Path $root 'uninstall.ps1') -Destination (Join-Path $installDir 'uninstall.ps1') -Force
Copy-Item -LiteralPath (Join-Path $root 'uninstall.bat') -Destination (Join-Path $installDir 'uninstall.bat') -Force
[IO.File]::WriteAllText((Join-Path $installDir 'agy-path.txt'), $agyExe, [Text.UTF8Encoding]::new($false))
Write-Host "      Installed permanently -> $installDir" -ForegroundColor Green

# 4. Create Desktop shortcut pointing to permanent %LOCALAPPDATA%\AntigravityNeonBoot\AntigravityBoot.exe
if (-not $NoDesktopShortcut) {
  $desktop = [Environment]::GetFolderPath('Desktop')
  $lnkPath = Join-Path $desktop 'Antigravity Boot.lnk'
  $shell = New-Object -ComObject WScript.Shell
  $sc = $shell.CreateShortcut($lnkPath)
  $sc.TargetPath = Join-Path $installDir 'AntigravityBoot.exe'
  $sc.Arguments = ''
  $sc.WorkingDirectory = $installDir
  if (Test-Path $agyExe) {
    $sc.IconLocation = "$agyExe,0"
  }
  $sc.Description = 'Launch Antigravity with 75fps boot animation and full-window DWM wallpaper'
  $sc.Save()
  Write-Host "[4/4] Created Desktop shortcut -> $lnkPath" -ForegroundColor Green
}

Write-Host ''
Write-Host '================ Installation Complete! ================' -ForegroundColor Green
Write-Host 'Next 2 steps in Antigravity:' -ForegroundColor Yellow
Write-Host '  1. Open Antigravity -> Settings > Appearance > Preset (or Plugins > Installed > Gemini-chan Neon Live)'
Write-Host '     - For full-window wallpaper: click Apply on "Gemini-chan Neon Live · Overlay" (recommended, zero ghosting)'
Write-Host '     - For native Home/Chat wallpaper only: click Apply on "Gemini-chan Neon Live"'
Write-Host '  2. Close Antigravity and launch from Desktop "Antigravity Boot" shortcut!'
Write-Host ''
Write-Host 'Live Hotkeys & Tray Controls:' -ForegroundColor Cyan
Write-Host '  Ctrl + Alt + W       : Toggle full-window wallpaper ON / OFF'
Write-Host '  Ctrl + Alt + M       : Switch blend mode (Soft Additive / Pure Additive / Smart Alpha)'
Write-Host '  Ctrl + Alt + Up/Down : Adjust wallpaper brightness (8% - 50%)'
Write-Host '  Tray icon Right-Click: Pick custom wallpaper image, adjust mode, or exit overlay'
Write-Host ''

# Offer instant live overlay preview if Antigravity is already running
if (-not $Quiet) {
  $agyRunning = Get-Process -Name 'Antigravity' -ErrorAction SilentlyContinue
  if ($agyRunning) {
    $ans = Read-Host 'Antigravity is currently running. Start full-window wallpaper overlay right now? [Y/n]'
    if ([string]::IsNullOrWhiteSpace($ans) -or $ans -match '^[yY]') {
      Start-Process -FilePath (Join-Path $installDir 'AntigravityWall.exe') -WorkingDirectory $installDir
      Write-Host '[OK] Full-window wallpaper overlay started! Check your Antigravity window.' -ForegroundColor Green
    }
  }
}
