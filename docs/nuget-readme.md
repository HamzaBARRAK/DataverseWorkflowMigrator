# Dataverse Workflow Migrator for XrmToolBox

**Audit the classic workflows of a Dataverse environment and convert them to Power Automate cloud flows, with a detailed gap report for every conversion.**

Classic workflows still run many Dataverse and Dynamics 365 processes, and Microsoft recommends moving them to Power Automate. Dataverse Workflow Migrator tells you what you have, what it is worth migrating, and does the conversion work for you: every designer step becomes the matching flow action, and what has no direct equivalent is listed, never hidden.

This package is an **XrmToolBox tool**. Install it from XrmToolBox: **Configuration › Tool Library**, search for **Dataverse Workflow Migrator**, click **Install**.

## How it works

1. **Load workflows**: every classic workflow of the environment (or of one solution) is read, parsed and scored. The run history comes from the system jobs.
2. Review the audit: complexity level, recommended target, indicative effort, unused workflows, flows already converted. Export it to Excel.
3. Select a workflow and click **Convert to cloud flow**: review the steps, the gap report and the flow JSON.
4. **Save solution zip**, import it in Power Apps, bind the connection reference, test the flow and turn it on.

The tool is read-only: it never creates or changes anything in your environment.

## Features

- Audit: complexity score and level, run history over 30 and 90 days, unused workflows, recommended target, effort, adjustable score settings, Excel export
- Automated flows for background and real-time workflows, manual flows for on-demand and child workflows
- Create, update, assign, change status, conditions, waits (duration, date, wait condition), e-mails (recipients and templates), actions and Custom APIs, child workflows, stop
- Child workflows generated in the same solution as their parent; custom workflow activities called as Custom APIs
- Gap report per flow: result of each step, behaviour differences, assumptions, actions to do, suggested tests
- English and French interface (Windows language by default)

## Documentation

Full documentation, screenshots, requirements and troubleshooting: https://github.com/HamzaBARRAK/DataverseWorkflowMigrator

License: MIT · Author: Hamza BARRAK
