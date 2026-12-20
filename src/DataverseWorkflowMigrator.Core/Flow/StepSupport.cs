using System.Linq;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>How well a step converts to a cloud flow (green, orange, red in the screens).</summary>
    public enum StepSupport
    {
        Automatic,
        Partial,
        NotConverted,
    }

    /// <summary>
    /// First estimate of the conversion of a step, from the mapping table of the specification. Used by the audit screen
    /// before any generation; the flow generator refines it (missing metadata, values it cannot write).
    /// </summary>
    public static class StepSupportClassifier
    {
        public static StepSupport Classify(Step step, out string? reason)
        {
            reason = null;
            switch (step)
            {
                case CreateStep _:
                case UpdateStep _:
                case AssignStep _:
                case SetStateStep _:
                case StopStep _:
                    return Values(step, out reason);
                case ConditionStep condition:
                    if (condition.Branches.Any(b => b.Condition?.HasUnknownParts ?? false))
                    {
                        reason = "A condition could not be read completely.";
                        return StepSupport.Partial;
                    }
                    return Values(step, out reason);
                case SendEmailStep email when email.UsesTemplate:
                    reason = "E-mail from a template: rendered by the InstantiateTemplate action; check the result in a test run.";
                    return StepSupport.Partial;
                case SendEmailStep _:
                case WaitStep { IsTimeout: true }:
                case ActionStep _:
                    return Values(step, out reason);
                case WaitStep _:
                    reason = "Wait condition: converted to a loop that reads the row again until the condition is met.";
                    return StepSupport.Partial;
                case ChildWorkflowStep child when child.WorkflowId == null:
                    reason = "Child workflow: its id could not be read.";
                    return StepSupport.NotConverted;
                case ChildWorkflowStep _:
                    return StepSupport.Automatic;
                case CustomActivityStep custom:
                    reason = "Custom workflow activity " + custom.TypeName + ": the flow calls a Custom API to create with its code.";
                    return StepSupport.Partial;
                case UnknownStep unknown:
                    reason = "Activity " + unknown.Activity + " is not recognised.";
                    return StepSupport.NotConverted;
                default:
                    reason = "Step kind not handled.";
                    return StepSupport.NotConverted;
            }
        }

        private static StepSupport Values(Step step, out string? reason)
        {
            reason = null;
            var values = step.Fields.Cast<ValueExpression>().ToList();
            switch (step)
            {
                case CreateStep create: values.AddRange(create.Assignments.Select(a => a.Value)); break;
                case UpdateStep update: values.AddRange(update.Assignments.Select(a => a.Value)); break;
                case AssignStep assign: values.Add(assign.Owner); break;
                case SendEmailStep email: values.AddRange(email.Assignments.Select(a => a.Value)); break;
                case WaitStep wait when wait.Until != null: values.Add(wait.Until); break;
                case ActionStep action: values.AddRange(action.Inputs.Select(i => i.Value)); break;
            }
            if (values.Any(Unreadable))
            {
                reason = "A value could not be read.";
                return StepSupport.Partial;
            }
            return StepSupport.Automatic;
        }

        private static bool Unreadable(ValueExpression value)
        {
            switch (value)
            {
                case UnknownValue _:
                    return true;
                case PartyListValue parties: return parties.Parties.Any(Unreadable);
                case TextTemplate text: return text.Parts.Any(Unreadable);
                case FirstNonNullValue first: return first.Candidates.Any(Unreadable);
                case OperationValue operation: return operation.Operands.Any(Unreadable);
                default: return false;
            }
        }
    }
}
