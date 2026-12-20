using System;
using System.Collections.Generic;
using System.Linq;

namespace Xrm.Workflow.Core.Model
{
    /// <summary>Neutral model of a classic workflow: its context (table, trigger, mode) and its ordered steps.</summary>
    public sealed class WorkflowModel
    {
        public WorkflowModel(
            Guid id,
            string name,
            string primaryEntity,
            WorkflowMode mode,
            WorkflowScope scope,
            WorkflowRunAs runAs,
            WorkflowTrigger trigger,
            IEnumerable<Step> steps,
            string? parseError = null)
        {
            Id = id;
            Name = name;
            PrimaryEntity = primaryEntity;
            Mode = mode;
            Scope = scope;
            RunAs = runAs;
            Trigger = trigger;
            Steps = steps.ToList();
            ParseError = parseError;
        }

        public Guid Id { get; }
        public string Name { get; }
        public string PrimaryEntity { get; }
        public WorkflowMode Mode { get; }
        public WorkflowScope Scope { get; }
        public WorkflowRunAs RunAs { get; }
        public WorkflowTrigger Trigger { get; }
        public IReadOnlyList<Step> Steps { get; }

        /// <summary>Why the XAML could not be read at all (the step list is then empty).</summary>
        public string? ParseError { get; }

        /// <summary>Every step, depth first, in designer order.</summary>
        public IEnumerable<Step> AllSteps => Flatten(Steps);

        private static IEnumerable<Step> Flatten(IEnumerable<Step> steps)
        {
            foreach (var step in steps)
            {
                yield return step;
                foreach (var child in Flatten(step.Children))
                    yield return child;
            }
        }
    }
}
