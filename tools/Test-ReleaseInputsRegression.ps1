[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseInputs.ps1')
$builder = Join-Path (Split-Path $PSScriptRoot -Parent) 'Build-Release.ps1'
$base = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $base ('SieEncode-inputs-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $root 'input'
$staged = Join-Path $root 'staged'
$failuresChecked = [Collections.Generic.List[string]]::new()

function Assert-InputRejected([string]$reason, [scriptblock]$action) {
    try { $null = & $action }
    catch {
        if ($_.Exception.Message -notlike "*$reason*") { throw }
        $failuresChecked.Add($reason)
        return
    }
    throw "Expected package input refusal: $reason"
}

function Read-TestInputs([string]$version, [string]$label = '1.0.0-test.1') {
    # Never invoke WiX, publish, signing, or cleanup of any release output.
    & $builder -CheckInputsOnly -WixBin '' -SkipPortable -PackageVersion $label -MsiProductVersion $version -WarningAction SilentlyContinue
}

try {
    [void][IO.Directory]::CreateDirectory($source)
    foreach ($name in 'SieEncode.Runtime.exe','SieEncode.Runtime.dll') {
        [IO.File]::WriteAllText((Join-Path $source $name), 'synthetic input ' + $name)
    }
    $identityPath = Join-Path $source 'BUILD-IDENTITY.json'
    $id = [ordered]@{
        schemaVersion = '1.0'
        createdUtc = '2026-01-02T03:04:05.0000000Z'
        sourceRoot = 'local-only-source'
        sourceCommit = 'a' * 40
        sourceHadUncommittedChanges = $false
        testsExecuted = $true
        executable = Get-SieEncodeRuntimeFile $source 'SieEncode.Runtime.exe'
        assembly = Get-SieEncodeRuntimeFile $source 'SieEncode.Runtime.dll'
    }
    function Write-TestIdentity { $id | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $identityPath -Encoding UTF8 }
    Write-TestIdentity
    $identityHash = (Get-FileHash -LiteralPath $identityPath).Hash
    $before = Read-TestInputs '1.3.1'
    if ($before.hostMode -ne 'SeparateRFiDGear' -or $before.bundledRuntime -ne $false -or
        $before.portable -ne $false -or $before.PSObject.Properties['runtime']) { throw 'Unexpected host packaging mode.' }
    Assert-InputRejected 'separate' { & $builder -RuntimeSource $source -CheckInputsOnly }
    Assert-InputRejected 'separate' { & $builder -AcceptanceCandidateRuntime -CheckInputsOnly }
    Assert-InputRejected 'InstallerProbe' { & $builder -InstallerProbe -RequireSignature }
    Assert-InputRejected 'InstallerProbe' { & $builder -InstallerProbe -ArtifactsPath $source }
    [xml]$template = Get-Content -Raw -LiteralPath (Join-Path (Split-Path $builder -Parent) 'installer/Product.wxs')
    Assert-SieEncodeStudioLayout $template
    foreach ($pair in @(@('StudioFolder','RuntimeFolder'), @('StudioComponents','RuntimeComponents'),
        @('StudioComponents','UnreviewedComponent'), @('Name="Studio"', 'Name="Runtime"'))) {
        $mutated = [xml]$template.OuterXml.Replace($pair[0], $pair[1])
        Assert-InputRejected 'Studio only' { Assert-SieEncodeStudioLayout $mutated }
    }
    Assert-InputRejected 'upgrade policy' {
        Assert-SieEncodeStudioLayout ([xml]$template.OuterXml.Replace('afterInstallInitialize','afterInstallValidate'))
    }
    Assert-InputRejected 'upgrade policy' {
        Assert-SieEncodeStudioLayout ([xml]$template.OuterXml.Replace('AllowSameVersionUpgrades="no"', 'AllowSameVersionUpgrades="yes"'))
    }
    Assert-InputRejected 'upgrade policy' {
        Assert-SieEncodeStudioLayout ([xml]$template.OuterXml.Replace('OnlyDetect="yes"', 'OnlyDetect="no"'))
    }
    Assert-InputRejected 'already used' { & $builder -PackageVersion '1.0.0-probe.1' -MsiProductVersion '1.3.0' -WixBin '' }
    # Keep testing the historical runtime identity reader separately from the new packaging path.
    $runtimeProof = Get-SieEncodeRuntimeIdentity $source
    if (!$before.versionIncreases -or $before.upgradeCode -ne '{3AEDCDB0-0E05-4D4F-AEF7-5436C27CB880}' -or
        ($before | ConvertTo-Json -Depth 5) -match 'local-only-source|sourceRoot' -or
        (Get-FileHash -LiteralPath $identityPath).Hash -ne $identityHash) { throw 'Input probe changed or leaked local information.' }
    # A caller may have changed directory since PowerShell started.
    Push-Location -LiteralPath $root
    try {
        $relative = Get-SieEncodeRuntimeIdentity (Resolve-SieEncodeBuildPath './input')
        if ($relative.assembly.sha256 -ne $runtimeProof.assembly.sha256) { throw 'Wrong relative runtime path.' }
    } finally { Pop-Location }

    if ((Read-TestInputs '1.3.0').versionIncreases) { throw 'Same-version candidate described as a newer release.' }
    if (!(Read-TestInputs '255.255.65535').versionIncreases) { throw 'Valid limit rejected.' }
    Assert-InputRejected 'MSI downgrade' { Read-TestInputs '1.1.14' }
    foreach ($version in '','1.3','1.3.0.1','1.3.-1','256.0.0','1.256.0','1.3.65536') {
        Assert-InputRejected 'MSI ProductVersion' { Read-TestInputs $version }
    }
    Assert-InputRejected 'PackageVersion' { Read-TestInputs '1.3.1' '' }
    Assert-InputRejected 'separate' { Assert-SieEncodeReleasePaths $source $root @($source) }
    Assert-InputRejected 'separate' { Assert-SieEncodeReleasePaths $source $root @((Join-Path $source 'out')) }
    Assert-InputRejected 'separate' { Assert-SieEncodeReleasePaths $source $root @($root) }
    Assert-InputRejected 'separate' { Assert-SieEncodeReleasePaths $source $root @((Join-Path $root '../outside')) }

    Assert-InputRejected 'filesystem' { Resolve-SieEncodeBuildPath 'Env:PATH' }
    Assert-InputRejected 'separate' { Assert-SieEncodeReleasePaths $source (Join-Path $root 'out') @((Join-Path $root 'out')) }
    foreach ($rel in 'unexpected.json','de/extra.test') {
        $dirty = Join-Path $root ([Guid]::NewGuid().ToString('N'))
        Copy-Item -LiteralPath $source -Destination $dirty -Recurse
        $extra = Join-Path $dirty $rel
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $extra))
        [IO.File]::WriteAllText($extra, '{}')
        Assert-InputRejected 'unreviewed' { Assert-SieEncodeRuntimeCopy $dirty $runtimeProof }
    }
    $nested = Join-Path $source 'de'
    [void][IO.Directory]::CreateDirectory($nested)
    [IO.File]::WriteAllText((Join-Path $nested 'Synthetic.resources.dll'), 'synthetic')
    [IO.File]::WriteAllText((Join-Path $source 'runtime-defaults.sample.json'), '{}')
    $null = Get-SieEncodeRuntimeIdentity $source

    # The runtime build may replace only a separate, empty or identified output.
    $other = Join-Path $root 'other'
    Assert-SieEncodeRuntimeOutput $source $root $other
    [void][IO.Directory]::CreateDirectory($other)
    Assert-SieEncodeRuntimeOutput $source $root $other
    [IO.File]::WriteAllText((Join-Path $other 'preserve.txt'), 'synthetic')
    Assert-InputRejected 'unidentified' { Assert-SieEncodeRuntimeOutput $source $root $other }
    if (!(Test-Path -LiteralPath (Join-Path $other 'preserve.txt'))) { throw 'Output guard modified a file.' }
    Assert-InputRejected 'separate' { Assert-SieEncodeRuntimeOutput $source $root (Join-Path $source 'out') }
    Assert-InputRejected 'separate' { Assert-SieEncodeRuntimeOutput (Join-Path $other 'src') $root $other }

    Copy-Item -LiteralPath $source -Destination $staged -Recurse
    Assert-SieEncodeRuntimeOutput $source $root $staged
    Assert-SieEncodeRuntimeCopy $staged $runtimeProof
    $stagedExe = Join-Path $staged 'SieEncode.Runtime.exe'
    [IO.File]::AppendAllText($stagedExe, 'changed')
    Assert-InputRejected 'mismatch' { Assert-SieEncodeRuntimeCopy $staged $runtimeProof }
    $replacement = Get-SieEncodeRuntimeFile $staged 'SieEncode.Runtime.exe'
    $id.executable = $replacement
    $stagedId = Join-Path $staged 'BUILD-IDENTITY.json'
    $id | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $stagedId -Encoding UTF8
    Assert-InputRejected 'source changed' { Assert-SieEncodeRuntimeCopy $staged $runtimeProof }
    # Exercise the metadata transition only. This does not sign a binary.
    $runtimeProof['preSigningExecutableSha256'] = $runtimeProof.executable.sha256
    $runtimeProof['executable'] = $replacement
    $runtimeProof | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $stagedId -Encoding UTF8
    Assert-SieEncodeRuntimeCopy $staged $runtimeProof

    $id.executable = Get-SieEncodeRuntimeFile $source 'SieEncode.Runtime.exe'
    $id.assembly.file = '../SieEncode.Runtime.dll'
    Write-TestIdentity
    Assert-InputRejected 'mismatch' { Get-SieEncodeRuntimeIdentity $source }
    $id.assembly.file = 'SieEncode.Runtime.dll'
    $id.testsExecuted = 'false'
    Write-TestIdentity
    Assert-InputRejected 'metadata' { Get-SieEncodeRuntimeIdentity $source }
    $id.testsExecuted = $false
    $id.sourceHadUncommittedChanges = $true
    Write-TestIdentity
    $legacy = Get-SieEncodeRuntimeIdentity $source
    if ($legacy.testsExecuted -or !$legacy.sourceHadUncommittedChanges) { throw 'Provenance flags lost.' }
    $dll = Join-Path $source 'SieEncode.Runtime.dll'
    [IO.File]::WriteAllText($dll, ('x' * $id.assembly.bytes))
    Assert-InputRejected 'mismatch' { Get-SieEncodeRuntimeIdentity $source }
    Write-Host "PASS package input checks, $($failuresChecked.Count) negative cases, no MSI or signing"
}
finally {
    if (Test-Path -LiteralPath $root) {
        $resolved = (Resolve-Path -LiteralPath $root).Path
        if ($resolved -ne $root -or (Split-Path $resolved -Parent) -ne $base.TrimEnd([IO.Path]::DirectorySeparatorChar) -or
            (Split-Path $resolved -Leaf) -notmatch '\ASieEncode-inputs-[0-9a-f]{32}\z') { throw 'Unexpected fixture path.' }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
