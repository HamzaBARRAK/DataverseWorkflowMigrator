namespace Xrm.Workflow.Core.Model
{
    /// <summary>Values of the <c>category</c> column of the Dataverse <c>workflow</c> table.</summary>
    public enum WorkflowCategory
    {
        /// <summary>Classic workflow: the only category audited and converted in V1.</summary>
        Workflow = 0,
        Dialog = 1,
        BusinessRule = 2,
        Action = 3,
        BusinessProcessFlow = 4,
        ModernFlow = 5,
    }
}
