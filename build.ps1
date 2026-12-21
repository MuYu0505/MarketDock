param([switch]$Dev)
# Build MarketDock with the in-box .NET Framework 4.8 C# compiler.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "未找到 .NET Framework C# 编译器：$csc" }
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @(
  'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\UIAutomationClient.dll',
  'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationTypes.dll', 'System.Xaml.dll', 'System.Web.Extensions.dll', 'System.Net.Http.dll',
  'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Core.dll', 'System.dll'
)
$argsList = @()
foreach ($r in $refs) { $argsList += ('/reference:' + (Join-Path $fx $r)) }
$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
$argsList += '/nologo', '/utf8output', '/target:winexe', '/platform:anycpu', '/optimize+', '/debug-', ('/out:' + (Join-Path $dist 'MarketDock.exe'))
$manifest = Join-Path $root 'assets\app.manifest'
$icon = Join-Path $root 'assets\app.ico'
if (Test-Path $manifest) { $argsList += ('/win32manifest:' + $manifest) }
if (Test-Path $icon) { $argsList += ('/win32icon:' + $icon) }
$argsList += $sources
if ($Dev) { $argsList += '/define:MARKETDOCK_DEV' }
& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
Write-Host "已生成 $(Join-Path $dist 'MarketDock.exe')"
