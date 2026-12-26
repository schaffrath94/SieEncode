#Requires -Version 7.4
<#
.SYNOPSIS
  Build and inspect a local linux/amd64 SDK test archive. No daemon, push or runtime start.
.DESCRIPTION
  The build context mirrors the Dockerfile and contains only server and Core sources.
  Fetches the Microsoft runtime base image. Requires dotnet and tar. The result remains
  in an individual temporary directory. This does not execute the Dockerfile or test EFS.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = Split-Path -Parent $PSScriptRoot
$stage = [IO.Directory]::CreateTempSubdirectory('SieEncode-container-').FullName
$archive = Join-Path $stage 'sieencode-sync.tar'
Push-Location -LiteralPath $repository
try {
    foreach ($file in 'global.json','NuGet.Config','Directory.Build.props') {
        Copy-Item -LiteralPath $file -Destination $stage
    }
    foreach ($component in 'Core','SyncServer') {
        $source = "src/RFiDGear.Builder.$component"
        $dest = New-Item -ItemType Directory -Path (Join-Path $stage $source)
        Get-ChildItem -LiteralPath $source -File | Where-Object Extension -In '.cs','.csproj' | Copy-Item -Destination $dest.FullName
    }
    $docker = Get-Content -LiteralPath src/RFiDGear.Builder.SyncServer/Dockerfile -Raw
    foreach ($required in @('USER $APP_UID', 'EXPOSE 8443', 'FROM mcr.microsoft.com/dotnet/aspnet:8.0',
            'FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build', 'ENV ASPNETCORE_HTTP_PORTS=""',
            'ENTRYPOINT ["dotnet", "RFiDGear.Builder.SyncServer.dll"]')) {
        if (!$docker.Contains($required)) { throw "Recheck the SDK mirror against the Dockerfile. Missing $required" }
    }
    $envXml = [regex]::Matches($docker,'(?m)^\s*(?:ENV )?((?:SIEENCODE_SYNC_[A-Z_]+)|DOTNET_EnableDiagnostics)=([A-Za-z0-9/.-]+)') | ForEach-Object {
        '<ContainerEnvironmentVariable Include="' + $_.Groups[1].Value + '" Value="' + $_.Groups[2].Value + '" />'
    }
    if ($envXml.Count -ne 5) { throw 'Unexpected Dockerfile environment.' }
    $targets = '<Project><ItemGroup><ContainerEnvironmentVariable Include="ASPNETCORE_HTTP_PORTS" Value="" />' + ($envXml -join '') + '<ContainerPort Include="8443" Type="tcp" /></ItemGroup></Project>'
    Set-Content -LiteralPath (Join-Path $stage 'Directory.Build.targets') -Value $targets -Encoding utf8
    Set-Location -LiteralPath $stage
    $project = 'src/RFiDGear.Builder.SyncServer/RFiDGear.Builder.SyncServer.csproj'
    $properties = @('-p:UseAppHost=false', '-p:ContainerRepository=sieencode-sync',
        '-p:ContainerImageTag=check', '-p:ContainerBaseImage=mcr.microsoft.com/dotnet/aspnet:8.0',
        '-p:ContainerUser=1654', "-p:ContainerArchiveOutputPath=$archive")
    $sdk = dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Requested SDK unavailable.' }
    dotnet publish $project -c Release --configfile NuGet.Config -r linux-x64 --no-self-contained @properties -t:PublishContainer -m:1
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $archive -PathType Leaf)) { throw 'Local archive build failed.' }
}
finally { Pop-Location }

# Read the configuration without extracting any filesystem content.
$manifest = tar -xOf "$archive" manifest.json | ConvertFrom-Json
if ($manifest.Config -cnotmatch '^[a-f0-9]{64}\.json$') { throw 'Invalid image configuration name.' }
$config = tar -xOf "$archive" $manifest.Config | ConvertFrom-Json -AsHashtable
$cfg = $config.config
if ($config.os -ne 'linux' -or $config.architecture -ne 'amd64' -or $cfg.User -ne '1654' -or
    $cfg.WorkingDir -ne '/app' -or ($cfg.Entrypoint -join ' ') -cne 'dotnet RFiDGear.Builder.SyncServer.dll' -or
    $cfg.ExposedPorts.Count -ne 1 -or !$cfg.ExposedPorts.Contains('8443/tcp') -or
    ($manifest.RepoTags -join '') -ne 'sieencode-sync:check') { throw 'Image configuration mismatch.' }
$expected = @('SIEENCODE_SYNC_HOSTING=fargate', 'SIEENCODE_SYNC_START_MODE=existing',
    'SIEENCODE_SYNC_STATE_FILE=/var/lib/sieencode/live/central-state.json', 'SIEENCODE_SYNC_PORT=8443')
