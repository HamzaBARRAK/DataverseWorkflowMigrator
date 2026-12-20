using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.Core.Gaps;
using DataverseWorkflowMigrator.Dataverse;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DwmLab
{
    /// <summary>
    /// Developer tool run against a test environment.
    /// <c>scan &lt;url&gt;</c> is read-only: it reads every classic workflow, runs the parser, the audit and the flow
    /// generator on it, and writes the XAML and a report under corpus/.local (never committed).
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var command = args.Length > 0 ? args[0] : string.Empty;
            if (command != "scan" && command != "setup" && command != "convert" && command != "jobs" && command != "probe" && command != "templates")
            {
                Console.WriteLine("Usage: DwmLab scan [environment url] [user name]   read-only analysis of every classic workflow");
                Console.WriteLine("       DwmLab setup                                 TEST environment: WMREF workflows and sample accounts");
                Console.WriteLine("       DwmLab convert <name prefix>                 TEST environment: convert one workflow and import the zip");
                Console.WriteLine("The url and user name are kept in dwmlab.connection.json (never committed) for the next runs.");
                return 1;
            }

            var settings = ConnectionSettings.Load(RepositoryRoot());
            if (command == "scan" && args.Length > 1) settings.Url = args[1];
            if (command == "scan" && args.Length > 2) settings.UserName = args[2];
            if (string.IsNullOrEmpty(settings.Url))
            {
                Console.WriteLine("No environment url: pass it once, it is kept for the next runs.");
                return 1;
            }
            settings.Save(RepositoryRoot());

            using var client = Connect(settings);
            switch (command)
            {
                case "setup":
                    ReferenceSetup.Setup(client);
                    break;
                case "probe":
                    ReferenceSetup.ProbeAll(client);
                    break;
                case "templates":
                    ReferenceSetup.Templates(client);
                    break;
                case "jobs":
                    ReferenceSetup.Jobs(client);
                    break;
                case "convert":
                    ReferenceSetup.Convert(client, args.Length > 1 ? args[1] : "WMREF-01", Path.Combine(RepositoryRoot(), "corpus", ".local", "converted"));
                    break;
                default:
                    Scan(client, Path.Combine(RepositoryRoot(), "corpus", ".local", "scan"));
                    break;
            }
            return 0;
        }

        private static ServiceClient Connect(ConnectionSettings settings)
        {
            // Interactive sign-in with the public sample application id. The token is cached outside the repository, and the
            // user name lets the next runs reuse it silently instead of asking again.
            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DwmLab", "tokens");
            var connectionString = "AuthType=OAuth;Url=" + settings.Url
                + (string.IsNullOrEmpty(settings.UserName) ? string.Empty : ";Username=" + settings.UserName)
                + ";AppId=51f81489-12ee-4a9e-aaae-a2591f45987d;RedirectUri=http://localhost;LoginPrompt=Auto;TokenCacheStorePath=" + cache;
            var client = new ServiceClient(connectionString);
            if (!client.IsReady) throw new InvalidOperationException("Connection failed: " + client.LastError, client.LastException);
            Console.WriteLine("Connected to " + client.ConnectedOrgFriendlyName + " (" + client.ConnectedOrgVersion + ")");
            return client;
        }

        private static void Scan(ServiceClient client, string output)
        {
            var ct = CancellationToken.None;
            Directory.CreateDirectory(output);
            var source = new DataverseWorkflowSource(client);
            var metadata = new DataverseMetadataSource(client);
            var audit = new AuditService(source, new ScoreSettings());

            var report = audit.Run(new WorkflowQuery { IncludeDeactivated = true }, loadStatistics: true, Console.WriteLine, ct);
            Console.WriteLine(report.Workflows.Count + " classic workflows read.");

            var text = new StringBuilder();
            var elements = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var unknownActivities = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var notConverted = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var generator = new FlowGenerator(metadata, new FlowGenerationSettings());

            foreach (var row in report.Workflows)
            {
                var definition = row.Definition;
                File.WriteAllText(Path.Combine(output, FileName(definition) + ".xaml"), definition.Xaml ?? string.Empty);
                CountElements(definition.Xaml, elements);

                var model = AuditService.BuildModel(definition);
                text.AppendLine("## " + definition.Name + " (" + definition.PrimaryEntity + ", " + definition.Mode + ", " + (definition.IsManaged ? "managed" : "unmanaged") + ")");
                text.AppendLine("- Trigger: " + definition.Trigger + "; level " + row.Complexity.Level + ", score " + row.Complexity.Score + "; target " + row.Target);
                var stats = row.Statistics;
                text.AppendLine("- History: " + (stats == null ? "none" : stats.Runs30Days + " runs/30 d, " + stats.Failures30Days + " failed, " + stats.Runs90Days + " runs/90 d, last " + stats.LastRun));
                if (model.ParseError != null) text.AppendLine("- PARSE ERROR: " + model.ParseError);
                if (row.ConvertedFlow != null) text.AppendLine("- Converted flow: " + row.ConvertedFlow.Name + (row.ConvertedFlow.IsOn ? " (on)" : " (off)"));

                foreach (var step in model.AllSteps)
                {
                    text.AppendLine("  - " + step.Id + " [" + step.Kind + "] " + step.Summary);
                    if (step is Xrm.Workflow.Core.Model.UnknownStep unknown) Increment(unknownActivities, unknown.Activity);
                }

                if (row.CanConvert)
                {
                    try
                    {
                        var flow = generator.Generate(model);
                        File.WriteAllText(Path.Combine(output, FileName(definition) + ".flow.json"), flow.ClientData.ToString());
                        File.WriteAllText(Path.Combine(output, FileName(definition) + ".gaps.md"), GapReportWriter.ToMarkdown(flow.Gaps));
                        text.AppendLine("- Flow: " + flow.Gaps.Converted + " converted, " + flow.Gaps.Partial + " partial, " + flow.Gaps.NotConverted + " not converted");
                        foreach (var gap in flow.Gaps.Steps.Where(s => s.Support != StepSupport.Automatic))
                            Increment(notConverted, gap.Kind + ": " + gap.Reason);
                    }
                    catch (Exception ex)
                    {
                        text.AppendLine("- GENERATOR EXCEPTION: " + ex);
                    }
                }
                else
                {
                    text.AppendLine("- Not converted: " + row.ConversionBlocker);
                }
                text.AppendLine();
            }

            var summary = new StringBuilder();
            summary.AppendLine("# Scan of " + client.ConnectedOrgFriendlyName + " (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            summary.AppendLine();
            summary.AppendLine(report.Workflows.Count + " workflows; parse errors: " + report.Workflows.Count(w => AuditService.BuildModel(w.Definition).ParseError != null));
            summary.AppendLine();
            summary.AppendLine("## Unknown activities");
            foreach (var pair in unknownActivities) summary.AppendLine("- " + pair.Key + " × " + pair.Value);
            summary.AppendLine();
            summary.AppendLine("## Steps not fully converted");
            foreach (var pair in notConverted.OrderByDescending(p => p.Value)) summary.AppendLine("- " + pair.Key + " × " + pair.Value);
            summary.AppendLine();
            summary.AppendLine("## XAML elements");
            foreach (var pair in elements) summary.AppendLine("- " + pair.Key + " × " + pair.Value);
            summary.AppendLine();
            summary.Append(text);

            var path = Path.Combine(output, "scan-report.md");
            File.WriteAllText(path, summary.ToString());
            Console.WriteLine("Report: " + path);
        }

        /// <summary>Counts element names, and the class of each ActivityReference, across a XAML document.</summary>
        private static void CountElements(string? xaml, IDictionary<string, int> counts)
        {
            if (string.IsNullOrEmpty(xaml)) return;
            XDocument document;
            try { document = XDocument.Parse(xaml); }
            catch (Exception) { return; }
            foreach (var element in document.Descendants())
            {
                var name = element.Name.LocalName;
                if (name == "ActivityReference")
                {
                    var type = (string?)element.Attribute("AssemblyQualifiedName") ?? string.Empty;
                    name += " " + type.Split(',')[0];
                }
                Increment(counts, name);
            }
        }

        private static void Increment(IDictionary<string, int> counts, string key) => counts[key] = counts.TryGetValue(key, out var n) ? n + 1 : 1;

        private static string FileName(WorkflowDefinition definition)
        {
            var name = new string(definition.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            return (name.Length > 60 ? name.Substring(0, 60) : name) + " " + definition.Id.ToString("N").Substring(0, 8);
        }

        private static string RepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "DataverseWorkflowMigrator.sln"))) directory = directory.Parent;
            return directory?.FullName ?? Directory.GetCurrentDirectory();
        }
    }
}
