using System;
using DataverseWorkflowMigrator.Core.Abstractions;
using Microsoft.Xrm.Sdk;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Dataverse
{
    /// <summary>Turns a <c>workflow</c> row into the plain <see cref="WorkflowDefinition"/> of the core.</summary>
    public static class WorkflowMapper
    {
        /// <summary>Columns read for each workflow definition.</summary>
        public static readonly string[] Columns =
        {
            "name", "uniquename", "description", "primaryentity", "category", "mode", "scope", "runas",
            "triggeroncreate", "triggerondelete", "triggeronupdateattributelist", "ondemand", "subprocess",
            "createstage", "updatestage", "deletestage", "statecode", "ismanaged", "asyncautodelete",
            "ownerid", "modifiedon", "xaml",
        };

        public static WorkflowDefinition ToDefinition(Entity row)
        {
            return new WorkflowDefinition
            {
                Id = row.Id,
                Name = row.GetAttributeValue<string>("name") ?? string.Empty,
                UniqueName = row.GetAttributeValue<string>("uniquename"),
                Description = row.GetAttributeValue<string>("description"),
                PrimaryEntity = (row.GetAttributeValue<string>("primaryentity") ?? string.Empty).ToLowerInvariant(),
                Category = (WorkflowCategory)Option(row, "category", 0),
                Mode = (WorkflowMode)Option(row, "mode", 0),
                Scope = Enum.IsDefined(typeof(WorkflowScope), Option(row, "scope", 1)) ? (WorkflowScope)Option(row, "scope", 1) : WorkflowScope.User,
                RunAs = (WorkflowRunAs)Option(row, "runas", 0),
                Trigger = WorkflowTrigger.FromColumns(
                    row.GetAttributeValue<bool>("triggeroncreate"),
                    row.GetAttributeValue<bool>("triggerondelete"),
                    row.GetAttributeValue<string>("triggeronupdateattributelist"),
                    row.GetAttributeValue<bool>("ondemand"),
                    row.GetAttributeValue<bool>("subprocess"),
                    OptionOrNull(row, "createstage"),
                    OptionOrNull(row, "updatestage"),
                    OptionOrNull(row, "deletestage")),
                IsActivated = Option(row, "statecode", 0) == 1,
                IsManaged = row.GetAttributeValue<bool>("ismanaged"),
                DeletesCompletedJobs = row.GetAttributeValue<bool>("asyncautodelete"),
                OwnerName = row.GetAttributeValue<EntityReference>("ownerid")?.Name,
                ModifiedOn = row.GetAttributeValue<DateTime?>("modifiedon")?.ToLocalTime(),
                Xaml = row.GetAttributeValue<string>("xaml"),
            };
        }

        private static int Option(Entity row, string attribute, int fallback) => OptionOrNull(row, attribute) ?? fallback;

        /// <summary>Choice columns come back as OptionSetValue; a few (stages) may also come back as plain integers.</summary>
        private static int? OptionOrNull(Entity row, string attribute)
        {
            if (!row.Attributes.TryGetValue(attribute, out var value) || value == null) return null;
            switch (value)
            {
                case OptionSetValue option: return option.Value;
                case int number: return number;
                default: return null;
            }
        }
    }
}
