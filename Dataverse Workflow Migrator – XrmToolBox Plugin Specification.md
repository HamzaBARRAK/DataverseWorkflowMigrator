# Dataverse Workflow Migrator – XrmToolBox Plugin Specification

Author: Hamza BARRAK · Version: 1.8 · Date: 2026-12-25

## Version history

- **1.8 (2026-12-25)**: version 1.2026.12.25. Trace of the conversion in every flow (metadata of the trigger and last line of the description), stable flow id documented as a contract, gap report note on flows that update the row that starts them.

- **1.7 (2026-12-24)**: version 1.2026.12.24. Fix: each wait keeps its own date when its steps hold another wait; the steps of a parallel wait branch are reported (a "Manual step" action per branch, its steps not converted) instead of being left out.
- **1.6 (2026-12-23)**: version 1.2026.12.23. The complexity score, level, recommended target and effort are computed by the shared analysis of `HamzaBarrak.Xrm.Workflow.Core` (`ComplexityAnalyzer`), with the rules, weights and thresholds of this specification; the "Score settings" screen feeds it.
- **1.5 (2026-12-21)**: version 1.2026.12.21. The plugin is shipped as one file (its libraries merged into it with ILRepack); the shared parser `Xrm.Workflow.Core` moved to its own repository and NuGet package (`HamzaBarrak.Xrm.Workflow.Core`).
- **1.4 (2026-12-20)**: first published version (1.2026.12.20). Conversion now covers every step of the classic designer: waits (duration, date plus offset, wait condition through a re-read loop), e-mails (recipients, templates through InstantiateTemplate), actions, child workflows (child flows generated in the same solution), on-demand and child workflows (manual trigger), custom workflow activities (call to a Custom API to be created). The gap report follows the language of the user interface (English or French). Score settings screen. Validated on a Dynamics 365 Sales trial environment: 22 Microsoft workflows read, 12 WMREF reference workflows created, run and converted, 24 flows imported (see "Roadmap, tests, limitations and open questions").
- **1.3**: the tool converts everything that can be converted, whatever the score (the score is used to estimate the effort, never to block a conversion). Real-time workflows can also be converted to a cloud flow, with a warning. All step translators, including child workflows, on-demand workflows and e-mail templates, are part of the open-source code.
- **1.2**: the product is now named **Dataverse Workflow Migrator** (formerly Workflow Modernizer), to avoid any confusion with the open-source tool rnwood/workflow-moderniser; published under the name of Hamza BARRAK. Solution structure updated (sections 0.4 and "Technical architecture"); fully synthetic corpus (section 0.1).
- **1.1**: added section 0 (scope, prerequisites, architecture rules, code organisation), the text architecture diagram and the development guidelines.

## 0. Scope, prerequisites and rules

### 0.1 Prerequisites before any line of code

1. **Check that no Microsoft converter exists**: open a classic workflow in make.powerautomate.com and in the solution editor, and look for any option that converts it to a cloud flow. Two unofficial blogs mention a "workflow to flow converter"; the Microsoft documentation ("Replace classic workflows with flows") mentions none. If a converter exists, revisit the purpose of the tool (the audit and the gap report remain useful).
2. **Build the corpus**, fully synthetic: no customer workflow, even anonymised, enters the public repository.
   - *Reference workflows*: 23 `WMREF-*` workflows created by hand in a development environment (Power Apps Developer Plan), covering every step of the mapping table, plus a custom table `wmref_projet` (entity set name and prefix in the trigger and the actions of the flow) and a synthetic custom workflow activity `WMRef.Activities` (MIT). Creation guide: `docs/reference-workflows-guide.md`.
   - *Corpus export tool* (read-only, never writes to Dataverse; implemented by `tools/DwmLab scan`, output in `corpus/.local/scan/`, not versioned): reads the workflows whose name starts with `WMREF-` and writes one XAML file and one metadata file per workflow to `corpus/reference/` (category, mode, scope, triggers, run as); GUIDs and organisation names are replaced as a precaution; no customer data, no secret.
   - *Synthetic variants*: generated from the reference XAML (combinations, nesting, edge cases, namespaces in version 5.0.0.0) in `corpus/synthetic/`, clearly marked as generated; used only by the parser tests, never for real import tests.
