[CmdletBinding()]
param(
    [string]$RuntimeSource = '',
    [string]$ArtifactsPath = '',
    [string]$WixBin = $env:WIX_BIN,
    [string]$PackageVersion = '',
    [string]$MsiProductVersion = '',
    [string]$CodeSigningCertificateThumbprint = '',
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$RequireSignature,
    [switch]$AcceptanceCandidateRuntime,
    [switch]$SkipPortable,
    [switch]$InstallerProbe,
    [switch]$CheckInputsOnly
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($PSScriptRoot)
. (Join-Path $root 'tools/ReleaseInputs.ps1')
# Old build callers must never accidentally stage a second card engine.
if ($PSBoundParameters.ContainsKey('RuntimeSource') -or $AcceptanceCandidateRuntime) {
    throw 'Only the separate RFiDGear installation is supported. Remove RuntimeSource and AcceptanceCandidateRuntime.'
}
if ($InstallerProbe -and ($ArtifactsPath -or $RequireSignature -or $CodeSigningCertificateThumbprint -or $CheckInputsOnly)) {
    throw 'InstallerProbe requires an isolated, unsigned test without release output.'
}
$artifacts = [IO.Path]::GetFullPath((Join-Path $root 'artifacts'))
if ($InstallerProbe) {
    $ArtifactsPath = Join-Path $artifacts ('installer-probe-' + [guid]::NewGuid().ToString('N'))
}
if (-not [string]::IsNullOrWhiteSpace($ArtifactsPath)) {
    $candidateArtifacts = Resolve-SieEncodeBuildPath $ArtifactsPath
    if (-not $candidateArtifacts.StartsWith($artifacts + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'ArtifactsPath muss ein Unterordner des Repository-Artefaktordners sein.'
    }
    $artifacts = $candidateArtifacts
}
$release = [IO.Path]::GetFullPath((Join-Path $artifacts 'release'))
$package = [IO.Path]::GetFullPath((Join-Path $artifacts 'package'))
$studio = Join-Path $release 'Studio'
$wixWork = Join-Path $artifacts 'wix'
if ($PackageVersion -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z') {
    throw 'Eine ausdrückliche Paketversion angeben (-PackageVersion).'
}
# Internal candidates 1.3.0-offline-groups.2 through .7 share this numeric
# version and UpgradeCode. The Studio label can follow a different sequence.
$previousMsi = [version]'1.3.0'
$nextMsi = Get-SieEncodeMsiVersion $MsiProductVersion
if ($nextMsi -lt $previousMsi) { throw "MSI downgrade: $nextMsi < $previousMsi" }
if ($nextMsi -eq $previousMsi -and !$CheckInputsOnly) { throw 'MSI version already used. Select a newer version.' }
$upgradeCode = '{3AEDCDB0-0E05-4D4F-AEF7-5436C27CB880}'
[xml]$wixDefinition = Get-Content -LiteralPath (Join-Path $root 'installer/Product.wxs') -Raw
if ([guid]$wixDefinition.Wix.Product.UpgradeCode -ne [guid]$upgradeCode) {
    throw 'UpgradeCode passt nicht zur SieEncode-Produktfamilie.'
}
Assert-SieEncodeStudioLayout $wixDefinition
$outputs = @($release, $package, $wixWork)
Assert-SieEncodeReleasePaths (Join-Path $root 'src') (Join-Path $root 'artifacts') $outputs
if ($CheckInputsOnly) {
    [pscustomobject]@{
        packageVersion = $PackageVersion
        msiProductVersion = $MsiProductVersion
        upgradeCode = $upgradeCode
        versionIncreases = $nextMsi -gt $previousMsi
        hostMode = 'SeparateRFiDGear'
        bundledRuntime = $false
        portable = $false
    }
    return
}
if ([string]::IsNullOrWhiteSpace($WixBin)) { throw 'WiX 3 bin directory must be supplied with -WixBin or WIX_BIN.' }
$wixBin = Resolve-SieEncodeBuildPath $WixBin
$signingEnabled = -not [string]::IsNullOrWhiteSpace($CodeSigningCertificateThumbprint)
if ($RequireSignature -and -not $signingEnabled) { throw 'Release-Signatur ist vorgeschrieben, aber kein Zertifikat-Thumbprint wurde angegeben.' }
foreach ($tool in @('heat.exe','candle.exe','light.exe')) {
    if (-not (Test-Path -LiteralPath (Join-Path $wixBin $tool))) { throw "WiX-Werkzeug fehlt: $tool" }
}
$packageVersionFilePart = $PackageVersion -replace '[^0-9A-Za-z.-]', '-'

function Find-SignTool {
    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $candidate = Get-ChildItem -LiteralPath $kits -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $candidate) { throw 'signtool.exe wurde nicht gefunden.' }
    return $candidate.FullName
}

function Sign-And-Verify([string]$path) {
    if (-not $signingEnabled) { return }
    if (-not (Test-Path -LiteralPath $path)) { throw "Zu signierende Datei fehlt: $path" }
    & $script:signTool sign /sha1 $CodeSigningCertificateThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $path
    if ($LASTEXITCODE -ne 0) { throw "Authenticode-Signatur fehlgeschlagen: $path" }
    & $script:signTool verify /pa /all $path
    if ($LASTEXITCODE -ne 0) { throw "Authenticode-Prüfung fehlgeschlagen: $path" }
}

# Never replace previous builds, acceptance evidence or an existing package directory.
foreach ($path in $outputs) {
    if (Test-Path -LiteralPath $path) { throw 'Output exists. Choose a new -ArtifactsPath below artifacts.' }
}
foreach ($path in $outputs) {
    New-Item -ItemType Directory -Path $path | Out-Null
}

$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

$publishArguments = @(
    'publish', (Join-Path $root 'src\RFiDGear.Builder.App\RFiDGear.Builder.App.csproj'),
    '--configuration', 'Release',
    '--runtime', 'win-x64',
    '--self-contained', 'true',
    '--output', $studio,
    '--configfile', (Join-Path $root 'NuGet.Config'),
    "-p:Version=$PackageVersion"
)
& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) { throw "SieEncode Studio Publish fehlgeschlagen: $LASTEXITCODE" }

