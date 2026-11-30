<#
.SYNOPSIS
    Validates that a repository follows the WARP-referenced build infrastructure
    (setup-update-warp-refd-infra skill).

.DESCRIPTION
    Read-only. Reports PASS/WARN/FAIL per rule and exits 1 when any rule fails.
    Rules: solution pair ({Solution}.Dev.slnx with WARP source projects from
    ..\git-refs\<Repo>\WARP, {Solution}.slnx without them), Directory.Build.props
    switching, csproj WARP references, Initialize-WarpSource.cmd/.ps1, build.cmd/.ps1
    options, nuget.config, MSIX packaging and the dedicated clone itself.

.PARAMETER RepositoryRoot
    Repository to validate. Defaults to the git top level of the current directory.

.PARAMETER Json
    Emit the findings as JSON instead of a table.

.EXAMPLE
    pwsh -File Test-WarpRefdInfra.ps1 -RepositoryRoot D:\git\WarpEditor
#>
[CmdletBinding()]
param(
    [string] $RepositoryRoot,
    [switch] $Json
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$findings = [System.Collections.Generic.List[object]]::new()

function Add-Finding([string] $Status, [string] $Rule, [string] $Message) {
    $findings.Add([pscustomobject]@{ Status = $Status; Rule = $Rule; Message = $Message })
}

function Get-FullPath([string] $Base, [string] $Relative) {
    return [IO.Path]::GetFullPath((Join-Path $Base ($Relative -replace '/', '\')))
}

function Get-SlnxProjectPaths([string] $Path) {
    [xml] $xml = Get-Content -LiteralPath $Path -Raw
    return @($xml.SelectNodes('//Project') | ForEach-Object { $_.GetAttribute('Path') -replace '/', '\' })
}

function Find-UpwardFile([string] $StartDirectory, [string] $Name, [string] $StopDirectory) {
    $directory = $StartDirectory
    while ($directory) {
        $candidate = Join-Path $directory $Name
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        if ($directory.TrimEnd('\') -eq $StopDirectory.TrimEnd('\')) { break }
        $directory = Split-Path -Parent $directory
    }
    return $null
}

if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    $RepositoryRoot = (& git rev-parse --show-toplevel 2>$null)
    if (-not $RepositoryRoot) { throw 'Not inside a git repository; pass -RepositoryRoot.' }
}
$root = [IO.Path]::GetFullPath($RepositoryRoot).TrimEnd('\')
$repoName = Split-Path -Leaf $root
$expectedClone = [IO.Path]::GetFullPath((Join-Path $root "..\git-refs\$repoName\WARP"))
$cloneMarker = "git-refs\$repoName\WARP\"

# 1. Settings
$settingsPath = Join-Path $root 'eng\build.settings.psd1'
$settings = $null
if (Test-Path -LiteralPath $settingsPath -PathType Leaf) {
    $settings = Import-PowerShellDataFile -LiteralPath $settingsPath
    $missingKeys = @('SourceSolution', 'PackageSolution', 'AppProject') | Where-Object { -not $settings.ContainsKey($_) }
    if ($missingKeys) { Add-Finding FAIL 'settings' "eng\build.settings.psd1 lacks: $($missingKeys -join ', ')." }
    else { Add-Finding PASS 'settings' 'eng\build.settings.psd1 defines SourceSolution, PackageSolution and AppProject.' }
    $refsProperty = if ($settings.ContainsKey('WarpRefsRootProperty')) { $settings.WarpRefsRootProperty } else { 'WarpRefsRoot' }
    if ($refsProperty -ne 'WarpRefsRoot') {
        Add-Finding WARN 'settings' "Legacy refs-root property '$refsProperty'; the convention is 'WarpRefsRoot'."
    }
}
else {
    Add-Finding FAIL 'settings' 'eng\build.settings.psd1 is missing.'
}

# 2. Solution pair
$devSolution = $null
$packageSolution = $null
if ($settings -and $settings.ContainsKey('SourceSolution') -and $settings.ContainsKey('PackageSolution')) {
    $devSolution = Join-Path $root $settings.SourceSolution
    $packageSolution = Join-Path $root $settings.PackageSolution
}
else {
    $devSolution = @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.Dev.slnx' -File -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName)[0]
    if ($devSolution) { $packageSolution = $devSolution -replace '\.Dev\.slnx$', '.slnx' }
}

if (-not $devSolution -or -not (Test-Path -LiteralPath $devSolution -PathType Leaf)) {
    Add-Finding FAIL 'solutions' 'No {Solution}.Dev.slnx found.'
}
elseif (-not $devSolution.EndsWith('.Dev.slnx', [StringComparison]::OrdinalIgnoreCase)) {
    Add-Finding FAIL 'solutions' "Source solution '$devSolution' must be named {Solution}.Dev.slnx."
}
else {
    $expectedPackage = $devSolution -replace '\.Dev\.slnx$', '.slnx'
    if (-not $packageSolution -or -not (Test-Path -LiteralPath $packageSolution -PathType Leaf)) {
        Add-Finding FAIL 'solutions' "Package solution '$expectedPackage' is missing."
    }
    elseif ([IO.Path]::GetFullPath($packageSolution) -ne [IO.Path]::GetFullPath($expectedPackage)) {
        Add-Finding WARN 'solutions' "Package solution '$packageSolution' does not pair with '$expectedPackage' by name."
    }
    else {
        Add-Finding PASS 'solutions' "Solution pair $(Split-Path -Leaf $devSolution) / $(Split-Path -Leaf $packageSolution) exists."
    }

    $devDirectory = Split-Path -Parent $devSolution
    $devProjects = Get-SlnxProjectPaths $devSolution
    $warpProjects = @($devProjects | Where-Object { (Split-Path -Leaf $_) -like 'WarpToolkit.*.csproj' })
    $clonedProjects = @($warpProjects | Where-Object { $_.IndexOf($cloneMarker, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
    $foreignProjects = @($warpProjects | Where-Object { $_.IndexOf($cloneMarker, [StringComparison]::OrdinalIgnoreCase) -lt 0 })
    if ($clonedProjects.Count -eq 0) {
        Add-Finding FAIL 'dev-solution' "$(Split-Path -Leaf $devSolution) lists no WARP projects from ..\$cloneMarker."
    }
    else {
        Add-Finding PASS 'dev-solution' "$(Split-Path -Leaf $devSolution) lists $($clonedProjects.Count) WARP source projects from the dedicated clone."
    }
    if ($foreignProjects.Count -gt 0) {
        Add-Finding FAIL 'dev-solution' "WARP projects outside the dedicated clone: $($foreignProjects -join '; ')."
    }
    if (Test-Path -LiteralPath $expectedClone) {
        $missing = @($clonedProjects | Where-Object { -not (Test-Path -LiteralPath (Get-FullPath $devDirectory $_) -PathType Leaf) })
        if ($missing.Count -gt 0) { Add-Finding WARN 'dev-solution' "Listed WARP projects missing in the clone: $($missing -join '; ')." }
    }

    if ($packageSolution -and (Test-Path -LiteralPath $packageSolution -PathType Leaf)) {
        $packageWarp = @(Get-SlnxProjectPaths $packageSolution | Where-Object { (Split-Path -Leaf $_) -like 'WarpToolkit.*.csproj' })
        if ($packageWarp.Count -gt 0) { Add-Finding FAIL 'package-solution' "$(Split-Path -Leaf $packageSolution) must not contain WARP projects: $($packageWarp -join '; ')." }
        else { Add-Finding PASS 'package-solution' "$(Split-Path -Leaf $packageSolution) contains no WARP source projects." }
    }
}

# 3. Directory.Build.props switching
$script:expectedBranch = $null
$appProject = $null
if ($settings -and $settings.ContainsKey('AppProject')) { $appProject = Join-Path $root $settings.AppProject }
$propsStart = $null
if ($appProject -and (Test-Path -LiteralPath $appProject -PathType Leaf)) { $propsStart = Split-Path -Parent $appProject }
elseif ($appProject) { Add-Finding FAIL 'settings' "AppProject '$($settings.AppProject)' does not exist." }
if (-not $propsStart -and $devSolution -and (Test-Path -LiteralPath $devSolution -PathType Leaf)) { $propsStart = Split-Path -Parent $devSolution }
if (-not $propsStart) { $propsStart = $root }
& {
    $props = Find-UpwardFile $propsStart 'Directory.Build.props' $root
    if (-not $props) {
        Add-Finding FAIL 'props' 'No Directory.Build.props above the app project.'
    }
    else {
        $propsText = Get-Content -LiteralPath $props -Raw
        $required = [ordered]@{
            'git-refs path'           = 'git-refs'
            'UsePackageDependency'    = '<UsePackageDependency'
            'WarpToolkitVersion'      = '<WarpToolkitVersion'
            'WarpSourceRepositoryUrl' = '<WarpSourceRepositoryUrl>'
            'WarpSourceBranch'        = '<WarpSourceBranch>'
            'per-mode bin/obj'        = 'WarpReferenceMode'
        }
        $absent = @($required.Keys | Where-Object { $propsText.IndexOf($required[$_], [StringComparison]::OrdinalIgnoreCase) -lt 0 })
        if ($absent.Count -gt 0) { Add-Finding FAIL 'props' "Directory.Build.props lacks: $($absent -join ', ')." }
        else { Add-Finding PASS 'props' 'Directory.Build.props selects source/package mode and the git-refs clone.' }
        if ($propsText -match '<WarpSourceBranch>\s*([^<]+?)\s*</WarpSourceBranch>') { $script:expectedBranch = $Matches[1] }
        if ($propsText -notmatch 'SolutionName') {
            Add-Finding WARN 'props' 'Mode is not derived from the solution name; {Solution}.slnx builds source mode whenever the clone exists.'
        }
        if ($propsText -match '<WarpToolkitVersion[^>]*>\s*\d[^<]*</WarpToolkitVersion>') {
            Add-Finding WARN 'props' "WarpToolkitVersion is pinned ($($Matches[0] -replace '<[^>]+>', '')); package mode will not pick up the latest feed version."
        }
    }

    # 4. Project references
    $directRefs = @()
    $unconditional = @()
    foreach ($project in Get-ChildItem -LiteralPath $root -Recurse -Filter '*.csproj' -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj|artifacts)\\' }) {
        $text = Get-Content -LiteralPath $project.FullName -Raw
        foreach ($match in [regex]::Matches($text, '<ProjectReference\s+Include="([^"]*WarpToolkit[^"]*)"')) {
            if ($match.Groups[1].Value -notmatch '\$\(WarpRoot\)') { $directRefs += "$($project.Name): $($match.Groups[1].Value)" }
        }
        if ($text -match '<PackageReference\s+Include="WarpToolkit\.' -and $text -notmatch "UsePackageDependency\)'\s*==\s*'true'") {
            $unconditional += $project.Name
        }
    }
    if ($directRefs.Count -gt 0) { Add-Finding FAIL 'csproj' "Hard-coded WARP ProjectReferences (use @(WarpSourceProject) with `$(WarpRoot)): $($directRefs -join '; ')." }
    else { Add-Finding PASS 'csproj' 'WARP project references go through $(WarpRoot).' }
    if ($unconditional.Count -gt 0) { Add-Finding FAIL 'csproj' "WarpToolkit PackageReferences not conditioned on UsePackageDependency: $($unconditional -join ', ')." }
}

# 5. Initialize-WarpSource
$initCmd = @(Get-ChildItem -LiteralPath $root -Recurse -Filter 'Initialize-WarpSource.cmd' -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj|artifacts)\\' })
$initPs1 = @(Get-ChildItem -LiteralPath $root -Recurse -Filter 'Initialize-WarpSource.ps1' -File -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '\\(bin|obj|artifacts)\\' })
if ($initCmd.Count -eq 0 -or $initPs1.Count -eq 0) {
    Add-Finding FAIL 'init' 'Initialize-WarpSource.cmd and Initialize-WarpSource.ps1 must both exist.'
}
else {
    Add-Finding PASS 'init' "Initialize-WarpSource.cmd/.ps1 found ($($initCmd[0].FullName.Substring($root.Length + 1)))."
    $initText = Get-Content -LiteralPath $initPs1[0].FullName -Raw
    if ($initText -notmatch 'dotnetup') { Add-Finding WARN 'init' 'Initialize-WarpSource.ps1 does not bootstrap SDKs through dotnetup.' }
    if ($initText -notmatch 'build\.settings\.psd1') { Add-Finding WARN 'init' 'Initialize-WarpSource.ps1 does not read eng\build.settings.psd1 (old, repo-specific version).' }
}

# 6. Build driver
$buildCmd = Join-Path $root 'build.cmd'
$buildPs1 = Join-Path $root 'build.ps1'
if (-not (Test-Path -LiteralPath $buildCmd -PathType Leaf) -or -not (Test-Path -LiteralPath $buildPs1 -PathType Leaf)) {
    Add-Finding FAIL 'build' 'build.cmd and build.ps1 must exist in the repository root.'
}
else {
    $buildText = Get-Content -LiteralPath $buildPs1 -Raw
    $options = [ordered]@{
        'Debug/Release (-c)' = "'-c'"
        '-clean'             = "'-clean'"
        '-build'             = "'-build'"
        '-test'              = "'-test'"
        '-publish'           = "'-publish'"
        '-output'            = "'-output'"
        '-msix'              = "'-msix'"
    }
    $absent = @($options.Keys | Where-Object { $buildText.IndexOf($options[$_], [StringComparison]::OrdinalIgnoreCase) -lt 0 })
    if ($absent.Count -gt 0) { Add-Finding FAIL 'build' "build.ps1 lacks options: $($absent -join ', ')." }
    else { Add-Finding PASS 'build' 'build.ps1 supports Debug/Release, clean, build, test, publish -output and msix.' }
    if ($buildText -match "'-(templates|pack|docs|publishPages)'") {
        Add-Finding WARN 'build' "build.ps1 carries library-only option '-$($Matches[1])'; remove it for app repositories."
    }
}

# 7. NuGet sources
if (Test-Path -LiteralPath (Join-Path $root 'nuget.config') -PathType Leaf) { Add-Finding PASS 'nuget' 'nuget.config defines the package sources.' }
else { Add-Finding WARN 'nuget' 'No nuget.config; package mode depends on machine-level sources.' }

# 8. MSIX packaging
if ($settings -and $settings.ContainsKey('PackageScript') -and (Test-Path -LiteralPath (Join-Path $root $settings.PackageScript) -PathType Leaf)) {
    $packaging = Split-Path -Parent (Join-Path $root $settings.PackageScript)
    $manifest = @(Get-ChildItem -LiteralPath $packaging -File | Where-Object { $_.Name -match '^(AppxManifest\.xml\.template|Package\.appxmanifest)$' })
    if ($manifest.Count -eq 0) { Add-Finding FAIL 'msix' 'Packaging folder has no AppxManifest.xml.template / Package.appxmanifest.' }
    else { Add-Finding PASS 'msix' "MSIX pipeline: $($settings.PackageScript) with $($manifest[0].Name)." }
    $packageScriptText = Get-Content -LiteralPath (Join-Path $root $settings.PackageScript) -Raw
    if ($packageScriptText.Contains("'..\WARP'")) {
        Add-Finding FAIL 'msix' "$($settings.PackageScript) falls back to the shared ..\WARP checkout; update it from the template."
    }
    if ($packageScriptText.Contains("in @('WarpToolkit.")) {
        Add-Finding WARN 'msix' "$($settings.PackageScript) hard-codes the WARP project list instead of evaluating @(WarpSourceProject)."
    }
    if ($packageScriptText -notmatch 'Production package mode requires a pinned WarpToolkitVersion') {
        Add-Finding WARN 'msix' "$($settings.PackageScript) does not reject a floating WarpToolkitVersion for production package builds."
    }
    $configPath = Join-Path $packaging 'PackageConfig.json'
    if (Test-Path -LiteralPath $configPath -PathType Leaf) {
        $configText = Get-Content -LiteralPath $configPath -Raw
        if ($configText -match 'REPLACE_WITH') { Add-Finding WARN 'msix' 'PackageConfig.json still has REPLACE_WITH placeholders (Store/Download identity).' }
        if ($configText -match '"(BrandingApproved|RedistributionReviewed)"\s*:\s*false') { Add-Finding WARN 'msix' 'Release reviews (BrandingApproved/RedistributionReviewed) are still false.' }
    }
}
else {
    Add-Finding FAIL 'msix' 'No MSIX pipeline (PackageScript in eng\build.settings.psd1).'
}

# 9. Dedicated clone
if (Test-Path -LiteralPath (Join-Path $expectedClone '.git') -PathType Container) {
    $branch = (& git -C $expectedClone branch --show-current 2>$null) -join ''
    Add-Finding PASS 'clone' "Dedicated clone $expectedClone exists (branch '$branch')."
    if ($script:expectedBranch -and $script:expectedBranch -notmatch '\$\(' -and $branch -ne $script:expectedBranch) {
        $shown = if ($branch) { $branch } else { 'detached HEAD' }
        Add-Finding WARN 'clone' "Clone is on '$shown', but WarpSourceBranch is '$($script:expectedBranch)'; run Initialize-WarpSource.cmd -SwitchBranch."
    }
}
elseif (Test-Path -LiteralPath (Join-Path $expectedClone '.git') -PathType Leaf) {
    Add-Finding FAIL 'clone' "$expectedClone is a git worktree; it must be an independent clone."
}
else {
    Add-Finding WARN 'clone' "Dedicated clone $expectedClone is missing; run Initialize-WarpSource.cmd."
}

if ($Json) {
    $findings | ConvertTo-Json -Depth 3
}
else {
    $colors = @{ PASS = 'Green'; WARN = 'Yellow'; FAIL = 'Red' }
    Write-Host "WARP-referenced infrastructure check: $root"
    foreach ($finding in $findings) {
        Write-Host ('[{0}] {1,-16} {2}' -f $finding.Status, $finding.Rule, $finding.Message) -ForegroundColor $colors[$finding.Status]
    }
    $failCount = @($findings | Where-Object Status -eq 'FAIL').Count
    $warnCount = @($findings | Where-Object Status -eq 'WARN').Count
    Write-Host "$failCount failure(s), $warnCount warning(s)."
}

if (@($findings | Where-Object Status -eq 'FAIL').Count -gt 0) { exit 1 }
exit 0
