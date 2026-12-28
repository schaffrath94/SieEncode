#Requires -Version 5.1
<#
  Synthetic, read-only regression test for BridgeReadinessStatusParser.ps1.
  No RFiDGear installation, process, hardware, pipe, cards or credentials needed.
  Run manually on Windows: powershell -NoProfile -File .\tools\Test-BridgeReadinessStatusParser.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'BridgeReadinessStatusParser.ps1')

function Assert-True {
    param([bool] $Condition, [string] $Explanation)
    if (-not $Condition) { throw ('FAIL: ' + $Explanation) }
}

$required = 'session, status, project.load, project.revision, execution.run, execution.resultLookup, execution.journal, reader.scan, keys.provider, keys.context, execution.verificationDetails'
$goodLines = @(
    'RFiDGear 2.1.1.0, protocol 1.0, instance synthetic-instance',
    ('offers: ' + $required),
    'start-up complete: True, running: False, project: 2 tasks',
    'main window: answers',
    'reader: noReader, no card, latest result: 0'
)

$good = Get-BridgeReadinessFromStatus -Lines $goodLines -ExitCode 0
Assert-True $good.statusCommandSucceeded 'A successful status call is acknowledged'
Assert-True $good.readOnlyPreflightObserved 'All required capabilities, startup and UI must be observed'
Assert-True ($good.missingCapabilities.Count -eq 0) 'No missing capabilities on complete sample'
Assert-True ($good.keyContextOffered -and $good.verificationDetailsOffered -and $good.executionJournalOffered) 'Three recent guarantees were captured'
Assert-True (-not $good.productiveWritingApproved) 'Even complete status does not authorize card writing'

$legacyLines = @(
    'offers: session, status, project.load, execution.run, execution.resultLookup, reader.scan, keys.provider',
    'start-up complete: True, running: False, project: 1 tasks',
    'main window: answers'
)
$legacy = Get-BridgeReadinessFromStatus -Lines $legacyLines -ExitCode 0
Assert-True (-not $legacy.readOnlyPreflightObserved) 'Older bridge cannot pass new preflight'
foreach ($missing in @('project.revision','execution.journal','keys.context','execution.verificationDetails')) {
    Assert-True ($legacy.missingCapabilities -ccontains $missing) ('Missing required capability is reported: ' + $missing)
}

$failed = Get-BridgeReadinessFromStatus -Lines $goodLines -ExitCode 1
Assert-True (-not $failed.statusCommandSucceeded -and -not $failed.readOnlyPreflightObserved) 'A failing status command cannot give a green result'

$notStarted = Get-BridgeReadinessFromStatus -Lines (@($goodLines | Where-Object { $_ -notmatch '^start-up complete:' }) + @('start-up complete: False, running: False')) -ExitCode 0
Assert-True (-not $notStarted.readOnlyPreflightObserved) 'Host still starting is not ready'

$unresponsive = Get-BridgeReadinessFromStatus -Lines (@($goodLines | Where-Object { $_ -notmatch '^main window:' }) + @('main window: DOES NOT ANSWER, stale: True')) -ExitCode 0
Assert-True (-not $unresponsive.readOnlyPreflightObserved) 'Unresponsive host cannot pass'

$missingStatus = Get-BridgeReadinessFromStatus -Lines @('offers: ' + $required) -ExitCode 0
Assert-True (-not $missingStatus.readOnlyPreflightObserved) 'Missing status fields cannot pass'

$missingOffers = Get-BridgeReadinessFromStatus -Lines @('start-up complete: True', 'main window: answers') -ExitCode 0
Assert-True (-not $missingOffers.requiredCapabilitiesObserved) 'Missing offers list cannot pass'

$noisy = Get-BridgeReadinessFromStatus -Lines @(
    'offers: keys.context.extra, execution.verificationDetails2, secret://synthetic-test, C:\private\path, keys.context',
    'start-up complete: True',
    'main window: answers'
) -ExitCode 0
Assert-True (-not $noisy.verificationDetailsOffered) 'Substring match must not substitute for exact capability'
Assert-True ($noisy.capabilities -cnotcontains 'secret://synthetic-test') 'Secret-like strings are never returned'
Assert-True ($noisy.capabilities -cnotcontains 'C:\private\path') 'Paths are never returned'

$duplicates = Get-BridgeReadinessFromStatus -Lines @(
    'offers: session, session, status, status',
    'start-up complete: True',
    'main window: answers'
) -ExitCode 0
Assert-True ($duplicates.capabilities.Count -eq 2) 'Duplicate tokens are ignored'
Assert-True (-not $duplicates.productiveWritingApproved) 'No synthetic test can give writing approval'

$approvalNames = @('autoMode', 'events.autoMode', 'autoMode.approval')
$approvalLines = @(('offers: ' + $required + ', ' + ($approvalNames -join ', ')),
    'start-up complete: True, running: False, project: 2 tasks', 'main window: answers')
$approval = Get-BridgeReadinessFromStatus -Lines $approvalLines -ExitCode 0
Assert-True ($approval.approvalModeCapabilitiesObserved -and $approval.readOnlyPreflightObserved -and
    -not $approval.productiveWritingApproved) 'A complete offer is still only an observation'
