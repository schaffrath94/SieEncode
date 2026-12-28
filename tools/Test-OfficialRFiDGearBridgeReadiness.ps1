#Requires -Version 5.1
<#
.SYNOPSIS
  Read-only identity and capability check for an *already installed* official RFiDGear.
.DESCRIPTION
  Never installs, starts or modifies RFiDGear. No reader scan, no project load,
  no key registration, no run, no automatic mode and no card writes.
  Optionally invokes only the official sample client's "status" command when
  its executable is supplied explicitly. Emits a key-free JSON report.
  Reports SHA-256 matches and Authenticode results separately for five files.
  The optional live probe refuses an unexpected binary. It cannot verify
  the owner of the responding pipe or replace Studio's full package check.
  A green status is NOT a productive bridge, vault or hardware acceptance.
.EXAMPLE
  .\tools\Test-OfficialRFiDGearBridgeReadiness.ps1 -RFiDGearDirectory 'C:\Program Files\Messgeraetetechnik Hansen\RFiDGear'
.EXAMPLE
  .\tools\Test-OfficialRFiDGearBridgeReadiness.ps1 -RFiDGearDirectory 'C:\Program Files\Messgeraetetechnik Hansen\RFiDGear' -SampleClientExePath 'C:\Lab\RFiDGear.Bridge.SampleClient.exe' -LiveStatus
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $RFiDGearDirectory,

    [string] $SampleClientExePath = '',

    [switch] $LiveStatus,

    [string] $ReportPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# This is a passive diagnostic, not Studio's full directory and extension check.
# Compare the apphost and managed binaries separately from Windows trust status.
$reviewed = [ordered]@{
    'RFiDGear.exe' = '5762C98C732C9B6F38F30D7F28BCFD65C4A4CB11474E17AAB8491FA3F29C410B'
    'RFiDGear.dll' = '384ADEB666395A0F61897E67BE4D43064B79ACC1E7A328CADD3CA78B32F774DE'
    'RFiDGear.Bridge.Contracts.dll' = 'B77DE8C75156B24DA205AE3CB6D118C89D21D835777468AE16619D71DC0940E3'
    'RFiDGear.Contracts.dll' = '05A3759AC243FFF078D555BF428324D8D56E8E579A5FE827B70D46F12AC798A7'
    'RFiDGear.ExtensionSdk.dll' = '5DF9B3929CB6E43F69A1DEDEA50D3766093CDA4989526D42EA2B9CBC7766721A'
}

function Get-FileEvidence {
    param([string] $Root, [string] $Name, [string] $ExpectedSha256)

    $path = Join-Path $Root $Name
    if (-not [IO.File]::Exists($path)) { throw "Required RFiDGear file missing: $Name" }
    $item = Get-Item -LiteralPath $path -ErrorAction Stop
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected file link: $Name" }
    $stream = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256 -ErrorAction Stop).Hash
        $signature = Get-AuthenticodeSignature -LiteralPath $item.FullName -ErrorAction Stop
        return [ordered]@{
            file = $Name
            bytes = [long]$stream.Length
            sha256 = $hash
            fileVersion = $item.VersionInfo.FileVersion
            matchesPublishedHash = $hash -ceq $ExpectedSha256
            signatureStatus = $signature.Status.ToString()
        }
    }
    finally { $stream.Dispose() }
}

. (Join-Path $PSScriptRoot 'BridgeReadinessStatusParser.ps1')

$root = [IO.Path]::GetFullPath($RFiDGearDirectory)
$files = @{}
foreach ($name in $reviewed.Keys) {
    $files[$name] = Get-FileEvidence -Root $root -Name $name -ExpectedSha256 $reviewed[$name]
}
$matching = @($files.Values | Where-Object { !$_.matchesPublishedHash }).Count -eq 0

$live = $null
if ($LiveStatus) {
    if (!$matching) { throw 'Unexpected RFiDGear files. Live status check skipped.' }
    if ([string]::IsNullOrWhiteSpace($SampleClientExePath)) {
        throw 'Fuer -LiveStatus muss -SampleClientExePath auf eine bereits gebaute offizielle SampleClient-EXE zeigen.'
    }
    $sample = [IO.Path]::GetFullPath($SampleClientExePath)
    if (-not [IO.File]::Exists($sample)) {
        throw 'Die angegebene SampleClient-EXE wurde nicht gefunden.'
    }

    # "status" is read-only; never call run, auto, keys, scanReader or loadProject.
    $output = @(& $sample status 2>&1 | ForEach-Object { [string] $_ })
    $exitCode = $LASTEXITCODE
    $live = Get-BridgeReadinessFromStatus -Lines $output -ExitCode $exitCode
}

$report = [ordered]@{
    schemaVersion = 1
    checkedAtUtc = [DateTime]::UtcNow.ToString('o')
    scope = 'read-only-engine-and-optional-status-probe'
    referenceVersion = '2.3.0'
    engine = $files['RFiDGear.exe']
    hostAssembly = $files['RFiDGear.dll']
    contract = $files['RFiDGear.Bridge.Contracts.dll']
    hostContracts = $files['RFiDGear.Contracts.dll']
    extensionSdk = $files['RFiDGear.ExtensionSdk.dll']
    executableSignatureStatus = $files['RFiDGear.exe'].signatureStatus
    selectedFilesMatchPublishedHashes = $matching
    fullInstallationVerified = $false
    liveStatus = $live
    # The SampleClient connects to a running process, which may not be this folder's EXE.
    liveStatusHostIdentityVerified = $false
    caveats = @(
        'Only five files are compared. Studio also checks the remaining program files and extension directories.'
        'A matching hash is independent of the local Authenticode status and does not prove that a bridge capability works.'
        'The live SampleClient status is not cryptographically bound to the EXE in RFiDGearDirectory; process-to-file identity is NOT verified.'
        'Studio currently checks the published x64 setup of RFiDGear 2.3.0. Always inspect actual capabilities instead of inferring them from a version label.'
        'Approval mode also requires a confirmed requireApproval handshake and one matching presence per approval. A status probe cannot demonstrate them.'
        'Capability observations do not verify the Check UID task gate, ownRunsOnly enforcement or a verified card readback.'
        'A project revision is valid only within its RFiDGear process; external payloads need separate SHA-256 checks.'
        'Vault authorization, card approval, real reader behavior and hardware writing are NOT tested by this script.'
        'Unknown start or run result means inspect and read back the card; never blindly repeat a write.'
    )
    productiveBridgeApproved = $false
    productiveWritingApproved = $false
}

$json = $report | ConvertTo-Json -Depth 8
if (-not [string]::IsNullOrWhiteSpace($ReportPath)) {
    $absolute = [IO.Path]::GetFullPath($ReportPath)
    if ([IO.File]::Exists($absolute)) {
        throw 'Der Bericht existiert bereits. Kein automatisches Ueberschreiben.'
    }
    $parent = [IO.Path]::GetDirectoryName($absolute)
    if (-not [IO.Directory]::Exists($parent)) {
        throw 'Der Zielordner fuer den Bericht existiert nicht.'
    }
    # Do not overwrite a file created between the existence check and this write.
    $outputFile = [IO.File]::Open($absolute, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($json)
        $outputFile.Write($bytes, 0, $bytes.Length)
    }
    finally { $outputFile.Dispose() }
}

Write-Output $json
