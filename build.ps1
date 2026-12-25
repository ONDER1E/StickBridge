# Makes StickBridge.exe with the compiler that is a part of Windows.   -Test makes and runs its tests instead
param([switch]$Test, [string]$Out = (Join-Path $PSScriptRoot 'out'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force $Out | Out-Null
$core = 'Core.cs', 'Reader.cs' | ForEach-Object { Join-Path $PSScriptRoot "src\$_" }
if ($Test) {
    $exe = Join-Path $Out 'stick-test.exe'
    & $csc /nologo /warnaserror /optimize /out:$exe $core (Join-Path $PSScriptRoot 'src\Test.cs')
    if ($LASTEXITCODE) { exit 1 }
    & $exe
    exit $LASTEXITCODE
}
$exe = Join-Path $Out 'StickBridge.exe'
& $csc /nologo /warnaserror /optimize /target:winexe /out:$exe $core (Join-Path $PSScriptRoot 'src\Window.cs')
if ($LASTEXITCODE) { exit 1 }
$exe
