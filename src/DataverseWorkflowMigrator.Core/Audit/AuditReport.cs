using System;
using System.Collections.Generic;
using System.Linq;
using DataverseWorkflowMigrator.Core.Abstractions;
using Xrm.Workflow.Core.Analysis;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Audit
{
    /// <summary>
    /// Audit of one workflow: definition, parsed model, score, execution history and recommendation. The score, level, target
    /// and effort come from the shared analysis of Xrm.Workflow.Core, so that every tool gives the same verdict.
    /// </summary>
    public sealed class WorkflowAudit
    {
        public WorkflowAudit(
            WorkflowDefinition definition,
            WorkflowModel model,
            ComplexityResult complexity,
            ExecutionStatistics? statistics,
            RecommendedTarget target,
            double effortDays,
            string? conversionBlocker)
        {
            Definition = definition;
            Model = model;
            Complexity = complexity;
            Statistics = statistics;
            Target = target;
            EffortDays = effortDays;
            ConversionBlocker = conversionBlocker;
        }

        public WorkflowDefinition Definition { get; }
        public WorkflowModel Model { get; }
        public ComplexityResult Complexity { get; }

        /// <summary>Null when not loaded, or for real-time workflows (they create no system job).</summary>
        public ExecutionStatistics? Statistics { get; }

        public RecommendedTarget Target { get; }
        public double EffortDays { get; }

        /// <summary>Why the tool cannot convert this workflow; null when it can.</summary>
        public string? ConversionBlocker { get; }

        public bool CanConvert => ConversionBlocker == null;

        /// <summary>Score breakdown, one line per element found, then why the level is Redesign whatever the score.</summary>
        public IEnumerable<string> ScoreLines =>
            Complexity.Items.Select(Describe)
                .Concat(Complexity.RedesignMessage == null ? Enumerable.Empty<string>() : new[] { Complexity.RedesignMessage });

        /// <summary>One line of the score breakdown: "Custom workflow activities × 2 = 20".</summary>
        public static string Describe(ScoreItem item) => item.Label + " × " + item.Count + " = " + item.Points;

        /// <summary>Execution history known to be incomplete (completed jobs deleted, or counts truncated).</summary>
        public bool HistoryIncomplete => Definition.DeletesCompletedJobs || (Statistics?.Truncated ?? false);

        /// <summary>A cloud flow converted from this workflow and found in the environment (same flow id); null when none.</summary>
        public CloudFlowInfo? ConvertedFlow { get; set; }
    }

    public sealed class AuditReport
    {
        public AuditReport(IEnumerable<WorkflowAudit> workflows, DateTime createdOn, bool statisticsLoaded)
        {
            Workflows = workflows.ToList();
            CreatedOn = createdOn;
            StatisticsLoaded = statisticsLoaded;
        }

        public IReadOnlyList<WorkflowAudit> Workflows { get; }
        public DateTime CreatedOn { get; }
        public bool StatisticsLoaded { get; }

        public int Count(ComplexityLevel level) => Workflows.Count(w => w.Complexity.Level == level);

        public double TotalEffortDays => Workflows.Where(w => w.Target != RecommendedTarget.Deactivate).Sum(w => w.EffortDays);
    }
}
