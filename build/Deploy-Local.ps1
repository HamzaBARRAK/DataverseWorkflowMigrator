<#
.SYNOPSIS
    Builds the plugin in Release and copies it into the local XrmToolBox plugins folder, for manual tests.

.DESCRIPTION
    Layout required by the Tool Library: DataverseWorkflowMigrator.dll in the Plugins folder, the tool's own libraries in
    Plugins\DataverseWorkflowMigrator\. Nothing else is copied (the SDK and Newtonsoft.Json come with XrmToolBox).
    Restart XrmToolBox afterwards: plugins are discovered at start-up. Remove-Local removes exactly these files.

.PARAMETER PluginsFolder
    XrmToolBox plugins folder. Default: %APPDATA%\MscrmTools\XrmToolBox\Plugins.

.PARAMETER Remove
    Removes the deployed files instead of deploying.
#>
param(
    [string]$PluginsFolder = (Join-Path $env:APPDATA 'MscrmTools\XrmToolBox\Plugins'),
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dependencyFolder = Join-Path $PluginsFolder 'DataverseWorkflowMigrator'
$libraries = 'Xrm.Workflow.Core.dll', 'DataverseWorkflowMigrator.Core.dll', 'DataverseWorkflowMigrator.Dataverse.dll'

if (-not (Test-Path $PluginsFolder)) { throw "XrmToolBox plugins folder not found: $PluginsFolder" }

if ($Remove) {
    Remove-Item (Join-Path $PluginsFolder 'DataverseWorkflowMigrator.dll'), (Join-Path $PluginsFolder 'DataverseWorkflowMigrator.pdb') -ErrorAction SilentlyContinue
    if (Test-Path $dependencyFolder) { Remove-Item $dependencyFolder -Recurse }
    Write-Host "Removed from $PluginsFolder"
    return
}

dotnet build (Join-Path $root 'src\DataverseWorkflowMigrator.XTB\DataverseWorkflowMigrator.XTB.csproj') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$output = Join-Path $root 'src\DataverseWorkflowMigrator.XTB\bin\Release\net48'
New-Item -ItemType Directory -Force $dependencyFolder | Out-Null
try {
    Copy-Item (Join-Path $output 'DataverseWorkflowMigrator.dll'), (Join-Path $output 'DataverseWorkflowMigrator.pdb') $PluginsFolder -Force
    foreach ($library in $libraries) {
        Copy-Item (Join-Path $output $library) $dependencyFolder -Force
        Copy-Item (Join-Path $output ([IO.Path]::ChangeExtension($library, '.pdb'))) $dependencyFolder -Force
    }
}
catch [System.IO.IOException] {
    throw "A file is locked: close XrmToolBox (or the tool) and run the script again. $($_.Exception.Message)"
}

Write-Host "Deployed to $PluginsFolder (libraries in $dependencyFolder). Restart XrmToolBox to load the tool."
