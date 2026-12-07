<#
.SYNOPSIS
    Builds, tests, cleans, publishes and MSIX-packages a WARP-referencing WinForms app.

.DESCRIPTION
    Generic driver: repository-specific values live in eng\build.settings.psd1.
    Run "build -help" for the options. build.cmd runs this script from cmd.exe.
#>
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$script:RepoRoot = $PSScriptRoot

function Read-BuildSettings {
    $path = Join-Path $script:RepoRoot 'eng\build.settings.psd1'
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing $path."
    }

    $settings = Import-PowerShellDataFile -LiteralPath $path
    foreach ($key in 'SourceSolution', 'PackageSolution', 'AppProject') {
        if (-not $settings.ContainsKey($key) -or [string]::IsNullOrWhiteSpace($settings[$key])) {
            throw "$path must define $key."
        }
    }

    return $settings
}

function ConvertTo-BuildOptions([string[]]$Arguments) {
    $options = @{
        Configuration = 'Debug'; Platform = ''; Solution = ''; Mode = ''
        Clean = $false; Build = $false; Test = $false; RestoreOnly = $false; PurgeJsonLocks = $false
        Publish = $false; Msix = $false; Output = ''
        Channel = 'Development'; Version = ''; CertificateThumbprint = ''; MsixValidateOnly = $false; WarpVersion = ''
        NoBuild = $false; NoRestore = $false; Ci = $false; Help = $false
    }

    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $argument = $Arguments[$i].ToLowerInvariant()
        switch ($argument) {
            { $_ -in '-configuration', '-c', '-platform', '-solution', '-mode', '-output', '-o', '-channel', '-version', '-certificatethumbprint', '-warpversion', '-warppackageversion' } {
                if (++$i -ge $Arguments.Count -or $Arguments[$i].StartsWith('-')) {
                    throw "Missing value for $argument."
                }

                $value = $Arguments[$i]
                switch ($argument) {
                    { $_ -in '-configuration', '-c' } {
                        switch ($value.ToLowerInvariant()) {
                            { $_ -in 'd', 'debug' } { $options.Configuration = 'Debug' }
                            { $_ -in 'r', 'release' } { $options.Configuration = 'Release' }
                            default { throw "Unsupported configuration '$value'; use Debug or Release." }
                        }
                    }
                    '-platform' {
                        if ($value.ToLowerInvariant() -notin 'x64', 'arm64', 'all') {
                            throw "Unsupported platform '$value'; use x64, arm64 or all."
                        }

                        $options.Platform = $value.ToLowerInvariant()
                    }
                    '-solution' { $options.Solution = $value }
                    '-mode' {
                        switch ($value.ToLowerInvariant()) {
                            { $_ -in 'project', 'source' } { $options.Mode = 'source' }
                            { $_ -in 'package', 'packages' } { $options.Mode = 'packages' }
                            default { throw "Unsupported mode '$value'; use project or package." }
                        }
                    }
                    { $_ -in '-output', '-o' } { $options.Output = $value }
                    '-channel' {
                        if ($value -notin 'Development', 'Store', 'Download') {
                            throw "Unsupported channel '$value'; use Development, Store or Download."
                        }

                        $options.Channel = (Get-Culture).TextInfo.ToTitleCase($value.ToLowerInvariant())
                    }
                    '-version' { $options.Version = $value }
                    '-certificatethumbprint' { $options.CertificateThumbprint = $value }
                    { $_ -in '-warpversion', '-warppackageversion' } { $options.WarpVersion = $value }
                }
            }
            '-source' { $options.Mode = 'source' }
            '-packages' { $options.Mode = 'packages' }
            '-clean' { $options.Clean = $true }
            '-purgejsonlocks' { $options.PurgeJsonLocks = $true }
            '-build' { $options.Build = $true }
            '-test' { $options.Test = $true }
            '-restore' { $options.RestoreOnly = $true }
            '-publish' { $options.Publish = $true }
            '-msix' { $options.Msix = $true }
            '-msixvalidate' { $options.Msix = $true; $options.MsixValidateOnly = $true }
            '-nobuild' { $options.NoBuild = $true }
            '-norestore' { $options.NoRestore = $true }
            '-ci' { $options.Ci = $true }
            { $_ -in '-help', '-h', '-?' } { $options.Help = $true }
            default { throw "Unknown build argument '$($Arguments[$i])'. Run build -help." }
        }
    }

    if ($options.Help) {
        return $options
    }

    if ($options.PurgeJsonLocks -and -not $options.Clean) {
        throw '-purgeJsonLocks requires -clean.'
    }

    if ($options.RestoreOnly -and ($options.Clean -or $options.Build -or $options.Test -or $options.Publish -or $options.Msix -or $options.NoBuild -or $options.NoRestore)) {
        throw '-restore is a standalone restore-only operation.'
    }

    if ($options.NoBuild -and ($options.Clean -or $options.Build)) {
        throw '-noBuild cannot be combined with -clean or -build.'
    }

    if ($options.NoBuild -and -not ($options.Test -or $options.Publish)) {
        throw '-noBuild requires -test or -publish.'
    }

    if ($options.Output -and -not ($options.Publish -or $options.Msix)) {
        throw '-output requires -publish or -msix.'
    }

    if (($options.Version -or $options.CertificateThumbprint -or $options.Channel -ne 'Development') -and -not $options.Msix) {
        throw '-channel, -version and -certificateThumbprint require -msix.'
    }

    if (-not ($options.Clean -or $options.Build -or $options.Test -or $options.RestoreOnly -or $options.Publish -or $options.Msix)) {
        $options.Build = $true
    }

    return $options
}

