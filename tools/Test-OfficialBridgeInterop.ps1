#Requires -Version 7.4
<#
.SYNOPSIS
  Test Studio against a separate, reviewed upstream source checkout, never an installation.
.DESCRIPTION
  Windows only. Use a disposable clean RFiDGear checkout and installed SDKs 8 and 10.
  The upstream test assembly supplies a scripted reader. A .NET 8 child
  checks the bridge and submits a fixed read-only lab project over private
  pipes using only generated test material, including a temporary test vault.
  The card-approval cases also use the original window model with a test bootstrapper.
  The command tests exercise each generated task separately with the original
  BridgeKeyProvider, a private in-memory channel and KeyRecordingReader. They
  repeat each task with a denied request. No installed provider is involved.
  On the reviewed v2.3.0 source, additional synthetic coding flows use a stateful
  test reader, distinct CheckUID runs and independent readback. -CodingFlowOnly
  requires the published assemblies and limits the run to those flows and their identity check.
  No desktop executable, personal credential store or physical reader is used.
  On the reviewed source including #481, a second process also exercises
  upstream composition, extension discovery, WPF bindings and dialog selection.
  A separate set checks ELATEC and PC/SC selection, DESFire and file settings
  with fixed software fixtures. It does not certify a FEIG or ELATEC model.
  With -PublishedBundle and -DarkExe, replace four managed host assemblies
  only in the temporary test output with the verified v2.3.0 versions. A
  separate test checks the loaded files. All other dependencies and tests
  still come from the corresponding source build. No installer is executed.
  No tests are added to the upstream checkout or product packages.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OriginalDirectory,
    [string]$OriginalDotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source,
    [switch]$TaskCommandsOnly,
    [switch]$CodingFlowOnly,
    [string]$OriginalNuGetConfig,
    [string]$PublishedBundle,
    [string]$DarkExe
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows is required for the official WPF test assembly.' }
$studio = (Resolve-Path -LiteralPath (Split-Path $PSScriptRoot -Parent)).Path
$original = (Resolve-Path -LiteralPath $OriginalDirectory).Path
$sdk = (Resolve-Path -LiteralPath $OriginalDotnet).Path
$studioSdk = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$target = Join-Path $studio 'tests/OfficialBridge.Interop/SieEncode.Interop.targets'
$project = Join-Path $original 'RFiDGear.Tests/RFiDGear.Tests.csproj'
$testDir = Join-Path $studio 'tests/RFiDGear.Builder.Tests'
if ($OriginalNuGetConfig) { $OriginalNuGetConfig = (Resolve-Path -LiteralPath $OriginalNuGetConfig).Path }
# The source pin is necessary but never sufficient to trust a published host.
$extensionRevision = 'eb690a475e074da03da4d668ac352ecebdac5749'
$commit = git -C $original rev-parse HEAD
if ($LASTEXITCODE -or $commit -notin @(
    '02ef5a22007a999e0512e774fa93c9def48bdc2c',
    'f70eaa9439a17c8e334dd8fee47a07a032161605',
    $extensionRevision
)) { throw 'Review original host, fixture and scripted reader before testing a new source revision.' }
$changed = git -C $original status --porcelain --untracked-files=normal
if ($LASTEXITCODE -or $changed) { throw 'Use a clean upstream test checkout.' }

