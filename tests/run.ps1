param([string[]]$Probes = @('HealthProbe','ListDragProbe','DragLogicProbe','TaskbarDetectionProbe'), [switch]$Live)
$ErrorActionPreference='Stop'
$root = Split-Path -Parent $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationProvider','UIAutomationTypes' |
    ForEach-Object { '/reference:' + (Join-Path $fx "WPF\$_.dll") }
$refs += 'System.Xaml','System.Web.Extensions','System.Net.Http','System.Windows.Forms','System.Drawing','System.Core','System' |
    ForEach-Object { '/reference:' + (Join-Path $fx "$_.dll") }
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
$target = Join-Path $root 'artifacts'
New-Item -Path $target -ItemType Directory -Force | Out-Null
if ($Live) { $Probes += 'LiveProbe' }
foreach ($probe in $Probes) {
    $exe = Join-Path $target "$probe.exe"
    & (Join-Path $fx 'csc.exe') /nologo /utf8output /target:exe "/main:$probe" "/out:$exe" @refs @sources (Join-Path $PSScriptRoot "$probe.cs")
    if ($LASTEXITCODE -ne 0) { throw "$probe could not compile" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "$probe failed" }
}