$provided = @($cfg.Env | Where-Object { $_ -like 'SIEENCODE*' })
if ($cfg.Env -cnotcontains 'ASPNETCORE_HTTP_PORTS=' -or $cfg.Env -cnotcontains 'DOTNET_EnableDiagnostics=0' -or
    $cfg.Env -cnotcontains 'APP_UID=1654' -or (Compare-Object $expected $provided -CaseSensitive)) {
    throw 'Invalid or unexpected server environment.'
}
if ($cfg.Labels['net.dot.sdk.version'] -ne $sdk) { throw 'SDK identity mismatch.' }
if ($manifest.Layers.Count -ne $config.rootfs.diff_ids.Count) { throw 'Missing layers.' }

function Get-StreamDigest([IO.Stream] $Stream) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Stream))
}

function Confirm-ServerLayer([IO.MemoryStream] $Layer) {
    $publish = Join-Path $stage 'src/RFiDGear.Builder.SyncServer/bin/Release/net8.0/linux-x64/publish'
    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-ChildItem -LiteralPath $publish -File) {
        if ($file.Name -cnotmatch '^RFiDGear\.Builder\.(Core|SyncServer)\.(dll|pdb|deps\.json|runtimeconfig\.json)$') {
            throw 'Unexpected application file.'
        }
        $files.Add('app/' + $file.Name, (Get-FileHash -LiteralPath $file.FullName).Hash)
    }
    if ($files.Count -ne 6) { throw 'Unexpected number of application files.' }
    $Layer.Position = 0
    $gzip = [IO.Compression.GZipStream]::new($Layer, [IO.Compression.CompressionMode]::Decompress, $true)
    $reader = [System.Formats.Tar.TarReader]::new($gzip)
    try {
        while ($null -ne ($file = $reader.GetNextEntry())) {
            if ($file.EntryType -eq 'Directory' -and $file.Name.TrimEnd('/') -ceq 'app') { continue }
            if ($file.EntryType -ne 'RegularFile' -or !$files.ContainsKey($file.Name) -or
                (Get-StreamDigest $file.DataStream) -ne $files[$file.Name]) { throw 'Unexpected or modified image file.' }
            [void]$files.Remove($file.Name)
        }
    }
    finally { $reader.Dispose() }
    if ($files.Count -ne 0) { throw 'Incomplete application layer.' }
}

# Check the image configuration, each compressed layer, each uncompressed
# diff ID and the final server payload. Never unpack the image on the host.
$stream = [IO.File]::OpenRead($archive)
$reader = [System.Formats.Tar.TarReader]::new($stream)
$index = 0
$checkedConfig = 0
try {
    while ($null -ne ($entry = $reader.GetNextEntry())) {
        if ($entry.Name -eq $manifest.Config) {
            if ((Get-StreamDigest $entry.DataStream) + '.json' -ne $manifest.Config) { throw 'Configuration digest mismatch.' }
            $checkedConfig++
            continue
        }
        if ($entry.Name -eq 'manifest.json') { continue }
        if ($entry.Name -cnotmatch '^[a-f0-9]{64}/layer\.tar$' -or $entry.Name -cne $manifest.Layers[$index]) {
            throw 'Unexpected archive entry or layer order.'
        }
        $compressed = [IO.MemoryStream]::new()
        try {
            $entry.DataStream.CopyTo($compressed)
            $compressed.Position = 0
            if ((Get-StreamDigest $compressed) + '/layer.tar' -ne $entry.Name) { throw "Layer $index digest mismatch." }
            $compressed.Position = 0
            $gzip = [IO.Compression.GZipStream]::new($compressed, [IO.Compression.CompressionMode]::Decompress, $true)
            try { $digest = Get-StreamDigest $gzip }
            finally { $gzip.Dispose() }
            if ("sha256:$digest" -ne $config.rootfs.diff_ids[$index]) { throw "Layer $index diff ID mismatch." }
            if ($index -eq $manifest.Layers.Count - 1) { Confirm-ServerLayer $compressed }
        }
        finally { $compressed.Dispose() }
        $index++
    }
}
finally { $reader.Dispose() }
if ($index -lt 1 -or $index -ne $manifest.Layers.Count -or $checkedConfig -ne 1) { throw 'Verification incomplete.' }

[pscustomobject]@{
    Sdk = $sdk
    Platform = "$($config.os)/$($config.architecture)"
    User = $cfg.User
    Port = $cfg.ExposedPorts.Keys -join ','
    BaseDigest = $cfg.Labels['org.opencontainers.image.base.digest']
    ConfigDigest = $manifest.Config.Replace('.json', '')
    LayersVerified = $index
    Archive = $archive
    Sha256 = (Get-FileHash -LiteralPath $archive).Hash
}