$published = $PSBoundParameters.ContainsKey('PublishedBundle')
if ($published -ne $PSBoundParameters.ContainsKey('DarkExe')) { throw 'Supply both the published bundle and dark.exe.' }
if ($CodingFlowOnly -and (!$published -or $TaskCommandsOnly)) {
    throw 'The focused coding flows require the reviewed published inputs and no other filter.'
}
$assemblies = @{}
if ($published) {
    if (!$PublishedBundle -or !$DarkExe -or $commit -cne $extensionRevision -or $TaskCommandsOnly) {
        throw 'Published assemblies require the reviewed suite and the exact v2.3.0 checkout.'
    }
    $trees = @(& "$PSScriptRoot/Get-OfficialBridgeReference.ps1" -Bundle $PublishedBundle -DarkExe $DarkExe -TestAssemblies $assemblies)
    if ($trees.Count -ne 2 -or $assemblies.Count -ne 4) { throw 'Incomplete published test inputs.' }
}
$flows = $commit -ceq $extensionRevision -and !$TaskCommandsOnly
$flowNames = @(
    'flow-prepared', 'flow-new', 'flow-extend', 'flow-collision', 'flow-swapped', 'flow-denied', 'flow-uncertain',
    'flow-immediate', 'flow-revoked', 'flow-held', 'flow-other', 'flow-independent', 'flow-metadata',
    'flow-revision', 'flow-project-edit', 'flow-cancel', 'flow-partial-key', 'flow-occupied', 'flow-second',
    'flow-multi-new', 'flow-multi-prepared', 'flow-multi-extend', 'flow-multi-occupied', 'flow-multi-crossed', 'flow-multi-revoked',
    'flow-backup-lost', 'flow-backup-size', 'flow-multi-backup-lost', 'flow-multi-type')
$expectedTotal = if ($published) { 89 } else { 88 }
if ($flows) { $expectedTotal += $flowNames.Count }

$names = @('APPDATA','LOCALAPPDATA','TEMP','TMP','DOTNET_ROOT','DOTNET_CLI_TELEMETRY_OPTOUT',
    'SIEENCODE_INTEROP_SHELLS','SIEENCODE_INTEROP_DOTNET','SIEENCODE_INTEROP_TESTS')
