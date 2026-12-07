#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$BundlePath,
    [string]$WarpRoot,
    [string]$WindowsSdkBin
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$build = Join-Path $PSScriptRoot 'Build-Package.ps1'
$common = @{ ValidateOnly = $true }
if ($WarpRoot) { $common.WarpRoot = $WarpRoot }
if ($WindowsSdkBin) { $common.WindowsSdkBin = $WindowsSdkBin }
$temporary = Join-Path ([IO.Path]::GetTempPath()) "__APP__-package-tests-$([guid]::NewGuid().ToString('N'))"
[IO.Directory]::CreateDirectory($temporary) | Out-Null

function Assert-Failure([scriptblock]$Action, [string]$Message) {
    $failure = $null
    try { & $Action | Out-Null }
    catch { $failure = $_ }
    if ($null -eq $failure -or $failure.Exception.Message -notlike "*$Message*") {
        throw "Expected failure containing '$Message'; received '$failure'."
    }
}

function Read-ZipText($Archive, [string]$Name) {
    $entry = $Archive.Entries | Where-Object Name -eq $Name | Select-Object -First 1
    if ($null -eq $entry) { throw "Missing archive entry: $Name" }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { return $reader.ReadToEnd() }
    finally { $reader.Dispose() }
}

try {
    $preflight = & $build @common
    if ($preflight.Identity -ne '__APP__.Development' -or
        $preflight.Architectures.Count -ne 2 -or -not $preflight.WarpRevision) {
        throw 'Development preflight did not preserve the source mode/two-architecture contract.'
    }
    Assert-Failure { & $build @common -Version '1.0.0.1' } 'Major.Minor.Build.0'
    Assert-Failure { & $build @common -Version '65536.0.0.0' } '65535'
    Assert-Failure { & $build @common -ExpectedWarpRevision ('0' * 40) } 'WARP revision mismatch'
    Assert-Failure { & $build @common -Channel Store } 'placeholder'
    $missingRoot = Join-Path $temporary 'missing-warp'
    Assert-Failure { & $build -ValidateOnly -WarpRoot $missingRoot } 'Supply a complete WARP checkout'
    Assert-Failure { & $build -ValidateOnly -WindowsSdkBin $temporary -WarpRoot $WarpRoot } 'Missing Windows SDK tool'
    Assert-Failure { & $build @common -CertificateThumbprint ('0' * 40) } 'does not exist'
    Assert-Failure {
        function Get-Item {
            param([string]$LiteralPath, [string]$ErrorAction)
            if ($LiteralPath -notlike 'Cert:*') { throw 'Unexpected certificate lookup.' }
            [pscustomobject]@{ HasPrivateKey = $true; Subject = 'CN=Different Publisher' }
        }
        & $build @common -CertificateThumbprint ('1' * 40)
    } 'certificate subject exactly matching'

    $config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'PackageConfig.json') -Raw | ConvertFrom-Json
    $config.Store.IdentityName = '__APP__.Store.Test'
    $config.Store.Publisher = 'CN=Store Test'
    $config.Store.PublisherDisplayName = 'Test Publisher'
    $testConfig = Join-Path $temporary 'config.json'
    $config | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $testConfig -Encoding UTF8
    Assert-Failure { & $build @common -ConfigPath $testConfig -Channel Store } 'approved branding'
    $config.BrandingApproved = $true
    $config.RedistributionReviewed = $true
    $config | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $testConfig -Encoding UTF8
    Assert-Failure { & $build @common -ConfigPath $testConfig -Channel Store } 'public GA'
    Write-Output 'Packaging preflight and release-gate checks passed.'

    if ($BundlePath) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $bundle = [IO.Compression.ZipFile]::OpenRead([IO.Path]::GetFullPath($BundlePath))
        try {
            [xml]$bundleManifest = Read-ZipText $bundle 'AppxBundleManifest.xml'
            $packages = @($bundleManifest.Bundle.Packages.Package | Where-Object Type -eq 'application')
            if ($packages.Count -eq 0) { throw 'Bundle contains no application packages.' }
            $names = @()
            $processors = @()
            foreach ($package in $packages) {
                $entry = $bundle.Entries | Where-Object FullName -eq $package.FileName
                if ($null -eq $entry) { throw "Missing architecture package: $($package.FileName)" }
                $path = Join-Path $temporary ([IO.Path]::GetFileName($package.FileName))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path)
                $archive = [IO.Compression.ZipFile]::OpenRead($path)
                try {
                    [xml]$manifest = Read-ZipText $archive 'AppxManifest.xml'
                    $names += "$($manifest.Package.Identity.Name)|$($manifest.Package.Identity.Publisher)|$($manifest.Package.Identity.Version)"
                    $processors += $manifest.Package.Identity.ProcessorArchitecture
                    if ($manifest.Package.Identity.ProcessorArchitecture -ne $package.Architecture) {
                        throw 'Package and bundle architecture declarations disagree.'
                    }
                    $extensions = @($manifest.SelectNodes("//*[local-name()='FileType']") | ForEach-Object InnerText | Sort-Object)
                    if (($extensions -join ',') -ne '.md,.txt') { throw 'Unexpected file associations.' }
                    $verb = $manifest.SelectSingleNode("//*[local-name()='Verb']")
                    if ($verb.Parameters -ne '"%1"' -or $verb.MultiSelectModel -ne 'Document' -or $verb.InnerText -ne 'Open') {
                        throw 'Shell activation must quote the path and open one process per document.'
                    }
                    $capabilities = @($manifest.SelectNodes("//*[local-name()='Capability']") | ForEach-Object Name)
                    if (($capabilities -join ',') -ne 'runFullTrust') { throw 'Unexpected package capabilities.' }
                    $entries = @($archive.Entries | ForEach-Object FullName)
                    if ('resources.pri' -notin $entries -or @($entries | Where-Object { $_ -match '\.scale-(100|125|150|200|400)\.png$' }).Count -ne 15) {
                        throw 'Package must include its resource index and all scale assets.'
                    }
                    $inventory = Read-ZipText $archive 'dependencies.json' | ConvertFrom-Json
                    if (@($inventory | Where-Object { $_.Dependency -like 'runtimepack.Microsoft.NETCore.App.Runtime.*' -and 'THIRD-PARTY-NOTICES.TXT' -in $_.IncludedNotices }).Count -ne 1) {
                        throw 'Bundled .NET runtime redistribution notices are missing.'
                    }
                    if (@($entries | Where-Object { $_ -match '\.(pfx|cs|csproj|pdb)$|__APP__Settings\.json$|Tests\.dll$' }).Count -gt 0) {
                        throw 'Source, symbols, secrets, tests, or user settings leaked into the package.'
                    }
                    $runtime = Read-ZipText $archive '__APP__.runtimeconfig.json' | ConvertFrom-Json
                    $frameworks = @($runtime.runtimeOptions.includedFrameworks.name)
                    if ('Microsoft.WindowsDesktop.App' -notin $frameworks -or 'Microsoft.NETCore.App' -notin $frameworks) {
                        throw 'The packaged application is not self-contained.'
                    }
                }
                finally { $archive.Dispose() }
            }
            if (@($names | Select-Object -Unique).Count -ne 1 -or
                @($processors | Select-Object -Unique).Count -ne $packages.Count) {
                throw 'Bundle identities must match and architectures must be unique.'
            }
            Write-Output "Bundle contents passed: $($processors -join ', '). This is not an installation or certification test."
        }
        finally { $bundle.Dispose() }
    }
}
finally {
    Remove-Item -LiteralPath $temporary -Recurse -Force
}
