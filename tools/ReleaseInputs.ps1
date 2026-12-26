# Input checks shared by the read-only rehearsal and the package build.
function Resolve-SieEncodeBuildPath {
    param([string]$Path)
    # Set-Location changes the PowerShell drive location, not the process CWD.
    $provider = $null
    $drive = $null
    $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path, [ref]$provider, [ref]$drive)
    if ($provider.Name -ne 'FileSystem') { throw 'Expected a filesystem build path.' }
    return [IO.Path]::GetFullPath($resolved)
}

function Get-SieEncodeMsiVersion {
    param([string]$Value)
    if ($Value -cnotmatch '\A(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})\z') {
        throw 'MSI ProductVersion must have three numeric fields (major.minor.build).'
    }
    $version = [version]$Value
    if ($version.Major -gt 255 -or $version.Minor -gt 255 -or $version.Build -gt 65535) {
        throw 'MSI ProductVersion exceeds the Windows Installer limits.'
    }
    return $version
}

# A synchronized directory may have a cloud reparse tag without redirecting
# its path. Reject filesystem links, including junctions, at the staging boundary.
function Test-SieEncodeLink {
    param([IO.FileSystemInfo]$Item)
    if (!($Item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
    return [bool]$Item.LinkTarget -or [bool](Get-Item -LiteralPath $Item.FullName -Force -ErrorAction Stop).LinkType
}

function Get-SieEncodeRuntimeFile {
    param([string]$Directory, [string]$Name)
    $item = Get-Item -LiteralPath (Join-Path $Directory $Name) -ErrorAction Stop
    if ($item.PSIsContainer -or $item.Length -le 0 -or (Test-SieEncodeLink $item)) {
        throw "Expected a regular, nonempty runtime file: $Name"
    }
    return [ordered]@{
        file = $Name
        sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
        bytes = $item.Length
    }
}

# WiX harvests the whole runtime directory. The binary manifest check runs
# separately after staging. Never silently include arbitrary local data files.
function Assert-SieEncodeRuntimeContents {
    param([string]$Directory)
    $sidecars = @('BUILD-IDENTITY.json','LICENSE','runtime-defaults.sample.json',
        'SieEncode.Runtime.deps.json','SieEncode.Runtime.runtimeconfig.json','liblogicalaccess.config')
    $root = [IO.DirectoryInfo]::new($Directory)
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push($root)
    while ($pending.Count) {
        $folder = $pending.Pop()
        if (Test-SieEncodeLink $folder) { throw 'Redirected runtime directory.' }
        foreach ($item in $folder.EnumerateFileSystemInfos()) {
            if ($item -is [IO.DirectoryInfo]) { $pending.Push($item); continue }
            if (Test-SieEncodeLink $item) { throw 'Redirected runtime file.' }
            if ($item.Extension -in '.dll','.exe','.rfext','.ocx') { continue }
            if ($folder.FullName -eq $root.FullName -and $item.Name -in $sidecars) { continue }
            throw 'Runtime contains unreviewed files. Use a clean runtime publish directory.'
        }
    }
}

function Get-SieEncodeRuntimeIdentity {
    param([string]$Directory)
    Assert-SieEncodeRuntimeContents $Directory
    $file = Get-Item -LiteralPath (Join-Path $Directory 'BUILD-IDENTITY.json') -ErrorAction Stop
    if ($file.PSIsContainer -or (Test-SieEncodeLink $file) -or $file.Length -gt 65536) {
        throw 'Invalid runtime BUILD-IDENTITY.json file.'
    }
    $id = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($id.schemaVersion -ne '1.0' -or $id.sourceCommit -isnot [string] -or
        $id.sourceCommit -notmatch '\A[0-9a-f]{40}\z' -or !$id.createdUtc -or
        $id.sourceHadUncommittedChanges -isnot [bool] -or $id.testsExecuted -isnot [bool]) {
        throw 'Invalid runtime build metadata.'
    }
    # Reconstruct the public fields. Never include a developer path or other
    # machine-local properties from the source build in the staged installer.
    $verified = [ordered]@{
        schemaVersion = '1.0'
        createdUtc = ([DateTimeOffset]$id.createdUtc).UtcDateTime.ToString('o')
        sourceCommit = $id.sourceCommit
        sourceHadUncommittedChanges = $id.sourceHadUncommittedChanges
        testsExecuted = $id.testsExecuted
    }
    foreach ($part in 'executable','assembly') {
        $name = if ($part -eq 'executable') { 'SieEncode.Runtime.exe' } else { 'SieEncode.Runtime.dll' }
        $actual = Get-SieEncodeRuntimeFile $Directory $name
        $record = $id.$part
        if ($record.file -isnot [string] -or $record.file -cne $name -or
            $record.sha256 -isnot [string] -or $record.sha256 -ne $actual.sha256 -or
            ($record.bytes -isnot [long] -and $record.bytes -isnot [int]) -or $record.bytes -ne $actual.bytes) {
            throw "Runtime build identity mismatch: $name"
        }
        $verified[$part] = $actual
    }
    if ($id.PSObject.Properties['preSigningExecutableSha256']) {
        $hash = $id.preSigningExecutableSha256
        if ($hash -isnot [string] -or $hash -cnotmatch '\A[0-9A-F]{64}\z') {
            throw 'Invalid original executable fingerprint.'
        }
        $verified['preSigningExecutableSha256'] = $hash
    }
    return $verified
}

function Assert-SieEncodeRuntimeCopy {
    param([string]$Directory, $Expected)
    $actual = Get-SieEncodeRuntimeIdentity $Directory
    if (($actual | ConvertTo-Json -Depth 4 -Compress) -cne ($Expected | ConvertTo-Json -Depth 4 -Compress)) {
        throw 'Runtime source changed while staging the package.'
    }
}

function Assert-SieEncodeRuntimeOutput {
    param([string]$SourceRoot, [string]$WorkspaceRoot, [string]$OutputPath)
    Assert-SieEncodeReleasePaths $SourceRoot $WorkspaceRoot @($OutputPath)
    if (!(Test-Path -LiteralPath $OutputPath)) { return }
    if ((Test-Path -LiteralPath $OutputPath -PathType Container) -and
        !(Get-ChildItem -LiteralPath $OutputPath -Force -ErrorAction Stop | Select-Object -First 1)) { return }
    try { $null = Get-SieEncodeRuntimeIdentity $OutputPath }
    catch { throw 'Cannot replace an unidentified runtime output. Choose a new empty output directory.' }
}

function Assert-SieEncodeReleasePaths {
    param([string]$RuntimeDirectory, [string]$ArtifactsRoot, [string[]]$OutputDirectories)
    $separator = [IO.Path]::DirectorySeparatorChar
    $source = [IO.Path]::GetFullPath($RuntimeDirectory).TrimEnd($separator) + $separator
    for ($entry = [IO.DirectoryInfo]::new($source); $entry; $entry = $entry.Parent) {
        if ($entry.Exists -and (Test-SieEncodeLink $entry)) { throw 'Runtime source must not use a redirected directory.' }
    }
    $base = [IO.Path]::GetFullPath($ArtifactsRoot).TrimEnd($separator) + $separator
    foreach ($output in $OutputDirectories) {
        $path = [IO.Path]::GetFullPath($output).TrimEnd($separator) + $separator
        if ($path -eq $base -or !$path.StartsWith($base, [StringComparison]::OrdinalIgnoreCase) -or
            $path.StartsWith($source, [StringComparison]::OrdinalIgnoreCase) -or
            $source.StartsWith($path, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Runtime and release output directories must be separate.'
        }
        for ($entry = [IO.DirectoryInfo]::new($path); $entry -and
             ($entry.FullName.TrimEnd($separator) + $separator).StartsWith($base, [StringComparison]::OrdinalIgnoreCase);
             $entry = $entry.Parent) {
            if ($entry.Exists -and (Test-SieEncodeLink $entry)) {
                throw 'Release output must not use a redirected directory.'
            }
        }
    }
}
