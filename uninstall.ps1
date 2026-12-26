# Remove the MarketDock program, shortcut and autostart entry.
param([switch]$PurgeData, [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'))
$ErrorActionPreference = 'Stop'
$installDir = [System.IO.Path]::GetFullPath($InstallDir)
$expected = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\MarketDock'))
if ($installDir -ne $expected -and $installDir -notlike '*\MarketDock') { throw '拒绝删除非 MarketDock 安装目录。' }
$oldExe = Join-Path $installDir 'MarketDock.exe'
$running = @(Get-Process -Name MarketDock -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $oldExe })
if ($running.Count -gt 0) {
    Start-Process -FilePath $oldExe -ArgumentList '--exit' -WindowStyle Hidden -Wait
    foreach ($instance in $running) {
        if (-not $instance.WaitForExit(8000)) { throw '旧版未正常退出，已停止卸载。' }
    }
}
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$startup = (Get-ItemProperty -Path $runKey -Name MarketDock -ErrorAction SilentlyContinue).MarketDock
if ($startup -eq ('"' + $oldExe + '" --autostart')) {
    Remove-ItemProperty -Path $runKey -Name MarketDock
}
$shell = New-Object -ComObject WScript.Shell
foreach ($path in @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) '行情条 MarketDock.lnk'),
    (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'MarketDock.lnk')
)) {
    if ((Test-Path -LiteralPath $path) -and $shell.CreateShortcut($path).TargetPath -eq $oldExe) {
        Remove-Item -LiteralPath $path -Force
    }
}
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
