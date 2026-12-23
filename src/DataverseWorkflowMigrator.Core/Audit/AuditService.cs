using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Flow;
using Xrm.Workflow.Core.Analysis;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Audit
{
    /// <summary>Builds the audit: reads the workflows, parses them, scores them and recommends a target. Never writes anything.</summary>
    public sealed class AuditService
    {
        private readonly IWorkflowSource _source;
        private readonly ComplexityAnalyzer _analyzer;

        public AuditService(IWorkflowSource source, ScoreSettings settings)
        {
            _source = source;
            _analyzer = new ComplexityAnalyzer(settings.ToAnalysisSettings());
        }

        /// <param name="progress">Receives a short status text; called from the calling thread.</param>
        public AuditReport Run(WorkflowQuery query, bool loadStatistics, Action<string>? progress, CancellationToken cancellationToken)
        {
            progress?.Invoke("Reading workflows…");
            var definitions = _source.GetWorkflows(query, cancellationToken)
                .Where(d => d.Category == WorkflowCategory.Workflow)
                .ToList();

            IReadOnlyDictionary<Guid, ExecutionStatistics>? statistics = null;
            if (loadStatistics && definitions.Count > 0)
            {
                progress?.Invoke("Reading execution history (system jobs)…");
                statistics = _source.GetExecutionStatistics(definitions.Select(d => d.Id).ToList(), cancellationToken);
            }

            progress?.Invoke("Looking for flows already converted…");
            var flows = definitions.Count == 0
                ? new Dictionary<Guid, CloudFlowInfo>()
                : _source.GetCloudFlows(definitions.SelectMany(d => new[] { FlowBundle.FlowId(d.Id, false), FlowBundle.FlowId(d.Id, true) }).ToList(), cancellationToken);

            var rows = new List<WorkflowAudit>();
            foreach (var definition in definitions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Invoke("Analysing " + definition.Name);
                var row = Audit(definition, statistics);
                row.ConvertedFlow = ConvertedFlow(definition.Id, flows);
                rows.Add(row);
            }
            return new AuditReport(rows.OrderBy(r => r.Definition.Name, StringComparer.CurrentCultureIgnoreCase), DateTime.Now, statistics != null);
        }

        public WorkflowAudit Audit(WorkflowDefinition definition, IReadOnlyDictionary<Guid, ExecutionStatistics>? statistics)
        {
            var model = BuildModel(definition);

            ExecutionStatistics? stats = null;
            if (statistics != null && definition.Mode == WorkflowMode.Background)
                stats = statistics.TryGetValue(definition.Id, out var found) ? found : new ExecutionStatistics();

            var assessment = _analyzer.Assess(model, Usage(definition, stats));
            return new WorkflowAudit(definition, model, assessment.Complexity, stats, assessment.Target, assessment.EffortDays, ConversionBlocker(definition, model));
        }

        /// <summary>
        /// Run history for the shared analysis: unknown without statistics, purged when completed jobs are deleted, truncated
        /// when a count hit the platform limit. Only a complete history with no run proposes deactivation.
        /// </summary>
        public static WorkflowUsage Usage(WorkflowDefinition definition, ExecutionStatistics? stats) =>
            stats == null ? WorkflowUsage.Unknown
            : definition.DeletesCompletedJobs ? WorkflowUsage.Purged(definition.IsActivated, stats.Runs90Days)
            : stats.Truncated ? WorkflowUsage.Truncated(definition.IsActivated, stats.Runs90Days)
            : WorkflowUsage.Known(definition.IsActivated, stats.Runs90Days);

        /// <summary>The flow converted from a workflow (its own flow, else its child-flow copy), when it exists in the environment.</summary>
        public static CloudFlowInfo? ConvertedFlow(Guid workflowId, IReadOnlyDictionary<Guid, CloudFlowInfo> flows) =>
            flows.TryGetValue(FlowBundle.FlowId(workflowId, false), out var flow) ? flow
            : flows.TryGetValue(FlowBundle.FlowId(workflowId, true), out var child) ? child : null;

        public static WorkflowModel BuildModel(WorkflowDefinition definition) =>
            WorkflowModel.FromXaml(
                definition.Id,
                definition.Name,
                definition.PrimaryEntity,
                definition.Mode,
                definition.Scope,
                definition.RunAs,
                definition.Trigger,
                definition.Xaml);

        /// <summary>
        /// Everything the generator can convert is converted, whatever the score: the score only sizes the work. What cannot
        /// be converted stays in the flow as "Manual step" actions and in the gap report. Only technical limits block.
        /// </summary>
        private static string? ConversionBlocker(WorkflowDefinition definition, WorkflowModel model)
        {
            if (model.ParseError != null) return "The XAML could not be read.";
            return null;
        }
    }
}
