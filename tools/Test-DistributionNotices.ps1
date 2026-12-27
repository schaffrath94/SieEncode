[CmdletBinding()]
param(
    [string]$LegalRoot,
    [string]$Studio,
    [string]$Runtime,
    [switch]$StudioOnly
)

# A check of the shipped files and their notices, not legal clearance.
$ErrorActionPreference = 'Stop'
if (!$LegalRoot) { $LegalRoot = Join-Path $PSScriptRoot '../legal' }
if ($StudioOnly) {
    if (!$Studio -or $PSBoundParameters.ContainsKey('Runtime')) { throw 'StudioOnly requires Studio without Runtime.' }
} elseif ([bool]$Studio -ne [bool]$Runtime) { throw 'Supply both Studio and Runtime for a payload check.' }

function Get-NoticeHash([string]$Path) {
    # Git text checkouts may use CRLF. Files under components/ retain their original bytes.
    $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Path).Path).Replace("`r`n", "`n")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '') }
    finally { $sha.Dispose() }
}

$catalog = Get-Content -LiteralPath (Join-Path $LegalRoot 'components.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$notice = Get-Content -LiteralPath (Join-Path $LegalRoot 'THIRD-PARTY-NOTICES.md') -Raw -Encoding UTF8
$packages = @{}
$requiredTexts = @($catalog.base)
if ($requiredTexts -notcontains 'RFiDGear-MIT-LICENSE.txt') { throw 'Missing RFiDGear MIT notice reference.' }
foreach ($pkg in $catalog.packages) {
    if (!$pkg.id -or $packages.ContainsKey($pkg.id) -or !$pkg.texts -or
        $notice -cnotmatch ('(?<![\w.-])' + [regex]::Escape($pkg.id) + '(?![\w.-])')) {
        throw "Missing or duplicate package notice: $($pkg.id)"
    }
    $packages[$pkg.id] = $pkg
    $requiredTexts += $pkg.texts
}
if (!$packages.Count) { throw 'Empty notice catalog.' }
foreach ($file in ($requiredTexts | Sort-Object -Unique)) {
    if ($file -notmatch '^(components/)?[A-Za-z0-9._-]+\.txt$') { throw "Invalid notice path: $file" }
    $path = Join-Path $LegalRoot $file
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing license text: $file" }
    $hash = if ($file.StartsWith('components/')) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
            else { Get-NoticeHash $path }
    if ($hash -ne $catalog.sha256.$file) { throw "Changed license text: $file" }
}
Write-Host "Notices checked: $($packages.Count) package versions, $(@($requiredTexts | Sort-Object -Unique).Count) texts."
if (!$Studio) { return }

function Test-PublishedFiles([string]$Folder, [string]$App, [string[]]$Projects) {
    $root = (Resolve-Path -LiteralPath $Folder).Path
    $deps = Get-Content -LiteralPath (Join-Path $root "$App.deps.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    $target = $deps.targets.($deps.runtimeTarget.name)
    if (!$target -or $deps.runtimeTarget.name -notlike '*/win-x64') { throw "Expected win-x64 dependencies for $App." }
    $allowed = @{ "$App.exe" = $true }
    $checked = 0
    $appFound = $false
    $hasRuntimePack = $false
    foreach ($entry in $target.PSObject.Properties) {
        $key = $entry.Name
        $meta = $deps.libraries.$key
        $assets = @(foreach ($kind in 'runtime','native','resources','runtimeTargets') {
            foreach ($item in $entry.Value.$kind.PSObject.Properties) {
                if ($item.Name) { [IO.Path]::GetFileName($item.Name) }
            }
        })
        if (!$assets.Count) {
            # No files selected for this RID (e.g. macOS packages in the dependency graph).
            if ($key -like 'LibLogicalAccessNetCE.Native/*') {
                Write-Warning "$App has no selected native assets for $key. Verify the reader backend separately."
            }
            continue
        }
        foreach ($name in $assets) { $allowed[$name] = $true }
        if ($meta.type -eq 'project') {
            $project = $key.Split('/')[0]
            if ($Projects -notcontains $project -or
                @($assets | Where-Object { $_ -notin "$project.dll","$project.resources.dll" }).Count) {
                throw "Unreviewed bundled project: $key"
            }
            if ($project -eq $App -and $assets -contains "$App.dll") { $appFound = $true }
            continue
        }
        if ($StudioOnly -and $meta.type -ne 'runtimepack') { throw "Non-framework package in separate host build: $key" }
        $id = $key -replace '^runtimepack\.', ''
        $pkg = $packages[$id]
        if (!$pkg) { throw "Unreviewed package: $key" }
        if ($meta.type -eq 'runtimepack' -and $key -like 'runtimepack.*' -and !$pkg.files) {
            $hasRuntimePack = $true
        }
        elseif ($meta.type -eq 'package' -and $pkg.files -and $pkg.sha512 -and $pkg.sha512 -ceq $meta.sha512) {
            # Compare the NuGet contentHash, then the actual file bytes (the signed .nupkg has a separate hash).
            if ($assets.Count -ne @($pkg.files.PSObject.Properties).Count) { throw "Changed asset list: $key" }
            foreach ($name in $assets) {
                $file = Join-Path $root $name
                if (!$pkg.files.$name -or !(Test-Path -LiteralPath $file -PathType Leaf) -or
                    (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $pkg.files.$name) {
                    throw "Unreviewed package file: $key / $name"
                }
            }
        }
        else { throw "Unexpected package type or content hash: $key" }
        $checked++
    }
    if (!$appFound -or !$hasRuntimePack) { throw "Incomplete dependency manifest: $App" }
    if ($StudioOnly) {
        foreach ($required in @('SieEncode.exe', 'SieEncode.runtimeconfig.json') + @($Projects | ForEach-Object { "$_.dll" })) {
            if (!(Test-Path -LiteralPath (Join-Path $root $required) -PathType Leaf) -or
                ($required.EndsWith('.dll') -and !$allowed.ContainsKey($required))) { throw "Missing Studio file: $required" }
        }
    }
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File -Force) {
        if ($file.Extension -notin '.dll','.exe','.rfext','.ocx','.so','.dylib','.nupkg','.msi','.msix') { continue }
        $relative = $file.FullName.Substring($root.Length + 1)
        if ($allowed.ContainsKey($relative)) { continue }
        # The Windows Desktop pack also publishes localized satellite assemblies.
        if ($relative -match '^[a-z]{2,3}(?:-[a-z0-9]+)*[\\/]([^\\/]+)\.resources\.dll$' -and
            ($allowed.ContainsKey($file.Name) -or $allowed.ContainsKey($Matches[1] + '.dll'))) { continue }
        throw "Unexpected binary outside dependency manifest: $App / $relative"
    }
    Write-Host "$App checked against notices: $checked external packages with assets."
}

if ($StudioOnly) {
    $prefix = (Get-Item -LiteralPath $Studio).FullName.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    foreach ($item in Get-ChildItem -LiteralPath $Studio -Recurse -Force) {
        $relative = $item.FullName.Substring($prefix.Length).Replace('\','/')
        if (!$item.PSIsContainer -and $item.Extension -eq '.json' -and
            $relative -notin 'SieEncode.deps.json','SieEncode.runtimeconfig.json','Legal/components.json','assets/test-fixtures/Synthetic-AES-Mixed.base.json') {
            throw 'Unexpected host, private data or executable payload in Studio.'
        }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint -or
            ($item.PSIsContainer -and $item.Name -in 'Runtime','RFiDGear') -or
            $item.Name -match '^(?:SieEncode\.Runtime\.|RFiDGear\.(?:exe$|dll$|Bridge\.|deps\.|runtimeconfig\.)|liblogicalaccess.*\.(?:config|dll)$)' -or
            $item.Name -match '\.(?:pfx|p12|key|pem|rfext|rfprj|seproj|vault\.json|group-private\.json|zip|7z|cmd|ps1)$') {
            throw 'Unexpected host, private data or executable payload in Studio.'
        }
    }
    Test-PublishedFiles $Studio 'SieEncode' @('SieEncode','RFiDGear.Builder.Core','RFiDGear.Builder.RfPrj','RFiDGear.Builder.Runtime')
    return
}
# Historical bundle checks still require both payloads and the reviewed license.
if ((Get-NoticeHash (Join-Path $Runtime 'LICENSE')) -ne $catalog.sha256.'RFiDGear-MIT-LICENSE.txt') {
    throw 'Runtime LICENSE does not match the reviewed RFiDGear MIT notice.'
}
Test-PublishedFiles $Studio 'SieEncode' @('SieEncode','RFiDGear.Builder.Core','RFiDGear.Builder.RfPrj','RFiDGear.Builder.Runtime')
Test-PublishedFiles $Runtime 'SieEncode.Runtime' @('SieEncode.Runtime')
