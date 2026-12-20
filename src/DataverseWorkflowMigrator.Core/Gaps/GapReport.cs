using System;
using System.Collections.Generic;
using System.Linq;
using DataverseWorkflowMigrator.Core.Flow;

namespace DataverseWorkflowMigrator.Core.Gaps
{
    /// <summary>What happened to one step of the original workflow.</summary>
    public sealed class StepOutcome
    {
        public StepOutcome(string stepId, string? description, string kind, StepSupport support, string? reason, string? actionName)
            : this(stepId, description, kind, support, reason == null ? Array.Empty<string>() : new[] { reason }, actionName)
        {
        }

        public StepOutcome(string stepId, string? description, string kind, StepSupport support, IEnumerable<string> notes, string? actionName)
        {
            Notes = notes.Distinct().ToList();
            var reason = Notes.Count == 0 ? null : string.Join(" ", Notes);
            StepId = stepId;
            Description = description;
            Kind = kind;
            Support = support;
            Reason = reason;
            ActionName = actionName;
        }

        public string StepId { get; }
        public string? Description { get; }
        public string Kind { get; }
        public StepSupport Support { get; }
        public string? Reason { get; }

        /// <summary>The notes that make the <see cref="Reason"/>, one sentence each (translated one by one in the report).</summary>
        public IReadOnlyList<string> Notes { get; }

        /// <summary>Name of the generated flow action (a "Manual step" Compose when not converted).</summary>
        public string? ActionName { get; }
    }

    /// <summary>
    /// Gap report of one conversion (specification, "Gap report"): what was converted, what was not and why, behaviour
    /// differences, assumptions, actions to do and suggested tests. A conversion is never presented as finished.
    /// </summary>
    public sealed class GapReport
    {
        public GapReport(string workflowName, string flowName)
        {
            WorkflowName = workflowName;
            FlowName = flowName;
        }

        /// <summary>Language of the written report: "en" or "fr" (see <see cref="GapText"/>).</summary>
        public string Language { get; set; } = "en";

        public string WorkflowName { get; }
        public string FlowName { get; }
        public List<StepOutcome> Steps { get; } = new List<StepOutcome>();
        public List<string> BehaviourDifferences { get; } = new List<string>();
        public List<string> Assumptions { get; } = new List<string>();
        public List<string> ActionsToDo { get; } = new List<string>();
        public List<string> SuggestedTests { get; } = new List<string>();

        public int Converted => Steps.Count(s => s.Support == StepSupport.Automatic);
        public int Partial => Steps.Count(s => s.Support == StepSupport.Partial);
        public int NotConverted => Steps.Count(s => s.Support == StepSupport.NotConverted);
    }
}
