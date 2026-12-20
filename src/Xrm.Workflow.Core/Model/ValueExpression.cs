using System.Collections.Generic;
using System.Linq;

namespace Xrm.Workflow.Core.Model
{
    /// <summary>A value set by a step or compared by a condition.</summary>
    public abstract class ValueExpression
    {
        /// <summary>Dynamic values (columns of records) used by this expression, including nested ones.</summary>
        public virtual IEnumerable<FieldValue> Fields => Enumerable.Empty<FieldValue>();
    }

    /// <summary>Type of a literal, as written by the workflow designer (<c>WorkflowPropertyType</c>).</summary>
    public enum LiteralType
    {
        String,
        Integer,
        Decimal,
        Double,
        Money,
        Boolean,
        OptionSet,
        EntityReference,
        DateTime,
        Null,
        Other,
    }

    /// <summary>A constant value typed in the designer.</summary>
    public sealed class LiteralValue : ValueExpression
    {
        public LiteralValue(LiteralType type, string? text, string? entity = null)
        {
            Type = type;
            Text = text;
            Entity = entity;
        }

        public LiteralType Type { get; }

        /// <summary>The value in invariant culture (option value, record id, number, text).</summary>
        public string? Text { get; }

        /// <summary>Table of an <see cref="LiteralType.EntityReference"/> literal.</summary>
        public string? Entity { get; }

        public override string ToString() => Type == LiteralType.Null ? "null" : Type == LiteralType.String ? "\"" + Text + "\"" : Text ?? string.Empty;
    }

    /// <summary>A duration typed in the designer (<c>XrmTimeSpan</c>): "1 day", "2 hours 30 minutes"…</summary>
    public sealed class DurationValue : ValueExpression
    {
        public DurationValue(int years, int months, int days, int hours, int minutes)
        {
            Years = years;
            Months = months;
            Days = days;
            Hours = hours;
            Minutes = minutes;
        }

        public int Years { get; }
        public int Months { get; }
        public int Days { get; }
        public int Hours { get; }
        public int Minutes { get; }

        public bool IsZero => Years == 0 && Months == 0 && Days == 0 && Hours == 0 && Minutes == 0;

        /// <summary>Non-zero parts with the unit names of the flow function addToTime.</summary>
        public IEnumerable<KeyValuePair<string, int>> Parts =>
            new[]
            {
                new KeyValuePair<string, int>("Year", Years),
                new KeyValuePair<string, int>("Month", Months),
                new KeyValuePair<string, int>("Day", Days),
                new KeyValuePair<string, int>("Hour", Hours),
                new KeyValuePair<string, int>("Minute", Minutes),
            }.Where(p => p.Value != 0);

        public override string ToString() => IsZero ? "0 minutes" : string.Join(" ", Parts.Select(p => p.Value + " " + p.Key.ToLowerInvariant() + (p.Value == 1 ? string.Empty : "s")));
    }

    /// <summary>Recipients of an e-mail (activity party list) with several parties.</summary>
    public sealed class PartyListValue : ValueExpression
    {
        public PartyListValue(IEnumerable<ValueExpression> parties)
        {
            Parties = parties.ToList();
        }

        public IReadOnlyList<ValueExpression> Parties { get; }
        public override IEnumerable<FieldValue> Fields => Parties.SelectMany(p => p.Fields);
        public override string ToString() => string.Join("; ", Parties);
    }

    /// <summary>A column of the primary record, of a related record or of a record created by an earlier step.</summary>
    public sealed class FieldValue : ValueExpression
    {
        public FieldValue(RecordReference record, string attribute)
        {
            Record = record;
            Attribute = attribute;
        }

        public RecordReference Record { get; }
        public string Attribute { get; }

        public override IEnumerable<FieldValue> Fields => new[] { this };

        public override string ToString() => Record.Kind == RecordKind.Primary ? Attribute : Record + "." + Attribute;
    }

    /// <summary>Text with dynamic parts ("Hello {firstname}").</summary>
    public sealed class TextTemplate : ValueExpression
    {
        public TextTemplate(IEnumerable<ValueExpression> parts)
        {
            Parts = parts.ToList();
        }

        public IReadOnlyList<ValueExpression> Parts { get; }

        public override IEnumerable<FieldValue> Fields => Parts.SelectMany(p => p.Fields);

        public override string ToString() => string.Concat(Parts.Select(p => p is LiteralValue l ? l.Text : "{" + p + "}"));
    }

    /// <summary>The first value that is not null ("default value" operator of the designer).</summary>
    public sealed class FirstNonNullValue : ValueExpression
    {
        public FirstNonNullValue(IEnumerable<ValueExpression> candidates)
        {
            Candidates = candidates.ToList();
        }

        public IReadOnlyList<ValueExpression> Candidates { get; }

        public override IEnumerable<FieldValue> Fields => Candidates.SelectMany(p => p.Fields);

        public override string ToString() => string.Join(" ?? ", Candidates);
    }

    /// <summary>Date and time when the workflow runs ("Process > Execution Time").</summary>
    public sealed class CurrentTimeValue : ValueExpression
    {
        public override string ToString() => "now";
    }

    /// <summary>An operation of the designer (Increment by, Add days, Multiply by…).</summary>
    public sealed class OperationValue : ValueExpression
    {
        public OperationValue(string @operator, IEnumerable<ValueExpression> operands)
        {
            Operator = @operator;
            Operands = operands.ToList();
        }

        /// <summary>The <c>ExpressionOperator</c> as written in the XAML (Add, Subtract, Multiply, AddDays…).</summary>
        public string Operator { get; }

        public IReadOnlyList<ValueExpression> Operands { get; }

        public override IEnumerable<FieldValue> Fields => Operands.SelectMany(p => p.Fields);

        public override string ToString() => Operator + "(" + string.Join(", ", Operands) + ")";
    }

    /// <summary>An output of an earlier custom workflow activity step.</summary>
    public sealed class StepOutputValue : ValueExpression
    {
        public StepOutputValue(string stepId, string output, bool fromAction = false)
        {
            StepId = stepId;
            Output = output;
            FromAction = fromAction;
        }

        /// <summary>True for an output of a "Perform action" step (available in the flow), false for a custom workflow activity.</summary>
        public bool FromAction { get; }

        public string StepId { get; }
        public string Output { get; }

        public override string ToString() => StepId + "." + Output;
    }

    /// <summary>An expression the parser does not understand; kept verbatim for the gap report.</summary>
    public sealed class UnknownValue : ValueExpression
    {
        public UnknownValue(string expression)
        {
            Expression = expression;
        }

        public string Expression { get; }

        public override string ToString() => Expression;
    }
}