3. **Check the Tool Library**: no XrmToolBox tool already performs this conversion. Search done on 2026-12-19: no Microsoft converter; the only public conversion tool found is rnwood/workflow-moderniser (alpha, focused on real-time workflows).

### 0.2 What the tool does

- **M1 – Audit**: inventory, complexity score, levels, prioritisation, Excel export.
- **M2 – Conversion to cloud flow** of **everything that can be converted**, whatever the level (Simple, Medium, Complex, Redesign), one workflow at a time, in **file mode** (an unmanaged solution zip that the user imports). Steps with no equivalent become "Manual step" actions listed in the gap report.
- **M2 – Real-time workflows** converted to a cloud flow, with a warning (the flow is asynchronous).
- **M2 – Child workflows** (child flows generated in the same solution as the parent), **on-demand workflows** (manual trigger) and **e-mail templates**.
- **M3 – Gap report** for each converted workflow.

The score is used to estimate the effort, never to block a conversion. Only a technical limit prevents a conversion: an unreadable XAML.

**Out of scope of version 1**: classic actions (workflow `category` 3) and business process flows (`category` 4). Only `category` 0 workflows are audited and converted.

**Out of scope / possible future work**:

- Generating C# plug-ins for real-time workflows that must stay synchronous.
- Batch conversion of several workflows in one run.
- Writing the generated flows directly to the environment (the tool only produces a solution zip).
- Guided cutover: test checklist, activation of the flow, deactivation of the old workflow, rollback and observation period.
- A command-line version of the same core, to audit many environments in a batch.

### 0.3 Architecture rules (mandatory from the start)

1. **Core independent of XrmToolBox.** XAML parser, neutral model, complexity analysis, translators and gap report live in libraries with no reference to XrmToolBox or WinForms. XrmToolBox is only a host, called through interfaces (for example `IConnectionProvider` for the Dataverse connection, `IHostUi` for notifications and dialogs).
2. **`netstandard2.0` target** for the shared libraries: loaded by XrmToolBox (.NET Framework 4.8) and by .NET 10 hosts (tools, tests).
3. **Isolated user interface** in the XrmToolBox project: no business logic in the screens.
4. **Shared parser**: reading workflows (XAML, triggers) is a common library, `Xrm.Workflow.Core`, shared with other tools. It has its own public repository ([XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore), MIT) and is consumed as the NuGet package `HamzaBarrak.Xrm.Workflow.Core`, at a fixed version.
5. **Read-only**: the tool neither creates nor modifies anything in the environment (file mode produces a solution zip that the user imports).
6. **Core without the Dataverse SDK.** `DataverseWorkflowMigrator.Core` never exposes `IOrganizationService`: it has its own abstractions (for example `IWorkflowSource`, which returns plain objects: definition, XAML, triggers, run statistics), implemented in `DataverseWorkflowMigrator.Dataverse`. `IConnectionProvider` and `IHostUi` stay on the host side. An architecture test checks that no shared library references WinForms, XrmToolBox or the Dataverse SDK (except the Dataverse project).
7. **Dependencies.** Only open-source libraries under permissive licences (MIT, Apache 2.0, BSD); any other licence is flagged before it is added. Newtonsoft.Json and the Dataverse SDK are the ones shipped with XrmToolBox, never embedded. The plugin is shipped as one file: its own libraries and `Xrm.Workflow.Core` are merged into the plugin DLL at build time (ILRepack, Apache 2.0, build tool only), so no other tool can load a conflicting version of them. The Excel export goes through an interface (`IAuditExporter`); the first implementation is a home-made xlsx writer with no dependency. DocumentFormat.OpenXml (MIT) is allowed only in the test projects (to validate the produced xlsx files), never in the plugin.

### 0.4 Code organisation

