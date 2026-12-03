@{
    SourceSolution       = 'Sensored.Dev.slnx'
    PackageSolution      = 'Sensored.slnx'
    AppProject           = 'src\Sensored\Sensored\Sensored.csproj'
    TestProjects         = @(
        'src\Sensored\WarpSensorsDataProcessor.Tests\WarpSensorsDataProcessor.Tests.csproj'
        'src\FusionGauges\FusionGauges.Tests\FusionGauges.Tests.csproj'
    )
    PublishProps         = 'src\Sensored\Packaging\Restore.props'
    PackageScript        = 'src\Sensored\Packaging\Build-Package.ps1'
    WarpRefsRootProperty = 'WarpRefsRoot'
    DotNetChannels       = @('10.0', '11.0')
}
