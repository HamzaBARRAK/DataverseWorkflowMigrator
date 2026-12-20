# Changelog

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