A public repository, `dataverse-workflow-migrator` (MIT), contains: `DataverseWorkflowMigrator.Core` (audit, all step translators to flows, gap report), `DataverseWorkflowMigrator.Dataverse` (Dataverse access), the XrmToolBox tool, the corpus tool (`tools/DwmLab`), the tests and the synthetic corpus.

The shared parser is published as a NuGet package (`HamzaBarrak.Xrm.Workflow.Core`), so that other tools reference it instead of copying it.

### 0.5 Architecture diagram

```text
Dataverse (workflow.xaml, metadata)
        │
        ▼
XamlParser (Xrm.Workflow.Core NuGet package, shared with other tools)
        │
        ▼
WorkflowModel (trigger, steps, values) ── neutral model
        │
        ├──► ComplexityAnalyzer ──► inventory, score, levels
        └──► FlowGenerator      ──► clientdata, solution zip (one workflow at a time, file mode)
                    │
                    ▼
              GapReport ──► gaps, assumptions, recommended tests
```

### 0.6 Delivery plan (estimates, part time)

| Step | Content | Duration |
| --- | --- | --- |
| 1 | Prerequisites 0.1, corpus, solution structure (rules 0.3) | 1 week |
| 2 | `Xrm.Workflow.Core`: XAML parser and neutral model, covering the whole corpus (unknown steps → `UnknownStep`, never a blocking error) | 3 weeks |
| 3 | Audit: `ComplexityAnalyzer`, inventory, runs over 30 days, Excel export, screens | 2 weeks |
| 4 | Conversion of all background workflows (and real-time ones, with a warning) in file mode + gap report; golden-file tests and a real import test | 3 weeks |
| 5 | Beta (5 to 10 testers), README, video, publication in the Tool Library | 2 weeks |

### 0.7 Development guidelines

1. Read the whole specification; section 0 prevails over the rest when the scope is in doubt.
2. Before coding a new area, propose the structure, the versions (.NET, XrmToolBox), the plan of the step and, for the parser, the list of XAML activities to record from the corpus.
3. Move forward in small, verifiable steps, each with its tests.
4. Code in English; user interface in English by default, with French resources.
5. No secret and no customer data in the repository: the corpus is fully synthetic.
6. State honestly what has only been checked with simulated tests and what has been checked on a real environment.

---

## Vision

Dataverse Workflow Migrator audits the classic workflows of a Dataverse environment and converts them automatically into Power Automate cloud flows. Each conversion comes with a gap report.