$prior = @{}
foreach ($name in $names) { $prior[$name] = [Environment]::GetEnvironmentVariable($name) }
$lab = [IO.Directory]::CreateTempSubdirectory('SieEncode-Original-').FullName
$build = Join-Path $lab 'build'
# Keep the client independent of Test-CI and of any concurrent original-host run.
$client = Join-Path $build 'studio'
$clientBin = Join-Path $client 'bin/RFiDGear.Builder.Tests/release'
$testDll = Join-Path $clientBin 'RFiDGear.Builder.Tests.dll'
Push-Location -LiteralPath $studio
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    # Keep the random output directory out of the deterministic client binaries.
    $clientBuild = @('build', (Join-Path $testDir 'RFiDGear.Builder.Tests.csproj'), '-c', 'Release',
        '--artifacts-path', $client, "-p:PathMap=$client=/_/studio", '--configfile', (Join-Path $studio 'NuGet.Config'), '-v:q')
    & $studioSdk @clientBuild
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $testDll -PathType Leaf)) { throw 'Studio test client build failed.' }
    $env:SIEENCODE_INTEROP_TESTS = $testDll
    $env:SIEENCODE_INTEROP_DOTNET = $studioSdk
    $env:SIEENCODE_INTEROP_SHELLS = Join-Path $studio 'assets/task-shells'
    $env:DOTNET_ROOT = Split-Path $sdk -Parent
    $env:APPDATA = $lab
    $env:LOCALAPPDATA = $lab
    $env:TEMP = $lab
    $env:TMP = $lab
    Set-Location -LiteralPath $original
    # Compile referenced extensions for the tests. Their optional package target
    # assumes a relative intermediate path and writes outside the isolated build.
    $test = @('test', $project, '-c', 'Release', '--artifacts-path', $build,
        '-p:PackExtension=false', "-p:SieEncodeClientDirectory=$clientBin",
        '-p:ImportDirectoryBuildProps=false', "-p:CustomAfterMicrosoftCommonTargets=$target")
    if ($flows) { $test += '-p:SieEncodeFlowTest=true' }
    $hostBin = Join-Path $build 'bin/RFiDGear.Tests/release'
    if ($published) {
        # Build fixtures and referenced projects first. No build after copying.
        $test += '-p:SieEncodeReleaseTest=true'
        $compile = $test.Clone()
        $compile[0] = 'build'
        if ($OriginalNuGetConfig) { $compile += "-p:RestoreConfigFile=$OriginalNuGetConfig" }
        & $sdk @compile
        if ($LASTEXITCODE) { throw 'Test fixture build for released libraries failed.' }
        foreach ($name in $assemblies.Keys) {
            $file = Get-Item -LiteralPath (Join-Path $hostBin $name) -Force
            if ($file.Name -cne $name -or $file.LinkType -or $file.Directory.FullName -ne $hostBin) {
                throw 'Expected a regular temporary test assembly.'
            }
            # Replace the directory entry, never write through an MSBuild hard link.
            $replacement = Join-Path $hostBin ([IO.Path]::GetRandomFileName())
            $stream = [IO.File]::Open($replacement, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $stream.Write($assemblies[$name], 0, $assemblies[$name].Length) }
            finally { $stream.Dispose() }
            [IO.File]::Move($replacement, $file.FullName, $true)
        }
    }
    $suite = 'FullyQualifiedName~RFiDGear.Tests.SieEncodeOriginalTests.'
    if ($TaskCommandsOnly) { $suite += 'GeneratedTaskKeysUseFakeReader' }
    if ($CodingFlowOnly) { $suite = $suite + 'SyntheticCodingFlow|' + $suite + 'PublishedAssembliesMatchReviewed230Package' }
    $options = $test + @('--filter', $suite,
        '--logger', 'trx;LogFileName=interop.trx', '--results-directory', $lab)
    if ($OriginalNuGetConfig) { $options += "-p:RestoreConfigFile=$OriginalNuGetConfig" }
    if ($published) { $options += '--no-build', '--no-restore' }
    & $sdk @options
    if ($LASTEXITCODE) { throw 'Original interoperability test failed.' }
    [xml]$result = Get-Content -LiteralPath (Join-Path $lab 'interop.trx') -Raw
    $cases = @($result.TestRun.Results.UnitTestResult)
    $commands = @($cases | Where-Object { $_.testName -like '*.GeneratedTaskKeysUseFakeReader(*' })
    $flowCases = @($cases | Where-Object { $_.testName -like '*.SyntheticCodingFlow(*' })
    if ($flows) {
        if ($flowCases.Count -ne $flowNames.Count -or @($flowCases | Where-Object outcome -ne 'Passed').Count) {
            throw 'Unexpected synthetic coding flow results.'
        }
        foreach ($scenario in $flowNames) {
            $name = 'RFiDGear.Tests.SieEncodeOriginalTests.SyntheticCodingFlow(scenario: "{0}")' -f $scenario
            if ($flowCases.testName -cnotcontains $name) { throw "Missing coding scenario $scenario." }
        }
    }
    if (!$CodingFlowOnly -and ($commands.Count -ne 6 -or @($commands.testName | Sort-Object -Unique).Count -ne 6 -or
        @($commands | Where-Object outcome -ne 'Passed').Count)) { throw 'Missing original fake-reader command tests.' }
    if ($CodingFlowOnly) {
        if ($cases.Count -ne ($flowNames.Count + 1) -or @($cases | Where-Object outcome -ne 'Passed').Count -or
            $cases.testName -cnotcontains 'RFiDGear.Tests.SieEncodeOriginalTests.PublishedAssembliesMatchReviewed230Package') {
            throw 'Missing published identity check or unexpected coding flow test.'
        }
        $expectedTotal = $flowNames.Count + 1
    }
    elseif ($TaskCommandsOnly) {
        if ($cases.Count -ne 6) { throw 'Unexpected additional command cases.' }
    }
    else {
        $scenarios = @($cases | Where-Object { $_.testName -like '*.EndToEndReadOnly(*' })
        $approved = @($cases | Where-Object { $_.testName -like '*.ApprovedCardAtExecution(*' })
        $cardRuns = @($cases | Where-Object { $_.testName -like '*.EndToEndCardApproval(*' })
        $expectedSingle = @('reader-no-mode', 'match', 'different', 'file-policy', 'file-permission', 'file-no-data',
            'denied', 'swapped', 'revision', 'reconnect',
            'library', 'revoked', 'interrupted', 'lost-start', 'receipt-only', 'uid-missing', 'uid-wrong',
            'multi-library', 'multi-different', 'multi-revoked', 'multi-extension',
            'picc-ok', 'picc-rejected', 'picc-permission', 'picc-transport', 'picc-withheld')
        foreach ($scenario in $expectedSingle) {
            $name = 'RFiDGear.Tests.SieEncodeOriginalTests.EndToEndReadOnly(scenario: "{0}")' -f $scenario
            if ($scenarios.testName -cnotcontains $name) { throw "Missing Studio single-run case $scenario." }
        }
        $expectedCards = @('reader-only', 'reader-empty', 'reader-ev2', 'reader-unknown', 'reader-multiple',
            'auto-library', 'auto-different', 'auto-revoked', 'auto-swapped',
            'auto-multi', 'auto-multi-different', 'auto-multi-revoked', 'auto-picc', 'auto-picc-revoked',
            'auto-revoked-before-approval', 'auto-expired', 'auto-disconnect', 'auto-uid-missing', 'auto-uid-wrong',
            'recheck-match', 'recheck-different', 'recheck-held', 'recheck-other', 'recheck-revoked')
        foreach ($scenario in $expectedCards) {
            $name = 'RFiDGear.Tests.SieEncodeOriginalTests.EndToEndCardApproval(scenario: "{0}")' -f $scenario
            if ($cardRuns.testName -cnotcontains $name) { throw "Missing Studio approval case $scenario." }
        }
        $projectCases = @($cases | Where-Object { $_.testName -like '*.GeneratedProjectsLoadWithNativeSlots(*' })
        if ($projectCases.Count -ne 6) { throw 'Missing generated project round trips.' }
        if ($published -and $cases.testName -cnotcontains 'RFiDGear.Tests.SieEncodeOriginalTests.PublishedAssembliesMatchReviewed230Package') {
            throw 'The testhost did not verify the published assemblies.'
        }
        if ($cases.Count -ne $expectedTotal -or $scenarios.Count -ne $expectedSingle.Count -or $approved.Count -ne 2 -or
            $cardRuns.Count -ne $expectedCards.Count -or
            @($cases.testName | Sort-Object -Unique).Count -ne $expectedTotal -or @($cases | Where-Object {
            $_.outcome -ne 'Passed' -or $_.testName -notlike 'RFiDGear.Tests.SieEncodeOriginalTests.*'
        }).Count) { throw 'Missing, skipped, unexpected or failed interoperability cases.' }
        if ($commit -eq $extensionRevision) {
            # Only these reviewed classes. All reader traffic in this set is
            # simulated or replaced by pure selection and comparison tests.
            function Invoke-ReviewedOriginalCases {
                param([string]$Label, [int]$Total, [System.Collections.IDictionary]$Classes)
                $filter = ($Classes.Keys | ForEach-Object { "FullyQualifiedName~RFiDGear.Tests.$_." }) -join '|'
                $check = $test + @('--no-build', '--no-restore', '--filter', $filter,
                    '--logger', "trx;LogFileName=$Label.trx", '--results-directory', $lab)
                & $sdk @check
                if ($LASTEXITCODE) { throw "Original $Label regression test failed." }
                [xml]$xml = Get-Content -LiteralPath (Join-Path $lab "$Label.trx") -Raw
                $results = @($xml.TestRun.Results.UnitTestResult)
                if ($results.Count -ne $Total -or @($results.testName | Sort-Object -Unique -CaseSensitive).Count -ne $Total -or
                    @($results | Where-Object outcome -ne Passed).Count) { throw "Missing, skipped or failed $Label tests." }
                foreach ($class in $Classes.Keys) {
                    if (@($results | Where-Object testName -CLike "RFiDGear.Tests.$class.*").Count -ne $Classes[$class]) {
                        throw "Unexpected test coverage for $class."
                    }
                }
            }

            # Fresh testhosts, no installed extension folders or HIL test assembly.
            Invoke-ReviewedOriginalCases 'extensions' 45 ([ordered]@{
                MefHelperTests = 5
                MefHelperLoadingTests = 15
                ViewModelLocatorTests = 10
                DialogBehaviorGenericTypeTests = 15
            })
            "PASS 45/45 upstream extension and UI tests, upstream=$commit, installedExtensions=false, hardware=false"
            Invoke-ReviewedOriginalCases 'readers' 199 ([ordered]@{
                ElatecNetProviderTests = 16
                'Reader.ElatecDesfireIsoNamesTests' = 41
                PcscReaderChoiceTests = 40
                'CardAccess.PcscCardTypeSelectorTests' = 23
                'CardAccess.PcscCardAtrTests' = 29
                DesfireFileSettingsCheckerTests = 50
            })
            "PASS 199/199 upstream ELATEC, PC/SC and file settings software tests, upstream=$commit, hardware=false"
        }
    }
    $changed = git -C $original status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -or $changed -or (git -C $original rev-parse HEAD) -ne $commit) {
        throw 'Unexpected changes in upstream checkout.'
    }
    # Retain exact identities in the summary even for focused runs. The
    # temporary test assemblies are removed in finally, only the TRX remains.
    $digests = [ordered]@{
        StudioClientSHA256 = (Get-FileHash -LiteralPath $testDll -Algorithm SHA256).Hash
        RFiDGearAssemblySHA256 = (Get-FileHash -LiteralPath (Join-Path $hostBin 'RFiDGear.dll') -Algorithm SHA256).Hash
    }
    foreach ($component in 'Runtime', 'Core', 'RfPrj') {
        $assembly = "RFiDGear.Builder.$component.dll"
        $digest = (Get-FileHash -LiteralPath (Join-Path $clientBin $assembly) -Algorithm SHA256).Hash
        if ($digest -cne (Get-FileHash -LiteralPath (Join-Path $hostBin $assembly) -Algorithm SHA256).Hash) {
            throw 'The test host and Studio client used different Studio assemblies.'
        }
        $digests["Studio${component}SHA256"] = $digest
    }
    $reports = @('interop')
    if (!$TaskCommandsOnly -and !$CodingFlowOnly -and $commit -ceq $extensionRevision) {
        $reports += 'extensions', 'readers'
    }
    foreach ($report in $reports) {
        $digests["${report}TrxSHA256"] = (Get-FileHash -LiteralPath (Join-Path $lab "$report.trx") -Algorithm SHA256).Hash
    }
    $identity = ($digests.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ', '
    if ($TaskCommandsOnly) {
        "PASS 6/6 synthetic reader command cases, upstream=$commit, $identity, hardware=false"
        return
    }
    if ($CodingFlowOnly) {
        "PASS $expectedTotal/$expectedTotal, publishedAssemblies=$published, codingFlows=$($flowCases.Count), upstream=$commit, $identity, hardware=false"
        return
    }
    "PASS $expectedTotal/$expectedTotal, publishedAssemblies=$published, codingFlows=$($flowCases.Count), commandCases=6, projectLoads=39, endToEnd=25, cardApproval=2, studioApproval=19, reader=6, upstream=$commit, $identity, hardware=false"
}
finally {
    Pop-Location
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $prior[$name]) }
    # Retain the TRX, discard only this invocation's generated build tree.
    if (Test-Path -LiteralPath $build -PathType Container) {
        $folder = Get-Item -LiteralPath $build -Force
        if ($folder.FullName -eq $build -and $folder.Parent.FullName -eq $lab -and
            !$folder.LinkType -and !$folder.Parent.LinkType) {
            Remove-Item -LiteralPath $folder.FullName -Recurse -Force
        }
    }
    Write-Verbose "Isolated lab: $lab"
}
