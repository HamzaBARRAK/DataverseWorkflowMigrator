using Xrm.Workflow.Core.Model;
using Xunit;

namespace Xrm.Workflow.Core.Tests.Model
{
    /// <summary>The enums carry the option values stored by Dataverse in the workflow table.</summary>
    public class WorkflowCodesTests
    {
        [Theory]
        [InlineData(WorkflowCategory.Workflow, 0)]
        [InlineData(WorkflowCategory.Dialog, 1)]
        [InlineData(WorkflowCategory.BusinessRule, 2)]
        [InlineData(WorkflowCategory.Action, 3)]
        [InlineData(WorkflowCategory.BusinessProcessFlow, 4)]
        [InlineData(WorkflowCategory.ModernFlow, 5)]
        public void Category_matches_the_dataverse_option_value(WorkflowCategory category, int expected)
        {
            Assert.Equal(expected, (int)category);
        }

        [Theory]
        [InlineData(WorkflowMode.Background, 0)]
        [InlineData(WorkflowMode.RealTime, 1)]
        public void Mode_matches_the_dataverse_option_value(WorkflowMode mode, int expected)
        {
            Assert.Equal(expected, (int)mode);
        }
    }
}
