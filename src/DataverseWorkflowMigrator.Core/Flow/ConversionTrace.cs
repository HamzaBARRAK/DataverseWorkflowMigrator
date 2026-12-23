using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>
    /// Trace of a conversion, written in every generated flow so that other tools can link the flow to its classic workflow.
    /// It is kept in the metadata of the trigger (<c>properties.definition.triggers.&lt;trigger&gt;.metadata.dwm</c>), which
    /// the Power Automate designer keeps when the flow is saved, unlike the metadata of the definition itself; and, as a
    /// fallback, on the last line of the flow description. Only technical ids, never a name or a value of the environment.
    /// </summary>
    public sealed class ConversionTrace
    {
        /// <summary>Key of the trace in the metadata of the trigger.</summary>
        public const string MetadataKey = "dwm";

        /// <summary>Start of the last line of the description, in a fixed format that is never translated.</summary>
        public const string DescriptionPrefix = "dwm:";

        /// <summary>The flow of the workflow itself.</summary>
        public const string FlowRole = "flow";

        /// <summary>The copy of an automatic workflow generated to be called by a parent flow ("Run a Child Flow").</summary>
        public const string ChildFlowRole = "childFlow";

        public ConversionTrace(Guid sourceWorkflowId, string role, string migratorVersion, DateTime convertedOn)
        {
            SourceWorkflowId = sourceWorkflowId;
            Role = role;
            MigratorVersion = migratorVersion;
            ConvertedOn = DateTime.SpecifyKind(convertedOn.ToUniversalTime(), DateTimeKind.Utc);
        }

        /// <summary>Id of the classic workflow converted.</summary>
        public Guid SourceWorkflowId { get; }

        /// <summary><see cref="FlowRole"/> or <see cref="ChildFlowRole"/>: one flow per workflow and role.</summary>
        public string Role { get; }

        /// <summary>Version of Dataverse Workflow Migrator that generated the flow.</summary>
        public string MigratorVersion { get; }

        /// <summary>Time of the conversion, in UTC.</summary>
        public DateTime ConvertedOn { get; }

        /// <summary>Version of this assembly, written in the traces it generates.</summary>
        public static string CurrentVersion => typeof(ConversionTrace).Assembly.GetName().Version!.ToString();

        /// <summary>
        /// The flow id of a workflow and role, as the generator computes it. A flow whose id differs from it is a copy made
        /// after the conversion ("Save as"), even when it carries the same trace. Frozen contract, documented in the README
        /// ("Stable flow id"): SHA-1 of the UTF-8 text <c>DataverseWorkflowMigrator/&lt;workflow id&gt;</c> (lower case, with
        /// hyphens), followed by <c>/child-flow</c> for <see cref="ChildFlowRole"/>; the first 16 bytes, with the version and
        /// variant bits of a UUID version 5, in the byte order of RFC 4122.
        /// </summary>
        public static Guid ExpectedFlowId(Guid sourceWorkflowId, string role) =>
            FlowBundle.FlowId(sourceWorkflowId, string.Equals(role, ChildFlowRole, StringComparison.Ordinal));

        /// <summary>The trace as written in the metadata of the trigger. The unique name of the workflow is always null.</summary>
        public JObject ToJson() => new JObject
        {
            ["sourceWorkflowId"] = SourceWorkflowId.ToString("D"),
            ["sourceWorkflowUniqueName"] = null,
            ["migratorVersion"] = MigratorVersion,
            ["convertedOn"] = ConvertedOn.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["role"] = Role,
        };

        /// <summary>The last line of the description: <c>dwm:source=&lt;id&gt;;role=&lt;role&gt;;version=&lt;version&gt;</c>.</summary>
        public string DescriptionLine => DescriptionPrefix + "source=" + SourceWorkflowId.ToString("D") + ";role=" + Role + ";version=" + MigratorVersion;

        /// <summary>
        /// The trace of a flow: from the metadata of its trigger, else from the last line of its description (which gives no
        /// date). Null when the flow has neither.
        /// </summary>
        public static ConversionTrace? Read(JObject? clientData, string? description)
        {
            var triggers = clientData?["properties"]?["definition"]?["triggers"] as JObject;
            foreach (var trigger in triggers?.Properties() ?? Enumerable.Empty<JProperty>())
            {
                if (!(trigger.Value["metadata"]?[MetadataKey] is JObject trace)) continue;
                if (!Guid.TryParse((string?)trace["sourceWorkflowId"], out var id)) continue;
                var convertedOn = DateTime.TryParse((string?)trace["convertedOn"], CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date) ? date : DateTime.MinValue;
                return new ConversionTrace(id, (string?)trace["role"] ?? FlowRole, (string?)trace["migratorVersion"] ?? string.Empty, convertedOn);
            }

            var last = (description ?? string.Empty).Replace("\r\n", "\n").Split('\n').Last().Trim();
            if (!last.StartsWith(DescriptionPrefix, StringComparison.Ordinal)) return null;
            var parts = last.Substring(DescriptionPrefix.Length).Split(';')
                .Select(p => p.Split(new[] { '=' }, 2))
                .Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
            return parts.TryGetValue("source", out var source) && Guid.TryParse(source, out var workflowId)
                ? new ConversionTrace(workflowId, parts.TryGetValue("role", out var role) ? role : FlowRole, parts.TryGetValue("version", out var version) ? version : string.Empty, DateTime.MinValue)
                : null;
        }
    }
}
