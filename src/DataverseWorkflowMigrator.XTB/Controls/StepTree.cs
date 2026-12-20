using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.XTB.Localization;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.XTB.Controls
{
    /// <summary>Fills a TreeView with the steps of a workflow, each with a green, orange or red dot (specification, "Screens and UX").</summary>
    internal static class StepTree
    {
        private const string Green = "green";
        private const string Orange = "orange";
        private const string Red = "red";
        private const string Neutral = "neutral";

        public static ImageList CreateImages()
        {
            var images = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
            images.Images.Add(Green, Dot(Color.FromArgb(0x2E, 0x8B, 0x57)));
            images.Images.Add(Orange, Dot(Color.FromArgb(0xE6, 0x8A, 0x00)));
            images.Images.Add(Red, Dot(Color.FromArgb(0xC6, 0x28, 0x28)));
            images.Images.Add(Neutral, Dot(Color.FromArgb(0x9E, 0x9E, 0x9E)));
            return images;
        }

        /// <param name="support">Result of a step; the static classification of the audit, or the outcome of a generation.</param>
        public static void Fill(TreeView tree, WorkflowModel? model, Func<Step, (StepSupport Support, string? Reason)> support)
        {
            tree.BeginUpdate();
            try
            {
                tree.Nodes.Clear();
                if (model == null) return;
                if (model.ParseError != null)
                    tree.Nodes.Add(Node(L.F("Details.ParseError", model.ParseError), Red, null));
                Add(tree.Nodes, model.Steps, support);
                tree.ExpandAll();
                if (tree.Nodes.Count > 0) tree.Nodes[0].EnsureVisible();
            }
            finally
            {
                tree.EndUpdate();
            }
        }

        private static void Add(TreeNodeCollection nodes, IEnumerable<Step> steps, Func<Step, (StepSupport Support, string? Reason)> support)
        {
            foreach (var step in steps)
            {
                var (result, reason) = support(step);
                var text = step.Id + (step.Description == null ? string.Empty : ": " + step.Description) + "  —  " + step.Summary;
                var node = Node(text, Image(result), L.T("Support." + result) + (reason == null ? string.Empty : ": " + reason));
                node.Tag = step;
                nodes.Add(node);

                switch (step)
                {
                    case ConditionStep condition:
                        foreach (var branch in condition.Branches)
                        {
                            var label = branch.Condition == null ? L.T("Branch.Otherwise") : L.F("Branch.If", branch.Condition);
                            var branchNode = Node(label, Neutral, null);
                            node.Nodes.Add(branchNode);
                            Add(branchNode.Nodes, branch.Steps, support);
                        }
                        break;
                    default:
                        Add(node.Nodes, step.Children, support);
                        break;
                }
            }
        }

        private static TreeNode Node(string text, string image, string? tooltip) =>
            new TreeNode(text) { ImageKey = image, SelectedImageKey = image, ToolTipText = tooltip ?? string.Empty };

        private static string Image(StepSupport support) =>
            support == StepSupport.Automatic ? Green : support == StepSupport.Partial ? Orange : Red;

        private static Bitmap Dot(Color color)
        {
            var bitmap = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var brush = new SolidBrush(color))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.FillEllipse(brush, 3, 3, 10, 10);
            }
            return bitmap;
        }

        /// <summary>Static classification, used before any generation.</summary>
        public static (StepSupport, string?) Classify(Step step)
        {
            var result = StepSupportClassifier.Classify(step, out var reason);
            return (result, reason);
        }

        /// <summary>Outcomes of a generation, by step id; steps absent from it fall back to the static classification.</summary>
        public static Func<Step, (StepSupport, string?)> FromOutcomes(IEnumerable<Core.Gaps.StepOutcome> outcomes)
        {
            var byId = outcomes.GroupBy(o => o.StepId).ToDictionary(g => g.Key, g => g.First());
            return step => byId.TryGetValue(step.Id, out var outcome) ? (outcome.Support, outcome.Reason) : Classify(step);
        }
    }
}
