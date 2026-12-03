#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Development', 'Store', 'Download')]
    [string]$Channel = 'Development',
    [string]$ConfigPath = (Join-Path $PSScriptRoot 'PackageConfig.json'),
    [ValidateSet('x64', 'arm64')]
    [string[]]$Architecture = @('x64', 'arm64'),
    [string]$Version,
    [ValidateSet('true', 'false')]
    [string]$UsePackageDependency = 'false',
    [string]$WarpRoot,
    [string]$ExpectedWarpRevision,
    [string]$WarpToolkitVersion,
    [string]$WindowsSdkBin,
    [string]$CertificateThumbprint,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [string]$OutputRoot,
    [switch]$ValidateOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-Tool([string]$Tool, [string[]]$Arguments) {
    $encoding = [Console]::OutputEncoding
    try {
        if ([IO.Path]::GetFileName($Tool) -eq 'MakePri.exe') {
            [Console]::OutputEncoding = [Text.Encoding]::Unicode
        }
        & $Tool @Arguments | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "$([IO.Path]::GetFileName($Tool)) failed with exit code $LASTEXITCODE."
        }
    }
    finally { [Console]::OutputEncoding = $encoding }
}

function Get-GitValue([string]$Root, [string[]]$Arguments) {
    $result = & git -C $Root @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Cannot inspect source revision at $Root." }
    return ($result -join "`n").Trim()
}

function Get-WarpEvaluation([string]$Project, [string[]]$Properties) {
    # Same evaluation the build uses, so WarpRoot and the WARP project list come from
    # Directory.Build.props and the csproj instead of being duplicated here.
    $output = & dotnet msbuild $Project -nologo -nodeReuse:false -tl:on `
        -getProperty:WarpRoot -getProperty:WarpToolkitVersion -getItem:WarpSourceProject @Properties
    if ($LASTEXITCODE -ne 0) { throw "Could not evaluate $Project." }
    $json = $output -join "`n"
    return ($json.Substring($json.IndexOf('{')) | ConvertFrom-Json)
}

function Get-ProjectAssetsFile([string]$Project, [string[]]$Properties) {
    $output = & dotnet msbuild $Project -nologo -nodeReuse:false -tl:on -getProperty:ProjectAssetsFile @Properties
    if ($LASTEXITCODE -ne 0) { throw "Could not evaluate the restore assets path for $Project." }
    $path = ($output -join "`n").Trim()
    if ([string]::IsNullOrWhiteSpace($path)) { throw "No restore assets path was evaluated for $Project." }
    return $path
}

function Get-WarpSourceProjectPaths($Evaluation) {
    if (-not $Evaluation.PSObject.Properties['Items'] -or
        -not $Evaluation.Items.PSObject.Properties['WarpSourceProject']) { return @() }
    return @($Evaluation.Items.WarpSourceProject | ForEach-Object { $_.FullPath })
}

function Get-ResolvedWarpPackages([string]$AssetsFile) {
    if (-not (Test-Path -LiteralPath $AssetsFile -PathType Leaf)) { throw "Restore assets not found: $AssetsFile" }
    $assets = Get-Content -LiteralPath $AssetsFile -Raw | ConvertFrom-Json
    return @($assets.libraries.PSObject.Properties |
        Where-Object { $_.Value.type -eq 'package' -and $_.Name -like 'WarpToolkit.*' } |
        ForEach-Object {
            $parts = $_.Name.Split('/')
            [pscustomobject]@{ Id = $parts[0]; Version = $parts[1] }
        } | Sort-Object Id)
}

function Test-PackageVersion([string]$Value) {
    if ($Value -notmatch '^[1-9][0-9]*\.[0-9]+\.[0-9]+\.0$') {
        throw 'Package version must be Major.Minor.Build.0 with a nonzero Major.'
    }
    foreach ($part in $Value.Split('.')) {
        if ([long]$part -gt 65535) { throw 'Package version components must not exceed 65535.' }
    }
}

