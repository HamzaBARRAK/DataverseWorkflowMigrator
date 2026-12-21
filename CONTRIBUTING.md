# Contributing

Thanks for helping improve Dataverse Workflow Migrator.

## Reporting a problem

Open an issue with:

- the XrmToolBox and tool versions (*About* in XrmToolBox, or the NuGet package version);
- what you did, what you expected and what happened;
- the message shown by the tool or in the XrmToolBox log (*Help › Open log file*);
- for a conversion problem: the kind of step concerned and, if you can, the gap report of the flow.

Never attach the XAML or the export of a workflow from a real environment without removing its business content: workflows
contain table names, column values, e-mail addresses and user names. A synthetic workflow that reproduces the problem is the
best report.

## Building and testing

Requirements: Windows, the .NET SDK 10.0.405 or later (see `global.json`) and the .NET Framework 4.8 developer pack.

```powershell
dotnet build DataverseWorkflowMigrator.sln -c Release
dotnet test --solution DataverseWorkflowMigrator.sln -c Release
# Deploy to your local XrmToolBox (close XrmToolBox first)
./build/Deploy-Local.ps1
# Build, test and create the Tool Library package in artifacts\
./build/Pack.ps1
```

`tools/DwmLab` is a console tool for a **test** environment: a read-only scan of every workflow, the creation of the WMREF
reference workflows, their conversion and import. See the README.

## Pull requests

- One topic per pull request, with tests: the parser, the audit and the flow generator are tested without Dataverse.
- The XAML parser is the `HamzaBarrak.Xrm.Workflow.Core` package: a new XAML shape is added in its repository,
  [XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore), with a synthetic file and a parser test; this tool
  then takes the new version (fixed version in `Directory.Packages.props`) with a synthetic file in `corpus/synthetic`
  and a conversion test.
- Every sentence written in a gap report needs its French translation in `src/DataverseWorkflowMigrator.Core/Gaps/GapText.cs`;
  a test checks it on the whole synthetic corpus. Screen texts go in `src/DataverseWorkflowMigrator.XTB/Localization/L.cs`.
- The tool stays read-only: the Dataverse project only sends read requests, and a test fails on any write.
- Keep the style of the surrounding code; only MIT, Apache 2.0 or BSD dependencies, and none shipped with the plugin.