**Problem.** Microsoft recommends creating flows instead of classic workflows, and reviewing existing workflows to replace them ([Replace classic workflows with flows](https://learn.microsoft.com/power-automate/replace-workflows-with-flows)). For SharePoint, an official migration tool exists (SPMT). For Dataverse, nothing equivalent was found: each project rewrites its workflows one by one, by hand, without a reliable inventory or effort estimate.

**Target users.**

- Architects and tech leads preparing a modernisation project or a technical debt audit.
- Developers in charge of the migration.
- Application owners who need to estimate and prioritise the work.

**Value.**

1. A quantified inventory in a few minutes: how many workflows, which ones are simple, which ones are blocking.
2. Automatic conversion of the common cases, delivered in an unmanaged solution, disabled, ready to test.
3. A precise list of what remains to be done by hand.

**Link with Pipeline Inspector.** Both tools share the same XAML parser and the same event model. Pipeline Inspector shows what runs; Dataverse Workflow Migrator replaces what is obsolete.

**What sets it apart (to highlight in the README).** Compared with rnwood/workflow-moderniser (alpha, focused on converting real-time workflows):

1. Conversion of **background** workflows to Power Automate cloud flows.
2. **Detailed gap report** per workflow: steps not converted, behaviour differences, assumptions, actions to take, recommended tests.
3. **Audit of the run history** (asyncoperation): volumes, failure rate, unused workflows, prioritisation by benefit / effort.

## Scope: the modules

Three modules that follow one another: audit, convert, measure the gaps. None of them writes to the environment.

| Module | Role | Writes to Dataverse? | Version |
| --- | --- | --- | --- |
| M1 – Audit | Inventory, complexity score, effort estimate, recommended target (flow, plug-in, redesign) | No | MVP |
| M2 – Conversion to cloud flow | XAML of a workflow → flow JSON, packaged disabled in an unmanaged solution zip | No (produces a zip the user imports) | MVP |
| M3 – Gap report | What was not converted, why, and what to do | No | MVP |

**Workflows covered.**

| Workflow type | Proposed target | Version |
| --- | --- | --- |
| Background, triggered by Create, Update, Delete | Automated cloud flow (Dataverse trigger) | MVP |
| Child workflow | Child flow (manual trigger with the row id, called by "Run a Child Flow"), generated with the parent in the same solution | V1 |
| On demand | Flow with a manual trigger taking the row id (started from the flow list, another flow or a button) | V1 |
| Real-time (synchronous) | Cloud flow, with a warning in the gap report (the flow is asynchronous). If synchronous behaviour is required, the audit recommends a C# plug-in, to be written by a developer | MVP |
| Dialogs, classic actions (category 3), BPF (category 4) | Out of scope of V1 | – |

**Out of scope.** Converting the code of custom workflow activities (they are flagged, with their input and output parameters). Migrating run data (system job history). Deleting old workflows: the tool never deletes or deactivates anything.

## Data sources and XAML reading

Everything starts from the workflow table: the xaml column holds the full definition, the other columns describe the trigger and the execution context.

| Table | Useful columns | Usage |
| --- | --- | --- |
| workflow | name, category (0), type (1 = definition), mode (0 background, 1 real-time), primaryentity, xaml, triggeroncreate, triggerondelete, triggeronupdateattributelist, ondemand, subprocess, scope, runas, createstage, updatestage, deletestage, statecode, ismanaged, parentworkflowid | Definition and trigger |
| solutioncomponent | componenttype 29, objectid | Filter by solution |
| plugintype | typename, isworkflowactivity, workflowactivitygroupname | Identify the custom workflow activities called |
| template | title, templatetypecode, body | E-mail templates referenced by Send Email steps |
| asyncoperation | regardingobjectid, workflowactivationid, statuscode, createdon | Run volume over 30 or 90 days (for prioritisation) |
| connectionreference | connectionreferencelogicalname, connectorid | Reuse an existing Dataverse connection reference |
| Metadata | Attributes, Relationships | Resolve the columns and relationships of dynamic values |

**Direct mapping of the trigger properties.**

| Classic workflow | Cloud flow (Dataverse trigger) |
| --- | --- |
| triggeroncreate / triggerondelete / triggeronupdateattributelist | subscriptionRequest/message (1 Create, 2 Delete, 3 Update, 4 Create or Update, …) |
| triggeronupdateattributelist (list of columns) | subscriptionRequest/filteringattributes |
| scope 1 User, 2 Business Unit, 3 Parent: Child Business Units, 4 Organization | subscriptionRequest/scope, same codes |
| runas 0 Owner, 1 Calling user | subscriptionRequest/runas (triggering user, row owner, flow owner): to be chosen by the user |

**Reading the XAML.** The XAML is serialised Windows Workflow Foundation. The parser loads it as XML (no WF execution), walks the tree and produces a neutral model, independent of the target:

- WorkflowModel: trigger, context, list of steps.
- Step (abstract) with CreateStep, UpdateStep, AssignStep, SetStateStep, SendEmailStep, ConditionStep (branches), WaitStep, ChildWorkflowStep, StopStep, CustomActivityStep, UnknownStep.
- ValueExpression: literal, value of the current record, value of a related record (through a lookup), execution date and time, operation (addition, add days…).

The exact names of the activities and operators in the XAML (CreateEntity, UpdateEntity, SetEntityProperty, EvaluateExpression, ConditionSequence, ConditionBranch…) are to be confirmed and completed on a sample of real exported workflows (see `docs/xaml-activities.md` in the XrmWorkflowCore repository). Any unknown activity produces an UnknownStep that goes to the gap report, never a blocking error.

## Step mapping table

Each step of the neutral model has a flow target. Conversions marked "partial" work in simple cases and flag the others in the gap report.

| Classic step | Power Automate action (Dataverse connector) | Conversion |
| --- | --- | --- |
| Create record | Add a new row (CreateRecord) | Automatic |
| Update the current record | Update a row (UpdateRecord) on the trigger id | Automatic |
| Update a related record | Update a row on the lookup id | Automatic |
| Assign | Update a row (Owner column) | Automatic |
| Change status | Update a row (statecode, statuscode) | Automatic |
| Check condition (If / Otherwise if / Otherwise) | Condition, or Switch for several branches | Automatic, except conditions on relative dates (partial) |
| Value of a related record (e.g. the contact's account) | Get a row by ID, then reference to its output | Automatic (one Get action per distinct relationship) |
| Operations on values (date + duration, composed text, addition) | Expressions (exact addToTime for durations, concat for text, add…) | Automatic for dates and text, partial for numeric calculations |
| Send e-mail (typed message) | Add an e-mail row with its parties (email_activity_parties: sender, fixed recipients, lookups, customer or owner), then the bound action SendEmail | Automatic |
| Send e-mail (template) | Unbound action InstantiateTemplate (rendered subject and body), then creation of the e-mail and SendEmail | Partial (rendering to be checked in a test) |
| Start child workflow | "Run a Child Flow" to the child flow generated in the same solution | Automatic |
| Wait for a duration or until a date (timeout) | Delay until (exact addToTime) | Automatic (flow limited to 30 days, flagged) |
| Wait until a column changes (wait condition) | "Do until" loop that re-reads the row and pauses (adjustable interval, 30 days at most) | Partial (periodic re-read, flagged) |
| Stop workflow (succeeded or canceled) | Terminate (Succeeded or Cancelled) | Automatic |
| Custom workflow activity | Unbound action to a Custom API to be created (publisher prefix + class name), inputs and outputs wired | Partial: the Custom API must be created with the code of the activity |
| Perform action (action or Custom API) | "Perform a bound / unbound action" of the Dataverse connector, outputs reusable | Automatic (row-type inputs to be completed, flagged) |

**Dynamic values.** A column of the triggering record becomes a reference to the trigger output (for example triggerOutputs()?\['body/name'\]). A column of a related record adds a "Get a row by ID" action at the start of the flow, shared per relationship. Lookups are written in OData format (tablename(id)) with the navigation property name read from the metadata.

**Default values.** In a workflow, the "default value" operator of a dynamic field translates into the coalesce expression in the flow.

## Audit and complexity score

The audit classifies each active workflow into four levels and proposes a target, so that the work can be estimated before writing a line of code. The weights below are starting values, adjustable in the settings (Score settings screen).

**Score calculation.**

| Element detected | Points |
| --- | --- |
| Each automatic step (create, update, assign, status, stop) | 1 |
| Each condition branch | 2 |
| Each nesting level beyond the first | 3 |
| Each related record read (distinct relationship) | 2 |
| E-mail sent from a template | 3 |
| Wait for a duration | 3 |
| Wait until a column changes | 8 |
| Child workflow called | 4 |
| Custom workflow activity | 10 |
| Action called ("Perform action") | 4 |
| Real-time workflow | 5 |

**Levels.**

| Level | Score | Meaning | Indicative effort |
| --- | --- | --- | --- |
| Simple | 0–10 | Full automatic conversion expected | Testing only |
| Medium | 11–25 | Automatic conversion with a few adjustments | 0.5 day |
| Complex | 26–50 | Partial conversion, several gaps | 1 to 2 days |
| Redesign | > 50, or unreadable XAML | Rewriting recommended rather than translation | Design workshop |

**Other inventory columns.** Table, triggers, mode, owner, solution, managed or not, number of runs over 30 days (asyncoperation), failure rate, last modified date, recommended target (flow, plug-in, redesign, deactivate if no run for 90 days).

**Proposed prioritisation.** Sort by "benefit / effort": many runs and a low score first. Workflows with no recent run are proposed for deactivation rather than migration.

**Audit deliverable.** Excel export (one row per workflow, a summary sheet by level and by table) and a quantified summary on screen: number of workflows, breakdown by level, total estimated effort in days.

## Cloud flow generation

A solution cloud flow is also a record of the workflow table (category 5), whose definition is a JSON document in the clientdata column. The tool builds this JSON from the neutral model, places the record in an unmanaged solution zip and leaves it disabled.

**Generation steps.**

1. Choice of the target solution (unmanaged) and of the Dataverse connection reference: an existing one (connectionreference table) or a new one, created without a connection.
2. Construction of the Dataverse trigger "When a row is added, modified or deleted" with message, table, scope, filtering columns and run as (see the mapping in "Data sources and XAML reading").
3. Addition of the "Get a row by ID" actions needed by related record values, right after the trigger.
4. Translation of the steps in order, with readable action names ("Update_the_account") and a note recalling the original step.
5. Insertion of a "Manual step" Compose action at the exact place of each step that was not converted, with the description of the original step: the flow stays valid and the gap is visible in the designer.
6. Validation of the generated JSON (schema, references between actions, unique names).
7. Writing of the workflow record (category 5, type 1, clientdata) into the solution, in the disabled state.
8. Naming: "\[DWM\] " (adjustable prefix) + original name, and a link to the old workflow in the description.
9. Trace of the conversion, technical ids only: `metadata.dwm` of the trigger (`sourceWorkflowId`, `sourceWorkflowUniqueName` always null, `migratorVersion`, `convertedOn` in UTC, `role` = `flow` or `childFlow`), and the last line of the description `dwm:source=<id>;role=<role>;version=<version>`, never translated. One flow per workflow and role (stable flow id); a reconversion updates the trace. The metadata of the definition is not used: the Power Automate designer drops it when it saves. The stable flow id is a frozen contract (README, "Stable flow id"): SHA-1 of `DataverseWorkflowMigrator/<workflow id>` (lower case, hyphens) plus `/child-flow` for `childFlow`, first 16 bytes with the version 5 and RFC 4122 variant bits.

**Skeleton of the generated clientdata (simplified).**

```json
{
  "properties": {
    "connectionReferences": {
      "shared_commondataserviceforapps": {
        "runtimeSource": "embedded",
        "connection": { "connectionReferenceLogicalName": "new_sharedcommondataserviceforapps_xxxxx" },
        "api": { "name": "shared_commondataserviceforapps" }
      }
    },
    "definition": {
      "$schema": "https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#",
      "contentVersion": "1.0.0.0",
      "triggers": {
        "When_an_account_is_modified": {
          "type": "OpenApiConnectionWebhook",
          "inputs": {
            "host": { "connectionName": "shared_commondataserviceforapps", "operationId": "SubscribeWebhookTrigger", "apiId": "/providers/Microsoft.PowerApps/apis/shared_commondataserviceforapps" },
            "parameters": {
              "subscriptionRequest/message": 3,
              "subscriptionRequest/entityname": "account",
              "subscriptionRequest/scope": 4,
              "subscriptionRequest/filteringattributes": "revenue"
            }
          }
        }
      },
      "actions": { }
    }
  },
  "schemaVersion": "1.0.0.0"
}
```

The exact format (property names, operationId of the UpdateRecord, CreateRecord and GetItem actions) is modelled on flows created in the designer and then exported, and frozen in regression tests.

**File mode.** The tool writes nothing to the environment: it generates an unmanaged solution zip containing the flow, which the user imports manually. This suits customers who forbid any write from XrmToolBox.

## Gap report

A conversion is never presented as "finished": each converted workflow gets a report that says what is safe, what must be checked and what remains to be done. The report follows the language of the user interface (English or French).

**Report content, per workflow.**

| Section | Example |
| --- | --- |
| Conversion rate | 9 steps out of 11 converted automatically |
| Steps not converted | Step 6 "Wait until the status is Won": wait condition, converted to a re-read loop |
| Behaviour differences | The workflow ran as the owner; the flow runs as the flow owner |
| Assumptions | E-mail template rendered in the flow: future changes to the template will not be picked up |
| Actions to take | Create a Custom API to replace the Contoso.CalculateTax activity |
| Recommended tests | One case per condition branch, with the values that activate it |

**Behaviour differences always reported.**

- A background workflow and a flow are both asynchronous, but flows go through a webhook trigger and have their own quotas and request limits.
- Security context (run as) differs depending on the chosen setting.
- History: runs appear in the flow run history, no longer in the system jobs.
- Execution order: not guaranteed between several flows or workflows on the same event.
- An activated converted flow requires a licence that covers the Dataverse connector (Premium).

**After the conversion.** The developer imports the solution, opens the flow in the designer, handles the "Manual step" actions, binds the connection reference and tests with the recommended tests. Activating the flow and deactivating the old workflow are done by the user, through the usual ALM process in managed environments (UAT, PROD). The tool never deletes the old workflow.

## Screens and UX

Two tabs that follow the work: Audit and Conversion. The user can stop after the audit.

**Audit tab.**

- Toolbar: Load, solution filter, table filter, "include deactivated workflows" option, Export the audit, Score settings.
- Summary banner: total number, breakdown by level (Simple, Medium, Complex, Redesign), total estimated effort.
- Sortable grid: name, table, triggers, mode, level, score, runs over 30 days, recommended target, check box for the selection.
- Detail panel: tree of the steps read from the XAML, each step with a green (automatic), orange (partial) or red (not converted) dot.

**Conversion tab.**

- Left: the selected workflows.
- Centre: side-by-side view, original steps on the left, generated actions on the right, with lines linking them.
- Right: settings (target solution, connection reference, run as, name prefix).
- Buttons: Preview JSON, Generate. Generation shows a summary (the flow generated, disabled, in solution Y) and asks for confirmation before writing the solution zip.

**Principles.** Every long operation goes through WorkAsync with progress and cancellation. Nothing is produced without a confirmation window listing what will be generated. Texts in English by default, with resources for French.

## Technical architecture

The core is a three-stage compiler: read the XAML, build a neutral model, generate for a target. Adding a target or a step means adding a class, without touching the rest.

Diagram: see section 0.5 (a single neutral model feeds the audit and the flow generation).

The parser and the model live in a library shared with other tools (`Xrm.Workflow.Core`); only the generators are specific to Dataverse Workflow Migrator.

**Solution structure (public repository `dataverse-workflow-migrator`).**

```text
DataverseWorkflowMigrator.sln
├─ src/
│  ├─ DataverseWorkflowMigrator.Core/        netstandard2.0, no Dataverse SDK
│  │  ├─ Abstractions/  IWorkflowSource (plain objects: definition, XAML, triggers, statistics)
│  │  ├─ Audit/     ComplexityAnalyzer, ScoreSettings
│  │  ├─ Export/    IAuditExporter, xlsx writer (Excel)
│  │  ├─ Flow/      FlowGenerator, IFlowStepTranslator<TStep>, ExpressionBuilder, FlowValidator, solution zip writer
│  │  └─ Gaps/      GapReport, GapReportWriter (Markdown, Excel)
│  ├─ DataverseWorkflowMigrator.Dataverse/   net48 (Microsoft.CrmSdk.CoreAssemblies) + net10.0 (Microsoft.PowerPlatform.Dataverse.Client)
│  │                implements IWorkflowSource (workflow, asyncoperation, solutioncomponent, metadata)
│  └─ DataverseWorkflowMigrator.XTB/         net48, XrmToolBox user interface (PluginControlBase), no business logic
├─ tools/
│  └─ DwmLab/                                net10.0, corpus tool (setup, scan: XAML + manifest)
├─ samples/
│  └─ WMRef.Activities/                      synthetic custom workflow activity (MIT)
├─ tests/
│  ├─ DataverseWorkflowMigrator.Core.Tests/  net48 + net10.0, golden files (XAML → expected JSON)
│  ├─ DataverseWorkflowMigrator.Dataverse.Tests/  net48 + net10.0
│  └─ Architecture.Tests/                    dependency rules (section 0.3)
└─ corpus/
   ├─ reference/    exported reference workflows + manifest
   └─ synthetic/    generated variants (parser tests only)
```

**Step translator contract.**

```csharp
public interface IFlowStepTranslator<in TStep> where TStep : Step
{
    TranslationResult ToFlow(TStep step, FlowBuildContext ctx);     // JSON actions + gaps
}
```

**Technical choices.**

- .NET Framework 4.8 for the XrmToolBox layer; core libraries in netstandard2.0 so that they can be reused from the command line (CI, Azure DevOps).
- JSON built with Newtonsoft.Json (JObject), never by string concatenation.

## Roadmap, tests, limitations and open questions

A useful MVP in about 3 months part time: full audit and conversion of all workflows, one at a time, in file mode. Durations are estimates.

**Phases.**

1. Corpus and parser (month 1): create the reference workflows in a development environment and generate the synthetic variants (section 0.1), write XamlParser and the neutral model, cover every activity of the corpus.
2. Audit (start of month 2): ComplexityAnalyzer, grid, Excel export. A first release is possible at this stage: the audit alone is already useful.
3. Conversion to flow (end of month 2 and month 3): Create, Update, Assign, Status, Condition, Stop, simple e-mail and related value translators; gap report; file mode (solution zip).
4. Child workflows, on-demand workflows, e-mail templates, waits, actions and custom workflow activities: delivered in V1 (version 1.4).

**Test strategy.**

- Golden-file tests: for each XAML of the corpus, the expected JSON is versioned; any generator change that modifies it must be reviewed.
- Real import test: each generated flow is imported into a test environment, activated, then triggered; the state of the record is compared with the one produced by the original workflow.
- Equivalence tests: same data set, original workflow then flow, column-by-column comparison.
- Validation done on a Dynamics 365 Sales trial environment (2026-12-20): 22 Microsoft workflows read, 12 WMREF reference workflows created, run and converted, 24 flows imported.
- On-premises compatibility: audit available; conversion to flow not applicable (no cloud flows).

**Known limitations.**

- Custom workflow activities become a call to a Custom API: their code still has to be ported into that Custom API.
- Wait conditions become a re-read loop: for an immediate reaction, a second flow triggered on the column remains preferable.
- Activating a converted flow requires a licence that covers the Dataverse connector (Premium): flagged in the gap report.
- Real-time workflows become asynchronous flows: when synchronous behaviour is required, a C# plug-in must be written by hand.
- The generated flows work but are "mechanical": a developer can often simplify them.
- A flow is not always the right target: a very high-volume workflow may be better served by an asynchronous plug-in. The audit flags it when the run volume is high.

**Open questions.**

- [x] Exact names of the activities and operators in the XAML: established on 22 Microsoft workflows and 12 reference workflows (trial, 2026-12-20).
- [x] Exact XAML shape of the "Assign" and "Send e-mail from a template" steps: recorded on two workflows created in the classic designer of the trial (WMREF-05 and WMREF-10), read, converted and imported.
- [ ] Creating a cloud flow through the SDK: mandatory properties of the workflow record and activation behaviour when the connection reference has no connection.
- [x] E-mail from a template: InstantiateTemplate, then creation and sending of the e-mail.
- [ ] Check that no recent tool (Tool Library, GitHub, ISV) already performs this conversion for Dataverse.
- [x] Licence: open-source tool (MIT) that converts everything that can be converted (version 1.3).

## Sources

- [Replace classic Microsoft Dataverse workflows with flows, Microsoft Learn](https://learn.microsoft.com/power-automate/replace-workflows-with-flows)
- [Migrate SharePoint Server workflows to Power Automate (SPMT), Microsoft Learn](https://learn.microsoft.com/sharepointmigration/spmt-workflow-overview)