function Get-PeMachine([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $reader = [IO.BinaryReader]::new($stream)
    try {
        if ($reader.ReadUInt16() -ne 0x5a4d) { throw "Not a PE file: $Path" }
        $stream.Position = 0x3c
        $stream.Position = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x4550) { throw "Invalid PE signature: $Path" }
        return $reader.ReadUInt16()
    }
    finally { $reader.Dispose() }
}

function Write-PackageManifest([string]$Destination, [string]$Processor) {
    [xml]$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.xml.template') -Raw
    $namespaces = [Xml.XmlNamespaceManager]::new($manifest.NameTable)
    $namespaces.AddNamespace('f', $manifest.DocumentElement.NamespaceURI)
    $namespaces.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $identityNode = $manifest.SelectSingleNode('/f:Package/f:Identity', $namespaces)
    $identityNode.SetAttribute('Name', $identity.IdentityName)
    $identityNode.SetAttribute('Publisher', $identity.Publisher)
    $identityNode.SetAttribute('Version', $Version)
    $identityNode.SetAttribute('ProcessorArchitecture', $Processor)
    foreach ($entry in @{
        DisplayName = $displayName
        PublisherDisplayName = $identity.PublisherDisplayName
        Description = $config.Description
    }.GetEnumerator()) {
        $manifest.SelectSingleNode("/f:Package/f:Properties/f:$($entry.Key)", $namespaces).InnerText = $entry.Value
    }
    $family = $manifest.SelectSingleNode('/f:Package/f:Dependencies/f:TargetDeviceFamily', $namespaces)
    $family.SetAttribute('MinVersion', $config.MinimumWindowsVersion)
    $family.SetAttribute('MaxVersionTested', $config.MaxVersionTested)
    $manifest.SelectSingleNode('/f:Package/f:Resources/f:Resource', $namespaces).SetAttribute('Language', $config.Language)
    $visuals = $manifest.SelectSingleNode('//uap:VisualElements', $namespaces)
    $visuals.SetAttribute('DisplayName', $displayName)
    $visuals.SetAttribute('Description', $config.Description)
    $manifest.Save($Destination)
}