function Show-BuildHelp {
    @'
App build (WARP via git-refs clone or NuGet; settings in eng\build.settings.psd1)
  build                              Restore/build Debug
  build -c r                         Release (-c d|debug|r|release)
  build -clean [-build]              Clean repository projects and purge their bin/obj
  build -clean -purgeJsonLocks       Also remove packages.lock.json files under src
  build -test                        Build, then run the configured test projects
  build -restore                     Restore only
  build -publish [-c r] [-platform x64|arm64|all] [-output dir]
                                     Self-contained publish per RID into
                                     <dir>\<Configuration>\win-<arch> (default artifacts\publish)
                                     Always prefers the project-referenced WARP
                                     source when the dedicated clone exists, even
                                     with -packages/-mode package; pass -warpVersion
                                     to force a pinned package publish instead.
  build -msix [-channel Development|Store|Download] [-version 1.2.3.0]
             [-platform x64|arm64|all] [-certificateThumbprint t] [-output dir]
                                     Create/update the MSIX bundle (always Release)
  build -msixValidate [-channel ...]  MSIX preflight only
  -source                            {Solution}.Dev.slnx, WARP project references
  -packages                          {Solution}.slnx, WARP NuGet packages
                                     (default: what Directory.Build.props selects)
  -warpVersion 0.9.x                 Pin WarpToolkit.* in package mode (required for
                                     Store/Download MSIX unless built in source mode)
  -mode project|package              Compatibility alias for -source / -packages
  -warpPackageVersion version        Compatibility alias for -warpVersion
  -solution path                     Build another solution/project
  -noRestore / -noBuild              Reuse restore assets / binaries (-noBuild: -test, -publish)
  -ci                                Enable continuous-integration build properties
Create the WARP source clone first with Initialize-WarpSource.cmd.
'@ | Write-Host
}

function Invoke-BuildTool([string]$Tool, [string[]]$Arguments) {
    Write-Host ("{0} {1}" -f $Tool, ($Arguments -join ' ')) -ForegroundColor DarkGray
    & $Tool @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "$Tool failed with exit code $LASTEXITCODE."
    }
}

function Resolve-RepositoryPath([string]$Path) {
    if ([IO.Path]::IsPathRooted($Path)) {
        return [IO.Path]::GetFullPath($Path)
    }

    return [IO.Path]::GetFullPath((Join-Path $script:RepoRoot $Path))
}

function Get-ProjectProperties([string]$Project, [string[]]$Names, [string[]]$Properties = @()) {
    $arguments = @('msbuild', $Project, '-nologo', '-nodeReuse:false', '-tl:on', "-getProperty:$($Names -join ',')") + $Properties
    $output = & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Could not evaluate $Project."
    }

    $json = $output -join "`n"
    if ($Names.Count -eq 1) {
        return [pscustomobject]@{ $Names[0] = $json.Trim() }
    }

    return ($json.Substring($json.IndexOf('{')) | ConvertFrom-Json).Properties
}

