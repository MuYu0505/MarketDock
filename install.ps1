# Install or upgrade MarketDock for the current Windows user (no admin needed).
param([string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distExe = Join-Path $root 'dist\MarketDock.exe'
if (-not (Test-Path -LiteralPath $distExe)) {
    # Release ZIP layout: MarketDock.exe sits at the archive root, no compiler needed.
    $rootExe = Join-Path $root 'MarketDock.exe'
    if (Test-Path -LiteralPath $rootExe) { $distExe = $rootExe }
}
if (-not (Test-Path -LiteralPath $distExe)) { & (Join-Path $root 'build.ps1') }
if (-not (Test-Path $distExe)) { throw '找不到已编译的 MarketDock.exe，请先运行 build.ps1。' }
$installDir = [System.IO.Path]::GetFullPath($InstallDir)
$targetExe = Join-Path $installDir 'MarketDock.exe'

$running = Get-Process MarketDock -ErrorAction SilentlyContinue
if ($running) {
    Write-Host '正在关闭旧的行情条实例…'
    # Ask a running MarketDock to exit through its tray cleanup first.
    $oldExe = @($running | Where-Object { $_.Path } | Select-Object -First 1 -ExpandProperty Path)
    if ($oldExe.Count -gt 0 -and (Test-Path -LiteralPath $oldExe[0])) {
        try {
            Start-Process -FilePath $oldExe[0] -ArgumentList '--exit' -WindowStyle Hidden
            for ($i = 0; $i -lt 24; $i++) {
                Start-Sleep -Milliseconds 250
                if (-not (Get-Process MarketDock -ErrorAction SilentlyContinue)) { break }
            }
        } catch { }
    }
    Get-Process MarketDock -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 700
}
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -LiteralPath $distExe -Destination $targetExe -Force
foreach ($doc in @('README.md', '使用说明.html')) {
    $srcDoc = Join-Path $root $doc
    if (Test-Path $srcDoc) { Copy-Item -LiteralPath $srcDoc -Destination (Join-Path $installDir $doc) -Force }
}
$shotDir = Join-Path $root 'screenshots'
if (Test-Path $shotDir) {
    $targetShots = Join-Path $installDir 'screenshots'
    New-Item -ItemType Directory -Force -Path $targetShots | Out-Null
    Copy-Item -Path (Join-Path $shotDir '*') -Destination $targetShots -Force
}

# Per-user logon autostart. No scheduled task, service or admin privileges.
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -Path $runKey -Force | Out-Null
Set-ItemProperty -Path $runKey -Name 'MarketDock' -Value ('"' + $targetExe + '" --autostart')

# Start-menu shortcut for re-opening after exiting from the tray menu.
try {
    $programs = [Environment]::GetFolderPath('Programs')
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $programs '行情条 MarketDock.lnk'))
    $shortcut.TargetPath = $targetExe
    $shortcut.WorkingDirectory = $installDir
    $shortcut.Description = 'MarketDock 实时自选行情'
    $shortcut.IconLocation = $targetExe + ',0'
    $shortcut.Save()
} catch { Write-Host ('开始菜单快捷方式创建失败（不影响使用）：' + $_.Exception.Message) }

Start-Process -FilePath $targetExe -WorkingDirectory $installDir
Write-Host ''
Write-Host ' 行情条已安装并启动' -ForegroundColor Green
Write-Host (' 程序位置：' + $targetExe)
Write-Host ' 开机自启：已启用（可在托盘右键菜单关闭）'
Write-Host ' 使用方法：点击任务栏上的「自选」或任意固定行情打开自选面板。'
Write-Host ' 数据与设置：%LOCALAPPDATA%\MarketDock'
