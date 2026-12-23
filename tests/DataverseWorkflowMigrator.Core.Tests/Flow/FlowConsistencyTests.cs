using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using Newtonsoft.Json.Linq;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Flow
{
    /// <summary>
    /// Structural rules of a Logic Apps definition, checked on the flows generated from every XAML file of the corpus: what the
    /// designer or the import would refuse, or what would make a step disappear.
    /// </summary>
    public class FlowConsistencyTests
    {
        private static readonly Regex ActionReference = new Regex(@"\b(?:outputs|body|actions|result)\('(?<name>[^']+)'\)", RegexOptions.CultureInvariant);

        public static IEnumerable<object[]> CorpusFiles() =>
            new[] { "synthetic", "reference" }
                .SelectMany(folder => Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "corpus", folder), "*.xaml").Select(f => new object[] { folder + "/" + Path.GetFileName(f) }));

        [Theory]
        [MemberData(nameof(CorpusFiles))]
        public void Generated_flow_is_consistent(string file)
        {
            var definition = TestData.Definition("Consistency " + file, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "corpus", file)));
            var model = AuditService.BuildModel(definition);
            var flow = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(model);

            var scopes = new List<(string Path, JObject Actions)>();
            Collect((JObject)flow.Definition["actions"]!, "root", scopes);
            var names = scopes.SelectMany(s => s.Actions.Properties().Select(p => p.Name)).ToList();

            // Action names are unique in the whole definition.
            Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());

            foreach (var (path, actions) in scopes)
            {
                // Actions of a scope run one after the other: one first action, every other one after a sibling.
                Assert.True(actions.Count == 0 || actions.Properties().Count(p => Empty(p.Value["runAfter"])) == 1, path + ": not one chain");
                foreach (var action in actions.Properties())
                {
                    if (action.Value["runAfter"] is JObject runAfter)
                        foreach (var previous in runAfter.Properties())
                            Assert.True(actions[previous.Name] != null, path + "/" + action.Name + " runs after " + previous.Name + ", not in its scope");
                }
            }

            // Every expression reads an action that exists.
            foreach (var value in flow.Definition.Descendants().OfType<JValue>().Select(v => v.Value as string ?? string.Empty))
                foreach (Match match in ActionReference.Matches(value))
                    Assert.True(names.Contains(match.Groups["name"].Value), "Expression reads a missing action: " + match.Value);

            // No step of the workflow is left out of the gap report.
            var reported = new HashSet<string>(flow.Gaps.Steps.Select(s => s.StepId), StringComparer.Ordinal);
            Assert.All(model.AllSteps, step => Assert.True(reported.Contains(step.Id), step.Id + " is not in the gap report"));
        }

        private static bool Empty(JToken? runAfter) => runAfter == null || runAfter is JObject o && o.Count == 0;

        private static void Collect(JObject actions, string path, List<(string, JObject)> scopes)
        {
            scopes.Add((path, actions));
            foreach (var action in actions.Properties())
            {
                if (action.Value["actions"] is JObject inner) Collect(inner, path + "/" + action.Name, scopes);
                if (action.Value["else"]?["actions"] is JObject @else) Collect(@else, path + "/" + action.Name + "/else", scopes);
                if (action.Value["cases"] is JObject cases)
                    foreach (var @case in cases.Properties())
                        if (@case.Value["actions"] is JObject caseActions) Collect(caseActions, path + "/" + action.Name + "/" + @case.Name, scopes);
                if (action.Value["default"]?["actions"] is JObject @default) Collect(@default, path + "/" + action.Name + "/default", scopes);
            }
        }
    }
}
