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
        Clean = $false; Build = $false; Test = $false; RestoreOnly = $false
        Publish = $false; Msix = $false; Output = ''
        Channel = 'Development'; Version = ''; CertificateThumbprint = ''; MsixValidateOnly = $false; WarpVersion = ''
        NoBuild = $false; NoRestore = $false; Ci = $false; Help = $false
    }

    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $argument = $Arguments[$i].ToLowerInvariant()
        switch ($argument) {
            { $_ -in '-configuration', '-c', '-platform', '-solution', '-output', '-o', '-channel', '-version', '-certificatethumbprint', '-warpversion' } {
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
                    { $_ -in '-output', '-o' } { $options.Output = $value }
                    '-channel' {
                        if ($value -notin 'Development', 'Store', 'Download') {
                            throw "Unsupported channel '$value'; use Development, Store or Download."
                        }

                        $options.Channel = (Get-Culture).TextInfo.ToTitleCase($value.ToLowerInvariant())
                    }
                    '-version' { $options.Version = $value }
                    '-certificatethumbprint' { $options.CertificateThumbprint = $value }
                    '-warpversion' { $options.WarpVersion = $value }
                }
            }
            '-source' { $options.Mode = 'source' }
            '-packages' { $options.Mode = 'packages' }
            '-clean' { $options.Clean = $true }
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
  build -clean [-build]              dotnet clean, then purge this repository's bin/obj
  build -test                        Build, then run the configured test projects
  build -restore                     Restore only
  build -publish [-c r] [-platform x64|arm64|all] [-output dir]
                                     Self-contained publish per RID into
                                     <dir>\<Configuration>\win-<arch> (default artifacts\publish)
  build -msix [-channel Development|Store|Download] [-version 1.2.3.0]
             [-platform x64|arm64|all] [-certificateThumbprint t] [-output dir]
                                     Create/update the MSIX bundle (always Release)
  build -msixValidate [-channel ...]  MSIX preflight only
  -source                            {Solution}.Dev.slnx, WARP project references
  -packages                          {Solution}.slnx, WARP NuGet packages
                                     (default: what Directory.Build.props selects)
  -warpVersion 0.9.x                 Pin WarpToolkit.* in package mode (required for
                                     Store/Download MSIX unless built in source mode)
  -solution path                     Build another solution/project
  -noRestore / -noBuild              Reuse restore assets / binaries (-noBuild: -test, -publish)
  -ci                                Disable the terminal logger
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
    $arguments = @('msbuild', $Project, '-nologo', '-nodeReuse:false', "-getProperty:$($Names -join ',')") + $Properties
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

function Remove-RepositoryBuildOutputs([string[]]$Solutions) {
    $root = [IO.Path]::GetFullPath($script:RepoRoot).TrimEnd('\') + '\'
    $projects = @($Solutions | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Get-SolutionProjects $_ } |
        Where-Object { $_.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) } | Sort-Object -Unique)
    $paths = @(foreach ($project in $projects) {
        Join-Path (Split-Path $project) 'bin'
        Join-Path (Split-Path $project) 'obj'
    })

    foreach ($path in $paths) {
        if (-not (Test-Path -LiteralPath $path)) {
            continue
        }

        $reparse = @(Get-Item -LiteralPath $path -Force) + @(Get-ChildItem -LiteralPath $path -Recurse -Force) |
            Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1
        if ($reparse) {
            throw "Refusing to clean through reparse point '$($reparse.FullName)'."
        }

        Write-Host "Deleting build output: $path"
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}

