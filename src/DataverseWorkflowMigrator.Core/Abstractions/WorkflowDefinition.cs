using System;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Abstractions
{
    /// <summary>A row of the Dataverse <c>workflow</c> table (definition), as plain data: no SDK type.</summary>
    public sealed class WorkflowDefinition
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? UniqueName { get; set; }
        public string? Description { get; set; }
        public string PrimaryEntity { get; set; } = string.Empty;
        public WorkflowCategory Category { get; set; }
        public WorkflowMode Mode { get; set; }
        public WorkflowScope Scope { get; set; } = WorkflowScope.User;
        public WorkflowRunAs RunAs { get; set; }
        public WorkflowTrigger Trigger { get; set; } = new WorkflowTrigger(false, false, false);

        /// <summary>statecode = 1 (Activated).</summary>
        public bool IsActivated { get; set; }

        public bool IsManaged { get; set; }

        /// <summary><c>asyncautodelete</c>: successful system jobs are deleted, so the execution history is incomplete.</summary>
        public bool DeletesCompletedJobs { get; set; }

        public string? OwnerName { get; set; }
        public DateTime? ModifiedOn { get; set; }
        public string? Xaml { get; set; }
    }
}
