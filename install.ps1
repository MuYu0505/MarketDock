# Install or upgrade MarketDock for the current Windows user (no admin needed).
param([string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'), [switch]$NoLaunch)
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

$upgrade = Test-Path -LiteralPath $targetExe
$running = @(Get-Process -Name MarketDock -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $targetExe })
if ($running.Count -gt 0) {
    Write-Host '正在退出旧版 MarketDock…'
    Start-Process -FilePath $targetExe -ArgumentList '--exit' -WindowStyle Hidden -Wait
    foreach ($instance in $running) {
        if (-not $instance.WaitForExit(8000)) { throw '旧版未正常退出，已停止安装。' }
    }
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

# Preserve the user's login preference when upgrading.
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey | Out-Null }
if (-not $upgrade -or (Get-ItemProperty -LiteralPath $runKey -Name MarketDock -ErrorAction SilentlyContinue)) {
    Set-ItemProperty -LiteralPath $runKey -Name MarketDock -Value ('"' + $targetExe + '" --autostart')
}

$shell = New-Object -ComObject WScript.Shell
$links = @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) '行情条 MarketDock.lnk'),
    (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'MarketDock.lnk')
)
foreach ($path in $links) {
    try {
        $shortcut = $shell.CreateShortcut($path)
        if ((Test-Path -LiteralPath $path) -and $shortcut.TargetPath -ne $targetExe) {
            Write-Warning "已保留指向其他位置的快捷方式 $path"
            continue
        }
        $shortcut.TargetPath = $targetExe
        $shortcut.WorkingDirectory = $installDir
        $shortcut.Arguments = ''
        $shortcut.Description = '启动 MarketDock 并打开自选行情'
        $shortcut.IconLocation = $targetExe + ',0'
        $shortcut.Save()
    } catch { Write-Warning ("无法创建 $path " + $_.Exception.Message) }
}

if (-not $NoLaunch) { Start-Process -FilePath $targetExe -WorkingDirectory $installDir }
Write-Host (' MarketDock 已安装到 ' + $targetExe) -ForegroundColor Green
Write-Host ' 打开桌面的 MarketDock 可随时查看自选。右键行情条切换悬浮模式或设置开机启动。'
Write-Host ' 数据与设置：%LOCALAPPDATA%\MarketDock'
