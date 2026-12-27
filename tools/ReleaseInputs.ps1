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

function Assert-SieEncodeStudioLayout {
    param([xml]$Definition)
    $install = @($Definition.SelectNodes("//*[local-name()='Directory' and @Id='INSTALLFOLDER']"))
    $folders = @($Definition.SelectNodes("//*[local-name()='Directory' and @Id='INSTALLFOLDER']/*[local-name()='Directory']"))
    $groups = @($Definition.SelectNodes("//*[local-name()='ComponentGroupRef']"))
    if ($Definition.Wix.Product.MajorUpgrade.Schedule -cne 'afterInstallInitialize' -or
        $Definition.Wix.Product.MajorUpgrade.AllowSameVersionUpgrades -cne 'no' -or
        $Definition.Wix.Product.Upgrade.Id -ne $Definition.Wix.Product.UpgradeCode -or
        $Definition.Wix.Product.Upgrade.UpgradeVersion.Property -cne 'SIEENCODE_SAME_VERSION' -or
        $Definition.Wix.Product.Upgrade.UpgradeVersion.OnlyDetect -cne 'yes' -or
        $Definition.SelectSingleNode("//*[@Id='REINSTALLMODE']")) { throw 'Unexpected upgrade policy.' }
    if ($install.Count -ne 1 -or $install[0].Name -cne 'SieEncode' -or
        $folders.Count -ne 1 -or $folders[0].Id -cne 'StudioFolder' -or $folders[0].Name -cne 'Studio' -or
        $groups.Count -ne 1 -or $groups[0].Id -cne 'StudioComponents' -or
        $Definition.SelectSingleNode("//*[@Id='RuntimeFolder' or @Id='RuntimeComponents']")) {
        throw 'Installer must contain Studio only.'
    }
}

# Check the linked MSI, including every target path, independently of the WiX template.
function Test-SieEncodeInstallerFiles {
    param($Database, [string]$Studio)
    $directories = @{}
    $components = @{}
    $files = @{}
    $queries = @(
        'SELECT `Directory`,`Directory_Parent`,`DefaultDir` FROM `Directory`',
        'SELECT `Component`,`Directory_` FROM `Component`',
        'SELECT `File`,`Component_`,`FileName`,`FileSize` FROM `File`'
    )
    for ($i = 0; $i -lt $queries.Length; $i++) {
        $view = $Database.OpenView($queries[$i])
        try {
            [void]$view.Execute()
            while ($row = $view.Fetch()) {
                try {
                    $id = $row.StringData(1)
                    $parent = $row.StringData(2)
                    if ($i -eq 1) { $components.Add($id, $parent); continue }
                    $name = $row.StringData(3).Split(':')[0].Split('|')[-1]
                    if ($i -eq 0) {
                        $directories.Add($id, @{ Name = $name; Parent = $parent })
                        continue
                    }
                    $files.Add($id, @{ Name = $name; Component = $parent; Length = $row.IntegerData(4) })
                } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($row) }
            }
        }
        finally {
            [void]$view.Close()
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
        }
    }
    if ($directories['StudioFolder'].Parent -ne 'INSTALLFOLDER' -or $directories['StudioFolder'].Name -ne 'Studio' -or
        $directories['INSTALLFOLDER'].Parent -ne 'ProgramFiles64Folder' -or $directories['INSTALLFOLDER'].Name -ne 'SieEncode' -or
        $directories.ContainsKey('RuntimeFolder')) { throw 'Unexpected installer directory layout.' }
    $base = (Get-Item -LiteralPath $Studio).FullName.TrimEnd('\') + '\'
    $expected = @{}
    foreach ($file in Get-ChildItem -LiteralPath $base -Recurse -File -Force) {
        $expected.Add($file.FullName.Substring($base.Length), $file.Length)
    }
    foreach ($file in $files.Values) {
        $relative = $file.Name
        $current = $components[$file.Component]
        $visited = @{}
        while ($current -ne 'StudioFolder') {
            if (!$current -or $visited.ContainsKey($current) -or !$directories.ContainsKey($current)) {
                throw 'Installer file is outside Studio.'
            }
            $visited.Add($current, $true)
            $relative = $directories[$current].Name + '\' + $relative
            $current = $directories[$current].Parent
        }
        if (!$expected.ContainsKey($relative) -or $expected[$relative] -ne $file.Length) {
            throw 'Unexpected, duplicated or changed installer file.'
        }
        $expected.Remove($relative)
    }
    if ($expected.Count -or !$files.Count) { throw 'Missing Studio files in installer.' }
    return $files.Count
}

