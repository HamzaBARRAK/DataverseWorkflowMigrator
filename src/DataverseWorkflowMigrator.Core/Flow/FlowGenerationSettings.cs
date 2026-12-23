using System;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using DataverseWorkflowMigrator.Core.Gaps;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>Values of <c>subscriptionRequest/runas</c> of the Dataverse trigger.</summary>
    public enum FlowRunAs
    {
        TriggeringUser = 1,
        RecordOwner = 2,
        FlowOwner = 3,
    }

    public sealed class FlowGenerationSettings
    {
        /// <summary>Prefix of the generated flow names (specification: "[DWM] ", adjustable).</summary>
        public string NamePrefix { get; set; } = "[DWM] ";

        /// <summary>Connection reference of the Dataverse connector used by every generated flow.</summary>
        public string ConnectionReferenceLogicalName { get; set; } = "dwm_sharedcommondataserviceforapps";

        /// <summary>Null: the closest to the workflow (owner → flow owner, calling user → triggering user).</summary>
        public FlowRunAs? RunAs { get; set; }

        /// <summary>Wait conditions become a loop that reads the row again every this many minutes.</summary>
        public int WaitPollingMinutes { get; set; } = 60;

        /// <summary>Prefix of the Custom APIs that replace custom workflow activities (usually the publisher prefix).</summary>
        public string CustomApiPrefix { get; set; } = "dwm";

        /// <summary>Language of the gap report and of the notes written in the flow: "en" (default) or "fr".</summary>
        public string Language { get; set; } = "en";

        /// <summary>Time written in the conversion trace (<see cref="ConversionTrace"/>); null: the time of the generation.</summary>
        public DateTime? ConvertedOn { get; set; }

        public FlowRunAs EffectiveRunAs(WorkflowRunAs workflowRunAs) =>
            RunAs ?? (workflowRunAs == WorkflowRunAs.CallingUser ? FlowRunAs.TriggeringUser : FlowRunAs.FlowOwner);
    }

    /// <summary>How one flow of a conversion is built: as the flow of its workflow, or as a child flow called by another one.</summary>
    public sealed class FlowBuildOptions
    {
        /// <summary>Generate a manual trigger even for an automatic workflow: the flow is called by "Run a Child Flow".</summary>
        public bool AsChildFlow { get; set; }

        /// <summary>Flow ids of the child workflows generated in the same solution, by workflow id.</summary>
        public System.Collections.Generic.IReadOnlyDictionary<Guid, Guid>? ChildFlowIds { get; set; }
    }

    /// <summary>A cloud flow generated from a classic workflow, with its gap report.</summary>
    public sealed class GeneratedFlow
    {
        public GeneratedFlow(Guid flowId, string name, string description, JObject clientData, GapReport gaps, WorkflowModel source)
        {
            FlowId = flowId;
            Name = name;
            Description = description;
            ClientData = clientData;
            Gaps = gaps;
            Source = source;
        }

        /// <summary>Derived from the workflow id: generating the same workflow again gives the same flow id.</summary>
        public Guid FlowId { get; }

        public string Name { get; }
        public string Description { get; }

        /// <summary>Content of the <c>clientdata</c> column (properties.definition holds the Logic Apps definition).</summary>
        public JObject ClientData { get; }

        public GapReport Gaps { get; }
        public WorkflowModel Source { get; }

        public JObject Definition => (JObject)ClientData["properties"]!["definition"]!;

        /// <summary>A stable id computed from a name (UUID version 5 layout, SHA-1).</summary>
        public static Guid StableId(string name)
        {
            byte[] hash;
            using (var sha1 = SHA1.Create())
                hash = sha1.ComputeHash(Encoding.UTF8.GetBytes("DataverseWorkflowMigrator/" + name));
            var bytes = new byte[16];
            Array.Copy(hash, bytes, 16);
            bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            // Guid(byte[]) reads the first three groups little-endian: swap them to keep the RFC byte order readable.
            Array.Reverse(bytes, 0, 4);
            Array.Reverse(bytes, 4, 2);
            Array.Reverse(bytes, 6, 2);
            return new Guid(bytes);
        }
    }
}
