using System;
using System.Collections.Generic;
using System.Threading;

namespace DataverseWorkflowMigrator.Core.Abstractions
{
    /// <summary>A solution that can filter the workflows.</summary>
    public sealed class SolutionInfo
    {
        public SolutionInfo(Guid id, string uniqueName, string friendlyName, bool isManaged)
        {
            Id = id;
            UniqueName = uniqueName;
            FriendlyName = friendlyName;
            IsManaged = isManaged;
        }

        public Guid Id { get; }
        public string UniqueName { get; }
        public string FriendlyName { get; }
        public bool IsManaged { get; }

        public override string ToString() => FriendlyName + " (" + UniqueName + ")";
    }

    /// <summary>Which workflows to read.</summary>
    public sealed class WorkflowQuery
    {
        /// <summary>Only the workflows of this solution; null for all.</summary>
        public Guid? SolutionId { get; set; }

        public bool IncludeDeactivated { get; set; } = true;

        /// <summary>Only workflows whose name starts with this text (used by the corpus export: "WMREF-").</summary>
        public string? NamePrefix { get; set; }

        /// <summary>Only these workflow definitions (child workflows of a conversion); null for all.</summary>
        public IReadOnlyCollection<Guid>? Ids { get; set; }
    }

    /// <summary>
    /// Read-only access to the classic workflows of an environment. Implemented in DataverseWorkflowMigrator.Dataverse;
    /// the core never sees the Dataverse SDK.
    /// </summary>
    public interface IWorkflowSource
    {
        /// <summary>Classic workflow definitions (category 0, type 1) with their XAML.</summary>
        IReadOnlyList<WorkflowDefinition> GetWorkflows(WorkflowQuery query, CancellationToken cancellationToken);

        /// <summary>Execution history by workflow definition id. Definitions without any system job are absent.</summary>
        IReadOnlyDictionary<Guid, ExecutionStatistics> GetExecutionStatistics(IReadOnlyCollection<Guid> workflowIds, CancellationToken cancellationToken);

        IReadOnlyList<SolutionInfo> GetSolutions(CancellationToken cancellationToken);

        /// <summary>Cloud flows (category 5) among these ids: used to show which workflows already have a converted flow.</summary>
        IReadOnlyDictionary<Guid, CloudFlowInfo> GetCloudFlows(IReadOnlyCollection<Guid> flowIds, CancellationToken cancellationToken);
    }

    /// <summary>A cloud flow found in the environment.</summary>
    public sealed class CloudFlowInfo
    {
        public CloudFlowInfo(Guid id, string name, bool isOn)
        {
            Id = id;
            Name = name;
            IsOn = isOn;
        }

        public Guid Id { get; }
        public string Name { get; }

        /// <summary>The flow is turned on (statecode 1).</summary>
        public bool IsOn { get; }

        public override string ToString() => Name;
    }
}
