# Synthetic workflow XAML (generated, not exported)

**Every file in this folder is synthetic.** None was exported from a Dataverse environment and none comes from a customer.

They were written by hand following the structure of XAML produced by the classic workflow designer. They are used **only** by the tests (`tests/DataverseWorkflowMigrator.Core.Tests`; the parser tests are in the [XrmWorkflowCore](https://github.com/HamzaBARRAK/XrmWorkflowCore) repository, with the same files) to cover combinations, nesting, edge cases and the `5.0.0.0` assembly versions. They are never imported into an environment.

Their structure follows the XAML of Microsoft workflows read in a trial environment (see [docs/xaml-activities.md](https://github.com/HamzaBARRAK/XrmWorkflowCore/blob/main/docs/xaml-activities.md) in the XrmWorkflowCore repository).

| File | Covers |
| --- | --- |
| `syn-01-update-create.xaml` | Update of the primary record (text with dynamic part, Boolean, choice), Create with lookup to the primary record and "Add days" on the execution time, update of a related record |
| `syn-02-conditions.xaml` | If / Otherwise if / Otherwise, And condition, null test, Assign to a team, Change status, Stop workflow (canceled with a message), nested condition |
| `syn-03-waits-custom-v5.xaml` | `5.0.0.0` assemblies, wait (timeout), wait condition, custom workflow activity with inputs and outputs, output reused in an update, child workflow, send e-mail, unknown activity |
| `syn-04-invalid.xaml` | Not well-formed XML (the parser must return an error, never throw) |
| `syn-05-action-text-add.xaml` | Text joined with `Add`, lookup in `SelectFirstNonNull`, `ConvertCrmXrmTypes`, "Perform action" (`InvokeSdkMessageActivity`) with an output reused in a condition. Structure checked against Microsoft workflows of a trial environment |
| `syn-06-waits-email-child.xaml` | Wait for a duration, wait until a date column plus an offset, e-mail with a fixed sender and a lookup recipient, child workflow (shapes read in a trial environment) |
| `syn-07-assign-template.xaml` | Assign record to a fixed user and Send e-mail from a template, in the shape of two workflows made in the designer of a trial environment |
| `syn-13-wait-several-branches.xaml` | Wait condition with a second branch (update of a related record, update of the primary record), as in XrmWorkflowCore. Shape not yet seen on an environment |
