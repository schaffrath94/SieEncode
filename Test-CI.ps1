[CmdletBinding()]
param([switch]$LocalSyncOnly)
$ErrorActionPreference = 'Stop'
$previous = @{}
foreach ($name in 'DOTNET_CLI_TELEMETRY_OPTOUT','APPDATA','LOCALAPPDATA','SIEENCODE_TEST_FILTER') {
    $previous[$name] = [Environment]::GetEnvironmentVariable($name)
}
Push-Location $PSScriptRoot
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:APPDATA = Join-Path $PSScriptRoot 'tmp/ci/appdata'
    $env:LOCALAPPDATA = Join-Path $PSScriptRoot 'tmp/ci/localappdata'
    # A previous focused run must never silently reduce the milestone suite.
    $env:SIEENCODE_TEST_FILTER = $null
    if (!$LocalSyncOnly) {
        & ./tools/Test-BridgeReadinessStatusParser.ps1
        & ./tools/Test-DistributionNoticesRegression.ps1
        & ./tools/Test-ReleaseInputsRegression.ps1
    }
    $tests = 'tests/RFiDGear.Builder.Tests/RFiDGear.Builder.Tests.csproj'
    & dotnet build $tests -c Release --configfile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    if (!$LocalSyncOnly) {
        # This is an executable test harness; dotnet test alone does not execute it.
        & dotnet run --project $tests -c Release --no-build --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }
        if ($PSVersionTable.PSVersion.Major -ge 7 -and $IsWindows) {
            # Two roles across separate processes on ONE Windows profile.
            & ./tools/Test-KeyLibraryProfiles.ps1 -Mode Local
        } else {
            Write-Host 'SKIP KeyLibraryLab (requires Windows and PowerShell 7)'
        }
        foreach ($project in @('src/RFiDGear.Builder.Cli/RFiDGear.Builder.Cli.csproj', 'src/RFiDGear.Builder.App/RFiDGear.Builder.App.csproj')) {
            & dotnet build $project -c Release --configfile NuGet.Config
            if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
        }
        & dotnet run --project $tests -c Release --no-build --no-restore -- official-cli-build
        if ($LASTEXITCODE -ne 0) { throw 'Original CLI archive checks failed.' }
    }

    # The real service is a separate child process. No installed application,
    # credentials, VM, external endpoint or platform deployment is required.
    $server = 'src/RFiDGear.Builder.SyncServer'
    & dotnet build "$server/RFiDGear.Builder.SyncServer.csproj" -c Release --configfile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw 'SyncServer build failed.' }
    $serverBin = "$server/bin/Release/net8.0"
    $testBin = "$(Split-Path -Parent $tests)/bin/Release/net8.0"
    $core = 'RFiDGear.Builder.Core.dll'
    if ((Get-FileHash -LiteralPath "$testBin/$core").Hash -ne (Get-FileHash -LiteralPath "$serverBin/$core").Hash) {
        throw 'Test client and local service use different Core assemblies.'
    }
    & dotnet run --project $tests -c Release --no-build --no-restore -- sync-https
    if ($LASTEXITCODE -ne 0) { throw 'Local HTTPS synchronization tests failed.' }
    $hash = (Get-FileHash -LiteralPath "$serverBin/RFiDGear.Builder.SyncServer.dll").Hash
    Write-Host "PASS local HTTPS lab, loopback only, SieTask=false, hardware=false, SyncServer SHA256=$hash"
} finally {
    Pop-Location
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name])
    }
}
