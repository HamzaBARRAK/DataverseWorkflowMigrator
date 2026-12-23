using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Tests
{
    internal static class TestData
    {
        public static string Synthetic(string fileName) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "corpus", "synthetic", fileName));

        public static string Reference(string fileName) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "corpus", "reference", fileName));

        public static WorkflowDefinition Definition(
            string name,
            string? xaml,
            WorkflowMode mode = WorkflowMode.Background,
            WorkflowTrigger? trigger = null,
            string entity = "account")
        {
            return new WorkflowDefinition
            {
                Id = Guid.NewGuid(),
                Name = name,
                PrimaryEntity = entity,
                Category = WorkflowCategory.Workflow,
                Mode = mode,
                Scope = WorkflowScope.Organization,
                Trigger = trigger ?? WorkflowTrigger.FromColumns(true, false, null),
                IsActivated = true,
                Xaml = xaml,
                ModifiedOn = new DateTime(2026, 12, 1, 10, 30, 0),
                OwnerName = "Synthetic owner",
            };
        }
    }

    /// <summary>In-memory <see cref="IWorkflowSource"/>.</summary>
    internal sealed class FakeWorkflowSource : IWorkflowSource
    {
        public List<WorkflowDefinition> Workflows { get; } = new List<WorkflowDefinition>();
        public Dictionary<Guid, ExecutionStatistics> Statistics { get; } = new Dictionary<Guid, ExecutionStatistics>();

        public IReadOnlyList<WorkflowDefinition> GetWorkflows(WorkflowQuery query, CancellationToken cancellationToken) =>
            Workflows.Where(w => (query.NamePrefix == null || w.Name.StartsWith(query.NamePrefix, StringComparison.Ordinal)) && (query.Ids == null || query.Ids.Contains(w.Id))).ToList();

        public IReadOnlyDictionary<Guid, ExecutionStatistics> GetExecutionStatistics(IReadOnlyCollection<Guid> workflowIds, CancellationToken cancellationToken) =>
            Statistics;

        public IReadOnlyList<SolutionInfo> GetSolutions(CancellationToken cancellationToken) => new List<SolutionInfo>();

        public Dictionary<Guid, CloudFlowInfo> Flows { get; } = new Dictionary<Guid, CloudFlowInfo>();

        public IReadOnlyDictionary<Guid, CloudFlowInfo> GetCloudFlows(IReadOnlyCollection<Guid> flowIds, CancellationToken cancellationToken) =>
            Flows.Where(f => flowIds.Contains(f.Key)).ToDictionary(f => f.Key, f => f.Value);
    }
}
