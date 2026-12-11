<#
.SYNOPSIS
    Creates the dedicated WARP clone (..\git-refs\<RepositoryName>\WARP) this repository builds
    against in source mode.

.DESCRIPTION
    Reads eng\build.settings.psd1 (AppProject, WarpRefsRootProperty, DotNetChannels), then
    evaluates AppProject for the clone location, WarpSourceRepositoryUrl and WarpSourceBranch,
    which Directory.Build.props defines, so the location and branch are defined in one place.

    The clone is an independent repository (not a worktree), so any branch can be checked out
    in it regardless of other WARP checkouts. When a sibling WARP repository exists on the same
    volume, the clone is seeded from it: Git hardlinks the object files, so the second copy
    costs almost no extra disk space. Its remotes are then "origin" (GitHub) and "local"
    (the sibling checkout).

    An existing clone is only fetched. When it is on a different branch than WarpSourceBranch,
    the script warns; with -SwitchBranch it switches, but only when the clone has no local changes.

    WarpSourceBranch is resolved flexibly: when it is empty, the default branch of the WARP
    remote (normally main) is used. When it names a branch that exists neither on the remote nor
    locally in the clone or the seed repository (typically a feature branch that was merged and
    deleted), the script warns and falls back to the remote's default branch.

    Before cloning, the script makes sure the toolchain is in place: it installs dotnetup
    (https://aka.ms/dotnetup) when missing, then checks that the latest released SDK of each
    channel in DotNetChannels is available, either machine-wide or in the dotnetup-managed
    installation, and installs missing ones with dotnetup. dotnetup never writes to
    Program Files\dotnet; when only its installation has every required SDK, this script
    prefers it for its own process and prints how to make that permanent.

    Initialize-WarpSource.cmd runs this script from cmd.exe or Explorer.

.PARAMETER SeedRepository
    WARP repository used to seed the clone. Defaults to the WARP checkout beside this
    repository. Pass an empty string to clone from the network only.

.PARAMETER Destination
    Overrides the configured clone location, for example to try the script without touching the clone.

.PARAMETER DotNetChannels
    .NET channels whose latest released SDK must be present. Defaults to DotNetChannels in
    eng\build.settings.psd1, otherwise 10.0 and 11.0.

.PARAMETER SkipDotNetSetup
    Skips the dotnetup and SDK checks, for example on an offline machine.

.PARAMETER SwitchBranch
    Switches an existing clone to WarpSourceBranch when it is on another branch. Refuses when
    the clone has uncommitted changes.
#>
[CmdletBinding()]
param(
    [string]$SeedRepository,
    [string]$Destination,
    [string[]]$DotNetChannels = @('10.0', '11.0'),
    [switch]$SkipDotNetSetup,
    [switch]$SwitchBranch
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$releasesIndexUrl = 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json'
$dotnetupScriptUrl = 'https://aka.ms/dotnetup/get-dotnetup.ps1'
$dotnetupInstallDirectory = Join-Path $HOME '.dotnetup'
$dotnetupDotNetRoot = Join-Path $env:LOCALAPPDATA 'dotnetup\dotnet'

function Get-DotNetupPath {
    $command = Get-Command dotnetup -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) {
        return $command.Source
    }

    $candidate = Join-Path $dotnetupInstallDirectory 'dotnetup.exe'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) {
        return $candidate
    }

    return $null
}

function Install-DotNetup {
    $script = Join-Path ([IO.Path]::GetTempPath()) "get-dotnetup-$([guid]::NewGuid().ToString('N')).ps1"
    try {
        Write-Host "Installing dotnetup into $dotnetupInstallDirectory."
        Invoke-WebRequest -Uri $dotnetupScriptUrl -OutFile $script -UseBasicParsing

        # The official script verifies the SHA-512 checksum; run it in a child process because it may call exit.
        $shell = (Get-Process -Id $PID).Path
        & $shell -NoProfile -ExecutionPolicy Bypass -File $script -InstallDir $dotnetupInstallDirectory | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "The dotnetup installer failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Remove-Item -LiteralPath $script -Force -ErrorAction SilentlyContinue
    }

    $env:PATH = "$dotnetupInstallDirectory;$env:PATH"
    $path = Get-DotNetupPath
    if (-not $path) {
        throw "dotnetup was not found in $dotnetupInstallDirectory after installation."
    }
    return $path
}

