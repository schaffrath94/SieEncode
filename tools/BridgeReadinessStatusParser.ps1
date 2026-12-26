#Requires -Version 5.1
<#
.SYNOPSIS
  Parse the official RFiDGear SampleClient "status" output without any host or card access.
.DESCRIPTION
  Pure function. Input is transient: never log or return raw lines, paths, card data or keys.
  A capability list is an observation, not proof of authorization or a hardware acceptance.
#>
function Get-BridgeReadinessFromStatus {
    [CmdletBinding()]
    param(
        [AllowEmptyCollection()][string[]] $Lines = @(),
        [int] $ExitCode
    )

    $found = New-Object 'System.Collections.Generic.List[string]'
    $startupComplete = $null
    $uiResponsive = $null
    $offersSeen = $false
    $ambiguous = $false
    foreach ($line in @($Lines)) {
        $lineText = [string] $line
        if ($lineText -cmatch '^offers:\s*(.*)$') {
            # Never combine observations from different status responses.
            if ($offersSeen) { $ambiguous = $true }
            $offersSeen = $true
            foreach ($entry in ($Matches[1] -split '\s*,\s*')) {
                $cap = $entry.Trim()
                if ($cap -cmatch '^[a-zA-Z0-9._-]{1,80}$' -and -not $found.Contains($cap)) {
                    [void] $found.Add($cap)
                }
            }
        }
        elseif ($lineText -cmatch '^start-up complete:\s*(True|False)(?:,|$)') {
            if ($null -ne $startupComplete) { $ambiguous = $true }
            $startupComplete = ($Matches[1] -ceq 'True')
        }
        elseif ($lineText -cmatch '^main window:\s*(answers|DOES NOT ANSWER)(?:,|$)') {
            if ($null -ne $uiResponsive) { $ambiguous = $true }
            $uiResponsive = ($Matches[1] -ceq 'answers')
        }
    }

    # Names verified against BridgeNames.cs in v2.1.1 and upstream f70eaa9.
    # Not a substitute for checking the exact supported task types and host build.
    $required = @(
        'session', 'status', 'project.load', 'project.revision',
        'execution.run', 'execution.resultLookup', 'execution.journal',
        'reader.scan', 'keys.provider', 'keys.context', 'execution.verificationDetails'
    )
    $missing = @($required | Where-Object { -not $found.Contains($_) })
    $commandSucceeded = ($ExitCode -eq 0)
    $capabilitiesObserved = ($commandSucceeded -and -not $ambiguous -and $missing.Count -eq 0)
    $statusUsable = ($commandSucceeded -and $startupComplete -eq $true -and $uiResponsive -eq $true)
    $missingApproval = @('autoMode', 'events.autoMode', 'autoMode.approval' |
        Where-Object { -not $found.Contains($_) })

    return [ordered]@{
        statusCommandSucceeded = $commandSucceeded
        ambiguousStatus = $ambiguous
        startupComplete = $startupComplete
        uiResponsive = $uiResponsive
        capabilities = @($found.ToArray())
        executionRunOffered = $found.Contains('execution.run')
        projectRevisionOffered = $found.Contains('project.revision')
        keyProviderOffered = $found.Contains('keys.provider')
        keyContextOffered = $found.Contains('keys.context')
        verificationDetailsOffered = $found.Contains('execution.verificationDetails')
        executionJournalOffered = $found.Contains('execution.journal')
        missingApprovalCapabilities = $missingApproval
        approvalModeCapabilitiesObserved = ($capabilitiesObserved -and $missingApproval.Count -eq 0)
        requiredCapabilities = @($required)
        missingCapabilities = @($missing)
        requiredCapabilitiesObserved = $capabilitiesObserved
        # Only a software/status observation, never a release or card-writing approval.
        readOnlyPreflightObserved = ($statusUsable -and $capabilitiesObserved)
        productiveWritingApproved = $false
    }
}
