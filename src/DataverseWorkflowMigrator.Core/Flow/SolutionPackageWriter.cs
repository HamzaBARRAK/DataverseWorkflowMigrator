using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>Unmanaged solution that carries the generated flows.</summary>
    public sealed class SolutionSettings
    {
        public string UniqueName { get; set; } = "DWMConvertedFlows";
        public string DisplayName { get; set; } = "Converted flows (Dataverse Workflow Migrator)";
        public string Version { get; set; } = "1.0.0.0";
        public string PublisherUniqueName { get; set; } = "dwm";
        public string PublisherDisplayName { get; set; } = "Dataverse Workflow Migrator";

        /// <summary>Must start the connection reference logical name.</summary>
        public string PublisherPrefix { get; set; } = "dwm";

        public int OptionValuePrefix { get; set; } = 10724;
        public string ConnectionReferenceDisplayName { get; set; } = "Dataverse (Dataverse Workflow Migrator)";
    }

    /// <summary>
    /// "File mode" of the specification: an unmanaged solution zip, imported by the user. Nothing is written in the
    /// environment. Flows are delivered off (statecode 0) with a Dataverse connection reference that has no connection yet.
    /// </summary>
    /// <remarks>Layout copied from solutions exported by Dataverse; a real import is still to be tested on the reference environment.</remarks>
    public static class SolutionPackageWriter
    {
        private const int WorkflowComponent = 29;
        private static readonly Regex FileNameCleaner = new Regex(@"[^A-Za-z0-9]+", RegexOptions.CultureInvariant);

        public static void Write(Stream output, SolutionSettings solution, string connectionReferenceLogicalName, IReadOnlyList<GeneratedFlow> flows)
        {
            if (flows.Count == 0) throw new ArgumentException("At least one flow is required.", nameof(flows));
            if (!connectionReferenceLogicalName.StartsWith(solution.PublisherPrefix + "_", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The connection reference logical name must start with the publisher prefix \"" + solution.PublisherPrefix + "_\".", nameof(connectionReferenceLogicalName));
            if (flows.Select(f => f.FlowId).Distinct().Count() != flows.Count)
                throw new ArgumentException("The same workflow is converted twice.", nameof(flows));

            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                Xml(zip, "[Content_Types].xml", ContentTypes());
                Xml(zip, "solution.xml", Manifest(solution, flows));
                Xml(zip, "customizations.xml", Customizations(solution, connectionReferenceLogicalName, flows));
                foreach (var flow in flows)
                {
                    var entry = zip.CreateEntry("Workflows/" + JsonFileName(flow), CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                        writer.Write(flow.ClientData.ToString(Newtonsoft.Json.Formatting.None));
                }
            }
        }

        /// <summary>Name of the flow JSON inside the solution: letters and digits of the name, then the id in upper case.</summary>
        public static string JsonFileName(GeneratedFlow flow)
        {
            var name = FileNameCleaner.Replace(flow.Name, string.Empty);
            if (name.Length > 80) name = name.Substring(0, 80);
            return name + "-" + flow.FlowId.ToString("D").ToUpperInvariant() + ".json";
        }

        private static XDocument ContentTypes()
        {
            XNamespace ns = "http://schemas.openxmlformats.org/package/2006/content-types";
            return new XDocument(new XElement(ns + "Types",
                new XElement(ns + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/octet-stream")),
                new XElement(ns + "Default", new XAttribute("Extension", "json"), new XAttribute("ContentType", "application/octet-stream"))));
        }

        private static XDocument Manifest(SolutionSettings solution, IEnumerable<GeneratedFlow> flows)
        {
            XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
            return new XDocument(new XElement("ImportExportXml",
                new XAttribute("version", "9.2.0.0"),
                new XAttribute("SolutionPackageVersion", "9.2"),
                new XAttribute("languagecode", "1033"),
                new XAttribute("generatedBy", "CrmLive"),
                new XAttribute(XNamespace.Xmlns + "xsi", xsi.NamespaceName),
                new XElement("SolutionManifest",
                    new XElement("UniqueName", solution.UniqueName),
                    LocalizedNames(solution.DisplayName),
                    new XElement("Descriptions"),
                    new XElement("Version", solution.Version),
                    new XElement("Managed", "0"),
                    new XElement("Publisher",
                        new XElement("UniqueName", solution.PublisherUniqueName),
                        LocalizedNames(solution.PublisherDisplayName),
                        new XElement("Descriptions"),
                        new XElement("EMailAddress", new XAttribute(xsi + "nil", "true")),
                        new XElement("SupportingWebsiteUrl", new XAttribute(xsi + "nil", "true")),
                        new XElement("CustomizationPrefix", solution.PublisherPrefix),
                        new XElement("CustomizationOptionValuePrefix", solution.OptionValuePrefix.ToString(CultureInfo.InvariantCulture)),
                        new XElement("Addresses")),
                    new XElement("RootComponents",
                        flows.Select(f => new XElement("RootComponent",
                            new XAttribute("type", WorkflowComponent.ToString(CultureInfo.InvariantCulture)),
                            new XAttribute("id", "{" + f.FlowId.ToString("D") + "}"),
                            new XAttribute("behavior", "0")))),
                    new XElement("MissingDependencies"))));
        }

        private static XDocument Customizations(SolutionSettings solution, string connectionReference, IEnumerable<GeneratedFlow> flows)
        {
            return new XDocument(new XElement("ImportExportXml",
                new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
                new XAttribute("OrganizationVersion", "9.2.0.0"),
                new XAttribute("OrganizationSchemaType", "Standard"),
                new XElement("Entities"),
                new XElement("Roles"),
                new XElement("Workflows", flows.Select(f => new XElement("Workflow",
                    new XAttribute("WorkflowId", "{" + f.FlowId.ToString("D") + "}"),
                    new XAttribute("Name", f.Name),
                    new XAttribute("Description", f.Description),
                    new XElement("JsonFileName", "/Workflows/" + JsonFileName(f)),
                    new XElement("Type", "1"),
                    new XElement("Subprocess", "0"),
                    new XElement("Category", "5"),
                    new XElement("Mode", "0"),
                    new XElement("Scope", "4"),
                    new XElement("OnDemand", "0"),
                    new XElement("TriggerOnCreate", "0"),
                    new XElement("TriggerOnDelete", "0"),
                    new XElement("AsyncAutodelete", "0"),
                    new XElement("SyncWorkflowLogOnFailure", "0"),
                    new XElement("StateCode", "0"),
                    new XElement("StatusCode", "1"),
                    new XElement("RunAs", "1"),
                    new XElement("IsTransacted", "1"),
                    new XElement("IntroducedVersion", solution.Version),
                    new XElement("IsCustomizable", "1"),
                    new XElement("BusinessProcessType", "0"),
                    new XElement("IsCustomProcessingStepAllowedForOtherPublishers", "1"),
                    new XElement("PrimaryEntity", "none"),
                    LocalizedNames(f.Name)))),
                new XElement("FieldSecurityProfiles"),
                new XElement("Templates"),
                new XElement("EntityMaps"),
                new XElement("EntityRelationships"),
                new XElement("OrganizationSettings"),
                new XElement("optionsets"),
                new XElement("CustomControls"),
                new XElement("EntityDataProviders"),
                new XElement("connectionreferences",
                    new XElement("connectionreference",
                        new XAttribute("connectionreferencelogicalname", connectionReference),
                        new XElement("connectionreferencedisplayname", solution.ConnectionReferenceDisplayName),
                        new XElement("connectorid", FlowGenerator.ConnectorApiId),
                        new XElement("iscustomizable", "1"),
                        new XElement("promptingbehavior", "0"),
                        new XElement("statecode", "0"),
                        new XElement("statuscode", "1"))),
                new XElement("Languages", new XElement("Language", "1033"))));
        }

        private static XElement LocalizedNames(string name) =>
            new XElement("LocalizedNames", new XElement("LocalizedName", new XAttribute("description", name), new XAttribute("languagecode", "1033")));

        private static void Xml(ZipArchive zip, string path, XDocument document)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (var stream = entry.Open())
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                document.Save(writer);
        }
    }
}
