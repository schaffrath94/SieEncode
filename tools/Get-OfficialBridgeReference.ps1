#Requires -Version 7.4
<#
.SYNOPSIS
  Independently reproduce the RFiDGear 2.3.0 x64 file references from the published bundle.
.DESCRIPTION
  Windows, trusted WiX 3.14.1 installation. No network, installation or registry changes.
  The installer is read as data. This never approves a new version or the local copy.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Bundle,
    [Parameter(Mandatory)][string]$DarkExe,
    [hashtable]$TestAssemblies
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'WiX 3.14.1 on Windows is required.' }
$dark = Get-Item -LiteralPath $DarkExe
if ($dark.Name -ne 'dark.exe' -or $dark.VersionInfo.ProductVersion -ne '3.14.1.8722' -or
    (Get-FileHash -LiteralPath $dark.FullName).Hash -ne 'A5717DB404E5B7CF10C40272D3A206BBE39A579FDB1DD378BA20A0C7419078E7') {
    throw 'Select dark.exe from the reviewed WiX 3.14.1 distribution.'
}

function Expand-VerifiedPackage([string]$File, [string]$Digest, [string]$Output) {
    $stream = [IO.File]::OpenRead($File)
    try {
        if ((Get-FileHash -InputStream $stream).Hash -ne $Digest) { throw 'Unexpected installer hash.' }
        & $dark.FullName -nologo -x $Output $File "$Output.wxs" *> "$Output.log"
        if ($LASTEXITCODE) { throw 'Failed to extract WiX data.' }
    }
    finally { $stream.Dispose() }
}

# Exact release asset and its embedded x64 MSI. Never execute either one.
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$lab = [IO.Directory]::CreateTempSubdirectory('SieEncode-WixReference-')
try {
    $out = $lab.FullName
    Expand-VerifiedPackage (Resolve-Path -LiteralPath $Bundle).Path '404A2C5CAA848BCF9CC6314CD28F80CABC7C82DE05EDA9E7F80ED31EB92DEE41' "$out/bundle"
    $msi = @(Get-ChildItem -LiteralPath "$out/bundle" -Filter 'RFiDGear_Setup_x64.msi' -Recurse -File)
    if ($msi.Count -ne 1) { throw 'Expected one x64 MSI.' }
    Expand-VerifiedPackage $msi[0].FullName 'B373197C54AF5222294DBE3A8440002BC239C6E37450F8A4B6ADBE2FF0241E42' "$out/msi"

    [xml]$wix = Get-Content -LiteralPath "$out/msi.wxs" -Raw
    $product = $wix.SelectSingleNode("//*[local-name()='Product']")
    if ($product.Version -ne '2.3.0.0' -or $product.Id -ne '{A52D6B31-7B6B-4BFD-B166-8630BD3BE475}') {
        throw 'Unexpected RFiDGear product identity.'
    }
    $expected = @{
        INSTALLDIR = @(149, 98352183, 'BE1D2420241A446ABCAFFE72344369591A5ED6AC90F16872B1FC532F8EFB98EB')
        RFiDGearExtensionsFolder = @(0, 0, 'E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855')
    }
    $roots = 'INSTALLDIR', 'RFiDGearExtensionsFolder'
    $sourceRoot = [IO.Path]::GetFullPath("$out/msi/File/")
    $files = foreach ($file in $wix.SelectNodes("//*[local-name()='File']")) {
        $path = $file.GetAttribute('Name')
        $directory = $file.ParentNode.ParentNode
        while ($directory.LocalName -eq 'Directory' -and $directory.Id -notin $roots) {
            $path = $directory.GetAttribute('Name') + '/' + $path
            $directory = $directory.ParentNode
        }
        $source = [IO.Path]::GetFullPath($file.GetAttribute('Source'))
        if ($directory.Id -notin $roots -or !$source.StartsWith($sourceRoot, [StringComparison]::OrdinalIgnoreCase) -or
            $path -match '(^|/)\.{1,2}(/|$)|[\\:\x00-\x1f]') { throw 'Unexpected MSI file layout.' }
        [pscustomobject]@{
            Source = $source
            Scope = $directory.Id
            File = $path
            Size = (Get-Item -LiteralPath $source).Length
            Hash = (Get-FileHash -LiteralPath $source).Hash
        }
    }

    foreach ($scope in $roots) {
        $set = @($files | Where-Object { $_.Scope -eq $scope })
        if (@($set | Select-Object -ExpandProperty File | Sort-Object -Unique).Count -ne $set.Count) {
            throw 'Duplicate MSI file.'
        }
        # The path is relative, slash-separated and case-sensitive. Each line ends in LF, including the last.
        $rows = [string[]]@($set | ForEach-Object { $_.File + [char]9 + $_.Hash + [char]10 })
        [Array]::Sort($rows, [StringComparer]::Ordinal)
        $bytes = [Text.Encoding]::UTF8.GetBytes(($rows -join ''))
        $result = [pscustomobject]@{
            Root = $scope
            Count = $set.Count
            Bytes = [long]($set | Measure-Object -Property Size -Sum).Sum
            TreeSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
        }
        $count, $size, $hash = $expected[$scope]
        if ($result.Count -ne $count -or $result.Bytes -ne $size -or $result.TreeSha256 -cne $hash) {
            throw 'The extracted tree does not match the reviewed release.'
        }
        $result
    }

    # The optional caller is the isolated software test host. Only return the four
    # managed assemblies from the verified tree, never the setup, apphost or reader.
    if ($PSBoundParameters.ContainsKey('TestAssemblies')) {
        if ($null -eq $TestAssemblies -or $TestAssemblies.Count) { throw 'Expected an empty test assembly table.' }
        foreach ($name in 'RFiDGear.dll', 'RFiDGear.Bridge.Contracts.dll', 'RFiDGear.Contracts.dll', 'RFiDGear.ExtensionSdk.dll') {
            $item = @($files | Where-Object { $_.Scope -ceq 'INSTALLDIR' -and $_.File -ceq $name })
            if ($item.Count -ne 1) { throw 'Missing managed test assembly.' }
            $data = [IO.File]::ReadAllBytes($item[0].Source)
            if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data)) -cne $item[0].Hash) {
                throw 'Managed test assembly changed since extraction.'
            }
            $TestAssemblies.Add($name, $data)
        }
    }
}
finally {
    $lab.Refresh()
    if ($lab.Exists -and !$lab.LinkTarget -and $lab.Name.StartsWith('SieEncode-WixReference-') -and
        $lab.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator($temp) -and
        (Resolve-Path -LiteralPath $lab.FullName).Path -eq $lab.FullName) {
        Remove-Item -LiteralPath $lab.FullName -Recurse -Force
    }
}