function Get-NativeArchitecture {
    $architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    if ($architecture -notin 'x64', 'arm64') {
        throw "Unsupported native architecture '$architecture'."
    }

    return $architecture
}

function Get-SolutionProjects([string]$Solution) {
    switch ([IO.Path]::GetExtension($Solution).ToLowerInvariant()) {
        { $_ -in '.csproj', '.vbproj' } { return @($Solution) }
        '.slnx' {
            [xml]$content = Get-Content -LiteralPath $Solution -Raw
            return @($content.SelectNodes('//Project[@Path]') | ForEach-Object {
                [IO.Path]::GetFullPath((Join-Path (Split-Path $Solution) $_.Path))
            } | Sort-Object -Unique)
        }
        default { throw "Unsupported solution/project format: $Solution" }
    }
}

function Assert-RepositoryPath([string]$Path) {
    $root = [IO.Path]::GetFullPath($script:RepoRoot).TrimEnd('\') + '\'
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path is outside the repository: $full"
    }

    $current = $full
    while ($current.Length -ge $root.Length) {
        if ((Test-Path -LiteralPath $current) -and
            ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to follow a reparse point: $current"
        }

        $current = Split-Path -Parent $current
    }

    return $full
}

function Get-RepositoryProjects([string[]]$Solutions) {
    $root = [IO.Path]::GetFullPath($script:RepoRoot).TrimEnd('\') + '\'
    return @($Solutions | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-SolutionProjects $_ } |
        Where-Object { $_.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) } |
        Sort-Object -Unique | ForEach-Object { Assert-RepositoryPath $_ })
}

function Remove-RepositoryBuildOutputs([string[]]$Solutions, [bool]$PurgeJsonLocks) {
    $projects = @(Get-RepositoryProjects $Solutions)
    $paths = @(
        (Join-Path $script:RepoRoot 'artifacts\bin')
        (Join-Path $script:RepoRoot 'artifacts\obj')
    ) + @(foreach ($project in $projects) {
        Join-Path (Split-Path $project) 'bin'
        Join-Path (Split-Path $project) 'obj'
    })

    foreach ($path in $paths) {
        $resolved = Assert-RepositoryPath $path
        if (-not (Test-Path -LiteralPath $resolved)) {
            continue
        }

        $reparse = @(Get-Item -LiteralPath $resolved -Force) + @(Get-ChildItem -LiteralPath $resolved -Recurse -Force) |
            Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1
        if ($reparse) {
            throw "Refusing to clean through reparse point '$($reparse.FullName)'."
        }

        Write-Host "Deleting build output: $resolved"
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }

    if ($PurgeJsonLocks) {
        $source = Assert-RepositoryPath (Join-Path $script:RepoRoot 'src')
        if (Test-Path -LiteralPath $source -PathType Container) {
            foreach ($lock in Get-ChildItem -LiteralPath $source -Recurse -Filter 'packages.lock.json' -File) {
                $resolved = Assert-RepositoryPath $lock.FullName
                Write-Host "Deleting lock file: $resolved"
                Remove-Item -LiteralPath $resolved -Force
            }
        }
    }
}

