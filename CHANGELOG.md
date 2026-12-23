# Changelog

## 1.2026.12.25

Uses `HamzaBarrak.Xrm.Workflow.Core` 1.2026.12.25 (same code as 1.2026.12.24).


- Trace of the conversion in every generated flow, so that other tools can link a flow to its classic workflow: in the
  metadata of the trigger (`metadata.dwm`: workflow id, migrator version, UTC date of the conversion, role `flow` or
  `childFlow`; technical ids only) and on the last line of the description (`dwm:source=<id>;role=<role>;version=<version>`,
  never translated). Checked after a save in the Power Automate designer and an export and import of the solution. One flow
  per workflow and role: a reconversion updates the trace.
- The stable flow id (computed from the workflow id and the role) is documented as a contract that will not change, with
  reference values checked by the tests.
- Gap report: a flow that updates the row that starts it is checked. When it writes a column its trigger watches, or its
  trigger watches every column, an action to do warns of an infinite loop (the workflow engine stopped such loops, a flow
  does not). Otherwise an assumption explains that the designer's warning "may result in an infinite trigger loop" can be
  ignored. Seen on WMREF-02, run on a development environment: one run, no loop.

## 1.2026.12.24

Fix: dates of nested waits, and steps of parallel wait branches (`HamzaBarrak.Xrm.Workflow.Core` 1.2026.12.24).

- A wait until a date column ("2 minutes after created on") whose steps hold another wait was converted with the date of
  the inner wait ("1 day after now"). Each wait now keeps its own date. Seen on the reference workflow WMREF-11.
- The steps of a parallel wait branch (a wait with more than one branch) were left out of the flow and of the gap report.
  The flow still waits for the first branch only; each other branch is now a "Manual step" action (a timeout branch is
  named "timeout"), its steps are reported as not converted, and the wait as partly converted. The steps of these
  branches now count in the complexity score, which can raise the level of such workflows: on a trial environment, three
  Microsoft contract and entitlement workflows with timeout branches holding custom activities go from Medium or Complex
  to Redesign. No other workflow of that environment changes.

## 1.2026.12.23

- The complexity score, level, recommended target and effort now come from the shared analysis of
  `HamzaBarrak.Xrm.Workflow.Core` 1.2026.12.23 (`ComplexityAnalyzer`), so that every tool using it gives the same
  verdict. The rules, weights, thresholds and **Score settings** are unchanged, and so are the verdicts: they are checked
  on the synthetic corpus and on the reference workflows.

## 1.2026.12.21

- The tool is a single file: `DataverseWorkflowMigrator.dll` with its libraries merged into it (ILRepack, at build time).
  No more `Plugins\DataverseWorkflowMigrator` sub-folder, and no possible version conflict with the libraries of other
  XrmToolBox tools.
- The workflow XAML parser moved to its own repository, [XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore),
  and is used as the NuGet package `HamzaBarrak.Xrm.Workflow.Core` at a fixed version.

## 1.2026.12.20

First public version.

- Audit of the classic workflows (category 0) of an environment or of one solution: triggers, mode, status, step tree.
- Complexity score and level (Simple, Medium, Complex, Redesign) with the detail of the points; recommended target and
  indicative effort; weights, thresholds and effort adjustable in **Score settings**.
- Run history from the system jobs: runs, failures and waiting jobs over 30 days, runs over 90 days, last run; unused
  workflows proposed for deactivation; incomplete history flagged.
- Flows already converted found in the environment, with a confirmation before converting a workflow again.
- Excel export: workflows, summary by level, summary by table.
- Conversion to cloud flows in an unmanaged solution zip, delivered off:
  - automated flows (Dataverse trigger with table, message, scope, filtering columns and run-as) for background and
    real-time workflows, manual flows for on-demand and child workflows;
  - create, update (primary or related row), assign, change status, check condition, stop;
  - dynamic values, related rows, text with several parts, default values, date plus a duration;
  - wait for a duration or until a date (Delay until), wait condition (loop that reads the row again);
  - e-mails with their activity parties, e-mails from a template (InstantiateTemplate);
  - perform action (bound or unbound) with its outputs reused by the next steps;
  - child workflows generated in the same solution and called with Run a Child Flow;
  - custom workflow activities called as Custom APIs to create;
  - "Manual step" actions for anything without an equivalent.
- Gap report per flow (Markdown): result of each step, behaviour differences, assumptions, actions to do, suggested tests.
- English and French interface and gap report; the language of Windows by default, then the one picked in the toolbar.
