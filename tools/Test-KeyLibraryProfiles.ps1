#requires -Version 7.0
# Only synthetic data in fresh per-run folders. No installation or Windows account changes.
[CmdletBinding()]
param(
    [ValidateSet('Local','Prepare','VirtualBox')] [string] $Mode = 'Local',
    [string] $VmName,
    [string] $LeadUser,
    [string] $MemberUser,
    [string] $LeadPasswordFile,
    [string] $MemberPasswordFile,
    [string] $ExpectedSha256
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Requires Windows and CurrentUser DPAPI.' }
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'tests/SieEncode.KeyLibraryLab/SieEncode.KeyLibraryLab.csproj'
$bundle = Join-Path $root 'tmp/library-lab'
$exe = Join-Path $bundle 'SieEncode.KeyLibraryLab.exe'
$run = [guid]::NewGuid().ToString('N')
$guestFile = "SieEncode-LibraryLab-$run.exe"
$vbox = Join-Path $env:ProgramFiles 'Oracle/VirtualBox/VBoxManage.exe'
$ps = 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
$guest = @{}
$phases = @(
    'member-invite','lead-create','member-register','lead-serve','member-install',
    'lead-change','member-offline','lead-serve-change','member-interrupt','member-resume',
    'lead-revoke','member-old-copy','lead-refuse'
)

function Invoke-LabGuest([string] $Role, [string] $Operation, [string[]] $Options) {
    $account = $guest[$Role]
    $result = & $vbox guestcontrol $VmName $Operation "--username=$($account.User)" "--passwordfile=$($account.PasswordFile)" @Options
    if ($LASTEXITCODE) { throw "Guest operation failed ($Role, $Operation, exit $LASTEXITCODE)." }
    $result
}

function Invoke-LabGuestPowerShell([string] $Role, [string] $Command) {
    Invoke-LabGuest $Role 'run' @('--timeout=45000','--wait-stdout','--wait-stderr','--exe',$ps,
        '--','-NoProfile','-NonInteractive','-Command',$Command)
}

function Initialize-LabGuest {
    if (!$VmName -or $VmName.StartsWith('-') -or $LeadUser -notmatch '^[a-z0-9][a-z0-9_.-]{0,31}$' -or
        $MemberUser -notmatch '^[a-z0-9][a-z0-9_.-]{0,31}$' -or $LeadUser -eq $MemberUser) {
        throw 'Specify a dedicated lab VM and two different local lab accounts.'
    }
    $info = & $vbox showvminfo $VmName --machinereadable
    if ($LASTEXITCODE -or $info -notcontains 'VMState="running"' -or
        $info -notcontains 'clipboard="disabled"' -or $info -notcontains 'draganddrop="disabled"' -or
        $info -notcontains 'usb="off"' -or ($info -match '^SharedFolderName')) {
        throw 'Requires running isolated lab VM without shared folders, clipboard, drag and drop or USB.'
    }
    foreach ($nic in $info -match '^nic\d+="(?!none)') {
        if ($nic -notmatch '^nic(\d+)=' -or $info -notcontains ('cableconnected' + $Matches[1] + '="off"')) {
            throw 'Disconnect all VM network cables before testing.'
        }
    }

    $guest.lead = @{ User = $LeadUser; PasswordFile = (Resolve-Path -LiteralPath $LeadPasswordFile).Path }
    $guest.member = @{ User = $MemberUser; PasswordFile = (Resolve-Path -LiteralPath $MemberPasswordFile).Path }
    foreach ($role in 'lead','member') {
        $account = $guest[$role]
        if (!(Test-Path -LiteralPath $account.PasswordFile -PathType Leaf) -or
            $account.PasswordFile.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Supply only separate lab password files outside the checkout.'
        }
        # No keys or credentials are returned. The guest must already be prepared.
        $state = Invoke-LabGuestPowerShell $role @'
$ErrorActionPreference = 'Stop'
$system = Get-CimInstance Win32_ComputerSystem
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if ($system.PartOfDomain -or $system.Model -notlike '*VirtualBox*' -or !$identity.Name.StartsWith($env:COMPUTERNAME+'\',[StringComparison]::OrdinalIgnoreCase)) { exit 21 }
if (!(Get-CimInstance SoftwareLicensingProduct -Filter 'LicenseStatus=1' | Where-Object { $_.Name -like 'Windows*' -and !$_.LicenseIsAddon })) { exit 22 }
if ([Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 23 }
'READY|' + $env:USERNAME + '|' + $identity.User.Value + '|' + [IO.Path]::GetTempPath()
'@
        if ($state -isnot [string] -or $state -notmatch '^READY\|([^|]+)\|(S-1-[0-9-]+)\|([A-Za-z]:\\[^|]+\\)$' -or
            $Matches[1] -ne $account.User) { throw "Cannot verify isolated $role profile." }
        $account.Sid = $Matches[2]
        $account.File = $Matches[3] + $guestFile
    }
    if ($guest.lead.Sid -eq $guest.member.Sid -or $guest.lead.File -eq $guest.member.File) {
        throw 'Same Windows identity or shared temporary directory.'
    }
    foreach ($role in 'lead','member') {
        $account = $guest[$role]
        $absent = Invoke-LabGuestPowerShell $role ("if (Test-Path -LiteralPath ([IO.Path]::Combine([IO.Path]::GetTempPath(),'$guestFile'))) { exit 24 }; 'OK'")
        if ($absent -ne 'OK') { throw 'Guest preparation failed.' }
        $null = Invoke-LabGuest $role 'copyto' @($exe, $account.File)
        $account.Copied = $true
        $actual = Invoke-LabGuestPowerShell $role ("(Get-FileHash -LiteralPath ([IO.Path]::Combine([IO.Path]::GetTempPath(),'$guestFile')) -Algorithm SHA256).Hash")
        if ($actual -isnot [string] -or $actual -ne $ExpectedSha256) { throw 'Guest probe hash mismatch.' }
        $account.Verified = $true
    }
}

function Invoke-LabPhase([string] $Phase, [string] $Pin) {
    if ($Mode -eq 'VirtualBox') {
        $role = $Phase.Split('-')[0]
        if (!$guest[$role].Verified) { throw 'Unverified probe.' }
        $out = Invoke-LabGuest $role 'run' @('--timeout=120000','--wait-stdout','--wait-stderr',
            '--exe',$guest[$role].File,'--','VirtualBox',$run,$Phase,$Pin)
    } else {
        $out = & $exe Local $run $Phase $Pin
        if ($LASTEXITCODE) { throw "Local test failed at $Phase." }
    }
    if ($out -isnot [string] -or $out -cnotmatch "^PASS $Phase (OK|[0-9A-F]{64})$") {
        throw "Unexpected test result at $Phase."
    }
    $result = $Matches[1]
    if (($Phase -in 'member-invite','lead-create') -ne ($result -ne 'OK')) { throw 'Missing or unexpected public pin.' }
    Write-Host "PASS $Phase"
    if ($result -eq 'OK') { return '-' }
    return $result
}

Push-Location $root
try {
    if ($Mode -eq 'Local') {
        & dotnet build $project -c Release --configfile NuGet.Config
        if ($LASTEXITCODE) { throw 'Probe build failed.' }
        $exe = Join-Path (Split-Path $project) 'bin/Release/net8.0-windows/SieEncode.KeyLibraryLab.exe'
    } elseif ($Mode -eq 'Prepare') {
        & dotnet publish $project -c Release -r win-x64 --self-contained true --configfile NuGet.Config `
            -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:DebugType=None -o $bundle
        if ($LASTEXITCODE) { throw 'Self-contained test probe failed to build.' }
    }
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    if ($Mode -eq 'VirtualBox' -and ($ExpectedSha256 -notmatch '^[0-9A-F]{64}$' -or $hash -ne $ExpectedSha256)) {
        throw 'Run Prepare locally and supply its verified SHA-256.'
    }
    $cleanupFailed = $false
    try {
        if ($Mode -eq 'VirtualBox') { Initialize-LabGuest }
        $pin = '-'
        foreach ($phase in $phases) { $pin = Invoke-LabPhase $phase $pin }
    } finally {
        foreach ($role in 'member','lead') {
            if ($Mode -ne 'VirtualBox' -or $guest[$role].Verified) {
                try { $null = Invoke-LabPhase "$role-clean" '-' }
                catch { $cleanupFailed = $true; Write-Warning "Lab data cleanup failed for $role." }
            }
            if ($Mode -eq 'VirtualBox' -and $guest[$role].Copied) {
                try { $null = Invoke-LabGuest $role 'rm' @($guest[$role].File) }
                catch { $cleanupFailed = $true; Write-Warning "Lab executable cleanup failed for $role." }
            }
        }
        if ($cleanupFailed) { Write-Warning "Inspect test run $run in the lab." }
    }
    if ($cleanupFailed) { throw 'Incomplete cleanup.' }
    $profiles = if ($Mode -eq 'VirtualBox') { 2 } else { 1 }
    Write-Host "PASS KeyLibraryLab $($phases.Count) phases, mode=$Mode, Windows profiles=$profiles, hardware=false"
    if ($Mode -ne 'Local') { Write-Host "Lab probe SHA-256 $hash" }
} finally { Pop-Location }