function Invoke-Build([hashtable]$Options) {
    if ($Options.Help) {
        Show-BuildHelp
        return
    }

    $settings = Read-BuildSettings
    $appProject = Resolve-RepositoryPath $settings.AppProject

    if (-not $Options.Mode) {
        $selected = (Get-ProjectProperties $appProject @('UsePackageDependency')).UsePackageDependency
        $Options.Mode = if ($selected -eq 'true') { 'packages' } else { 'source' }
    }

    $usePackages = if ($Options.Mode -eq 'packages') { 'true' } else { 'false' }
    if ($Options.WarpVersion -and $usePackages -ne 'true') {
        throw '-warpVersion applies to package mode only; add -packages.'
    }
    $solution = if ($Options.Solution) {
        Resolve-RepositoryPath $Options.Solution
    }
    elseif ($Options.Mode -eq 'packages') {
        Resolve-RepositoryPath $settings.PackageSolution
    }
    else {
        Resolve-RepositoryPath $settings.SourceSolution
    }

    if (-not (Test-Path -LiteralPath $solution -PathType Leaf)) {
        throw "Solution/project not found: $solution"
    }

    $native = Get-NativeArchitecture
    $platform = if ($Options.Platform) { $Options.Platform } else { $native }
    $architectures = if ($platform -eq 'all') { @('x64', 'arm64') } else { @($platform) }
    $terminalLogger = if ($Options.Ci -or $env:CI -eq 'true' -or $env:GITHUB_ACTIONS -eq 'true') { '--tl:off' } else { '--tl:auto' }
    $properties = @("-p:Configuration=$($Options.Configuration)", "-p:UsePackageDependency=$usePackages")
    if ($Options.WarpVersion) { $properties += "-p:WarpToolkitVersion=$($Options.WarpVersion)" }
    $logs = Join-Path $script:RepoRoot 'artifacts\logs'

    Write-Host "WARP reference mode: $($Options.Mode) ($([IO.Path]::GetFileName($solution)))" -ForegroundColor Cyan

    Push-Location $script:RepoRoot
    try {
        if ($Options.Clean) {
            Invoke-BuildTool dotnet (@('clean', $solution, '--nologo', '-v:minimal', $terminalLogger) + $properties)
            Remove-RepositoryBuildOutputs @(
                (Resolve-RepositoryPath $settings.SourceSolution),
                (Resolve-RepositoryPath $settings.PackageSolution))
        }

        $needsBuild = ($Options.Build -or $Options.Test) -and -not $Options.NoBuild
        if ($Options.RestoreOnly -or ($needsBuild -and -not $Options.NoRestore)) {
            Invoke-BuildTool dotnet (@('restore', $solution, $terminalLogger) + $properties)
        }

        if ($needsBuild) {
            New-Item -ItemType Directory -Path $logs -Force | Out-Null
            $binlog = Join-Path $logs "build-$($Options.Configuration)-$($Options.Mode).binlog"
            Invoke-BuildTool dotnet (@('build', $solution, '--no-restore', '-m', $terminalLogger, "-bl:$binlog") + $properties)
        }

        if ($Options.Test) {
            foreach ($testProject in @($settings['TestProjects'] | Where-Object { $_ })) {
                $testPath = Resolve-RepositoryPath $testProject
                $isTestProject = (Get-ProjectProperties $testPath @('IsTestProject') $properties).IsTestProject
                if ($isTestProject -eq 'true') {
                    $results = Join-Path $script:RepoRoot "artifacts\TestResults\$($Options.Configuration)"
                    Invoke-BuildTool dotnet (@('test', $testPath, '--no-build', '--no-restore', '--results-directory', $results) + $properties)
                }
                else {
                    Invoke-BuildTool dotnet (@('run', '--project', $testPath, '--no-build', '--no-restore', '-c', $Options.Configuration) + $properties)
                }
            }
        }

        if ($Options.Publish) {
            $outputRoot = if ($Options.Output) { Resolve-RepositoryPath $Options.Output } else { Join-Path $script:RepoRoot 'artifacts\publish' }
            foreach ($architecture in $architectures) {
                $rid = "win-$architecture"
                $destination = Join-Path $outputRoot "$($Options.Configuration)\$rid"
                $publishArguments = @(
                    'publish', $appProject, '-c', $Options.Configuration, '-r', $rid, '--self-contained', 'true',
                    '-o', $destination, $terminalLogger, "-p:PlatformTarget=$architecture") + $properties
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

try {
    Invoke-Build (ConvertTo-BuildOptions $args)
    exit 0
}
catch {
    Write-Error $_ -ErrorAction Continue
    exit 1
}
