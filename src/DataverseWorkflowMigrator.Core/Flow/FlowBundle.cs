using System;
using System.Collections.Generic;
using System.Linq;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>
    /// The flows of one conversion: the selected workflow, plus a child flow for every child workflow it starts (directly or
    /// through other children), so that "Run a Child Flow" finds them in the same solution.
    /// </summary>
    public static class FlowBundle
    {
        /// <summary>
        /// Flow id of a workflow: derived from its id. An automatic workflow also started as a child gets a second flow (manual
        /// trigger) with another id, so both can live in the environment.
        /// </summary>
        public static Guid FlowId(Guid workflowId, bool childCopy) =>
            GeneratedFlow.StableId(workflowId.ToString("D") + (childCopy ? "/child-flow" : string.Empty));

        /// <summary>Ids of the child workflows started by these steps, in order of appearance.</summary>
        public static IEnumerable<Guid> ChildWorkflowIds(WorkflowModel model) =>
            model.AllSteps.OfType<ChildWorkflowStep>().Where(c => c.WorkflowId != null).Select(c => c.WorkflowId!.Value).Distinct();

        /// <summary>
        /// Generates the root flow first, then its child flows. <paramref name="findWorkflow"/> returns the model of a child
        /// workflow, or null when it cannot be read (the parent then reports it).
        /// </summary>
        public static IReadOnlyList<GeneratedFlow> Build(FlowGenerator generator, WorkflowModel root, Func<Guid, WorkflowModel?> findWorkflow)
        {
            var children = new Dictionary<Guid, WorkflowModel>();
            var pending = new Queue<Guid>(ChildWorkflowIds(root));
            while (pending.Count > 0)
            {
                var id = pending.Dequeue();
                if (children.ContainsKey(id)) continue;
                var model = id == root.Id ? root : findWorkflow(id);
                if (model == null) continue;
                children[id] = model;
                foreach (var next in ChildWorkflowIds(model)) pending.Enqueue(next);
            }

            // A child that is not automatic already has a manual trigger: its own flow is the child flow.
            var childFlowIds = children.ToDictionary(c => c.Key, c => FlowId(c.Key, c.Value.Trigger.IsAutomatic));
            var options = new FlowBuildOptions { ChildFlowIds = childFlowIds };
            var flows = new List<GeneratedFlow> { generator.Generate(root, options) };
            foreach (var child in children.Values)
            {
                // The root as its own child (a workflow that starts itself) is only generated again when its flow is automatic.
                if (child.Id == root.Id && !root.Trigger.IsAutomatic) continue;
                flows.Add(generator.Generate(child, new FlowBuildOptions { AsChildFlow = true, ChildFlowIds = childFlowIds }));
            }
            return flows;
        }
    }
}
