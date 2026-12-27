[CmdletBinding()]
param()

# No Runtime checkout, private fixtures, NuGet access or real binaries are needed.
$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot 'Test-DistributionNotices.ps1'
$source = Join-Path $PSScriptRoot '../legal'
$workspace = Join-Path $PSScriptRoot '../tmp/ci'
$root = Join-Path $workspace ('notices-' + [guid]::NewGuid().ToString('N'))
$studio = Join-Path $root 'Studio'
$runtime = Join-Path $root 'Runtime'
$legal = Join-Path $studio 'Legal'

function Set-SampleManifest([string]$Folder, [string]$App, [string]$Extra = '', [string]$Hash = '') {
    $target = '.NETCoreApp,Version=v8.0/win-x64'
    $pack = 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/8.0.34'
    $assets = @{
        "$App/1.0" = @{ runtime = @{ "$App.dll" = @{} } }
        $pack = @{ runtime = @{ 'System.Runtime.dll' = @{} } }
        'Unused/1.0' = @{}
    }
    $libraries = @{
        "$App/1.0" = @{ type = 'project' }
        $pack = @{ type = 'runtimepack' }
        'Unused/1.0' = @{ type = 'package' }
    }
    if ($App -eq 'SieEncode') {
        foreach ($name in 'RFiDGear.Builder.Core','RFiDGear.Builder.RfPrj','RFiDGear.Builder.Runtime') {
            $assets["$name/1.0"] = @{ runtime = @{ "$name.dll" = @{} } }
            $libraries["$name/1.0"] = @{ type = 'project' }
        }
    }
    if ($Extra) {
        $assets[$Extra] = @{ runtime = @{ 'Newtonsoft.Json.dll' = @{} } }
        $libraries[$Extra] = @{ type = 'package'; sha512 = $Hash }
    }
    @{ runtimeTarget = @{ name = $target }; targets = @{ $target = $assets }; libraries = $libraries } |
        ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Folder "$App.deps.json") -Encoding UTF8
}

$negativeChecks = [Collections.Generic.List[string]]::new()
function Assert-Rejected([string]$Reason, [hashtable]$Options = @{ Runtime = $runtime }) {
    try { & $check -LegalRoot $legal -Studio $studio @Options 6>$null }
    catch {
        if ($_.Exception.Message -like "$Reason*") { $negativeChecks.Add($Reason); return }
        throw
    }
    throw "Expected notice check rejection: $Reason"
}

New-Item -ItemType Directory -Force -Path $studio,$runtime | Out-Null
try {
    Copy-Item -LiteralPath $source -Destination $legal -Recurse
    $license = Join-Path $runtime 'LICENSE'
    Copy-Item -LiteralPath (Join-Path $legal 'RFiDGear-MIT-LICENSE.txt') -Destination $license
    Set-SampleManifest $studio 'SieEncode'
    Set-SampleManifest $runtime 'SieEncode.Runtime'
    & $check -LegalRoot $legal -Studio $studio -Runtime $runtime

    $only = @{ StudioOnly = $true }
    Assert-Rejected 'StudioOnly requires' @{ StudioOnly = $true; Runtime = $runtime }
    Assert-Rejected 'Missing Studio file:' $only
    foreach ($name in 'SieEncode.exe','SieEncode.dll','SieEncode.runtimeconfig.json','RFiDGear.Builder.Core.dll',
        'RFiDGear.Builder.Runtime.dll','RFiDGear.Builder.RfPrj.dll','System.Runtime.dll') {
        [IO.File]::WriteAllText((Join-Path $studio $name), 'synthetic')
    }
    & $check -LegalRoot $legal -Studio $studio -StudioOnly
    foreach ($name in 'SieEncode.Runtime.exe','RFiDGear.exe','RFiDGear.dll','liblogicalaccess.dll','Legacy.rfext',
        'synthetic.rfprj','synthetic.keys.vault.json','synthetic.group-private.json','test.pfx','reader.cmd','old.zip','settings.json','private.base.json') {
        $testFile = Join-Path $legal $name
        [IO.File]::WriteAllText($testFile, 'synthetic')
        Assert-Rejected 'Unexpected host' $only
        Remove-Item -LiteralPath $testFile
    }
    Set-SampleManifest $studio 'SieEncode' 'Newtonsoft.Json/999.0.0'
    Assert-Rejected 'Non-framework package' $only
    Set-SampleManifest $studio 'SieEncode'
    $package = (Get-Content (Join-Path $legal 'components.json') -Raw | ConvertFrom-Json).packages |
        Where-Object { $_.id -like 'Newtonsoft.Json/*' }
    Set-SampleManifest $runtime 'SieEncode.Runtime' 'Newtonsoft.Json/999.0.0'
    Assert-Rejected 'Unreviewed package:'
    Set-SampleManifest $runtime 'SieEncode.Runtime' $package.id 'wrong'
    Assert-Rejected 'Unexpected package type or content hash:'
    Set-SampleManifest $runtime 'SieEncode.Runtime' $package.id $package.sha512
    Assert-Rejected 'Unreviewed package file:'
    Set-Content -LiteralPath (Join-Path $runtime 'Newtonsoft.Json.dll') -Value 'test double'
    Assert-Rejected 'Unreviewed package file:'
    Set-SampleManifest $runtime 'SieEncode.Runtime'
    Assert-Rejected 'Unexpected binary outside dependency manifest:'
    Set-Content -LiteralPath $license -Value 'different license'
    Assert-Rejected 'Runtime LICENSE does not match'
    $text = Join-Path $legal 'components/Pkcs11Interop-Notice.txt'
    Set-Content -LiteralPath $text -Value 'truncated'
    Assert-Rejected 'Changed license text:'
    Rename-Item -LiteralPath $text -NewName 'removed.txt'
    Assert-Rejected 'Missing license text:'
    Write-Host "Distribution notices: Studio and historical fixture, $($negativeChecks.Count) negative checks passed."
}
finally {
    $path = (Resolve-Path -LiteralPath $root).Path
    if ([IO.Path]::GetDirectoryName($path) -eq (Resolve-Path -LiteralPath $workspace).Path -and
        [IO.Path]::GetFileName($path) -match '^notices-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
