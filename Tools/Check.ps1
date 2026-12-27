param(
    [string] $Editor = "C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor"
)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$MonoPath = Join-Path $Editor 'Data\MonoBleedingEdge'
$Mono = Join-Path $MonoPath 'bin\mono.exe'
$Compiler = Join-Path $MonoPath 'lib\mono\4.5\mcs.exe'
$Model = Join-Path $Root 'Assets\DeskPlanner\Runtime\Layout.cs'
$Dir = Join-Path $Root 'Builds\Checks'
New-Item -ItemType Directory -Force -Path $Dir | Out-Null
foreach ($Test in 'LayoutTests', 'control', 'profile') {
    $Source = Join-Path $PSScriptRoot "$Test.cs"
    $OutFile = Join-Path $Dir "$Test.exe"
    & $Mono $Compiler -codepage:utf8 "-out:$OutFile" $Model $Source
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $Test" }
    & $Mono $OutFile
    if ($LASTEXITCODE -ne 0) { throw "Test failed in $Test" }
}
