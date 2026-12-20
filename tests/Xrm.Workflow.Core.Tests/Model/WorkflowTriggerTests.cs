using Xrm.Workflow.Core.Model;
using Xunit;

namespace Xrm.Workflow.Core.Tests.Model
{
    public class WorkflowTriggerTests
    {
        [Fact]
        public void Null_update_list_means_no_update_trigger()
        {
            var trigger = WorkflowTrigger.FromColumns(true, false, null);

            Assert.True(trigger.OnCreate);
            Assert.False(trigger.OnUpdate);
            Assert.Equal("Create", trigger.ToString());
        }

        [Fact]
        public void Empty_update_list_means_update_on_any_column()
        {
            var trigger = WorkflowTrigger.FromColumns(false, false, string.Empty);

            Assert.True(trigger.OnUpdate);
            Assert.Empty(trigger.UpdateAttributes);
        }

        [Fact]
        public void Update_list_is_split_and_lowered()
        {
            var trigger = WorkflowTrigger.FromColumns(false, true, "Revenue, NumberOfEmployees");

            Assert.Equal(new[] { "revenue", "numberofemployees" }, trigger.UpdateAttributes);
            Assert.Equal("Update (revenue, numberofemployees), Delete", trigger.ToString());
        }

        [Fact]
        public void Missing_stages_take_the_platform_defaults()
        {
            var trigger = WorkflowTrigger.FromColumns(true, true, "", updateStage: 20);

            Assert.Equal(WorkflowStage.PostOperation, trigger.CreateStage);
            Assert.Equal(WorkflowStage.PreOperation, trigger.UpdateStage);
            Assert.Equal(WorkflowStage.PreOperation, trigger.DeleteStage);
        }

        [Fact]
        public void Record_reference_reads_designer_keys()
        {
            var related = RecordReference.FromKey("related_parentaccountid#account#Temp", "account", "contact");
            Assert.Equal(RecordKind.Related, related.Kind);
            Assert.Equal("parentaccountid", related.LookupAttribute);

            var created = RecordReference.FromKey("CreateStep2_localParameter#Temp", "task", "account");
            Assert.Equal(RecordKind.CreatedByStep, created.Kind);
            Assert.Equal("CreateStep2", created.StepId);

            Assert.Equal(RecordKind.Primary, RecordReference.FromKey("primaryEntity#Temp", null, "account").Kind);
        }
    }
}