function Get-InstalledSdkVersions([string]$DotNetExecutable) {
    if (-not $DotNetExecutable -or -not (Test-Path -LiteralPath $DotNetExecutable -PathType Leaf)) {
        return @()
    }

    $lines = & $DotNetExecutable --list-sdks 2> $null
    if ($LASTEXITCODE -ne 0) {
        return @()
    }

    return @($lines | ForEach-Object {
        if ($_ -match '^(\S+)\s+\[') { $Matches[1] }
    })
}

function Get-LatestSdkVersions([string[]]$Channels) {
    try {
        $index = Invoke-RestMethod -Uri $releasesIndexUrl -UseBasicParsing
    }
    catch {
        throw "Cannot read .NET release metadata ($($_.Exception.Message)). Use -SkipDotNetSetup when offline."
    }

    $latest = [ordered]@{}
    foreach ($channel in $Channels) {
        $entry = @($index.'releases-index' | Where-Object { $_.'channel-version' -eq $channel }) | Select-Object -First 1
        if (-not $entry) {
            throw ".NET channel $channel is not listed in $releasesIndexUrl."
        }

        $latest[$channel] = $entry.'latest-sdk'
    }

    return $latest
}

function Initialize-DotNetSdks([string[]]$Channels) {
    # Windows PowerShell 5.1 may still default to TLS 1.0, which the download hosts reject.
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $dotnetup = Get-DotNetupPath
    if (-not $dotnetup) {
        $dotnetup = Install-DotNetup
    }

    Write-Host "Using dotnetup at $dotnetup."

    $pathDotNet = $null
    $pathCommand = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pathCommand) {
        $pathDotNet = $pathCommand.Source
    }

    $managedDotNet = Join-Path $dotnetupDotNetRoot 'dotnet.exe'

    # powershell -File (used by the .cmd launcher) passes "10.0,11.0" as one string.
    $Channels = @($Channels | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $latest = Get-LatestSdkVersions $Channels

    $pathSdks = @(Get-InstalledSdkVersions $pathDotNet)
    $missingOnPath = @($latest.Keys | Where-Object { $pathSdks -notcontains $latest[$_] })
    if ($missingOnPath.Count -eq 0) {
        foreach ($channel in $latest.Keys) {
            Write-Host ".NET $channel SDK $($latest[$channel]) (latest release) is installed."
        }

        return
    }

    # The dotnet on PATH cannot see SDKs that dotnetup installs, so make the dotnetup-managed
    # installation complete for every channel and prefer it, rather than splitting SDKs across both.
    foreach ($channel in $latest.Keys) {
        $version = $latest[$channel]
        if ((Get-InstalledSdkVersions $managedDotNet) -contains $version) {
            Write-Host ".NET $channel SDK $version (latest release) is installed in $dotnetupDotNetRoot."
            continue
        }

        Write-Host ".NET $channel SDK $version (latest release) is missing; installing it with dotnetup."
        & $dotnetup install $channel --interactive false
        if ($LASTEXITCODE -ne 0) {
            throw "dotnetup install $channel failed with exit code $LASTEXITCODE."
        }

        if ((Get-InstalledSdkVersions $managedDotNet) -notcontains $version) {
            throw "dotnetup finished, but SDK $version is not in $dotnetupDotNetRoot."
        }
    }

    $env:DOTNET_ROOT = $dotnetupDotNetRoot
    $env:PATH = "$dotnetupDotNetRoot;$env:PATH"
    Write-Warning ("The dotnet on PATH lacks the latest SDK for $($missingOnPath -join ', '); this run uses $dotnetupDotNetRoot. " +
        "Run 'dotnetup env set shell' (or 'dotnetup init') so builds and IDEs use it too, or install those SDKs machine-wide.")
}

function Invoke-Git {
    git @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed with exit code $LASTEXITCODE."
    }
}

function Test-GitRef([string]$Repository, [string]$Ref) {
    git -C $Repository rev-parse --verify --quiet $Ref *> $null
    return $LASTEXITCODE -eq 0
}

