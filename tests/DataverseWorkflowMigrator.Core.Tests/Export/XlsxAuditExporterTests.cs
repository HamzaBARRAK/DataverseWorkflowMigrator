using System.IO;
using System.Linq;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Export;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Export
{
    /// <summary>The homemade writer is checked with the Open XML SDK (tests only, never shipped).</summary>
    public class XlsxAuditExporterTests
    {
        private static MemoryStream Export()
        {
            var source = new FakeWorkflowSource();
            var simple = TestData.Definition("Simple <&> \"quoted\"", TestData.Synthetic("syn-01-update-create.xaml"));
            source.Workflows.Add(simple);
            source.Workflows.Add(TestData.Definition("Medium", TestData.Synthetic("syn-02-conditions.xaml"), entity: "contact"));
            source.Workflows.Add(TestData.Definition("Broken\u0001", TestData.Synthetic("syn-04-invalid.xaml")));
            source.Statistics[simple.Id] = new ExecutionStatistics { Runs30Days = 8, Failures30Days = 2, Runs90Days = 20, LastRun = new System.DateTime(2026, 12, 18) };
            var flowId = DataverseWorkflowMigrator.Core.Flow.FlowBundle.FlowId(simple.Id, false);
            source.Flows[flowId] = new CloudFlowInfo(flowId, "[DWM] Simple", false);
            var report = new AuditService(source, new ScoreSettings()).Run(new WorkflowQuery(), true, null, TestContext.Current.CancellationToken);

            var stream = new MemoryStream();
            new XlsxAuditExporter().Export(report, stream);
            stream.Position = 0;
            return stream;
        }

        [Fact]
        public void Produces_a_valid_xlsx_package()
        {
            using (var document = SpreadsheetDocument.Open(Export(), false))
            {
                var errors = new OpenXmlValidator().Validate(document, TestContext.Current.CancellationToken).Select(e => e.Path?.XPath + ": " + e.Description).ToList();

                Assert.Empty(errors);
            }
        }

        [Fact]
        public void Has_the_three_sheets_of_the_specification()
        {
            using (var document = SpreadsheetDocument.Open(Export(), false))
            {
                var names = document.WorkbookPart!.Workbook!.Sheets!.Elements<Sheet>().Select(s => s.Name!.Value);

                Assert.Equal(new[] { "Workflows", "By level", "By table" }, names);
            }
        }

        [Fact]
        public void Writes_one_row_per_workflow_with_escaped_text()
        {
            using (var document = SpreadsheetDocument.Open(Export(), false))
            {
                var workbook = document.WorkbookPart!;
                var sheet = workbook.WorksheetParts.First(p => workbook.GetIdOfPart(p) == "rId1").Worksheet!;
                var rows = sheet.Descendants<Row>().ToList();

                Assert.Equal(4, rows.Count);
                var names = rows.Skip(1).Select(r => r.Elements<Cell>().First().InnerText).ToList();
                Assert.Contains("Simple <&> \"quoted\"", names);
                Assert.Contains("Broken", names);
                var simple = rows.Single(r => r.Elements<Cell>().First().InnerText.StartsWith("Simple"));
                Assert.Contains(simple.Elements<Cell>(), c => c.InnerText == "[DWM] Simple (off)");
            }
        }

        [Theory]
        [InlineData(0, "A")]
        [InlineData(25, "Z")]
        [InlineData(26, "AA")]
        [InlineData(701, "ZZ")]
        [InlineData(702, "AAA")]
        public void Column_names_follow_excel(int index, string expected)
        {
            Assert.Equal(expected, XlsxWriter.ColumnName(index));
        }
    }
}
