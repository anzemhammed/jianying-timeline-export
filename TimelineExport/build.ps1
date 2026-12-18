param([switch]$Test, [string]$OutDir = (Join-Path $PSScriptRoot "bin"))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "Requires 64-bit Windows with .NET Framework 4.8." }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path -LiteralPath $OutDir).Path
Push-Location $PSScriptRoot
try {
    $flags = @('/nologo', '/optimize+', '/codepage:65001', '/r:System.Web.Extensions.dll')
    & $csc @flags /target:winexe "/out:$OutDir\TimelineExport.exe" 'src\*.cs'
    if ($LASTEXITCODE) { throw "Build failed" }
    if ($Test) {
        & $csc @flags "/out:$OutDir\Checks.exe" src\Draft.cs src\Desktop.cs tests\Checks.cs
        if ($LASTEXITCODE) { throw "Checks build failed" }
        & "$OutDir\Checks.exe"
        if ($LASTEXITCODE) { throw "Checks failed" }
        & $csc @flags /define:SIMULATION "/out:$OutDir\Simulation.exe" src\Draft.cs src\Batch.cs tests\Simulation.cs
        if ($LASTEXITCODE) { throw "Simulation build failed" }
        & "$OutDir\Simulation.exe"
        if ($LASTEXITCODE) { throw "Simulation failed" }
    }
} finally { Pop-Location }