function Write-DependencyNotices([string]$Stage, [string]$AssetsFile) {
    $deps = Get-Content -LiteralPath (Join-Path $Stage 'Sensored.deps.json') -Raw | ConvertFrom-Json
    $restore = Get-Content -LiteralPath $AssetsFile -Raw | ConvertFrom-Json
    $packageFolders = @($restore.packageFolders.PSObject.Properties.Name)
    $notices = Join-Path $Stage 'ThirdPartyNotices'
    [IO.Directory]::CreateDirectory($notices) | Out-Null
    $inventory = @(
        foreach ($library in $deps.libraries.PSObject.Properties) {
            $parts = $library.Name.Split('/')
            $id = $parts[0] -replace '^runtimepack\.', ''
            $license = $null
            $noticeFiles = @()
            if ($library.Value.type -in @('package', 'runtimepack')) {
                $packageRoot = $null
                foreach ($folder in $packageFolders) {
                    $candidate = Join-Path $folder "$($id.ToLowerInvariant())\$($parts[1].ToLowerInvariant())"
                    if (Test-Path -LiteralPath $candidate -PathType Container) { $packageRoot = $candidate; break }
                }
                if ($null -eq $packageRoot) { throw "Cannot inspect redistribution metadata for $($library.Name)." }
                $nuspecFile = Get-ChildItem -LiteralPath $packageRoot -Filter '*.nuspec' | Select-Object -First 1
                if ($null -ne $nuspecFile) {
                    [xml]$nuspec = Get-Content -LiteralPath $nuspecFile.FullName -Raw
                    $licenseNode = $nuspec.SelectSingleNode("//*[local-name()='license' or local-name()='licenseUrl']")
                    if ($null -ne $licenseNode) { $license = $licenseNode.InnerText }
                }
                $packageNotices = @(Get-ChildItem -LiteralPath $packageRoot -File | Where-Object {
                    $_.Name -match '^(LICENSE|LICENCE|COPYING|NOTICE|THIRD[-_. ]PARTY)([-_. ].*)?$'
                })
                if ($packageNotices.Count -gt 0) {
                    $destination = Join-Path $notices "$id-$($parts[1])"
                    [IO.Directory]::CreateDirectory($destination) | Out-Null
                    foreach ($file in $packageNotices) {
                        Copy-Item -LiteralPath $file.FullName -Destination $destination
                        $noticeFiles += $file.Name
                    }
                }
            }
            [pscustomobject]@{ Dependency = $library.Name; Type = $library.Value.type; License = $license; IncludedNotices = $noticeFiles }
        }
    )
    $inventory | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $notices 'dependencies.json') -Encoding UTF8
    if ($config.AdditionalNoticesDirectory) {
        $additional = [IO.Path]::GetFullPath($config.AdditionalNoticesDirectory)
        if (-not (Test-Path -LiteralPath $additional -PathType Container)) { throw "Missing reviewed notices directory: $additional" }
        $destination = Join-Path $notices 'Reviewed'
        [IO.Directory]::CreateDirectory($destination) | Out-Null
        $files = @(Get-ChildItem -LiteralPath $additional -File)
        foreach ($file in $files) {
            if ($file.Extension -notin @('.txt', '.md') -and $file.Name -notin @('LICENSE', 'NOTICE', 'COPYING')) {
                throw "Only reviewed text/license documents are accepted in AdditionalNoticesDirectory: $($file.Name)"
            }
            Copy-Item -LiteralPath $file.FullName -Destination $destination
        }
    }
}

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$project = Join-Path $PSScriptRoot '..\Sensored\Sensored.csproj'
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($Version)) { $Version = $config.PackageVersion }
Test-PackageVersion $Version
$Architecture = @($Architecture | Select-Object -Unique)
if ($Architecture.Count -eq 0) { throw 'Select at least one architecture.' }
if ([version]$config.MinimumWindowsVersion -lt [version]'10.0.22000.0' -or
    [version]$config.MaxVersionTested -lt [version]$config.MinimumWindowsVersion) {
    throw 'Windows versions must preserve the application minimum and MaxVersionTested must not be lower.'
}
[Globalization.CultureInfo]::GetCultureInfo($config.Language) | Out-Null
$identity = $config.$Channel
$production = $Channel -ne 'Development'
$displayName = $config.DisplayName
if (-not $production) { $displayName += ' (Development)' }
foreach ($property in @('IdentityName', 'Publisher', 'PublisherDisplayName')) {
    if ([string]::IsNullOrWhiteSpace($identity.$property) -or $identity.$property -match 'REPLACE_WITH') {
        throw "$Channel identity $property is missing or still a placeholder."
    }
}
if ($identity.IdentityName -notmatch '^[A-Za-z0-9][A-Za-z0-9.-]{2,49}$' -or
    $identity.IdentityName -match '\.\.|-$') { throw 'Invalid package identity name.' }
