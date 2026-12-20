# XAML activities read by the parser

Status of each activity and argument name used by `Xrm.Workflow.Core.Parsing.WorkflowXamlParser`, checked on a Dynamics 365 Sales trial environment on 2026-12-20 with `tools/DwmLab`.

- **Seen**: present in the XAML of Microsoft workflows made with the designer (22 workflows read with `DwmLab scan`).
- **Accepted**: written by `DwmLab setup` in the shape of the Microsoft workflows, accepted by Dataverse (the online validation refuses any shape it does not support) and run with the expected result.
- **Seen (workflow made in the designer)**: read from a workflow created by hand in the classic designer of the trial. The same activities written by `DwmLab` are refused by the online validation, which also checks the expressions around them, so these two are not part of `DwmLab setup`.

Activities are matched on their class name only: `Version`, `Culture` and `PublicKeyToken` (5.0.0.0 or 9.0.0.0) are ignored. Anything not listed becomes an `UnknownStep`, never an error.

| Designer step | XAML | Arguments read | Status |
| --- | --- | --- | --- |
| Step label | `DisplayName="UpdateStep3: description"` on the activity or its enclosing `Sequence` | id, description | Seen |
| Column of a record | `GetEntityProperty` | `Entity` (`InputEntities("primaryEntity")`, `InputEntities("related_<lookup>#<table>")`), `EntityName`, `Attribute`, `Value` | Seen |
| Typed constant | `EvaluateExpression`, `CreateCrmType` | `Parameters` = `{ WorkflowPropertyType.X, value, "TargetType" }` (String, OptionSetValue, Boolean, Integer, Guid + `"Key"`, EntityReference + `"Lookup"`, PartyList), `Result` | Seen |
| Dynamic value (single or default value) | `EvaluateExpression`, `SelectFirstNonNull` | `Parameters`, `Result` | Seen |
| Text with several parts | `EvaluateExpression`, `Add` with `TargetType` `x:String` | `Parameters` (the parts), `Result` | Seen |
| Date plus a duration | `EvaluateExpression`, `Add` with `TargetType` `s:DateTime`; the duration is a `Variable` of type `XrmTimeSpan` (`Years`, `Months`, `Days`, `Hours`, `Minutes`) | `Parameters`, `Result` | Seen |
| Execution time, start of a wait | `EvaluateExpression`, `RetrieveCurrentTime` / `RetrieveLastExecutionTime` | `Result` | Seen |
| Type conversion before an action input | `ConvertCrmXrmTypes` | `Value`, `Result` | Seen |
| Empty value | step variable declared and never written | — | Seen |
| Set a column | `SetEntityProperty` | `Entity`, `EntityName`, `Attribute`, `Value` | Seen |
| Update record | `UpdateEntity` | `Entity` (`CreatedEntities("primaryEntity#Temp")`), `EntityName` | Seen |
| Create record | `CreateEntity` | `Entity` (`CreatedEntities("CreateStepN_localParameter#Temp")`), `EntityName` | Seen |
| Change status | `SetState` | `Entity`, `EntityId`, `EntityName`, `SetState.State` / `SetState.Status` elements holding an `OptionSetValue` | Seen |
| Send e-mail | `SendEmail` | `Entity` (created e-mail: `from`, `to`… set as party lists) | Seen |
| Start child workflow | `StartChildWorkflow` | `WorkflowId`, `EntityId`, `EntityName` | Seen |
| Stop workflow | `TerminateWorkflow` (default namespace) | `Exception` (`OperationStatus.Canceled` / `Succeeded`), `Reason` | Seen |
| Check condition | `ConditionSequence` with `Wait` = False, `ConditionBranch` (`Condition`, `Then`, `Else`) | Otherwise = a sibling branch whose condition is `True` | Seen |
| Condition test | `EvaluateCondition` | `ConditionOperator` (`Equal`, `NotEqual`, `In`, `NotIn`, `Null`, `NotNull`…), `Operand`, `Parameters`, `Result` | Seen |
| And / Or | `EvaluateLogicalCondition` | `LogicalOperator`, `LeftOperand`, `RightOperand`, `Result` | Seen |
| Wait condition | `ConditionSequence` with `Wait` = True, `WaitBranchStepN` branches | first branch condition and steps; parallel timeout branches | Seen |
| Wait (timeout) | `ConditionSequence` with `Wait` = True, `WaitTimeoutStepN`, `Postpone` in `Else` | `PostponeUntil` (`span.Add(DateTime.UtcNow)` or a computed date; the `IIf(IsNothing(x), DateTime.MaxValue, x)` guard is ignored) | Seen |
| Perform action | `InvokeSdkMessageActivity` (`clr-namespace:Microsoft.Crm.Workflow.Activities`) | `SdkMessageName`, `SdkMessageEntityName`, `InvokeSdkMessageActivity.Arguments` (inputs and outputs) | Seen |
| Custom workflow activity | `ActivityReference` whose class is outside `Microsoft.Crm.Workflow.*`, `Microsoft.Xrm.Sdk.*`, `System.*` (Microsoft solution activities included) | `InArgument` / `OutArgument` keyed by `x:Key` | Seen |
| Assign record | `AssignEntity` | `Entity`, `EntityId`, `EntityName`, `Owner` (a fixed user is wrapped twice: `Guid` + `"UniqueIdentifier"`, `EntityReference` + `"Lookup"`, then `EntityReference` + `"Owner"`) | Seen (workflow made in the designer) |
| Send e-mail from a template | `SendEmailFromTemplate` | `Entity` (created e-mail: `to`…), `TemplateId` (literal id), `RegardingId`, `RegardingType` | Seen (workflow made in the designer) |

Ignored plumbing: `Assign`, `Persist`, `Variable`, `x:Null`, property elements (`Sequence.Variables`, `…TargetType`).
