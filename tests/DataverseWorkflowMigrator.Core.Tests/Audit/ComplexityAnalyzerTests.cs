using System.Linq;
using DataverseWorkflowMigrator.Core.Audit;
using Xrm.Workflow.Core.Analysis;
using Xrm.Workflow.Core.Model;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Audit
{
    /// <summary>The shared analysis of Xrm.Workflow.Core, run with the settings of the tool, keeps the scores of the tool.</summary>
    public class ComplexityAnalyzerTests
    {
        private static ComplexityResult Analyze(string file, WorkflowMode mode = WorkflowMode.Background) =>
            new ComplexityAnalyzer(new ScoreSettings().ToAnalysisSettings()).Analyze(AuditService.BuildModel(TestData.Definition(file, TestData.Synthetic(file), mode)));

        [Fact]
        public void Flat_workflow_with_one_related_record_is_simple()
        {
            var result = Analyze("syn-01-update-create.xaml");

            // 3 automatic steps (1 point each) + 1 related record (primarycontactid, 2 points).
            Assert.Equal(5, result.Score);
            Assert.Equal(ComplexityLevel.Simple, result.Level);
            Assert.Equal(3, result.Items.Single(i => i.Label == "Automatic steps").Count);
            Assert.Equal(1, result.Items.Single(i => i.Label == "Related records read").Count);
        }

        [Fact]
        public void Nested_conditions_and_a_child_workflow_are_medium()
        {
            var result = Analyze("syn-02-conditions.xaml");

            // 4 automatic steps + 4 branches × 2 + 1 nesting level × 3 + 1 child workflow × 4.
            Assert.Equal(19, result.Score);
            Assert.Equal(ComplexityLevel.Medium, result.Level);
        }

        [Fact]
        public void Wait_condition_adds_its_weight_without_forcing_redesign()
        {
            // Wait conditions are converted (polling loop): they weigh in the score, they no longer force the Redesign level.
            var result = Analyze("syn-03-waits-custom-v5.xaml");

            Assert.Empty(result.RedesignReasons);
            Assert.Equal(8, result.Items.Single(i => i.Label == "Wait conditions").Points);
            Assert.Equal(2, result.Items.Single(i => i.Label == "Custom workflow activities").Count);
            Assert.Equal(1, result.Items.Single(i => i.Label == "Unknown activities").Count);
        }

        [Fact]
        public void Real_time_adds_its_weight()
        {
            var background = Analyze("syn-01-update-create.xaml");
            var realTime = Analyze("syn-01-update-create.xaml", WorkflowMode.RealTime);

            Assert.Equal(background.Score + 5, realTime.Score);
        }

        [Fact]
        public void Unreadable_xaml_is_redesign()
        {
            var result = Analyze("syn-04-invalid.xaml");

            Assert.Equal(ComplexityLevel.Redesign, result.Level);
            Assert.Single(result.RedesignReasons);
        }

        [Theory]
        [InlineData(10, ComplexityLevel.Simple)]
        [InlineData(11, ComplexityLevel.Medium)]
        [InlineData(25, ComplexityLevel.Medium)]
        [InlineData(26, ComplexityLevel.Complex)]
        [InlineData(50, ComplexityLevel.Complex)]
        [InlineData(51, ComplexityLevel.Redesign)]
        public void Thresholds_follow_the_specification(int automaticSteps, ComplexityLevel expected)
        {
            var steps = Enumerable.Range(1, automaticSteps)
                .Select(i => (Step)new StopStep("StopWorkflowStep" + i, null, false, null));
            var model = new WorkflowModel(System.Guid.NewGuid(), "n", "account", WorkflowMode.Background, WorkflowScope.User,
                WorkflowRunAs.Owner, WorkflowTrigger.FromColumns(true, false, null), steps);

            Assert.Equal(expected, new ComplexityAnalyzer(new ScoreSettings().ToAnalysisSettings()).Analyze(model).Level);
        }

        [Fact]
        public void Every_score_setting_reaches_the_shared_analysis()
        {
            // Each setting of the "Score settings" screen gets a distinct value, which must come out under the same name.
            var settings = new ScoreSettings();
            var properties = typeof(ScoreSettings).GetProperties().Where(p => p.CanWrite).ToList();
            for (var i = 0; i < properties.Count; i++)
                properties[i].SetValue(settings, System.Convert.ChangeType(100 + i, properties[i].PropertyType));

            var shared = settings.ToAnalysisSettings();

            Assert.Equal(typeof(AnalysisSettings).GetProperties().Length, properties.Count);
            foreach (var property in properties)
                Assert.Equal(property.GetValue(settings), typeof(AnalysisSettings).GetProperty(property.Name)!.GetValue(shared));
        }
    }
}