if (-not $identity.Publisher.StartsWith('CN=', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Publisher must be a certificate subject beginning with CN=.'
}
if ($production) {
    if (-not $config.BrandingApproved -or -not $config.RedistributionReviewed) {
        throw 'Production requires approved branding and reviewed redistribution licenses/notices.'
    }
    if ($config.ProductionSdkVersion -notmatch '^11\.\d+\.\d+$' -or
        $config.ProductionRuntimeVersion -notmatch '^11\.\d+\.\d+$') {
        throw 'Set public GA ProductionSdkVersion and ProductionRuntimeVersion before a production build.'
    }
}

$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
Push-Location $repoRoot
try {
    $sdk = (& $dotnet --version).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Unable to select a .NET SDK.' }
}
finally { Pop-Location }
if ($sdk -notmatch '^11\.') { throw 'Packaging requires a .NET 11 SDK selected at the repository root.' }
if ($production) {
    if ($sdk -ne $config.ProductionSdkVersion) {
        throw "Selected SDK $sdk does not match configured production SDK $($config.ProductionSdkVersion)."
    }
    $releases = Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json'
    if ($releases.'support-phase' -notin @('active', 'maintenance')) {
        throw '.NET 11 must have a supported public GA release before production packaging.'
    }
    $matchingReleases = @($releases.releases | Where-Object {
        $_.windowsdesktop.version -eq $config.ProductionRuntimeVersion -and
        $config.ProductionSdkVersion -in @($_.sdks.version)
    })
    if ($matchingReleases.Count -eq 0) { throw 'Configured SDK/runtime pair is not in public .NET 11 release metadata.' }
}

$appRevision = Get-GitValue $repoRoot @('rev-parse', 'HEAD')
$appDirty = -not [string]::IsNullOrEmpty((Get-GitValue $repoRoot @('status', '--porcelain')))
if ($production -and $appDirty) { throw 'Production packaging requires a clean committed application worktree.' }
$warpRevision = $null
$warpDirty = $null
$warpSourceProjects = @()
if ($UsePackageDependency -eq 'false') {
    # WarpRoot resolves exactly as in Directory.Build.props: an explicit -WarpRoot, otherwise the
    # repository-dedicated git-refs clone. There is deliberately no fallback to a shared ..\WARP.
    $evaluationProperties = @('-p:UsePackageDependency=false')
    if (-not [string]::IsNullOrWhiteSpace($WarpRoot)) { $evaluationProperties += "-p:WarpRoot=$WarpRoot" }
    $evaluation = Get-WarpEvaluation $project $evaluationProperties
    $WarpRoot = [IO.Path]::GetFullPath($evaluation.Properties.WarpRoot)
    $warpSourceProjects = @(Get-WarpSourceProjectPaths $evaluation)
    if ($warpSourceProjects.Count -eq 0) { throw "$project declares no WarpSourceProject items." }
    $missingProjects = @($warpSourceProjects | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
    if ($missingProjects.Count -gt 0) {
        throw ("Source mode requires these WARP projects, missing under $WarpRoot`: $($missingProjects -join '; '). " +
            'Run Initialize-WarpSource.cmd, pass -WarpRoot, or package in package mode.')
    }
    $warpRevision = Get-GitValue $WarpRoot @('rev-parse', 'HEAD')
    $warpStatus = Get-GitValue $WarpRoot @('status', '--porcelain')
    $warpDirty = -not [string]::IsNullOrEmpty($warpStatus)
    if ([string]::IsNullOrWhiteSpace($ExpectedWarpRevision)) { $ExpectedWarpRevision = $config.ExpectedWarpRevision }
    if ($production -and ($warpDirty -or [string]::IsNullOrWhiteSpace($ExpectedWarpRevision))) {
        throw 'Production source mode requires a clean WARP checkout and an explicit ExpectedWarpRevision.'
    }
    if ($ExpectedWarpRevision -and $warpRevision -ne $ExpectedWarpRevision) {
        throw "WARP revision mismatch: expected $ExpectedWarpRevision, found $warpRevision."
    }
}
else {
    $evaluationProperties = @('-p:UsePackageDependency=true')
    if (-not [string]::IsNullOrWhiteSpace($WarpToolkitVersion)) { $evaluationProperties += "-p:WarpToolkitVersion=$WarpToolkitVersion" }
    $WarpToolkitVersion = (Get-WarpEvaluation $project $evaluationProperties).Properties.WarpToolkitVersion
    # Floating versions and ranges resolve to whatever the feed holds today; a release must not.
    if ($production -and ([string]::IsNullOrWhiteSpace($WarpToolkitVersion) -or $WarpToolkitVersion -match '[\*\[\(,]')) {
        throw ("Production package mode requires a pinned WarpToolkitVersion, found '$WarpToolkitVersion'. " +
            'Use build -msix -warpVersion 0.9.x, or build in source mode against ExpectedWarpRevision.')
    }
}

if ([string]::IsNullOrWhiteSpace($WindowsSdkBin)) {
    $hostArchitecture = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    $WindowsSdkBin = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin\$($config.WindowsSdkVersion)\$hostArchitecture"
}
foreach ($tool in @('MakeAppx.exe', 'MakePri.exe', 'SignTool.exe')) {
    if (-not (Test-Path -LiteralPath (Join-Path $WindowsSdkBin $tool) -PathType Leaf)) {
        throw "Missing Windows SDK tool $tool in $WindowsSdkBin. Install the SDK or set WindowsSdkBin."
    }
}
$assets = Join-Path $PSScriptRoot 'Assets'
Add-Type -AssemblyName System.Drawing
foreach ($asset in @(
    @{ Name = 'StoreLogo'; Size = 50 },
    @{ Name = 'Square44x44Logo'; Size = 44 },
    @{ Name = 'Square150x150Logo'; Size = 150 }
)) {
    foreach ($scale in @(100, 125, 150, 200, 400)) {
        $path = Join-Path $assets "$($asset.Name).scale-$scale.png"
        $image = [Drawing.Image]::FromFile($path)
        try {
            $size = [int][Math]::Round($asset.Size * $scale / 100, [MidpointRounding]::AwayFromZero)
            if ($image.Width -ne $size -or $image.Height -ne $size) { throw "Invalid asset dimensions: $path" }
        }
        finally { $image.Dispose() }
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $assets 'Sensored.ico'))) { throw 'Missing executable icon.' }

$certificate = $null
if ($CertificateThumbprint) {
    $CertificateThumbprint = $CertificateThumbprint.Replace(' ', '')
    $certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint" -ErrorAction Stop
    if (-not $certificate.HasPrivateKey -or $certificate.Subject -cne $identity.Publisher) {
        throw 'Signing requires a private key and a certificate subject exactly matching the channel Publisher.'
    }
    $codeSigningEku = @($certificate.EnhancedKeyUsageList | Where-Object { $_.ObjectId.Value -eq '1.3.6.1.5.5.7.3.3' })
    if ($codeSigningEku.Count -eq 0 -or $certificate.NotAfter -le (Get-Date) -or $certificate.NotBefore -gt (Get-Date)) {
        throw 'Signing requires a currently valid code-signing certificate.'
    }
}
if ($Channel -eq 'Download') {
    if ($null -eq $certificate) { throw 'Download releases require CertificateThumbprint in CurrentUser\My.' }
    $chain = [Security.Cryptography.X509Certificates.X509Chain]::new()
    try {
        $chain.ChainPolicy.RevocationMode = [Security.Cryptography.X509Certificates.X509RevocationMode]::Online
        if (-not $chain.Build($certificate) -or $certificate.Subject -eq $certificate.Issuer) {
            throw 'Download releases require a trusted, non-self-signed code-signing certificate.'
        }
    }
    finally { $chain.Dispose() }
}
if ($CertificateThumbprint -and $TimestampUrl -notmatch '^https?://') { throw 'TimestampUrl must be an HTTP(S) URL.' }

$preflight = [pscustomobject]@{
    Channel = $Channel
    PackageVersion = $Version
    Architectures = $Architecture
    Identity = $identity.IdentityName
    SdkVersion = $sdk
    UsePackageDependency = $UsePackageDependency
    AppRevision = $appRevision
    AppDirty = $appDirty
    WarpRevision = $warpRevision
    WarpDirty = $warpDirty
    WarpSourceProjects = $warpSourceProjects
    WarpToolkitVersion = if ($UsePackageDependency -eq 'true') { $WarpToolkitVersion } else { $null }
    WindowsSdkVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $WindowsSdkBin 'MakeAppx.exe')).FileVersion
}
if ($ValidateOnly) { return $preflight }
if (-not $production) {
    Write-Warning 'DEVELOPMENT PACKAGE: placeholder artwork/runtime may be unsuitable for public distribution. Installation/signing trust is not changed by this script.'
}
if ([string]::IsNullOrWhiteSpace($OutputRoot)) { $OutputRoot = Join-Path $repoRoot 'artifacts\packages' }
$runRoot = Join-Path ([IO.Path]::GetFullPath($OutputRoot)) "$Channel\$Version\$([guid]::NewGuid().ToString('N'))"
$bundleInput = Join-Path $runRoot 'bundle-input'
[IO.Directory]::CreateDirectory($bundleInput) | Out-Null
$payloads = @()
$resolvedWarpPackages = @{}
Push-Location $repoRoot
try {
    foreach ($processor in $Architecture) {
        $rid = "win-$processor"
        $stage = Join-Path $runRoot "staging\$rid"
        $symbols = Join-Path $runRoot "symbols\$rid"
        [IO.Directory]::CreateDirectory($symbols) | Out-Null
        $projectProperties = @(
            "-p:UsePackageDependency=$UsePackageDependency", "-p:WarpBuildArchitecture=$processor",
            '-p:Configuration=Release', "-p:RuntimeIdentifier=$rid",
            "-p:CustomAfterMicrosoftCommonProps=$(Join-Path $PSScriptRoot 'Restore.props')"
        )
        if ($UsePackageDependency -eq 'false') { $projectProperties += "-p:WarpRoot=$WarpRoot" }
        else { $projectProperties += "-p:WarpToolkitVersion=$WarpToolkitVersion" }
        $publishArguments = @(
            'publish', $project, '-c', 'Release', '-r', $rid, '--self-contained', 'true',
            '--nologo', '-v:minimal', '--tl:on', '-nodeReuse:false', '-o', $stage,
            '-p:SensoredPackaging=true', "-p:SensoredPackageVersion=$Version", "-p:PlatformTarget=$processor"
        ) + $projectProperties
        if ($production) { $publishArguments += "-p:RuntimeFrameworkVersion=$($config.ProductionRuntimeVersion)" }
        Invoke-Tool $dotnet $publishArguments
        $assetsFile = Get-ProjectAssetsFile $project $projectProperties
        if ($UsePackageDependency -eq 'true') {
            $resolvedWarpPackages[$rid] = @(Get-ResolvedWarpPackages $assetsFile)
        }
        $expectedMachine = if ($processor -eq 'x64') { 0x8664 } else { 0xaa64 }
        foreach ($binary in @('Sensored.exe', 'coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll', 'clrjit.dll')) {
            if ((Get-PeMachine (Join-Path $stage $binary)) -ne $expectedMachine) {
                throw "Architecture mismatch in $rid\$binary."
            }
        }
        $runtimeConfig = Get-Content -LiteralPath (Join-Path $stage 'Sensored.runtimeconfig.json') -Raw | ConvertFrom-Json
        $includedFrameworks = @($runtimeConfig.runtimeOptions.includedFrameworks)
        if ('Microsoft.WindowsDesktop.App' -notin $includedFrameworks.name -or
            'Microsoft.NETCore.App' -notin $includedFrameworks.name) { throw 'The payload is not self-contained.' }
        if ($production -and @($includedFrameworks | Where-Object { $_.version -ne $config.ProductionRuntimeVersion }).Count -gt 0) {
            throw 'Published runtime versions do not match production configuration.'
        }
        Get-ChildItem -LiteralPath $stage -Filter '*.pdb' -Recurse | ForEach-Object {
            $relative = $_.FullName.Substring($stage.Length + 1)
            $destination = Join-Path $symbols $relative
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            Move-Item -LiteralPath $_.FullName -Destination $destination
        }
        Write-DependencyNotices $stage $assetsFile
        $resourceRoot = Join-Path $runRoot "resources\$processor"
        [IO.Directory]::CreateDirectory($resourceRoot) | Out-Null
        Copy-Item -LiteralPath $assets -Destination (Join-Path $resourceRoot 'Assets') -Recurse
        Copy-Item -LiteralPath $assets -Destination (Join-Path $stage 'Assets') -Recurse
        Write-PackageManifest (Join-Path $stage 'AppxManifest.xml') $processor
        $priConfig = Join-Path $runRoot "pri-$processor.xml"
        Invoke-Tool (Join-Path $WindowsSdkBin 'MakePri.exe') @('createconfig', '/cf', $priConfig, '/dq', $config.Language, '/o')
        [xml]$resourceConfig = Get-Content -LiteralPath $priConfig -Raw
        $resourceConfig.resources.RemoveChild($resourceConfig.resources.packaging) | Out-Null
        $resourceConfig.Save($priConfig)
        $compiledResources = Join-Path $runRoot "compiled-resources\$processor"
        [IO.Directory]::CreateDirectory($compiledResources) | Out-Null
        Invoke-Tool (Join-Path $WindowsSdkBin 'MakePri.exe') @(
            'new', '/pr', $resourceRoot, '/cf', $priConfig, '/mn', (Join-Path $stage 'AppxManifest.xml'),
            '/of', (Join-Path $compiledResources 'resources.pri'), '/o'
        )
        Copy-Item -LiteralPath (Join-Path $compiledResources 'resources.pri') -Destination (Join-Path $stage 'resources.pri')
        $package = Join-Path $bundleInput "Sensored_${Version}_$processor.msix"
        Invoke-Tool (Join-Path $WindowsSdkBin 'MakeAppx.exe') @('pack', '/d', $stage, '/p', $package, '/o')
        $payloads += [pscustomobject]@{ Rid = $rid; Frameworks = $includedFrameworks }
    }
    $suffix = if ($certificate) { 'signed' } else { 'unsigned' }
    $bundle = Join-Path $runRoot "Sensored_${Channel}_${Version}_$suffix.msixbundle"
    Invoke-Tool (Join-Path $WindowsSdkBin 'MakeAppx.exe') @('bundle', '/d', $bundleInput, '/p', $bundle, '/bv', $Version, '/o')
    if ($certificate) {
        Invoke-Tool (Join-Path $WindowsSdkBin 'SignTool.exe') @(
            'sign', '/sha1', $CertificateThumbprint, '/s', 'My', '/fd', 'SHA256',
            '/tr', $TimestampUrl, '/td', 'SHA256', $bundle
        )
        # A development self-signed certificate is not expected to be trusted by this machine.
        if ($production) {
            Invoke-Tool (Join-Path $WindowsSdkBin 'SignTool.exe') @('verify', '/pa', '/all', '/v', $bundle)
        }
    }
    if ($UsePackageDependency -eq 'false' -and
        ((Get-GitValue $WarpRoot @('status', '--porcelain')) -ne $warpStatus -or
         (Get-GitValue $WarpRoot @('rev-parse', 'HEAD')) -ne $warpRevision)) {
        throw 'WARP worktree changed during packaging. Inspect it before using the output.'
    }
    if ($production -and ((Get-GitValue $repoRoot @('rev-parse', 'HEAD')) -ne $appRevision -or
        -not [string]::IsNullOrEmpty((Get-GitValue $repoRoot @('status', '--porcelain'))))) {
        throw 'Application source changed during production packaging.'
    }
    $receipt = [ordered]@{
        Build = $preflight
        Payloads = $payloads
        # Resolved package versions: the actual pin record for package mode (source mode: WarpRevision).
        WarpPackages = $resolvedWarpPackages
        Bundle = [IO.Path]::GetFileName($bundle)
        SigningCertificate = if ($certificate) { $certificate.Thumbprint } else { $null }
        Production = $production
        InstalledOrRuntimeValidated = $false
    }
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $runRoot 'build-provenance.json') -Encoding UTF8
    Get-ChildItem -LiteralPath $runRoot -File -Recurse | Where-Object { $_.Extension -in @('.msix', '.msixbundle') } |
        ForEach-Object { "$(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256 | Select-Object -ExpandProperty Hash)  $($_.FullName.Substring($runRoot.Length + 1))" } |
        Set-Content -LiteralPath (Join-Path $runRoot 'SHA256SUMS.txt') -Encoding ASCII
    Write-Output "Bundle: $bundle"
    Write-Output "Build provenance, SHA256SUMS.txt, separate symbols, and staging: $runRoot"
}
finally { Pop-Location }
