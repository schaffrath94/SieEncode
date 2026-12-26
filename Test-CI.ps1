[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:APPDATA = Join-Path $PSScriptRoot 'tmp/ci/appdata'
    $env:LOCALAPPDATA = Join-Path $PSScriptRoot 'tmp/ci/localappdata'
    & ./tools/Test-DistributionNoticesRegression.ps1
    $tests = 'tests/RFiDGear.Builder.Tests/RFiDGear.Builder.Tests.csproj'
    & dotnet build $tests -c Release --configfile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    # This is an executable test harness; dotnet test alone does not execute it.
    & dotnet run --project $tests -c Release --no-build --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }
    if ($PSVersionTable.PSVersion.Major -ge 7 -and $IsWindows) {
        # Two roles across separate processes on ONE Windows profile.
        # This never starts a VM or requires credentials in CI.
        & ./tools/Test-KeyLibraryProfiles.ps1 -Mode Local
    } else {
        Write-Host 'SKIP KeyLibraryLab (requires Windows and PowerShell 7)'
    }
    foreach ($project in @('src/RFiDGear.Builder.Cli/RFiDGear.Builder.Cli.csproj', 'src/RFiDGear.Builder.App/RFiDGear.Builder.App.csproj', 'src/RFiDGear.Builder.SyncServer/RFiDGear.Builder.SyncServer.csproj')) {
        & dotnet build $project -c Release --configfile NuGet.Config
        if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
    }
} finally { Pop-Location }