$repoRoot = [IO.Path]::GetFullPath((git -C $PSScriptRoot rev-parse --show-toplevel))
if ($LASTEXITCODE -ne 0) {
    throw "$PSScriptRoot is not inside a Git repository."
}

$settingsPath = Join-Path $repoRoot 'eng\build.settings.psd1'
if (-not (Test-Path -LiteralPath $settingsPath -PathType Leaf)) {
    throw "Missing $settingsPath (AppProject, WarpRefsRootProperty, DotNetChannels)."
}

$settings = Import-PowerShellDataFile -LiteralPath $settingsPath
$refsRootProperty = if ($settings['WarpRefsRootProperty']) { $settings.WarpRefsRootProperty } else { 'WarpRefsRoot' }
if (-not $PSBoundParameters.ContainsKey('DotNetChannels') -and $settings['DotNetChannels']) {
    $DotNetChannels = @($settings.DotNetChannels)
}

if (-not $SkipDotNetSetup) {
    Initialize-DotNetSdks $DotNetChannels
}

$project = Join-Path $repoRoot $settings.AppProject
$json = dotnet msbuild $project -nologo -nodeReuse:false -tl:on `
    "-getProperty:$refsRootProperty" `
    -getProperty:WarpSourceRepositoryUrl `
    -getProperty:WarpSourceBranch
if ($LASTEXITCODE -ne 0) {
    throw "Could not evaluate $project. Is the .NET SDK installed?"
}

$properties = ($json | Out-String | ConvertFrom-Json).Properties
$refsRoot = $properties.$refsRootProperty
if (-not $Destination -and [string]::IsNullOrWhiteSpace($refsRoot)) {
    throw "$project does not define $refsRootProperty (expected ..\git-refs\<RepositoryName>\WARP in Directory.Build.props)."
}

$target = [IO.Path]::GetFullPath($(if ($Destination) { $Destination } else { $refsRoot }))
$url = $properties.WarpSourceRepositoryUrl
$branch = "$($properties.WarpSourceBranch)".Trim()

if (-not $PSBoundParameters.ContainsKey('SeedRepository')) {
    $SeedRepository = Join-Path (Split-Path -Parent $repoRoot) 'WARP'
}

function Get-RemoteDefaultBranch([string]$Url) {
    $lines = git ls-remote --symref $Url HEAD 2> $null
    if ($LASTEXITCODE -eq 0) {
        foreach ($line in $lines) {
            if ($line -match '^ref:\s+refs/heads/(\S+)\s+HEAD') {
                return $Matches[1]
            }
        }
    }

    return $null
}

function Test-RemoteBranch([string]$Url, [string]$Branch) {
    # $true/$false when the remote answered, $null when it could not be reached.
    $lines = git ls-remote --heads $Url "refs/heads/$Branch" 2> $null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }

    return [bool]($lines | Where-Object { $_ })
}

function Test-LocalBranch([string]$Repository, [string]$Branch) {
    return $Repository `
        -and (Test-Path -LiteralPath (Join-Path $Repository '.git')) `
        -and (Test-GitRef $Repository "refs/heads/$Branch")
}

# WarpSourceBranch is flexible: empty means "the default branch of the WARP remote", and a branch
# that no longer exists anywhere (typically a feature branch merged and deleted) falls back to it.
if (-not $branch) {
    $branch = Get-RemoteDefaultBranch $url
    if (-not $branch) {
        throw "WarpSourceBranch is empty and the default branch of $url cannot be determined. Set WarpSourceBranch in Directory.Build.props or check the network."
    }

    Write-Host "WarpSourceBranch is not set; using the default branch '$branch' of $url."
}
elseif ((Test-RemoteBranch $url $branch) -eq $false `
    -and -not (Test-LocalBranch $target $branch) `
    -and -not (Test-LocalBranch $SeedRepository $branch)) {
    $defaultBranch = Get-RemoteDefaultBranch $url
    if (-not $defaultBranch) {
        throw "Branch $branch does not exist on $url, and the default branch cannot be determined. Fix WarpSourceBranch in Directory.Build.props."
    }

    Write-Warning ("Branch '$branch' no longer exists on $url (merged and deleted?); using the default branch '$defaultBranch'. " +
        "Update WarpSourceBranch in Directory.Build.props (leave it empty to always follow the default branch).")
    $branch = $defaultBranch
}

function Switch-CloneBranch([string]$Repository, [string]$Branch) {
    if (Test-GitRef $Repository "refs/heads/$Branch") {
        Invoke-Git -C $Repository switch $Branch
    }
    elseif (Test-GitRef $Repository "refs/remotes/origin/$Branch") {
        Invoke-Git -C $Repository switch --create $Branch --track "origin/$Branch"
    }
    elseif (Test-GitRef $Repository "refs/remotes/local/$Branch") {
        Write-Warning "$Branch is not published to origin yet; tracking the copy from the seed repository."
        Invoke-Git -C $Repository switch --create $Branch --track "local/$Branch"
    }
    else {
        throw "Branch $Branch exists neither locally nor on a remote of $Repository. Push it, or fix WarpSourceBranch in Directory.Build.props."
    }
}

$gitMarker = Join-Path $target '.git'
if (Test-Path -LiteralPath $gitMarker -PathType Leaf) {
    throw "$target is a Git worktree, not an independent clone. Choose a separate destination."
}

if (Test-Path -LiteralPath $gitMarker -PathType Container) {
    Write-Host "WARP clone already exists at $target; fetching remotes."
    Invoke-Git -C $target fetch --all --prune

    $current = (git -C $target branch --show-current) -join ''
    if ($current -ne $branch) {
        $currentLabel = if ($current) { $current } else { '(detached HEAD)' }
        if (-not $SwitchBranch) {
            Write-Warning ("The clone is on $currentLabel, but Directory.Build.props expects WarpSourceBranch '$branch'. " +
                "Rerun with -SwitchBranch, or check out $branch in $target yourself.")
        }
        elseif ((git -C $target status --porcelain) -join '') {
            throw "The clone at $target has uncommitted changes on $currentLabel. Commit or stash them before switching to $branch."
        }
        else {
            Write-Host "Switching the clone from $currentLabel to $branch."
            Switch-CloneBranch $target $branch
        }
    }

    Invoke-Git -C $target status -sb
    return
}

if ((Test-Path -LiteralPath $target) -and (Get-ChildItem -LiteralPath $target -Force | Select-Object -First 1)) {
    throw "$target exists and is not empty, but is not a Git repository."
}

$seeded = -not [string]::IsNullOrWhiteSpace($SeedRepository) `
    -and (Test-Path -LiteralPath (Join-Path $SeedRepository '.git'))

