namespace Xrm.Workflow.Core.Model
{
    /// <summary>Values of the <c>scope</c> column of the Dataverse <c>workflow</c> table (same codes as the flow trigger scope).</summary>
    public enum WorkflowScope
    {
        User = 1,
        BusinessUnit = 2,
        ParentChildBusinessUnits = 3,
        Organization = 4,
    }
}
