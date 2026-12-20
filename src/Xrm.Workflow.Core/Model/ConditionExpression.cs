using System.Collections.Generic;
using System.Linq;

namespace Xrm.Workflow.Core.Model
{
    /// <summary>The test of a condition branch or of a wait condition.</summary>
    public abstract class ConditionExpression
    {
        /// <summary>Dynamic values used by this condition, including nested ones.</summary>
        public abstract IEnumerable<FieldValue> Fields { get; }

        /// <summary>True when the condition, or one of its parts, could not be read.</summary>
        public virtual bool HasUnknownParts => false;
    }

    /// <summary>A column compared with values (<c>EvaluateCondition</c>).</summary>
    public sealed class ComparisonCondition : ConditionExpression
    {
        public ComparisonCondition(ValueExpression operand, string @operator, IEnumerable<ValueExpression> values)
        {
            Operand = operand;
            Operator = @operator;
            Values = values.ToList();
        }

        public ValueExpression Operand { get; }

        /// <summary>The <c>ConditionOperator</c> as written in the XAML (Equal, GreaterThan, Null, BeginsWith, OlderThanXDays…).</summary>
        public string Operator { get; }

        public IReadOnlyList<ValueExpression> Values { get; }

        public override IEnumerable<FieldValue> Fields => Operand.Fields.Concat(Values.SelectMany(v => v.Fields));

        public override bool HasUnknownParts => Operand is UnknownValue || Values.Any(v => v is UnknownValue);

        public override string ToString() => Operand + " " + Operator + (Values.Count == 0 ? string.Empty : " " + string.Join(", ", Values));
    }

    /// <summary>Two conditions combined with And or Or (<c>EvaluateLogicalCondition</c>).</summary>
    public sealed class LogicalCondition : ConditionExpression
    {
        public LogicalCondition(bool isOr, ConditionExpression left, ConditionExpression right)
        {
            IsOr = isOr;
            Left = left;
            Right = right;
        }

        public bool IsOr { get; }
        public ConditionExpression Left { get; }
        public ConditionExpression Right { get; }

        public override IEnumerable<FieldValue> Fields => Left.Fields.Concat(Right.Fields);

        public override bool HasUnknownParts => Left.HasUnknownParts || Right.HasUnknownParts;

        public override string ToString() => "(" + Left + (IsOr ? " or " : " and ") + Right + ")";
    }

    /// <summary>A condition the parser does not understand; kept verbatim for the gap report.</summary>
    public sealed class UnknownCondition : ConditionExpression
    {
        public UnknownCondition(string expression)
        {
            Expression = expression;
        }

        public string Expression { get; }

        public override IEnumerable<FieldValue> Fields => Enumerable.Empty<FieldValue>();

        public override bool HasUnknownParts => true;

        public override string ToString() => "? " + Expression;
    }
}