Assert-True ($good.readOnlyPreflightObserved -and -not $good.approvalModeCapabilitiesObserved) 'Single-run observations remain separate'
foreach ($name in $approvalNames) {
    $partial = $approvalLines.Clone()
    $remaining = $approvalNames | Where-Object { $_ -cne $name }
    $partial[0] = 'offers: ' + $required + ', ' + ($remaining -join ', ')
    $incomplete = Get-BridgeReadinessFromStatus -Lines $partial -ExitCode 0
    Assert-True (-not $incomplete.approvalModeCapabilitiesObserved -and
        $incomplete.missingApprovalCapabilities -ccontains $name) ('Required for approval: ' + $name)
}
$mixed = Get-BridgeReadinessFromStatus -Lines ($goodLines + @('offers: autoMode, events.autoMode, autoMode.approval')) -ExitCode 0
Assert-True ($mixed.ambiguousStatus -and -not $mixed.approvalModeCapabilitiesObserved -and
    -not $mixed.readOnlyPreflightObserved) 'Offers from separate processes must never be combined'
$contradiction = Get-BridgeReadinessFromStatus -Lines (@('start-up complete: False') + $approvalLines) -ExitCode 0
Assert-True (-not $contradiction.readOnlyPreflightObserved) 'Contradictory status must fail closed'
$badSuffix = Get-BridgeReadinessFromStatus -Lines @('main window: answersUnexpected') -ExitCode 0
Assert-True ($null -eq $badSuffix.uiResponsive) 'A partial status token must not match'

Write-Output 'PASS: 16 synthetic bridge status scenarios; no RFiDGear process, card or reader used.'

# Keep the diagnostic report independent of an installation and of the real sample client.
if ($env:OS -eq 'Windows_NT') {
    $diagnostic = Join-Path $PSScriptRoot 'Test-OfficialRFiDGearBridgeReadiness.ps1'
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $leaf = 'SieEncode-Status-[' + [Guid]::NewGuid().ToString('N') + ']'
    $work = [IO.Directory]::CreateDirectory((Join-Path $parent $leaf))
    try {
        $names = 'RFiDGear.exe','RFiDGear.dll','RFiDGear.Bridge.Contracts.dll','RFiDGear.Contracts.dll','RFiDGear.ExtensionSdk.dll'
        $reportFile = Join-Path $work.FullName 'result.json'
        $value = 1
        foreach ($name in $names) {
            [IO.File]::WriteAllBytes((Join-Path $work.FullName $name), [byte[]]@(1,2,$value++))
        }
        $json = & $diagnostic -RFiDGearDirectory $work.FullName -ReportPath $reportFile
        $result = $json | ConvertFrom-Json
        $listed = @($result.engine, $result.hostAssembly, $result.contract, $result.hostContracts, $result.extensionSdk)
        Assert-True (($listed.file -join '|') -ceq ($names -join '|')) 'Report identifies apphost and four DLLs in a literal path'
        Assert-True ($json -notlike '*SieEncode-Status-*' -and [IO.File]::ReadAllText($reportFile) -ceq $json) 'Report omits the private path'
        Assert-True (!$result.fullInstallationVerified -and !$result.productiveBridgeApproved -and
            !$result.productiveWritingApproved -and !$result.selectedFilesMatchPublishedHashes -and $null -eq $result.liveStatus) 'Synthetic files give no approval'
        foreach ($entry in $listed) {
            $hash = (Get-FileHash -LiteralPath (Join-Path $work.FullName $entry.file)).Hash
            Assert-True ($hash -ceq $entry.sha256 -and !$entry.matchesPublishedHash -and !!$entry.signatureStatus) 'Each file has separate hash and signature evidence'
        }
        $hostPath = Join-Path $work.FullName 'RFiDGear.dll'
        [IO.File]::WriteAllBytes($hostPath, [byte[]]@(1,2,99))
        $changed = & $diagnostic -RFiDGearDirectory $work.FullName | ConvertFrom-Json
        Assert-True ($changed.engine.sha256 -ceq $result.engine.sha256 -and
            $changed.hostAssembly.sha256 -cne $result.hostAssembly.sha256) 'A same-length change in the host DLL remains visible'
        $refused = $false
        try { $null = & $diagnostic -RFiDGearDirectory $work.FullName -LiveStatus }
        catch { $refused = $_.Exception.Message -like 'Unexpected RFiDGear files*' }
        Assert-True $refused 'Unreviewed files cannot trigger a status client'
        $refused = $false
        try { $null = & $diagnostic -RFiDGearDirectory $work.FullName -ReportPath $reportFile }
        catch { $refused = $_.Exception.Message -like 'Der Bericht existiert bereits*' }
        Assert-True ($refused -and [IO.File]::ReadAllText($reportFile) -ceq $json) 'Existing evidence is preserved'
        [IO.File]::Delete($hostPath)
        $refused = $false
        try { $null = & $diagnostic -RFiDGearDirectory $work.FullName }
        catch { $refused = $_.Exception.Message -ceq 'Required RFiDGear file missing: RFiDGear.dll' }
        Assert-True $refused 'Missing host assembly is rejected'
        Write-Output 'PASS: offline readiness report, five binaries, hash change, missing DLL, live refusal and evidence preservation.'
    }
    finally {
        $work.Refresh()
        if ($work.Exists -and $work.Parent.FullName -eq $parent -and $work.Name -ceq $leaf -and
            !($work.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
            (Resolve-Path -LiteralPath $work.FullName).Path -eq $work.FullName) {
            Remove-Item -LiteralPath $work.FullName -Recurse -Force
        }
    }
}