# Copy only the documents used by the installed application and the reviewed notices.
# Do not sweep up local reports, test scripts, assets or historical pilot kits.
$documents = @(
    'LICENSE.md','README.md','PARITY.md','MIGRATION.md','RUNTIME.md',
    'docs/ERSTES-PROJEKT.md','docs/SCHLUESSELBIBLIOTHEK-1.0.md','docs/VAULT-EINFACH-1.0.md',
    'docs/STARTSEITE-UND-EINSTELLUNGEN.md','docs/KODIERSTATION-UND-ANALYSE.md','docs/GRUNDPROFILE.md',
    'docs/HARDWARE-ABNAHME.md','docs/DATENBAUSTEINE.md','docs/OFFLINE-GRUPPEN-SCHNELLSTART.md',
    'docs/design/RFIDGEAR-UMSTELLUNG-2026-12-27.md','docs/design/RFIDGEAR-RECHTE-2026-12-26.md',
    'docs/design/RFIDGEAR-230-2026-12-28.md',
    'docs/AUTOMATISCHE-PRUEFUNGEN.md','docs/ROADMAP.md','legal/THIRD-PARTY-NOTICES.md','legal/components.json',
    'legal/GPL-3.0.rtf','legal/GPL-3.0.txt','legal/LGPL-3.0.txt'
)
& (Join-Path $root 'tools/Test-DistributionNotices.ps1') -LegalRoot (Join-Path $root 'legal')
$noticeCatalog = Get-Content -LiteralPath (Join-Path $root 'legal/components.json') -Raw | ConvertFrom-Json
$documents += @($noticeCatalog.base + $noticeCatalog.packages.texts | Sort-Object -Unique | ForEach-Object { "legal/$_" })
foreach ($document in $documents) {
    $source = Get-Item -Force -LiteralPath (Join-Path $root $document)
    if ($source.PSIsContainer -or (Test-SieEncodeLink $source)) { throw "Invalid package document: $document" }
    $target = Join-Path $studio ($document -creplace '^docs/', 'Docs/' -creplace '^legal/', 'Legal/')
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Copy-Item -LiteralPath $source.FullName -Destination $target
}
$PackageVersion | Set-Content -LiteralPath (Join-Path $studio 'VERSION') -Encoding UTF8

# Verify the actual payload before signing or harvesting.
& (Join-Path $root 'tools\Test-DistributionNotices.ps1') -LegalRoot (Join-Path $studio 'Legal') -Studio $studio -StudioOnly

