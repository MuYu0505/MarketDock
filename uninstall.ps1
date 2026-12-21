# Remove the MarketDock program, shortcut and autostart entry.
param([switch]$PurgeData, [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'))
$ErrorActionPreference = 'Stop'
$installDir = [System.IO.Path]::GetFullPath($InstallDir)
$expected = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'))
if ($installDir -ne $expected -and $installDir -notlike '*\MarketDock') { throw '拒绝删除非 MarketDock 安装目录。' }
$oldExe = Join-Path $installDir 'MarketDock.exe'
if (Test-Path -LiteralPath $oldExe) {
    try {
        Start-Process -FilePath $oldExe -ArgumentList '--exit' -WindowStyle Hidden
        for ($i = 0; $i -lt 24; $i++) {
            Start-Sleep -Milliseconds 250
            if (-not (Get-Process MarketDock -ErrorAction SilentlyContinue)) { break }
        }
    } catch { }
}
Get-Process MarketDock -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'MarketDock' -ErrorAction SilentlyContinue
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) '行情条 MarketDock.lnk'
if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut -Force }
if (Test-Path -LiteralPath $installDir) {
    if ($installDir -ne $expected) {
        # Only the explicit named install directory is removed; protect arbitrary folders.
        $marker = Join-Path $installDir 'MarketDock.exe'
        if (-not (Test-Path -LiteralPath $marker)) { throw "该目录中没有 MarketDock.exe，已停止卸载：$installDir" }
    }
    Remove-Item -LiteralPath $installDir -Recurse -Force
}
$dataDir = Join-Path $env:LOCALAPPDATA 'MarketDock'
if ($PurgeData -and (Test-Path -LiteralPath $dataDir)) { Remove-Item -LiteralPath $dataDir -Recurse -Force }
Write-Host '行情条已卸载。'
if (-not $PurgeData) { Write-Host ('自选与设置已保留在 ' + $dataDir + '；加 -PurgeData 可一并清除。') }
