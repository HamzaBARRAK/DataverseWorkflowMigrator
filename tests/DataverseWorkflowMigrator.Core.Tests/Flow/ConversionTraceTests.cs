using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using Newtonsoft.Json.Linq;
using Xrm.Workflow.Core.Model;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Flow
{
    /// <summary>
    /// The trace written in every generated flow: in the metadata of the trigger, which the Power Automate designer keeps (checked
    /// by saving a converted flow in the designer of a development environment, then exporting and importing its solution), and
    /// on the last line of the description.
    /// </summary>
    public class ConversionTraceTests
    {
        private static readonly Guid WorkflowId = Guid.Parse("33333333-3333-4333-8333-333333333333");
        private static readonly DateTime ConvertedOn = new DateTime(2026, 12, 24, 9, 30, 15, DateTimeKind.Utc);

        private static GeneratedFlow Generate(string file = "syn-01-update-create.xaml", DateTime? convertedOn = null, string language = "en")
        {
            var definition = TestData.Definition("Account review for Contoso", TestData.Synthetic(file));
            definition.Id = WorkflowId;
            var settings = new FlowGenerationSettings { ConvertedOn = convertedOn ?? ConvertedOn, Language = language };
            return new FlowGenerator(new FakeMetadataSource(), settings).Generate(AuditService.BuildModel(definition));
        }

        private static JObject Trace(GeneratedFlow flow) =>
            (JObject)((JObject)flow.Definition["triggers"]!).Properties().Single().Value["metadata"]!["dwm"]!;

        [Fact]
        public void Trace_is_in_the_metadata_of_the_trigger_with_technical_ids_only()
        {
            var flow = Generate();

            var trace = Trace(flow);
            Assert.Equal(new[] { "sourceWorkflowId", "sourceWorkflowUniqueName", "migratorVersion", "convertedOn", "role" }, trace.Properties().Select(p => p.Name));
            Assert.Equal(WorkflowId.ToString("D"), (string?)trace["sourceWorkflowId"]);
            Assert.Equal(JTokenType.Null, trace["sourceWorkflowUniqueName"]!.Type);
            Assert.Equal(ConversionTrace.CurrentVersion, (string?)trace["migratorVersion"]);
            Assert.Equal("2026-12-24T09:30:15Z", trace["convertedOn"]!.ToString());
            Assert.Equal("flow", (string?)trace["role"]);

            // No name or value of the environment: the workflow name is in the readable description, never in the trace.
            Assert.DoesNotContain("Contoso", trace.ToString());
            Assert.DoesNotContain("Contoso", flow.Description.Split('\n').Last());
            // Not in the metadata of the definition, which the designer drops.
            Assert.Null(flow.Definition["metadata"]);
        }

        [Fact]
        public void Last_line_of_the_description_has_a_fixed_format_never_translated()
        {
            foreach (var language in new[] { "en", "fr" })
            {
                var lines = Generate(language: language).Description.Split('\n');

                Assert.Equal(2, lines.Length);
                Assert.StartsWith("Converted from the classic workflow", lines[0]);
                Assert.Equal("dwm:source=" + WorkflowId.ToString("D") + ";role=flow;version=" + ConversionTrace.CurrentVersion, lines[1]);
            }
        }

        [Fact]
        public void Reconversion_keeps_the_flow_id_and_updates_the_trace()
        {
            var first = Generate();
            var again = Generate(convertedOn: ConvertedOn.AddDays(3));

            Assert.Equal(first.FlowId, again.FlowId);
            Assert.Equal(ConversionTrace.ExpectedFlowId(WorkflowId, ConversionTrace.FlowRole), again.FlowId);
            Assert.Equal("2026-12-27T09:30:15Z", Trace(again)["convertedOn"]!.ToString());
            Assert.Equal(first.Description, again.Description);
        }

        [Fact]
        public void One_flow_per_workflow_and_role_when_an_automatic_workflow_is_also_a_child()
        {
            var childId = Guid.Parse("66666666-6666-4666-8666-666666666666");
            var parent = TestData.Definition("Parent", TestData.Synthetic("syn-06-waits-email-child.xaml"));
            parent.Id = WorkflowId;
            var child = TestData.Definition("Child", TestData.Synthetic("syn-01-update-create.xaml"), trigger: WorkflowTrigger.FromColumns(true, false, null));
            child.Id = childId;
            var generator = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings { ConvertedOn = ConvertedOn });

            var copy = FlowBundle.Build(generator, AuditService.BuildModel(parent), id => id == childId ? AuditService.BuildModel(child) : null)[1];
            var own = generator.Generate(AuditService.BuildModel(child));

            Assert.Equal("childFlow", (string?)Trace(copy)["role"]);
            Assert.Equal(childId.ToString("D"), (string?)Trace(copy)["sourceWorkflowId"]);
            Assert.EndsWith(";role=childFlow;version=" + ConversionTrace.CurrentVersion, copy.Description);
            Assert.Equal("flow", (string?)Trace(own)["role"]);
            Assert.NotEqual(own.FlowId, copy.FlowId);
            Assert.Equal(ConversionTrace.ExpectedFlowId(childId, ConversionTrace.ChildFlowRole), copy.FlowId);
            Assert.Equal(ConversionTrace.ExpectedFlowId(childId, ConversionTrace.FlowRole), own.FlowId);
        }

        [Theory]
        [InlineData("00000001-0000-0000-0000-000000000000", "flow", "7f29e841-794e-5054-bff2-2212456c0ac1")]
        [InlineData("00000001-0000-0000-0000-000000000000", "childFlow", "14aaaa0d-aa97-5ca5-b84d-187ebd5f0c4e")]
        [InlineData("C0312C17-F7B4-3786-C044-147E7A357576", "flow", "b9da3f15-e1e6-5b0d-80ee-168b54088cf5")]
        public void Stable_flow_id_is_a_frozen_contract(string workflowId, string role, string flowId)
        {
            // Computed by a second implementation of the documented algorithm (README, "Stable flow id"): never change these values.
            Assert.Equal(Guid.Parse(flowId), ConversionTrace.ExpectedFlowId(Guid.Parse(workflowId), role));
            Assert.Equal(Guid.Parse(flowId), FlowBundle.FlowId(Guid.Parse(workflowId), role == ConversionTrace.ChildFlowRole));
        }

        [Fact]
        public void Manual_trigger_carries_the_trace_too()
        {
            var definition = TestData.Definition("On demand", TestData.Synthetic("syn-01-update-create.xaml"), trigger: new WorkflowTrigger(false, false, false, onDemand: true));
            definition.Id = WorkflowId;

            var flow = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings { ConvertedOn = ConvertedOn }).Generate(AuditService.BuildModel(definition));

            Assert.Equal(WorkflowId.ToString("D"), (string?)flow.Definition["triggers"]![FlowGenerator.ManualTriggerName]!["metadata"]!["dwm"]!["sourceWorkflowId"]);
        }

        [Fact]
        public void Trace_is_read_back_after_a_save_in_the_designer_and_from_the_description_alone()
        {
            var flow = Generate();
            // What the designer keeps after a save: its own operationMetadataId next to the trace, no metadata on the definition.
            var saved = (JObject)flow.ClientData.DeepClone();
            var trigger = (JObject)((JObject)saved["properties"]!["definition"]!["triggers"]!).Properties().Single().Value;
            ((JObject)trigger["metadata"]!)["operationMetadataId"] = Guid.NewGuid().ToString("D");

            var read = ConversionTrace.Read(saved, flow.Description)!;
            Assert.Equal(WorkflowId, read.SourceWorkflowId);
            Assert.Equal(ConversionTrace.FlowRole, read.Role);
            Assert.Equal(ConvertedOn, read.ConvertedOn);

            // Trigger replaced in the designer: the description still gives the workflow, the role and the version.
            trigger.Remove("metadata");
            var fallback = ConversionTrace.Read(saved, flow.Description)!;
            Assert.Equal(WorkflowId, fallback.SourceWorkflowId);
            Assert.Equal(ConversionTrace.CurrentVersion, fallback.MigratorVersion);
            Assert.Null(ConversionTrace.Read(saved, "Written by hand."));
        }

        [Fact]
        public void Trace_survives_the_solution_package()
        {
            var flow = Generate();
            var stream = new MemoryStream();
            SolutionPackageWriter.Write(stream, new SolutionSettings(), "dwm_sharedcommondataserviceforapps", new[] { flow });
            stream.Position = 0;

            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                string json;
                using (var reader = new StreamReader(zip.GetEntry("Workflows/" + SolutionPackageWriter.JsonFileName(flow))!.Open())) json = reader.ReadToEnd();
                XDocument customizations;
                using (var entry = zip.GetEntry("customizations.xml")!.Open()) customizations = XDocument.Load(entry);
                var description = customizations.Descendants("Workflow").Single().Attribute("Description")!.Value;

                var read = ConversionTrace.Read(JObject.Parse(json), description)!;
                Assert.Equal(WorkflowId, read.SourceWorkflowId);
                Assert.Equal(ConvertedOn, read.ConvertedOn);
                // The new line is kept by the XML attribute, so the trace stays the last line of the description.
                Assert.Equal(flow.Description, description);
            }
        }
    }
}
