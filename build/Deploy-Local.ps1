<#
.SYNOPSIS
    Builds the plugin in Release and copies it into the local XrmToolBox plugins folder, for manual tests.

.DESCRIPTION
    The plugin is one file, DataverseWorkflowMigrator.dll, with its libraries merged into it (MergeLibraries target); it is
    copied with its PDB. The DataverseWorkflowMigrator sub-folder used by version 1.2026.12.20 for separate libraries is
    removed. Nothing else is copied (the SDK and Newtonsoft.Json come with XrmToolBox).
    Restart XrmToolBox afterwards: plugins are discovered at start-up. -Remove removes exactly these files.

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
$files = 'DataverseWorkflowMigrator.dll', 'DataverseWorkflowMigrator.pdb'
$legacyFolder = Join-Path $PluginsFolder 'DataverseWorkflowMigrator'

if (-not (Test-Path $PluginsFolder)) { throw "XrmToolBox plugins folder not found: $PluginsFolder" }

if ($Remove) {
    $files | ForEach-Object { Remove-Item (Join-Path $PluginsFolder $_) -ErrorAction SilentlyContinue }
    if (Test-Path $legacyFolder) { Remove-Item $legacyFolder -Recurse }
    Write-Host "Removed from $PluginsFolder"
    return
}

dotnet build (Join-Path $root 'src\DataverseWorkflowMigrator.XTB\DataverseWorkflowMigrator.XTB.csproj') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$output = Join-Path $root 'src\DataverseWorkflowMigrator.XTB\bin\Release\net48\Merged'
try {
    if (Test-Path $legacyFolder) { Remove-Item $legacyFolder -Recurse }
    $files | ForEach-Object { Copy-Item (Join-Path $output $_) $PluginsFolder -Force }
}
catch [System.IO.IOException] {
    throw "A file is locked: close XrmToolBox (or the tool) and run the script again. $($_.Exception.Message)"
}

Write-Host "Deployed to $PluginsFolder. Restart XrmToolBox to load the tool."
