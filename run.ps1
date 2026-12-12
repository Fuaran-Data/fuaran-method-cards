# fuaran-method-cards — "drop into the repo, run one command, the thing works".
#
# Stages: tool restore -> Fantomas -> build -> the Expecto suite (which holds the schema validation and
# the corpus byte-equality) -> the Fable leg (the library compiled for a browser host) -> the
# publication-boundary sweep (every tracked file and every commit message).
#
#   pwsh ./run.ps1                 full pass
#   pwsh ./run.ps1 -SkipFormat     skip the Fantomas pass
#   pwsh ./run.ps1 -SkipBuild      skip the build (implies a prior build)
#   pwsh ./run.ps1 -SkipTests      skip the Expecto suite
#   pwsh ./run.ps1 -SkipFable      skip the Fable leg
#   pwsh ./run.ps1 -SkipBoundary   skip the publication-boundary sweep
#Requires -Version 7.0
[CmdletBinding()]
param(
    [switch] $SkipFormat,
    [switch] $SkipBuild,
    [switch] $SkipTests,
    [switch] $SkipFable,
    [switch] $SkipBoundary
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# A stage that runs no native command must not inherit another stage's exit code, and the
# `global:` scope is what reaches the code a caller sees when this script is invoked with `&`.
$global:LASTEXITCODE = 0

$solution = 'Fuaran.MethodCards.slnx'
$testProject = 'tests/Fuaran.MethodCards.Tests'
$fableParityProject = 'tests/Fuaran.MethodCards.FableParity/Fuaran.MethodCards.FableParity.fsproj'

dotnet tool restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$global:LASTEXITCODE = 0
if (-not $SkipFormat) {
    dotnet fantomas src tests
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$global:LASTEXITCODE = 0
if (-not $SkipBuild) {
    dotnet build $solution --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$global:LASTEXITCODE = 0
if (-not $SkipTests) {
    # `--no-build` only when this run already built; otherwise let `dotnet run` build first.
    if ($SkipBuild) {
        dotnet run --project $testProject
    }
    else {
        dotnet run --project $testProject --no-build
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$global:LASTEXITCODE = 0
if (-not $SkipFable) {
    # The prompt fragment and the validator run in a browser host, so the library and its parity
    # suite must compile under Fable and execute cleanly under Node. The output goes to an ignored
    # directory that is cleaned before every pass and never kept.
    if (Test-Path 'fable-out') {
        Remove-Item -Recurse -Force 'fable-out'
    }
    dotnet fable $fableParityProject -o fable-out --noCache
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Set-Content -Path (Join-Path 'fable-out' 'package.json') -Value '{"type":"module"}' -Encoding utf8
    node (Join-Path 'fable-out' 'Program.js')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$global:LASTEXITCODE = 0
if (-not $SkipBoundary) {
    & (Join-Path $PSScriptRoot 'gates/check-publication-boundary.ps1')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
