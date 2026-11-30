@{
    # Repository-specific settings for build.ps1 and Initialize-WarpSource.ps1.
    # Paths are relative to the repository root. The scripts themselves are generic.

    # {Solution}.Dev.slnx: WARP as project (source) references from the dedicated git-refs clone.
    SourceSolution       = 'src\__APP__\__APP__.Dev.slnx'

    # {Solution}.slnx: WARP as NuGet packages from the configured sources.
    PackageSolution      = 'src\__APP__\__APP__.slnx'

    # Executable project published by -publish and evaluated for the WARP clone settings.
    AppProject           = 'src\__APP__\__APPPROJECTDIR__\__APP__.csproj'

    # Test projects: IsTestProject=true runs 'dotnet test'; console checkers run with 'dotnet run'.
    TestProjects         = @('src\__APP__\__APP__.Tests\__APP__.Tests.csproj')

    # Optional props injected into RID-specific publishes (keeps WARP lock files untouched).
    # Remove the key when the repository has no Packaging\Restore.props.
    PublishProps         = 'src\__APP__\Packaging\Restore.props'

    # MSIX pipeline invoked by -msix / -msixValidate. Remove the key when there is no MSIX.
    PackageScript        = 'src\__APP__\Packaging\Build-Package.ps1'

    # MSBuild property (Directory.Build.props) holding ..\git-refs\<RepositoryName>\WARP.
    WarpRefsRootProperty = 'WarpRefsRoot'

    # .NET channels whose latest released SDK Initialize-WarpSource ensures.
    DotNetChannels       = @('10.0', '11.0')
}
