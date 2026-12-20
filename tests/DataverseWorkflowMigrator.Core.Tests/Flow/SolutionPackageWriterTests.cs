using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using Newtonsoft.Json.Linq;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Flow
{
    public class SolutionPackageWriterTests
    {
        private static GeneratedFlow Flow(string file)
        {
            var definition = TestData.Definition("WMREF " + file, TestData.Synthetic(file));
            return new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(AuditService.BuildModel(definition));
        }

        private static ZipArchive Package(params GeneratedFlow[] flows)
        {
            var stream = new MemoryStream();
            SolutionPackageWriter.Write(stream, new SolutionSettings(), "dwm_sharedcommondataserviceforapps", flows);
            stream.Position = 0;
            return new ZipArchive(stream, ZipArchiveMode.Read);
        }

        [Fact]
        public void Contains_manifest_customizations_and_one_json_per_flow()
        {
            var first = Flow("syn-01-update-create.xaml");
            var second = Flow("syn-02-conditions.xaml");
            using (var zip = Package(first, second))
            {
                var names = zip.Entries.Select(e => e.FullName).ToList();
                Assert.Contains("[Content_Types].xml", names);
                Assert.Contains("solution.xml", names);
                Assert.Contains("customizations.xml", names);
                Assert.Contains("Workflows/" + SolutionPackageWriter.JsonFileName(first), names);
                Assert.Contains("Workflows/" + SolutionPackageWriter.JsonFileName(second), names);

                using (var reader = new StreamReader(zip.GetEntry("Workflows/" + SolutionPackageWriter.JsonFileName(first))!.Open()))
                    Assert.Equal(FlowGenerator.TriggerName, ((JObject)JObject.Parse(reader.ReadToEnd())["properties"]!["definition"]!["triggers"]!).Properties().Single().Name);
            }
        }

        [Fact]
        public void Manifest_is_unmanaged_and_lists_each_flow_as_a_root_component()
        {
            var flow = Flow("syn-01-update-create.xaml");
            using (var zip = Package(flow))
            {
                var manifest = XDocument.Load(zip.GetEntry("solution.xml")!.Open()).Root!.Element("SolutionManifest")!;
                Assert.Equal("0", manifest.Element("Managed")!.Value);
                Assert.Equal("dwm", manifest.Element("Publisher")!.Element("CustomizationPrefix")!.Value);
                var root = manifest.Element("RootComponents")!.Elements().Single();
                Assert.Equal("29", root.Attribute("type")!.Value);
                Assert.Equal("{" + flow.FlowId.ToString("D") + "}", root.Attribute("id")!.Value);
            }
        }

        [Fact]
        public void Flows_are_delivered_off_with_their_connection_reference()
        {
            var flow = Flow("syn-01-update-create.xaml");
            using (var zip = Package(flow))
            {
                var customizations = XDocument.Load(zip.GetEntry("customizations.xml")!.Open()).Root!;
                var workflow = customizations.Element("Workflows")!.Elements("Workflow").Single();
                Assert.Equal("5", workflow.Element("Category")!.Value);
                Assert.Equal("0", workflow.Element("StateCode")!.Value);
                Assert.Equal("/Workflows/" + SolutionPackageWriter.JsonFileName(flow), workflow.Element("JsonFileName")!.Value);
                var reference = customizations.Element("connectionreferences")!.Elements().Single();
                Assert.Equal("dwm_sharedcommondataserviceforapps", reference.Attribute("connectionreferencelogicalname")!.Value);
            }
        }

        [Fact]
        public void Connection_reference_must_use_the_publisher_prefix()
        {
            Assert.Throws<ArgumentException>(() =>
                SolutionPackageWriter.Write(new MemoryStream(), new SolutionSettings(), "new_dataverse", new[] { Flow("syn-01-update-create.xaml") }));
        }
    }
}
