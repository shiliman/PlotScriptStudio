param(
    [switch]$NoTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found: $csc"
}

Push-Location -LiteralPath $root
try {
    New-Item -ItemType Directory -Force -Path build, tests | Out-Null

    & $csc /nologo /optimize+ /target:winexe /out:build\PlotScriptStudio.exe `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll `
        src\PlotScript.Core.cs src\Program.cs
    if ($LASTEXITCODE -ne 0) {
        throw "Main build failed (exit $LASTEXITCODE). Close PlotScriptStudio.exe if it is running."
    }

    & $csc /nologo /optimize+ /target:exe /out:tests\PlotScript.Tests.exe `
        /r:System.Drawing.dll /r:System.Xml.dll `
        src\PlotScript.Core.cs tests\PlotScript.Tests.cs
    if ($LASTEXITCODE -ne 0) {
        throw "Test build failed (exit $LASTEXITCODE)."
    }

    if (-not $NoTests) {
        & .\tests\PlotScript.Tests.exe .
        if ($LASTEXITCODE -ne 0) {
            throw "Tests failed (exit $LASTEXITCODE)."
        }
    }

    Write-Host "Build OK: build\PlotScriptStudio.exe"
}
finally {
    Pop-Location
}