function Test-SieEncodeInstallerDatabase {
    param([string]$Msi, [string]$Studio, [string]$MsiProductVersion, [string]$UpgradeCode, [switch]$InstallerProbe)
    $windowsInstaller = New-Object -ComObject WindowsInstaller.Installer
    $msiDatabase = $null
    try {
        $msiDatabase = $windowsInstaller.OpenDatabase($Msi, 0)
        function Get-SieEncodeInstallerValues([string]$query, [int]$fieldCount) {
            $record = $null
            $view = $msiDatabase.OpenView($query)
            try {
                [void]$view.Execute()
                $record = $view.Fetch()
                if (-not $record) { return $null }
                return @(for ($field = 1; $field -le $fieldCount; $field++) { $record.StringData($field) })
            }
            finally {
                if ($record) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) }
                [void]$view.Close()
                [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
            }
        }
        if ($InstallerProbe) {
            $probeCondition = @(Get-SieEncodeInstallerValues 'SELECT `Condition` FROM `LaunchCondition` WHERE `Description`=''SieEncode installer test only''' 1)
            if ($probeCondition.Count -ne 1 -or $probeCondition[0] -cne '0') {
                throw 'Installer probe is missing its mandatory installation block.'
            }
        }
        $payloadCount = Test-SieEncodeInstallerFiles -Database $msiDatabase -Studio $studio
        $versionValues = @(Get-SieEncodeInstallerValues "SELECT Value FROM Property WHERE Property='ProductVersion'" 1)
        if ($versionValues.Count -ne 1 -or $versionValues[0] -ne $MsiProductVersion) {
            throw "MSI-Pruefung fehlgeschlagen: ProductVersion ist nicht $MsiProductVersion."
        }
        $upgradeValues = @(Get-SieEncodeInstallerValues "SELECT Value FROM Property WHERE Property='UpgradeCode'" 1)
        if ($upgradeValues.Count -ne 1 -or $upgradeValues[0] -ne $upgradeCode) {
            throw 'MSI-Pruefung fehlgeschlagen: abweichender UpgradeCode.'
        }
        $removed = [int](Get-SieEncodeInstallerValues "SELECT Sequence FROM InstallExecuteSequence WHERE Action='RemoveExistingProducts'" 1)
        $initialized = [int](Get-SieEncodeInstallerValues "SELECT Sequence FROM InstallExecuteSequence WHERE Action='InstallInitialize'" 1)
        $processComponents = [int](Get-SieEncodeInstallerValues "SELECT Sequence FROM InstallExecuteSequence WHERE Action='ProcessComponents'" 1)
        $upgrade = @(Get-SieEncodeInstallerValues 'SELECT `VersionMax`,`Attributes` FROM `Upgrade` WHERE `ActionProperty`=''WIX_UPGRADE_DETECTED''' 2)
        $downgrade = @(Get-SieEncodeInstallerValues 'SELECT `VersionMin`,`Attributes` FROM `Upgrade` WHERE `ActionProperty`=''WIX_DOWNGRADE_DETECTED''' 2)
        $same = @(Get-SieEncodeInstallerValues 'SELECT `VersionMin`,`VersionMax`,`Attributes`,`UpgradeCode` FROM `Upgrade` WHERE `ActionProperty`=''SIEENCODE_SAME_VERSION''' 4)
        $sameBlocked = Get-SieEncodeInstallerValues 'SELECT `Condition` FROM `LaunchCondition` WHERE `Condition`=''Installed OR NOT SIEENCODE_SAME_VERSION''' 1
        if (!$initialized -or $removed -le $initialized -or $removed -ge $processComponents -or
            $upgrade.Count -ne 2 -or $upgrade[0] -ne $MsiProductVersion -or ([int]$upgrade[1] -band 512) -or
            $downgrade.Count -ne 2 -or $downgrade[0] -ne $MsiProductVersion -or !([int]$downgrade[1] -band 2) -or
            $same.Count -ne 4 -or $same[0] -ne $MsiProductVersion -or $same[1] -ne $MsiProductVersion -or
            ([int]$same[2] -band 770) -ne 770 -or $same[3] -ne $UpgradeCode -or !$sameBlocked -or
            (Get-SieEncodeInstallerValues "SELECT Value FROM Property WHERE Property='REINSTALLMODE'" 1)) {
            throw 'Unexpected Studio upgrade version bounds, removal sequence or reinstall policy.'
        }
        $componentValues = @(Get-SieEncodeInstallerValues "SELECT Directory_,KeyPath FROM Component WHERE Component='StartMenuShortcuts'" 2)
        if ($componentValues.Count -ne 2 -or $componentValues[0] -ne 'ApplicationProgramsFolder' -or -not $componentValues[1]) {
            throw 'MSI-Pruefung fehlgeschlagen: RFiDGear-kompatible StartMenuShortcuts-Komponente fehlt.'
        }
        $featureValues = @(Get-SieEncodeInstallerValues "SELECT Feature_ FROM FeatureComponents WHERE Component_='StartMenuShortcuts'" 1)
        if ($featureValues.Count -ne 1 -or $featureValues[0] -ne 'StartMenu') {
            throw 'MSI-Pruefung fehlgeschlagen: StartMenuShortcuts ist nicht dem StartMenu-Feature zugeordnet.'
        }
        foreach ($expectedShortcut in @(
            @{ Id = 'StudioShortcut'; Arguments = '' }
        )) {
            $values = @(Get-SieEncodeInstallerValues "SELECT Directory_,Component_,Target,Arguments,Icon_ FROM Shortcut WHERE Shortcut='$($expectedShortcut.Id)'" 5)
            if ($values.Count -ne 5 -or
                $values[0] -ne 'ApplicationProgramsFolder' -or
                $values[1] -ne 'StartMenuShortcuts' -or
                $values[2] -ne '[StudioFolder]SieEncode.exe' -or
                $values[3] -ne $expectedShortcut.Arguments -or
                $values[4] -ne 'StartMenuIcon.exe') {
                throw "MSI-Pruefung fehlgeschlagen: $($expectedShortcut.Id) entspricht nicht dem RFiDGear-Shortcutvertrag."
            }
        }
        $stationShortcut = @(Get-SieEncodeInstallerValues "SELECT Shortcut FROM Shortcut WHERE Shortcut='StationShortcut'" 1 | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
        if ($stationShortcut.Count -ne 0) { throw 'MSI-Pruefung fehlgeschlagen: redundante Station-Verknuepfung ist noch enthalten.' }
        return $payloadCount
    }
    finally {
        if ($msiDatabase) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($msiDatabase) }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($windowsInstaller)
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