function Invoke-Build([hashtable]$Options) {
    if ($Options.Help) {
        Show-BuildHelp
        return
    }

    $settings = Read-BuildSettings
    $appProject = Assert-RepositoryPath (Resolve-RepositoryPath $settings.AppProject)
    $sourceSolution = Assert-RepositoryPath (Resolve-RepositoryPath $settings.SourceSolution)
    $packageSolution = Assert-RepositoryPath (Resolve-RepositoryPath $settings.PackageSolution)

    if ($Options.Solution) {
        $solution = Assert-RepositoryPath (Resolve-RepositoryPath $Options.Solution)
        if (-not $Options.Mode) {
            if ($solution.EndsWith('.Dev.slnx', [StringComparison]::OrdinalIgnoreCase)) {
                $Options.Mode = 'source'
            }
            elseif ($solution.EndsWith('.slnx', [StringComparison]::OrdinalIgnoreCase)) {
                $Options.Mode = 'packages'
            }
            else {
                $selected = (Get-ProjectProperties $solution @('UsePackageDependency')).UsePackageDependency
                $Options.Mode = if ($selected -eq 'true') { 'packages' } else { 'source' }
            }
        }
    }
    else {
        if (-not $Options.Mode) {
            $selected = (Get-ProjectProperties $appProject @('UsePackageDependency')).UsePackageDependency
            $Options.Mode = if ($selected -eq 'true') { 'packages' } else { 'source' }
        }

        $solution = if ($Options.Mode -eq 'packages') { $packageSolution } else { $sourceSolution }
    }

    $usePackages = if ($Options.Mode -eq 'packages') { 'true' } else { 'false' }
    if ($Options.WarpVersion -and $usePackages -ne 'true') {
        throw '-warpVersion applies to package mode only; add -packages.'
    }
    if ($usePackages -eq 'true' -and $solution.EndsWith('.Dev.slnx', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'A development solution contains WARP projects; use the package solution for package mode.'
    }

    if (-not (Test-Path -LiteralPath $solution -PathType Leaf)) {
        throw "Solution/project not found: $solution"
    }

    $publishUsePackages = $usePackages
    if ($Options.Publish -and $usePackages -eq 'true' -and -not $Options.WarpVersion) {
        $warpRoot = (Get-ProjectProperties $appProject @('WarpRoot')).WarpRoot
        $warpSourceAvailable = $warpRoot -and (Test-Path -LiteralPath (Join-Path $warpRoot 'src\WarpToolkit.Sensors\WarpToolkit.Sensors.csproj') -PathType Leaf)
        if ($warpSourceAvailable) {
            Write-Host "Publish prefers the project-referenced WARP source because the dedicated clone exists; ignoring -packages for -publish. Pass -warpVersion to force a pinned package publish." -ForegroundColor Yellow
            $publishUsePackages = 'false'
        }
    }

    $native = Get-NativeArchitecture
    $platform = if ($Options.Platform) { $Options.Platform } else { $native }
    $architectures = if ($platform -eq 'all') { @('x64', 'arm64') } else { @($platform) }
    $logs = Join-Path $script:RepoRoot 'artifacts\logs'

    Write-Host "WARP reference mode: $($Options.Mode) ($([IO.Path]::GetFileName($solution)))" -ForegroundColor Cyan

    Push-Location $script:RepoRoot
    try {
        if ($Options.Clean) {
            foreach ($architecture in $architectures) {
                $cleanProperties = @(
                    "-p:Configuration=$($Options.Configuration)", "-p:UsePackageDependency=$usePackages",
                    "-p:WarpBuildArchitecture=$architecture", '-p:BuildProjectReferences=false'
                )
                foreach ($project in @(Get-RepositoryProjects @($solution))) {
                    Invoke-BuildTool dotnet (@('clean', $project, '--nologo', '-v:minimal', '--tl:on', '-nodeReuse:false') + $cleanProperties)
                }
            }

            Remove-RepositoryBuildOutputs -Solutions @($sourceSolution, $packageSolution) -PurgeJsonLocks $Options.PurgeJsonLocks
        }

        $needsBuild = ($Options.Build -or $Options.Test) -and -not $Options.NoBuild
        $testProjects = @($settings['TestProjects'] | Where-Object { $_ })
        if ($Options.Test -and $testProjects.Count -eq 0) {
            throw 'eng\build.settings.psd1 defines no TestProjects for -test.'
        }

        foreach ($architecture in $architectures) {
            $properties = @(
                "-p:Configuration=$($Options.Configuration)", "-p:UsePackageDependency=$usePackages",
                "-p:WarpBuildArchitecture=$architecture", '-p:GenerateApiDocs=false'
            )
            if ($Options.WarpVersion) { $properties += "-p:WarpToolkitVersion=$($Options.WarpVersion)" }
            if ($Options.Ci) { $properties += '-p:ContinuousIntegrationBuild=true' }

            if ($Options.RestoreOnly -or ($needsBuild -and -not $Options.NoRestore)) {
                Invoke-BuildTool dotnet (@('restore', $solution, '--tl:on', '-m:1', '-nodeReuse:false') + $properties)
            }

            if ($needsBuild) {
                New-Item -ItemType Directory -Path $logs -Force | Out-Null
                $binlog = Join-Path $logs "build-$($Options.Configuration)-$($Options.Mode)-$architecture.binlog"
                Invoke-BuildTool dotnet (@('build', $solution, '--no-restore', '-m:1', '--tl:on', '-nodeReuse:false', "-bl:$binlog") + $properties)
            }

            if ($Options.Test) {
                if ($architecture -ne $native) {
                    Write-Warning "Built $architecture test inputs; runtime tests require a native $architecture machine and were not run."
                    continue
                }

                foreach ($testProject in $testProjects) {
                    $testPath = Assert-RepositoryPath (Resolve-RepositoryPath $testProject)
                    $isTestProject = (Get-ProjectProperties $testPath @('IsTestProject') $properties).IsTestProject
                    if ($isTestProject -eq 'true') {
                        $results = Join-Path $script:RepoRoot "artifacts\TestResults\$($Options.Mode)\$($Options.Configuration)\$architecture\$([IO.Path]::GetFileNameWithoutExtension($testPath))"
                        Invoke-BuildTool dotnet (@('test', $testPath, '--no-build', '--no-restore', '--tl:on', '-m:1',
                            '-nodeReuse:false', '-p:TestTfmsInParallel=false', '--results-directory', $results) + $properties)
                    }
                    else {
                        Invoke-BuildTool dotnet (@('run', '--project', $testPath, '--no-build', '--no-restore', '--tl:on', '-c', $Options.Configuration) + $properties)
                    }
                }
            }
        }

        if ($Options.Publish) {
            $outputRoot = if ($Options.Output) { Resolve-RepositoryPath $Options.Output } else { Join-Path $script:RepoRoot 'artifacts\publish' }
            foreach ($architecture in $architectures) {
                $rid = "win-$architecture"
                $destination = Join-Path $outputRoot "$($Options.Configuration)\$rid"
                $properties = @(
                    "-p:Configuration=$($Options.Configuration)", "-p:UsePackageDependency=$publishUsePackages",
                    "-p:WarpBuildArchitecture=$architecture", '-p:GenerateApiDocs=false'
                )
                if ($Options.WarpVersion) { $properties += "-p:WarpToolkitVersion=$($Options.WarpVersion)" }
                if ($Options.Ci) { $properties += '-p:ContinuousIntegrationBuild=true' }
                $publishArguments = @(
                    'publish', $appProject, '-c', $Options.Configuration, '-r', $rid, '--self-contained', 'true',
                    '-o', $destination, '--tl:on', '-nodeReuse:false', "-p:PlatformTarget=$architecture") + $properties
                if ($settings['PublishProps']) {
                    $publishArguments += "-p:CustomAfterMicrosoftCommonProps=$(Resolve-RepositoryPath $settings.PublishProps)"
                }

                if ($Options.NoBuild) {
                    $publishArguments += '--no-build'
                }

                if ($Options.NoRestore) {
                    $publishArguments += '--no-restore'
                }

                Invoke-BuildTool dotnet $publishArguments
                Write-Host "Published $rid ($($Options.Configuration)) to $destination" -ForegroundColor Green
            }
        }

        if ($Options.Msix) {
            if (-not $settings['PackageScript']) {
                throw 'eng\build.settings.psd1 defines no PackageScript for -msix.'
            }

            $packageArguments = @{
                Channel = $Options.Channel
                Architecture = $architectures
                UsePackageDependency = $usePackages
            }
            if ($Options.Version) { $packageArguments.Version = $Options.Version }
            if ($Options.WarpVersion) { $packageArguments.WarpToolkitVersion = $Options.WarpVersion }
            if ($Options.CertificateThumbprint) { $packageArguments.CertificateThumbprint = $Options.CertificateThumbprint }
            if ($Options.Output) { $packageArguments.OutputRoot = Resolve-RepositoryPath $Options.Output }
            if ($Options.MsixValidateOnly) { $packageArguments.ValidateOnly = $true }

            & (Resolve-RepositoryPath $settings.PackageScript) @packageArguments | Out-Host
        }
    }
    finally {
        Pop-Location
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    try {
        Invoke-Build (ConvertTo-BuildOptions $args)
        exit 0
    }
    catch {
        Write-Error $_ -ErrorAction Continue
        exit 1
    }
}