if ($signingEnabled) {
    $script:signTool = Find-SignTool
    Sign-And-Verify (Join-Path $studio 'SieEncode.exe')
}

$heat = Join-Path $wixBin 'heat.exe'
$candle = Join-Path $wixBin 'candle.exe'
$light = Join-Path $wixBin 'light.exe'
$studioWxs = Join-Path $wixWork 'StudioFiles.wxs'

& $heat dir $studio -cg StudioComponents -dr StudioFolder -srd -sfrag -sreg -scom -ag -var var.StudioSource -out $studioWxs
if ($LASTEXITCODE -ne 0) { throw "WiX Heat (Studio) fehlgeschlagen: $LASTEXITCODE" }

$productWxs = Join-Path $root 'installer\Product.wxs'
$candleDefinitions = @('-nologo','-arch','x64',"-dProjectRoot=$root","-dStudioSource=$studio","-dProductVersion=$MsiProductVersion")
if ($InstallerProbe) { $candleDefinitions += '-dSieEncodeTestOnly=1' }
foreach ($source in @($productWxs, $studioWxs)) {
    $objectPath = Join-Path $wixWork (([IO.Path]::GetFileNameWithoutExtension($source)) + '.wixobj')
    & $candle @candleDefinitions -out $objectPath $source
    if ($LASTEXITCODE -ne 0) { throw "WiX Candle fehlgeschlagen fuer $source`: $LASTEXITCODE" }
}

$msi = if ($InstallerProbe) { Join-Path $wixWork 'noninstallable-test.msi' }
       else { Join-Path $package ("SieEncode_{0}_internal_x64.msi" -f $packageVersionFilePart) }
$lightProcess = Start-Process -FilePath $light -ArgumentList @(
    '-nologo',
    '-ext', 'WixUIExtension',
    '-b', ('"{0}"' -f $root),
    '-out', ('"{0}"' -f $msi),
    ('"{0}"' -f (Join-Path $wixWork 'Product.wixobj')),
    ('"{0}"' -f (Join-Path $wixWork 'StudioFiles.wixobj'))
) -NoNewWindow -Wait -PassThru
if ($lightProcess.ExitCode -ne 0) { throw "WiX Light fehlgeschlagen: $($lightProcess.ExitCode)" }
Sign-And-Verify $msi

$payloadCount = Test-SieEncodeInstallerDatabase -Msi $msi -Studio $studio -MsiProductVersion $MsiProductVersion `
    -UpgradeCode $upgradeCode -InstallerProbe:$InstallerProbe
Write-Host 'OK: Studio-Dateien, Upgradegrenzen, Transaktion und Startmenü geprüft.' -ForegroundColor Green

if ($InstallerProbe) {
    $probeHash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash
    Remove-Item -LiteralPath $msi -Force
    Write-Host "PASS Studio installer probe: files=$payloadCount blocked=1 bundledHost=0 installed=0 SHA256=$probeHash"
    return
}

$hashes = @([pscustomobject]@{
    File = [IO.Path]::GetFileName($msi)
    SHA256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $msi).Hash
    Bytes = (Get-Item -LiteralPath $msi).Length
})
$hashes | Format-Table -AutoSize
ConvertTo-Json -InputObject $hashes | Set-Content -LiteralPath (Join-Path $package 'SHA256SUMS.json') -Encoding utf8
$signatureReport = [ordered]@{
    schemaVersion = '1.0'
    packageVersion = $PackageVersion
    msiProductVersion = $MsiProductVersion
    hostMode = 'SeparateRFiDGear'
    bundledRuntime = $false
    required = [bool]$RequireSignature
    signed = $signingEnabled
    certificateThumbprint = if ($signingEnabled) { $CodeSigningCertificateThumbprint.ToUpperInvariant() } else { $null }
    timestampUrl = if ($signingEnabled) { $TimestampUrl } else { $null }
    artifacts = @($hashes.File)
}
$signatureReport | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $package 'SIGNING.json') -Encoding utf8
if (-not $signingEnabled) { Write-Warning 'Internes Release ist nicht signiert. Vor externer Verteilung -RequireSignature und -CodeSigningCertificateThumbprint verwenden.' }
Write-Host "Release erzeugt: $package" -ForegroundColor Green
