using System.Linq;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using Xrm.Workflow.Core.Analysis;
using Xrm.Workflow.Core.Model;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Audit
{
    public class AuditServiceTests
    {
        private readonly FakeWorkflowSource _source = new FakeWorkflowSource();

        private AuditReport Run(bool statistics = true) =>
            new AuditService(_source, new ScoreSettings()).Run(new WorkflowQuery(), statistics, null, TestContext.Current.CancellationToken);

        [Fact]
        public void Flow_already_converted_is_found_by_its_flow_id_or_its_child_flow_copy()
        {
            var parent = TestData.Definition("Parent", TestData.Synthetic("syn-01-update-create.xaml"));
            var child = TestData.Definition("Child", TestData.Synthetic("syn-01-update-create.xaml"));
            var other = TestData.Definition("Other", TestData.Synthetic("syn-01-update-create.xaml"));
            _source.Workflows.AddRange(new[] { parent, child, other });
            var parentFlow = FlowBundle.FlowId(parent.Id, false);
            var childCopy = FlowBundle.FlowId(child.Id, true);
            _source.Flows[parentFlow] = new CloudFlowInfo(parentFlow, "[DWM] Parent", true);
            _source.Flows[childCopy] = new CloudFlowInfo(childCopy, "[DWM] Child (child flow)", false);

            var rows = Run(statistics: false).Workflows.ToDictionary(w => w.Definition.Name);

            Assert.Equal("[DWM] Parent", rows["Parent"].ConvertedFlow!.Name);
            Assert.True(rows["Parent"].ConvertedFlow!.IsOn);
            Assert.Equal("[DWM] Child (child flow)", rows["Child"].ConvertedFlow!.Name);
            Assert.Null(rows["Other"].ConvertedFlow);
        }

        [Fact]
        public void Simple_background_workflow_on_create_can_be_converted()
        {
            var definition = TestData.Definition("Simple", TestData.Synthetic("syn-01-update-create.xaml"));
            _source.Workflows.Add(definition);
            _source.Statistics[definition.Id] = new ExecutionStatistics { Runs30Days = 12, Runs90Days = 40 };

            var row = Assert.Single(Run().Workflows);

            Assert.True(row.CanConvert);
            Assert.Equal(RecommendedTarget.CloudFlow, row.Target);
            Assert.Equal(0.25, row.EffortDays);
        }

        [Fact]
        public void Workflow_without_runs_over_90_days_is_proposed_for_deactivation()
        {
            _source.Workflows.Add(TestData.Definition("Unused", TestData.Synthetic("syn-01-update-create.xaml")));

            var report = Run();

            Assert.Equal(RecommendedTarget.Deactivate, report.Workflows[0].Target);
            Assert.Equal(0, report.TotalEffortDays);
        }

        [Fact]
        public void Deleted_completed_jobs_make_the_history_unreliable_so_no_deactivation()
        {
            var definition = TestData.Definition("Auto delete", TestData.Synthetic("syn-01-update-create.xaml"));
            definition.DeletesCompletedJobs = true;
            _source.Workflows.Add(definition);

            var row = Run().Workflows[0];

            Assert.Equal(RecommendedTarget.CloudFlow, row.Target);
            Assert.True(row.HistoryIncomplete);
        }

        [Fact]
        public void Truncated_history_is_not_trusted_so_no_deactivation()
        {
            var definition = TestData.Definition("Truncated", TestData.Synthetic("syn-01-update-create.xaml"));
            _source.Workflows.Add(definition);
            _source.Statistics[definition.Id] = new ExecutionStatistics { Truncated = true };

            var row = Run().Workflows[0];

            Assert.Equal(RecommendedTarget.CloudFlow, row.Target);
            Assert.Equal(UsageStatus.Truncated, AuditService.Usage(definition, row.Statistics).Status);
        }

        [Fact]
        public void Without_statistics_nothing_is_proposed_for_deactivation()
        {
            _source.Workflows.Add(TestData.Definition("No stats", TestData.Synthetic("syn-01-update-create.xaml")));

            var report = Run(statistics: false);

            Assert.False(report.StatisticsLoaded);
            Assert.Null(report.Workflows[0].Statistics);
            Assert.Equal(RecommendedTarget.CloudFlow, report.Workflows[0].Target);
        }

        [Fact]
        public void Real_time_workflow_targets_a_plugin_but_can_still_be_converted_to_a_flow()
        {
            _source.Workflows.Add(TestData.Definition("Real time", TestData.Synthetic("syn-01-update-create.xaml"), WorkflowMode.RealTime));

            var row = Run().Workflows[0];

            Assert.Equal(RecommendedTarget.Plugin, row.Target);
            Assert.Null(row.Statistics);
            Assert.True(row.CanConvert);
        }

        [Fact]
        public void On_demand_only_workflow_is_converted_to_a_manual_flow()
        {
            _source.Workflows.Add(TestData.Definition("On demand", TestData.Synthetic("syn-01-update-create.xaml"),
                trigger: WorkflowTrigger.FromColumns(false, false, null, onDemand: true)));

            var row = Run(statistics: false).Workflows[0];

            Assert.Equal(RecommendedTarget.InstantFlow, row.Target);
            Assert.True(row.CanConvert);
        }

        [Fact]
        public void Any_level_can_be_converted_the_score_only_sizes_the_work()
        {
            _source.Workflows.Add(TestData.Definition("A medium", TestData.Synthetic("syn-02-conditions.xaml")));
            _source.Workflows.Add(TestData.Definition("B complex", TestData.Synthetic("syn-03-waits-custom-v5.xaml")));

            var report = Run(statistics: false);

            Assert.All(report.Workflows, w => Assert.True(w.CanConvert));
            Assert.Equal(ComplexityLevel.Complex, report.Workflows[1].Complexity.Level);
            Assert.Equal(1, report.Count(ComplexityLevel.Medium));
            Assert.Equal(2.0, report.TotalEffortDays);
        }

        [Fact]
        public void Unreadable_xaml_is_the_only_content_blocker()
        {
            _source.Workflows.Add(TestData.Definition("Broken", TestData.Synthetic("syn-04-invalid.xaml")));

            var row = Run(statistics: false).Workflows[0];

            Assert.False(row.CanConvert);
            Assert.Contains("XAML", row.ConversionBlocker);
        }

        [Fact]
        public void Only_classic_workflows_are_audited()
        {
            var action = TestData.Definition("Action", TestData.Synthetic("syn-01-update-create.xaml"));
            action.Category = WorkflowCategory.Action;
            _source.Workflows.Add(action);
            _source.Workflows.Add(TestData.Definition("Workflow", TestData.Synthetic("syn-01-update-create.xaml")));

            Assert.Equal(new[] { "Workflow" }, Run(statistics: false).Workflows.Select(w => w.Definition.Name));
        }
    }
}
