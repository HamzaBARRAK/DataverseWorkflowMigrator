using System;
using System.Collections.Generic;
using System.Linq;

namespace Xrm.Workflow.Core.Model
{
    /// <summary>
    /// A step of a classic workflow, as shown in the designer. <see cref="Id"/> is the designer name ("UpdateStep3"),
    /// <see cref="Description"/> the text typed by the maker after it.
    /// </summary>
    public abstract class Step
    {
        protected Step(string id, string? description)
        {
            Id = id;
            Description = string.IsNullOrWhiteSpace(description) ? null : description!.Trim();
        }

        public string Id { get; }
        public string? Description { get; }

        /// <summary>Short name of the kind of step, for display and reports.</summary>
        public abstract string Kind { get; }

        /// <summary>Steps nested in this one (condition branches, steps after a wait).</summary>
        public virtual IEnumerable<Step> Children => Enumerable.Empty<Step>();

        /// <summary>Dynamic values read by this step itself (not by its children).</summary>
        public virtual IEnumerable<FieldValue> Fields => Enumerable.Empty<FieldValue>();

        /// <summary>One line summary of what the step does.</summary>
        public abstract string Summary { get; }

        public override string ToString() => Id + (Description == null ? string.Empty : ": " + Description);
    }

    /// <summary>A column set by a Create, Update or Send email step.</summary>
    public sealed class FieldAssignment
    {
        public FieldAssignment(string attribute, ValueExpression value)
        {
            Attribute = attribute;
            Value = value;
        }

        public string Attribute { get; }
        public ValueExpression Value { get; }

        public override string ToString() => Attribute + " = " + Value;
    }

    public sealed class CreateStep : Step
    {
        public CreateStep(string id, string? description, string entity, IEnumerable<FieldAssignment> fields) : base(id, description)
        {
            Entity = entity;
            Assignments = fields.ToList();
        }

        public string Entity { get; }
        public IReadOnlyList<FieldAssignment> Assignments { get; }
        public override string Kind => "Create record";
        public override IEnumerable<FieldValue> Fields => Assignments.SelectMany(a => a.Value.Fields);
        public override string Summary => "Create " + Entity + " (" + Assignments.Count + " columns)";
    }

    public sealed class UpdateStep : Step
    {
        public UpdateStep(string id, string? description, RecordReference record, IEnumerable<FieldAssignment> fields) : base(id, description)
        {
            Record = record;
            Assignments = fields.ToList();
        }

        public RecordReference Record { get; }
        public IReadOnlyList<FieldAssignment> Assignments { get; }
        public override string Kind => "Update record";
        public override IEnumerable<FieldValue> Fields => Assignments.SelectMany(a => a.Value.Fields);
        public override string Summary => "Update " + Record + " (" + string.Join(", ", Assignments.Select(a => a.Attribute)) + ")";
    }

    public sealed class AssignStep : Step
    {
        public AssignStep(string id, string? description, RecordReference record, ValueExpression owner) : base(id, description)
        {
            Record = record;
            Owner = owner;
        }

        public RecordReference Record { get; }
        public ValueExpression Owner { get; }
        public override string Kind => "Assign record";
        public override IEnumerable<FieldValue> Fields => Owner.Fields;
        public override string Summary => "Assign " + Record + " to " + Owner;
    }

    public sealed class SetStateStep : Step
    {
        public SetStateStep(string id, string? description, RecordReference record, int? state, int? status) : base(id, description)
        {
            Record = record;
            State = state;
            Status = status;
        }

        public RecordReference Record { get; }
        public int? State { get; }
        public int? Status { get; }
        public override string Kind => "Change status";
        public override string Summary => "Set " + Record + " to state " + State + ", status " + Status;
    }

    public sealed class SendEmailStep : Step
    {
        public SendEmailStep(string id, string? description, IEnumerable<FieldAssignment> fields, bool usesTemplate, Guid? templateId)
            : base(id, description)
        {
            Assignments = fields.ToList();
            UsesTemplate = usesTemplate;
            TemplateId = templateId;
        }

        /// <summary>Columns of the e-mail (subject, description, to, from…).</summary>
        public IReadOnlyList<FieldAssignment> Assignments { get; }
        public bool UsesTemplate { get; }
        public Guid? TemplateId { get; }
        public override string Kind => UsesTemplate ? "Send e-mail (template)" : "Send e-mail";
        public override IEnumerable<FieldValue> Fields => Assignments.SelectMany(a => a.Value.Fields);
        public override string Summary => UsesTemplate ? "Send an e-mail from template " + TemplateId : "Send an e-mail (" + Assignments.Count + " columns)";
    }

    /// <summary>One branch of a condition: If, Otherwise if (with a condition) or Otherwise (no condition).</summary>
    public sealed class ConditionBranch
    {
        public ConditionBranch(ConditionExpression? condition, IEnumerable<Step> steps)
        {
            Condition = condition;
            Steps = steps.ToList();
        }

        /// <summary>Null for the final Otherwise branch.</summary>
        public ConditionExpression? Condition { get; }
        public IReadOnlyList<Step> Steps { get; }
    }

    public sealed class ConditionStep : Step
    {
        public ConditionStep(string id, string? description, IEnumerable<ConditionBranch> branches) : base(id, description)
        {
            Branches = branches.ToList();
        }

        public IReadOnlyList<ConditionBranch> Branches { get; }
        public override string Kind => "Check condition";
        public override IEnumerable<Step> Children => Branches.SelectMany(b => b.Steps);
        public override IEnumerable<FieldValue> Fields => Branches.Where(b => b.Condition != null).SelectMany(b => b.Condition!.Fields);
        public override string Summary => "If " + string.Join(" / else if ", Branches.Where(b => b.Condition != null).Select(b => b.Condition))
            + (Branches.Any(b => b.Condition == null) ? " / otherwise" : string.Empty);
    }

