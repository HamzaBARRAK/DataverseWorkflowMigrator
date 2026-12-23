# Dataverse Workflow Migrator

**Audit the classic workflows of a Dataverse environment and convert them to Power Automate cloud flows — with a detailed gap report for every conversion.**

Dataverse Workflow Migrator is an XrmToolBox tool for Microsoft Dataverse and Dynamics 365 Customer Engagement. Click **Load workflows**: every classic workflow of the environment is read, parsed step by step, scored and matched with its run history. You see at a glance what is simple, what needs work, what is no longer used and what has already been converted. Select a workflow, click **Convert to cloud flow**, and the tool generates the equivalent Power Automate flow — child workflows included — in an unmanaged solution zip, with a gap report that lists what was converted, what was not, and what to check before turning the flow on.

The tool is **read-only**: it only sends read requests to Dataverse. Nothing is created or changed in your environment; you import the generated solution yourself, when you are ready.

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/XrmToolBox-plugin-2b579a)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512bd4)
![Dataverse](https://img.shields.io/badge/Dataverse-online-0b6a0b)
![Tests](https://img.shields.io/badge/tests-238%20passing-brightgreen)

![Dataverse Workflow Migrator: the audit of an environment, with the step tree and the details of the selected workflow](docs/images/audit.png)

---

## Contents

- [Why this tool](#why-this-tool)
- [Features at a glance](#features-at-a-glance)
- [How it works](#how-it-works)
- [Installation](#installation)
- [Requirements and permissions](#requirements-and-permissions)
- [Quick start](#quick-start)
- [The window](#the-window)
- [The audit](#the-audit)
- [Score settings](#score-settings)
- [Excel export](#excel-export)
- [Converting a workflow](#converting-a-workflow)
- [How each step is converted](#how-each-step-is-converted)
- [The gap report](#the-gap-report)
- [Solution, publisher and connection reference](#solution-publisher-and-connection-reference)
- [Importing and turning on the flow](#importing-and-turning-on-the-flow)
- [Language](#language)
- [Security and privacy](#security-and-privacy)
- [What has been verified](#what-has-been-verified)
- [Known limitations](#known-limitations)
- [Troubleshooting and FAQ](#troubleshooting-and-faq)
- [Architecture](#architecture)
- [Building from source](#building-from-source)
- [Reference environment tool](#reference-environment-tool)
- [Contributing](#contributing)
- [Changelog](#changelog)
- [License and author](#license-and-author)

---

## Why this tool

Classic workflows have run Dataverse and Dynamics 365 processes for more than a decade. Microsoft now recommends Power Automate cloud flows for new automation, and many organisations have dozens or hundreds of workflows to review: some are critical, some were forgotten years ago, some are real-time and would be better as plug-ins.

Migrating them by hand raises the same questions every time:

- **What do we have?** Which workflows run, how often, how many fail, which ones nobody uses any more?
- **How much work is it?** Which workflows convert directly, which need a redesign?
- **How do we convert them without missing anything?** Every condition, every dynamic value, every lookup, every e-mail recipient, every wait.
- **What changes in behaviour?** Real-time becomes asynchronous, the security context changes, a flow run lasts 30 days at most.

Dataverse Workflow Migrator answers these questions in one place. The audit sizes the work from real data (the system jobs of the environment), and the conversion does the mechanical part while writing down, step by step, everything you need to check. A conversion is never presented as finished: the gap report says what to review and how to test it.

[rnwood/workflow-moderniser](https://github.com/rnwood/workflow-moderniser) focuses on converting real-time workflows. Dataverse Workflow Migrator covers every kind of classic workflow, puts the run history at the centre of the audit, and documents every conversion with a gap report.

## Features at a glance

| Area | What you get |
| --- | --- |
| Audit | Every classic workflow of the environment or of one solution, drafts included if you want: table, triggers, mode, status, step tree. |
| Complexity | A score with the detail of its points, a level (Simple, Medium, Complex, Redesign) and an indicative effort; all weights adjustable. |
| Run history | Runs, failures and waiting jobs over 30 days, runs over 90 days, last run — read from the system jobs, with incomplete histories flagged. |
| Recommendation | Cloud flow, child flow, instant flow, C# plug-in, redesign, or deactivate (no run in 90 days). |
| Already converted | The flow generated from a workflow is found in the environment (on or off), and you are asked before converting it again. |
| Excel export | Workflows, summary by level, summary by table, with filters and a frozen header. |
| Conversion | Automated flows for background and real-time workflows, manual flows for on-demand and child workflows, in an unmanaged solution zip. |
| Steps | Create, update, assign, change status, conditions, waits, wait conditions, e-mails and templates, actions and Custom APIs, child workflows, custom workflow activities, stop. |
| Gap report | Per flow: result of each step, behaviour differences, assumptions, actions to do, suggested tests. Saved as Markdown next to the zip. |
| Safety | Read-only; flows delivered off; same flow id when a workflow is converted again, so an import updates the flow instead of duplicating it. |
| Language | English and French screens and gap reports; the language of Windows by default. |

## How it works

```mermaid
flowchart LR
    D[("Dataverse<br/>workflow, asyncoperation,<br/>solution, metadata")] -- "read requests only" --> S["Dataverse source<br/>(XrmToolBox connection)"]
    S --> P["XAML parser<br/>neutral workflow model"]
    P --> A["Audit<br/>score, level, target, effort"]
    S --> H["Run history<br/>aggregate queries on system jobs"]
    H --> A
    A --> G["Audit grid<br/>step tree, details, Excel export"]
    P --> F["Flow generator<br/>+ child flows"]
    S -. "table metadata" .-> F
    F --> Z["Solution zip<br/>(unmanaged, flows off)"]
    F --> R["Gap report<br/>(Markdown)"]
    Z -. "you import it" .-> D
```

1. **Read.** The tool reads the definitions of the classic workflows (`workflow`, category 0, type definition) with their XAML, the solutions, and — if you ask for it — the system jobs (`asyncoperation`) through aggregate queries, so that thousands of jobs are counted without being downloaded.
2. **Parse.** The XAML written by the classic designer is turned into a neutral model: steps, conditions, dynamic values, related records, waits, e-mails, child workflows. An activity the parser does not know becomes an "unknown" step: it is reported, never an error.
3. **Audit.** Each workflow gets a score, a level, a recommended target and an indicative effort; its run history is attached; the flow already converted from it, if any, is found.
4. **Convert.** On demand, the generator writes the Logic Apps definition of the flow, using the table metadata (entity set names, lookup navigation properties) of the environment, and the flows of the child workflows it starts.
5. **Deliver.** You save an unmanaged solution zip (flows off, one Dataverse connection reference) and its gap report, review them, and import the solution when you are ready.

## Installation

### From the XrmToolBox Tool Library (recommended)

1. Open XrmToolBox and go to **Configuration › Tool Library**.
2. Search for **Dataverse Workflow Migrator**.
3. Click **Install**, then restart XrmToolBox if asked.

The package id is `HamzaBarrak.XrmToolBox.DataverseWorkflowMigrator`.

### Manual installation

Download the package from [NuGet](https://www.nuget.org/packages/HamzaBarrak.XrmToolBox.DataverseWorkflowMigrator), open the `.nupkg` as a zip file and copy the content of `lib/net48/Plugins` into your XrmToolBox plugins folder (by default `%APPDATA%\MscrmTools\XrmToolBox\Plugins`):

```text
Plugins\DataverseWorkflowMigrator.dll
```

Restart XrmToolBox: tools are discovered at start-up. The tool is a single file: its own libraries are merged into it. It ships no third-party library: the Dataverse SDK and Newtonsoft.Json come with XrmToolBox.

Version 1.2026.12.20 installed its libraries in a `Plugins\DataverseWorkflowMigrator` sub-folder; later versions no longer use it, and it can be deleted.

## Requirements and permissions

### Software

- XrmToolBox **1.2026.9.78** or later, on Windows with .NET Framework 4.8.
- A connection to a Dataverse environment. On-premises organisations can be audited and their workflows converted, but cloud flows need an online environment to run.

### Dataverse privileges

The tool only reads. The connected user needs read access to:

| Table | Why | Needed for |
| --- | --- | --- |
| Process (`workflow`) | Definitions and XAML of the workflows; cloud flows already converted | Everything |
| Solution, Solution Component | The solution filter | The solution list |
| System Job (`asyncoperation`) | Run history (aggregate queries) | **Run history** only |
| Table metadata | Entity set names, lookups and their navigation properties | Conversion |

The *System Customizer* and *System Administrator* roles have all of them. With a lower role, the audit only lists the workflows the user can read; without read access to system jobs, uncheck **Run history**.

### To use a converted flow

Importing the solution and turning the flow on happen in Power Apps, outside the tool. You need the right to import solutions, a Dataverse connection for the connection reference, and a licence that covers the Dataverse connector: it is a **Premium** connector, so the owner of the flow needs Power Automate Premium or a licence that includes it (for example a Dynamics 365 licence for flows in the context of its applications).

## Quick start

1. Connect XrmToolBox to your environment and open **Dataverse Workflow Migrator**.
2. Optionally pick a **Solution**, keep **Include drafts** and **Run history (30/90 days)** checked, and click **Load workflows**.
3. Read the summary line (number of workflows by level, convertible workflows, estimated effort) and sort the grid by level, runs or last run.
4. Click a workflow: its steps appear on the right, coloured by how they convert, with the details of its score and history below.
5. Click **Export to Excel** to share the audit.
6. Select one workflow and click **Convert to cloud flow**. Review the **Gap report** and the **Flow JSON**, then click **Save solution zip…**.
7. Import the zip in Power Apps, bind the connection reference, follow the actions of the gap report, test, then turn the flow on and deactivate the workflow.

## The window

### Toolbar

| Button | What it does |
| --- | --- |
| **Load workflows** | Reads, parses and audits the workflows (can be cancelled). |
| **Solution** | All solutions, or only the workflows of one solution. |
| **Include drafts** | Also lists deactivated (draft) workflows, shown in grey. |
| **Run history (30/90 days)** | Reads the system jobs. Uncheck it for a faster audit, or if you cannot read system jobs. |
| **Export to Excel** | Saves the loaded audit as an `.xlsx` file. |
| **Convert to cloud flow** | Converts the selected workflow (one at a time, with its child workflows). |
| **Score settings…** | Weights, level thresholds and indicative effort of the score. |
| **Language** | English or French. |

### Audit tab

The summary line gives the number of workflows, the count by level, the number of convertible workflows and the estimated effort. Below it, a filter (name or table), the grid, and on the right the **Steps** tree and the **Details** of the selected workflow.

### Conversion tab

The header gives the name of the flow and its conversion rate. Three tabs show the **Original steps** (coloured by result), the **Gap report** and the **Flow JSON**. The **Settings** panel on the right sets the flow name prefix, the connection reference, the run-as user, and the solution and publisher of the zip.

## The audit

### Columns

| Column | Content |
| --- | --- |
| Name, Table | Name of the workflow and its primary table. |
| Triggers | Create, Update (with its filtering columns), Delete, On demand, Child. |
| Mode, Status | Background or real-time; activated or draft. |
| Level, Score | Complexity level (coloured) and score. |
| Runs 30 d, Failures, Last run | Run history; `*` marks an incomplete history. |
| Recommended target | Cloud flow, child flow, instant flow, C# plug-in, redesign, deactivate. |
| Convertible | Whether the tool can convert it (only an unreadable XAML prevents it). |
| Converted flow | On or Off when the flow generated from this workflow exists in the environment. |

Click a column header to sort; click again to reverse.

### Steps tree

Every step of the workflow, as in the designer, with its description and a one-line summary. The coloured dot is the expected result of the conversion: green converted, orange partial (something to check), red not converted. After a conversion, the tree of the Conversion tab shows the actual result of each step.

### Complexity score and levels

Each element of the workflow adds points:

| Element | Points |
| --- | --- |
| Automatic step (create, update, assign, status, stop, e-mail) | 1 |
| Condition branch | 2 |
| Nesting level beyond the first | 3 |
| Related record read (distinct relation) | 2 |
| E-mail from a template | 3 |
| Wait (duration or date) | 3 |
| Wait condition | 8 |
| Child workflow | 4 |
| Action called | 4 |
| Custom workflow activity | 10 |
| Unknown activity | 5 |
| Real-time workflow (once) | 5 |

| Level | Score | Meaning | Indicative effort |
| --- | --- | --- | --- |
| Simple | 0–10 | Full automatic conversion expected | 0.25 day (tests) |
| Medium | 11–25 | Conversion with a few points to check | 0.5 day |
| Complex | 26–50 | Conversion with real work on the gaps | 1.5 days |
| Redesign | above 50, or unreadable XAML | Rewriting is advised rather than translating | 3 days |

All values are adjustable in [Score settings](#score-settings). The details of a workflow list every element with its points.

### Recommended target

| Target | When |
| --- | --- |
| Deactivate (unused) | Activated, automatic, no run in 90 days, and a complete history. |
| Redesign | Level Redesign. |
| C# plug-in | Real-time workflow: a flow is asynchronous, a plug-in keeps the synchronous behaviour. The tool can still convert it to a flow, with a warning. |
| Child flow | Started only as a child workflow. |
| Instant flow | Started only on demand. |
| Cloud flow | Everything else. |

### Run history

The history comes from the system jobs of the workflow, counted with aggregate queries grouped by workflow definition: runs, failures and waiting or suspended jobs over 30 days, runs over 90 days and the last run. Real-time workflows create no system job: they have no history. When a workflow deletes its completed jobs, or when the platform limit of 50,000 aggregated records is reached, the history is marked incomplete (`*`) and the tool never proposes to deactivate that workflow.

### Flows already converted

The id of a generated flow is derived from the id of its workflow. When you load the workflows, the tool looks for these ids among the cloud flows of the environment and shows the flow in the **Converted flow** column and in the details. Converting such a workflow again asks for a confirmation: the new zip has the same flow id, so importing it replaces the existing flow instead of creating a second one.

![Confirmation before converting a workflow again](docs/images/already-converted.png)

### Trace of the conversion

Every generated flow says which workflow it comes from, so that other tools can follow the conversions. The trace holds
technical ids only, never a name or a value of the environment:

- in the metadata of the trigger, `properties.definition.triggers.<trigger>.metadata.dwm`:

  ```json
  { "sourceWorkflowId": "<workflow id>", "sourceWorkflowUniqueName": null, "migratorVersion": "<version>",
    "convertedOn": "<UTC date, ISO 8601>", "role": "flow" }
  ```

  `role` is `flow` for the flow of the workflow, `childFlow` for the copy of an automatic workflow called by a parent flow;
- on the last line of the description, in a fixed format that is never translated, under the readable sentence:
  `dwm:source=<workflow id>;role=<role>;version=<version>`.

There is one flow per workflow and role: converting a workflow again keeps the flow id and updates the trace. The trace
was checked after a save in the Power Automate designer and after an export and import of the solution. The designer
removes metadata placed on the definition itself, which is why the trace is on the trigger. Replacing the trigger in the
designer removes it; the last line of the description remains. A copy made with "Save as" keeps the trace with another
flow id: only the flow whose id is the one computed from the workflow id and the role is the converted flow.

#### Stable flow id

The id of a generated flow is computed from the id of its workflow and its role. This calculation is a contract: it will
not change in later versions, so other tools can rely on it.

1. Text: `DataverseWorkflowMigrator/` followed by the workflow id in lower case with hyphens
   (`00000001-0000-0000-0000-000000000000`), followed by `/child-flow` when the role is `childFlow`.
2. SHA-1 of this text encoded in UTF-8; keep the first 16 bytes.
3. Byte 6: `(byte6 & 0x0F) | 0x50` (version 5); byte 8: `(byte8 & 0x3F) | 0x80` (RFC 4122 variant).
4. Write the 16 bytes as a UUID in their order (RFC 4122 byte order), in lower case.

This is the layout of a UUID version 5 with a text prefix instead of a namespace UUID, so it is not the result of a
standard "UUID v5 of a name in a namespace" function. Reference values, checked by the tests:

| Workflow id | Role | Flow id |
|---|---|---|
| `00000001-0000-0000-0000-000000000000` | `flow` | `7f29e841-794e-5054-bff2-2212456c0ac1` |
| `00000001-0000-0000-0000-000000000000` | `childFlow` | `14aaaa0d-aa97-5ca5-b84d-187ebd5f0c4e` |

## Score settings

**Score settings…** opens the weights of every element, the thresholds of the levels and the indicative effort per level. A loaded audit is scored again as soon as you click **OK**, without reading the environment again. **Default values** restores the values above; a changed value is shown in bold. The settings are saved with the tool settings of XrmToolBox.

![Score settings](docs/images/score-settings.png)

## Excel export

**Export to Excel** writes three sheets:

- **Workflows**: one row per workflow with its table, triggers, mode, status, managed state, owner, modification date, level, score and its detail, runs and failures, failure rate, last run, history state, recommended target, effort, convertible state, converted flow and id.
- **By level**: workflows, activated workflows, convertible workflows and effort per level.
- **By table**: workflows per level, runs and effort per table.

The header row is frozen and filtered. The file is written by the tool itself, without any Office component.

![Excel export](docs/images/excel-export.png)

## Converting a workflow

Select one workflow and click **Convert to cloud flow**. The tool reads the metadata of the tables the workflow uses, generates the flow, then shows the result in the Conversion tab:

![Gap report of a workflow and of its child flow](docs/images/conversion-gap-report.png)

### Settings

| Setting | Default | Use |
| --- | --- | --- |
| Flow name prefix | `[DWM] ` | Prefix of the flow names. |
| Connection reference | `dwm_sharedcommondataserviceforapps` | Logical name of the Dataverse connection reference used by every action; it must start with the publisher prefix. |
| Run as | Closest to the workflow | Run-as of the Dataverse trigger: the user who made the change, the owner of the row or the owner of the flow. "Closest" maps a workflow running as the calling user to the user who made the change, and a workflow running as its owner to the owner of the flow. |
| Solution unique name / display name | `DWMConvertedFlows` | Solution of the zip. |
| Publisher prefix | `dwm` | Publisher of the solution; also the prefix of the Custom APIs that replace custom workflow activities. |

**Refresh preview** generates again with new settings. **Save solution zip…** writes the zip and, next to it, `<zip name> - gap report.md`.

### Child workflows

A workflow is converted together with the child workflows it starts, directly or through other children: they are all generated in the same solution, and each **Start child workflow** step becomes a **Run a Child Flow** action pointing to the generated child flow. A child workflow that is also started automatically gets a second flow, marked `(child flow)`, with a manual trigger. When a child workflow cannot be read, the parent step is reported and the gap report tells you to convert and import it first.

### Flow JSON

The **Flow JSON** tab shows the definition of every flow of the conversion (the selected workflow first, then its child flows), as it is written in the solution.

![Flow JSON](docs/images/conversion-json.png)

## How each step is converted

### Triggers

| Workflow | Flow trigger |
| --- | --- |
| Background or real-time, on create, update and/or delete | Dataverse **When a row is added, modified or deleted**: table, message, scope (user, business unit, parent: child business units, organisation), filtering columns, run-as. |
| On demand, or child workflow only | Manual trigger with the **Row ID**: run it from the flow list, from another flow (*Run a Child Flow*) or from a button. The flow reads the row first and answers its caller at the end. |

### Steps

| Workflow step | Flow | Result |
| --- | --- | --- |
| Create record | Add a new row, lookups bound with their navigation property from the metadata | Converted |
| Update record (primary or related row) | Update a row | Converted |
| Assign record | Update a row (owner) | Converted |
| Change status | Update a row (`statecode`, `statuscode`) | Converted |
| Check condition (If, Otherwise if, Otherwise) | Nested Condition actions | Converted |
| Wait for a duration, or until a date plus an offset | Delay until, with `addToTime` | Converted |
| Wait condition | Do until loop that reads the row again and pauses (60 minutes by default, 30 days at most) | Partial |
| Send e-mail | Add an e-mail row with its activity parties, then the bound action SendEmail | Converted |
| Send e-mail from a template | InstantiateTemplate, then the e-mail as above | Partial |
| Perform action (action or Custom API) | Perform a bound or unbound action; its outputs are reused by the next steps | Converted |
| Start child workflow | Run a Child Flow | Converted |
| Custom workflow activity | Perform an unbound action calling the Custom API `<prefix>_<ClassName>`, inputs and outputs mapped | Partial |
| Stop workflow (succeeded or canceled) | Terminate | Converted |
| Unknown activity | "Manual step" Compose action at the same place | Not converted |

"Partial" means the flow is generated and works once the point listed in the gap report is handled. Nothing is ever left out silently: a step the tool cannot write becomes a **Manual step** Compose action at its exact place, with the text of the original step.

### Values

| Workflow value | Flow expression |
| --- | --- |
| Column of the row | `triggerOutputs()?['body/<column>']` (or the first *Get a row* of a manual flow) |
| Column of a related row | One *Get a row by ID* per distinct lookup, right after the trigger |
| Column of a row created by an earlier step | Output of the *Add a new row* action |
| Text with several dynamic parts | Interpolated text / `concat` |
| Default value | `coalesce` |
| Date plus or minus a duration | `addToTime` for each part (years, months, days, hours, minutes) |
| Execution time | `utcNow()` |
| Output of an action or Custom API | `outputs('<action>')?['body/<output>']` |
| Lookup | `<navigation property>@odata.bind = /<entity set>(<id>)` |
| E-mail recipient | Activity party (`participationtypemask` 1 from, 2 to, 3 cc, 4 bcc): fixed user, lookup, or customer and owner columns resolved at run time |

## The gap report

Every flow comes with a gap report, shown in the Conversion tab and saved as Markdown next to the zip. It contains:

- **Conversion rate**: steps converted, partial, not converted.
- **Steps**: every step with its kind, its result, the name of the flow action and the notes (what to check and why).
- **Behaviour differences**: for example *the workflow was real-time, the flow is asynchronous*, the security context, the 30-day limit of a flow run, the order of execution between flows.
- **Assumptions**: for example the run-as user, a related row read by a *Get a row* action that fails when its lookup is empty, or why the designer's warning *"may result in an infinite trigger loop"* can be ignored when the flow updates its own row on columns its trigger does not watch.
- **Actions to do**: bind the connection reference, check licences, create a Custom API, import a child flow first, handle every Manual step, and break a real loop: a flow that updates its own row on a column its trigger watches (or with a trigger that watches every column) would start itself again, where the workflow engine stopped such loops.
- **Suggested tests**: one per trigger and one per condition branch, plus a comparison of the workflow and the flow on the same data.

The report is written in the language of the screens, English or French.

## Solution, publisher and connection reference

The zip produced by **Save solution zip…** is a standard **unmanaged** Dataverse solution. Its content is set in the **Settings** panel of the Conversion tab:

| In the zip | Comes from | Default |
| --- | --- | --- |
| Solution unique name | *Solution unique name* | `DWMConvertedFlows` |
| Solution display name | *Solution display name* | `Converted flows (Dataverse Workflow Migrator)` |
| Solution version | Fixed | `1.0.0.0` |
| Publisher unique name **and** customization prefix | *Publisher prefix* | `dwm` |
| Publisher display name, option value prefix | Fixed | `Dataverse Workflow Migrator`, `10724` |
| Connection reference (one for all the flows) | *Connection reference (logical name)* | `dwm_sharedcommondataserviceforapps` |
| Cloud flows | One per converted workflow, plus its child flows | Named `[DWM] <workflow name>`, delivered **off** |

Rules to know:

- **The connection reference must start with the publisher prefix and an underscore** (`dwm_…`). If you change the prefix, change the connection reference too; the tool refuses to write a zip that breaks this rule.
- **The publisher is matched by its unique name.** The tool uses the prefix as the unique name of the publisher. On the first import Dataverse creates that publisher; on the next imports it reuses it.
- **Using your company publisher.** If your publisher's unique name is the same as its prefix (for example `contoso` / `contoso`), set *Publisher prefix* to `contoso` and the connection reference to `contoso_sharedcommondataserviceforapps`. If they differ (for example unique name `contoso`, prefix `con`), keep the default `dwm` publisher and move the flows afterwards: in your own solution, **Add existing › Automation › Cloud flow**, then select the `[DWM]` flows (and **Add existing › More › Connection reference** for the connection reference).
- **Several conversions, one solution.** Every zip with the same solution unique name adds its flows to that solution: you can convert workflows one by one and gather them in `DWMConvertedFlows`. Importing a zip never removes the flows imported before.
- **Converting again.** A flow keeps the id derived from its workflow, so importing a new zip of the same workflow **updates** the flow instead of creating a second one (the tool asks for a confirmation first).
- **Flow names.** Change *Flow name prefix* (default `[DWM] `) to name the flows after your conventions; leave it empty to keep the exact workflow names.

## Importing and turning on the flow

1. In [Power Apps](https://make.powerapps.com), select the **development** environment, open **Solutions › Import solution**, browse to the zip and click **Next**.
2. On the **Connections** page, select a Dataverse connection for the connection reference (or create one with **New connection**), then **Import**. The import takes a few seconds; the solution then appears in the list.
3. Open the solution and the flow. Handle each action of the gap report: *Manual step* actions, partial steps, Custom APIs to create, child flows to import first.
4. **Turn on** the flow and run the **suggested tests** of the gap report, next to the original workflow deactivated.
5. When the flow behaves like the workflow, **deactivate the original workflow** for good — never keep both active, or the process runs twice.

The flows are delivered **off**: nothing runs until you turn them on. If the connection reference was not bound during the import, open it in the solution (**Connection references**) and select a connection.

### Moving the flows to test and production

The generated solution is meant for a development environment. To deploy the converted flows:

1. In the development environment, add the flows to the solution you deploy with (or use `DWMConvertedFlows`), and remove the original workflows from that solution if they are in it.
2. **Export** the solution as **managed**, after **Publish all customizations**.
3. **Import** it in the test, then the production environment. Dataverse asks for a connection for the connection reference in each environment (or takes it from a deployment settings file in a pipeline).
4. Turn the flows on, and deactivate the original workflows in the same environment.

Power Platform pipelines and the Power Platform CLI (`pac solution export` / `pac solution import`) work with this solution like with any other one.

## Language

The screens and the gap reports exist in English and French. At first use the tool follows the language of Windows (French for a French Windows, English otherwise); the **Language** menu of the toolbar switches at once, and the choice is kept.

![The Conversion tab in French](docs/images/conversion-french.png)

## Security and privacy

- **Read-only.** The tool only sends read requests (`RetrieveMultiple`, metadata). The test suite runs the Dataverse layer against a fake service that fails on any write.
- **No external service.** Nothing leaves your machine: no telemetry, no call to any service other than your Dataverse environment through the XrmToolBox connection.
- **Your files.** The Excel export, the zip and the gap reports are written only where you save them. They contain workflow names, table and column names and values typed in the workflows: share them with care.

## What has been verified

Besides the unit and architecture tests (parser, audit, flow generator, Excel writer validated with the Open XML SDK, Dataverse layer against a fake service), the tool was validated on a Dynamics 365 Sales trial environment:

| Area | Verified |
| --- | --- |
| XAML parser | 22 Microsoft workflows made with the designer read with no unknown step; 12 reference workflows written in the designer's shape, accepted and run by Dataverse (create, update, status, conditions, waits, wait condition, e-mail, child workflow, on demand, real-time, stop); 2 workflows made by hand in the classic designer (Assign, Send e-mail from a template). |
| Run history | Aggregate queries on the system jobs of the environment. |
| Conversion | 24 converted flows imported into the environment in an unmanaged solution (waits, wait conditions, e-mails and templates, assignment, actions, child flows, custom workflow activities); the flows of 1.2026.12.25 of the 14 reference workflows and of 3 Microsoft workflows with parallel wait branches imported again, with their trace. |
| Flow run | On a development environment with a Power Automate licence: two converted flows (WMREF-01, account created: follow-up task; WMREF-02, phone changed: account updated) turned on and run, with the expected result and one run each (no loop). The trace of the conversion was also checked there after a save in the designer and an export and import of the solution. |
| XrmToolBox | Manual test in XrmToolBox 1.2026.9.78: audit, run history, flows already converted, Excel export opened in Excel, score settings, conversion of a workflow with its child flow, saved zip and gap report, English and French screens, language kept after a restart. |

Not verified: the run of the other converted flows (only two were run, on a development environment; the trial has no Premium licence to turn flows on) and the rendering of an e-mail template by InstantiateTemplate — which is why template e-mails are marked partial.

## Known limitations

- **Activation needs a Premium licence** for the Dataverse connector (see [To use a converted flow](#to-use-a-converted-flow)).
- **Wait conditions** become a loop that reads the row again periodically: it reacts within the polling interval, not immediately, and a flow run lasts 30 days at most. For an immediate reaction, a second flow triggered on the column is better.
- **Custom workflow activities** become the call of a Custom API: its code still has to be ported to that Custom API.
- **E-mail templates** are rendered with InstantiateTemplate: check the subject and body in a test run.
- **Real-time workflows** become asynchronous flows; when the process must block or roll back the save, a C# plug-in is the right target (the audit recommends it).
- **Clearing a lookup**, process values such as the record URL, and a few rare constructs are reported as partial, with the action to take.
- Classic actions (category 3), business process flows (category 4) and dialogs are out of scope.
- One workflow (with its child workflows) is converted at a time.

## Troubleshooting and FAQ

**The tool shows "Not converted: The XAML could not be read."**
The XAML of that workflow is not valid XML. Open it in the classic designer and save it again; if the problem remains, open an issue.

**The run history is empty.**
Either **Run history** is unchecked, the workflow is real-time (no system job), or your role cannot read system jobs. A `*` means the history is incomplete: the workflow deletes its completed jobs, or more than 50,000 jobs were counted.

**A step is orange (partial). What do I do?**
Read its notes in the gap report: each note says what to check or complete in the flow, for example the parameters of an action or the rendering of a template.

**What is a "Manual step" action?**
A Compose action placed exactly where the original step was, with its description. The flow stays valid and the gap is visible in the designer: replace the Compose with the actions you need.

**The import fails because of the connection reference.**
The logical name of the connection reference must start with the prefix of the publisher of the solution (`dwm_` by default). Change both in the settings, or keep the defaults. See [Solution, publisher and connection reference](#solution-publisher-and-connection-reference).

**Turning the flow on fails with "MissingAdequateQuotaPolicy".**
The owner of the flow has no licence that covers the Premium Dataverse connector. Assign Power Automate Premium (or a licence that includes it) and try again.

**I converted a workflow twice. Do I get two flows?**
No. The flow id is derived from the workflow id: importing the new zip updates the existing flow. The tool asks for a confirmation before converting a workflow that already has its flow.

**Can I convert several workflows at once?**
Not yet: one workflow at a time, with the child workflows it starts.

**Is anything written in my environment?**
No. The tool only reads. You import the solution yourself.

## Architecture

```text
src/
  DataverseWorkflowMigrator.Core/        netstandard2.0   audit, flow generator, gap report, Excel writer (no SDK)
  DataverseWorkflowMigrator.Dataverse/   net48 + net10.0  read-only Dataverse access (the only project using the SDK)
  DataverseWorkflowMigrator.XTB/         net48            XrmToolBox screens only
tests/
  DataverseWorkflowMigrator.Core.Tests/  net48 + net10.0  audit, generator, gap report, Excel export
  DataverseWorkflowMigrator.Dataverse.Tests/              Dataverse layer against a fake read-only service
  Architecture.Tests/                                     dependency rules, nothing third-party shipped
tools/DwmLab/                            net10.0          reference environment tool (never shipped)
corpus/synthetic/                                         synthetic workflow XAML used by the tests
samples/WMRef.Activities/                                 synthetic custom workflow activity
build/                                                    local deploy, NuGet package (nuspec, icon)
docs/                                                     images, reference workflows guide
```

| Project | Role |
| --- | --- |
| `HamzaBarrak.Xrm.Workflow.Core` (NuGet) | Reads the XAML of the classic designer into steps, conditions and values. Unknown activities become unknown steps, never an error. Shared with other tools, in its own repository: [XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore). Fixed version in `Directory.Packages.props`. |
| `DataverseWorkflowMigrator.Core` | Audit (complexity score and recommendation from the shared analysis of Xrm.Workflow.Core, with the score settings of the tool), run history model, flow generator (Logic Apps definition, child flows, solution package), gap report in English and French, Excel writer. |
| `DataverseWorkflowMigrator.Dataverse` | Reads workflows, system jobs (aggregate FetchXML), solutions, cloud flows and table metadata. Read requests only. |
| `DataverseWorkflowMigrator.XTB` | The XrmToolBox tool: toolbar, Audit and Conversion tabs, score settings, translations. |

The core libraries target .NET Standard 2.0 and have no dependency on the Dataverse SDK or on WinForms: the same code runs inside XrmToolBox (.NET Framework 4.8) and in command-line tools (.NET 10). `Architecture.Tests` enforces these rules and checks that the plugin ships no third-party assembly.

The plugin is shipped as **one file**. After the build, the `MergeLibraries` target of the plugin project merges `DataverseWorkflowMigrator.Core`, `DataverseWorkflowMigrator.Dataverse` and the `Xrm.Workflow.Core` package into `DataverseWorkflowMigrator.dll` with [ILRepack](https://github.com/gluck/il-repack) (Apache 2.0, build tool only), in `bin\Release\net48\Merged\`. Merged, the types of `Xrm.Workflow.Core` belong to the plugin assembly, so another XrmToolBox tool can load another version of the library in the same process without any conflict.

The specification of the tool is in [Dataverse Workflow Migrator – XrmToolBox Plugin Specification](Dataverse%20Workflow%20Migrator%20%E2%80%93%20XrmToolBox%20Plugin%20Specification.md); the XAML shapes read by the parser, and where each was confirmed, are listed in [docs/xaml-activities.md](https://github.com/HamzaBARRAK/XrmWorkflowCore/blob/main/docs/xaml-activities.md) of the XrmWorkflowCore repository.

## Building from source

Requirements: Windows, the .NET SDK 10.0.405 or later (see `global.json`) and the .NET Framework 4.8 developer pack.

```powershell
dotnet build DataverseWorkflowMigrator.sln -c Release
dotnet test --solution DataverseWorkflowMigrator.sln -c Release
# Deploy to your local XrmToolBox (close XrmToolBox first); -Remove removes exactly these files
./build/Deploy-Local.ps1
# Build, test and create the Tool Library package in artifacts\
./build/Pack.ps1
```

The package id is `HamzaBarrak.XrmToolBox.DataverseWorkflowMigrator`; its version is the version of `Directory.Build.props`.

## Reference environment tool

`tools/DwmLab` is a console tool for a **test** environment (never a production one). It signs in interactively; the URL and user name are kept in `dwmlab.connection.json`, which git ignores.

| Command | What it does |
| --- | --- |
| `scan <url> [user]` | Read-only: reads every classic workflow, runs the parser, the audit and the generator, and writes the XAML and a report in `corpus/.local/scan` (ignored by git). |
| `setup` | Writes in the test environment: WMRef publisher and solution, the WMREF reference workflows in the designer's shape, and sample accounts that run them. |
| `convert "WMREF-\|Other prefix"` | Converts the matching workflows with their child workflows and imports the zip. |
| `jobs` | Read-only: recent system jobs of the WMREF workflows and their effect on the sample accounts. |
| `probe` | Checks which XAML shapes Dataverse accepts (draft workflows created, then deleted). |
| `templates` | Read-only: the e-mail templates of the account table. |

The reference workflows are described in [docs/reference-workflows-guide.md](docs/reference-workflows-guide.md). The corpus committed in this repository is entirely synthetic: no customer workflow, even anonymised.

## Contributing

Issues and pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). When reporting a conversion problem, include the kind of step and the gap report, and never attach a workflow from a real environment without removing its business content.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License and author

[MIT](LICENSE) © 2026 Hamza BARRAK — [github.com/HamzaBARRAK/DataverseWorkflowMigrator](https://github.com/HamzaBARRAK/DataverseWorkflowMigrator)

Only free open-source libraries are used (MIT, Apache 2.0, BSD for the code; the Microsoft SDK licence for the Dataverse SDK), and none is shipped with the plugin:

| Package | Licence | Used by | Shipped |
| --- | --- | --- | --- |
| XrmToolBoxPackage, MscrmTools.Xrm.Connection | MIT | XTB | No (provided by XrmToolBox) |
| Microsoft.CrmSdk.CoreAssemblies | Microsoft SDK licence | Dataverse (net48), XTB | No (provided by XrmToolBox) |
| Microsoft.PowerPlatform.Dataverse.Client | Microsoft SDK licence | Dataverse (net10.0), DwmLab | No |
| Newtonsoft.Json | MIT | Core | No (provided by XrmToolBox) |
| xunit.v3 | Apache 2.0 | tests | No |
| DocumentFormat.OpenXml | MIT | tests (validates the Excel export) | No |
