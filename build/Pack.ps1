<#
.SYNOPSIS
    Builds the plugin in Release, runs the tests and creates the XrmToolBox NuGet package in artifacts\.

.DESCRIPTION
    The version comes from Directory.Build.props. Publishing is a separate, manual step:
        dotnet nuget push artifacts\HamzaBarrak.XrmToolBox.DataverseWorkflowMigrator.<version>.nupkg --api-key <key> --source https://api.nuget.org/v3/index.json
#>
param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'Version not found in Directory.Build.props.' }

dotnet build (Join-Path $root 'DataverseWorkflowMigrator.sln') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
if (-not $SkipTests) {
    dotnet test --solution (Join-Path $root 'DataverseWorkflowMigrator.sln') -c Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}

$output = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force $output | Out-Null
dotnet pack (Join-Path $root 'src\DataverseWorkflowMigrator.XTB\DataverseWorkflowMigrator.XTB.csproj') -c Release --no-build --nologo -o $output `
    "-p:NuspecFile=$(Join-Path $PSScriptRoot 'DataverseWorkflowMigrator.nuspec')" `
    "-p:NuspecBasePath=$root" `
    "-p:NuspecProperties=version=$version"
if ($LASTEXITCODE -ne 0) { throw 'Pack failed.' }

Write-Host "Package: $(Join-Path $output "HamzaBarrak.XrmToolBox.DataverseWorkflowMigrator.$version.nupkg")"