    /// <summary>A wait: until a date (timeout) or until a condition becomes true (wait condition).</summary>
    public sealed class WaitStep : Step
    {
        public WaitStep(string id, string? description, ConditionExpression? condition, ValueExpression? until, IEnumerable<Step> steps)
            : base(id, description)
        {
            Condition = condition;
            Until = until;
            Steps = steps.ToList();
        }

        /// <summary>Condition waited for; null for a pure timeout.</summary>
        public ConditionExpression? Condition { get; }

        /// <summary>Date waited for (timeout); null for a pure wait condition.</summary>
        public ValueExpression? Until { get; }

        /// <summary>Steps run once the wait ends.</summary>
        public IReadOnlyList<Step> Steps { get; }

        public bool IsTimeout => Until != null && Condition == null;
        public override string Kind => IsTimeout ? "Wait (timeout)" : "Wait condition";
        public override IEnumerable<Step> Children => Steps;
        public override IEnumerable<FieldValue> Fields => (Condition?.Fields ?? Enumerable.Empty<FieldValue>()).Concat(Until?.Fields ?? Enumerable.Empty<FieldValue>());
        public override string Summary => IsTimeout ? "Wait until " + Until : "Wait until " + (Condition?.ToString() ?? "?");
    }

    public sealed class ChildWorkflowStep : Step
    {
        public ChildWorkflowStep(string id, string? description, Guid? workflowId, string? entity, RecordReference? record = null) : base(id, description)
        {
            WorkflowId = workflowId;
            Entity = entity;
            Record = record ?? RecordReference.Primary(entity);
        }

        public Guid? WorkflowId { get; }
        public string? Entity { get; }

        /// <summary>Record the child workflow runs on: the primary record or a related one.</summary>
        public RecordReference Record { get; }
        public override string Kind => "Start child workflow";
        public override string Summary => "Start child workflow " + WorkflowId + " on " + Entity;
    }

    public sealed class StopStep : Step
    {
        public StopStep(string id, string? description, bool canceled, ValueExpression? message) : base(id, description)
        {
            Canceled = canceled;
            Message = message;
        }

        /// <summary>True for "Stop workflow: Canceled", false for "Succeeded".</summary>
        public bool Canceled { get; }
        public ValueExpression? Message { get; }
        public override string Kind => "Stop workflow";
        public override IEnumerable<FieldValue> Fields => Message?.Fields ?? Enumerable.Empty<FieldValue>();
        public override string Summary => "Stop workflow (" + (Canceled ? "canceled" : "succeeded") + ")" + (Message == null ? string.Empty : ": " + Message);
    }

    public sealed class CustomActivityStep : Step
    {
        public CustomActivityStep(
            string id,
            string? description,
            string typeName,
            string? assemblyName,
            IEnumerable<KeyValuePair<string, ValueExpression>> inputs,
            IEnumerable<string> outputs)
            : base(id, description)
        {
            TypeName = typeName;
            AssemblyName = assemblyName;
            Inputs = inputs.ToList();
            Outputs = outputs.ToList();
        }

        /// <summary>Full name of the activity class (WMRef.Activities.CalculateDiscount).</summary>
        public string TypeName { get; }
        public string? AssemblyName { get; }
        public IReadOnlyList<KeyValuePair<string, ValueExpression>> Inputs { get; }
        public IReadOnlyList<string> Outputs { get; }
        public override string Kind => "Custom activity";
        public override IEnumerable<FieldValue> Fields => Inputs.SelectMany(i => i.Value.Fields);
        public override string Summary => TypeName + " (in: " + string.Join(", ", Inputs.Select(i => i.Key)) + "; out: " + string.Join(", ", Outputs) + ")";
    }

    /// <summary>"Perform action": a Dataverse message (action or Custom API), bound to a table or not.</summary>
    public sealed class ActionStep : Step
    {
        public ActionStep(
            string id,
            string? description,
            string messageName,
            string? entity,
            IEnumerable<KeyValuePair<string, ValueExpression>> inputs,
            IEnumerable<string> outputs)
            : base(id, description)
        {
            MessageName = messageName;
            Entity = string.IsNullOrEmpty(entity) ? null : entity;
            Inputs = inputs.ToList();
            Outputs = outputs.ToList();
        }

        public string MessageName { get; }

        /// <summary>Table the action is bound to; null for a global action.</summary>
        public string? Entity { get; }
        public IReadOnlyList<KeyValuePair<string, ValueExpression>> Inputs { get; }
        public IReadOnlyList<string> Outputs { get; }
        public override string Kind => "Perform action";
        public override IEnumerable<FieldValue> Fields => Inputs.SelectMany(i => i.Value.Fields);
        public override string Summary => MessageName + (Entity == null ? string.Empty : " on " + Entity)
            + " (in: " + string.Join(", ", Inputs.Select(i => i.Key)) + "; out: " + string.Join(", ", Outputs) + ")";
    }

    /// <summary>An activity the parser does not recognise. Never an error: it goes to the gap report.</summary>
    public sealed class UnknownStep : Step
    {
        public UnknownStep(string id, string? description, string activity, string reason) : base(id, description)
        {
            Activity = activity;
            Reason = reason;
        }

        /// <summary>Element or class name of the activity in the XAML.</summary>
        public string Activity { get; }
        public string Reason { get; }
        public override string Kind => "Unknown";
        public override string Summary => Activity + ": " + Reason;
    }
}