New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null

try {
    if ($seeded) {
        $SeedRepository = [IO.Path]::GetFullPath($SeedRepository)
        Write-Host "Seeding $target from $SeedRepository (hardlinked objects)."
        Invoke-Git clone --origin local $SeedRepository $target
        Invoke-Git -C $target remote add origin $url
    }
    else {
        Write-Host "Cloning $url into $target."
        Invoke-Git clone $url $target
    }

    Invoke-Git -C $target fetch origin --prune

    $current = (git -C $target branch --show-current) -join ''
    if ($LASTEXITCODE -ne 0) {
        throw "Could not determine the checked-out branch in $target."
    }

    if ($current -ne $branch) {
        Switch-CloneBranch $target $branch
    }

    if (Test-GitRef $target "refs/remotes/origin/$branch") {
        Invoke-Git -C $target merge --ff-only "origin/$branch"
        Invoke-Git -C $target branch --quiet "--set-upstream-to=origin/$branch"
    }
    elseif ($seeded -and (Test-GitRef $target "refs/remotes/local/$branch")) {
        Write-Warning "$branch is not published to origin yet; tracking the copy from the seed repository."
        Invoke-Git -C $target branch --quiet "--set-upstream-to=local/$branch"
    }
    else {
        throw "Branch $branch was not found on $url$(if ($seeded) { " or in $SeedRepository" }). Push it, or set WarpSourceBranch in Directory.Build.props."
    }
}
catch {
    throw "WARP initialization failed: $($_.Exception.Message) Inspect the partial clone at $target before retrying."
}

Write-Host "WARP source is ready at $target ($branch)."
