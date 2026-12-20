using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Flow;
using Xrm.Workflow.Core.Model;
using Xrm.Workflow.Core.Parsing;

namespace DataverseWorkflowMigrator.Core.Audit
{
    /// <summary>Builds the audit: reads the workflows, parses them, scores them and recommends a target. Never writes anything.</summary>
    public sealed class AuditService
    {
        private readonly IWorkflowSource _source;
        private readonly ScoreSettings _settings;
        private readonly ComplexityAnalyzer _analyzer;

        public AuditService(IWorkflowSource source, ScoreSettings settings)
        {
            _source = source;
            _settings = settings;
            _analyzer = new ComplexityAnalyzer(settings);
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
            var complexity = _analyzer.Analyze(model);

            ExecutionStatistics? stats = null;
            if (statistics != null && definition.Mode == WorkflowMode.Background)
                stats = statistics.TryGetValue(definition.Id, out var found) ? found : new ExecutionStatistics();

            var target = Target(definition, complexity, stats);
            return new WorkflowAudit(definition, model, complexity, stats, target, Effort(complexity.Level), ConversionBlocker(definition, model));
        }

        /// <summary>The flow converted from a workflow (its own flow, else its child-flow copy), when it exists in the environment.</summary>
        public static CloudFlowInfo? ConvertedFlow(Guid workflowId, IReadOnlyDictionary<Guid, CloudFlowInfo> flows) =>
            flows.TryGetValue(FlowBundle.FlowId(workflowId, false), out var flow) ? flow
            : flows.TryGetValue(FlowBundle.FlowId(workflowId, true), out var child) ? child : null;

        public static WorkflowModel BuildModel(WorkflowDefinition definition)
        {
            var parsed = WorkflowXamlParser.Parse(definition.Xaml, definition.PrimaryEntity);
            return new WorkflowModel(
                definition.Id,
                definition.Name,
                definition.PrimaryEntity,
                definition.Mode,
                definition.Scope,
                definition.RunAs,
                definition.Trigger,
                parsed.Steps,
                parsed.Error);
        }

        private RecommendedTarget Target(WorkflowDefinition definition, ComplexityResult complexity, ExecutionStatistics? stats)
        {
            // No run over the period, with a history we can trust: deactivate rather than migrate.
            if (definition.IsActivated && definition.Trigger.IsAutomatic && stats != null && !stats.Truncated
                && !definition.DeletesCompletedJobs && stats.Runs90Days == 0)
                return RecommendedTarget.Deactivate;
            if (complexity.Level == ComplexityLevel.Redesign) return RecommendedTarget.Redesign;
            if (definition.Mode == WorkflowMode.RealTime) return RecommendedTarget.Plugin;
            if (!definition.Trigger.IsAutomatic && definition.Trigger.AsChildWorkflow) return RecommendedTarget.ChildFlow;
            if (!definition.Trigger.IsAutomatic && definition.Trigger.OnDemand) return RecommendedTarget.InstantFlow;
            return RecommendedTarget.CloudFlow;
        }

        private double Effort(ComplexityLevel level)
        {
            switch (level)
            {
                case ComplexityLevel.Simple: return _settings.SimpleDays;
                case ComplexityLevel.Medium: return _settings.MediumDays;
                case ComplexityLevel.Complex: return _settings.ComplexDays;
                default: return _settings.RedesignDays;
            }
        }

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
