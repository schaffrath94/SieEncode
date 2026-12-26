[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$target=Join-Path $repo 'artifacts/dialog-test-build'
Push-Location $repo
try {
    # A test build must leave a previously verified Studio build intact.
    $studio = Join-Path $repo 'src/RFiDGear.Builder.App/bin/Release/net8.0-windows'
    $existing = foreach ($name in 'SieEncode.dll','SieEncode.exe') {
        $file = Join-Path $studio $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Get-FileHash -LiteralPath $file -Algorithm SHA256 }
    }
    & dotnet publish src/RFiDGear.Builder.App/RFiDGear.Builder.App.csproj -c Release --no-restore -p:DialogTests=true -o $target
    if($LASTEXITCODE -ne 0){throw 'Dialog test build failed'}
    foreach ($before in $existing) {
        if (!(Test-Path -LiteralPath $before.Path -PathType Leaf) -or
            (Get-FileHash -LiteralPath $before.Path -Algorithm SHA256).Hash -ne $before.Hash) {
            throw 'The dialog test build removed or changed the existing Studio build.'
        }
    }
    [ordered]@{schemaVersion=1; syntheticOnly=$true; dllSha256=(Get-FileHash -LiteralPath (Join-Path $target 'SieEncode.DialogTests.dll')).Hash} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $target 'DIALOG-TEST-BUILD.json') -Encoding UTF8
} finally {Pop-Location}
