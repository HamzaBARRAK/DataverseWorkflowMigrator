using System;
using System.Collections.Generic;
using System.Linq;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Audit
{
    public enum ComplexityLevel
    {
        Simple,
        Medium,
        Complex,
        Redesign,
    }

    /// <summary>One line of the score breakdown: what was found, how many times, for how many points.</summary>
    public sealed class ScoreItem
    {
        public ScoreItem(string label, int count, int points)
        {
            Label = label;
            Count = count;
            Points = points;
        }

        public string Label { get; }
        public int Count { get; }
        public int Points { get; }

        public override string ToString() => Label + " × " + Count + " = " + Points;
    }

    public sealed class ComplexityResult
    {
        public ComplexityResult(int score, ComplexityLevel level, IEnumerable<ScoreItem> items, IEnumerable<string> redesignReasons)
        {
            Score = score;
            Level = level;
            Items = items.ToList();
            RedesignReasons = redesignReasons.ToList();
        }

        public int Score { get; }
        public ComplexityLevel Level { get; }
        public IReadOnlyList<ScoreItem> Items { get; }

        /// <summary>Why the level is Redesign whatever the score (wait condition, unreadable XAML).</summary>
        public IReadOnlyList<string> RedesignReasons { get; }
    }

    /// <summary>Scores a workflow model with <see cref="ScoreSettings"/> and classifies it.</summary>
    public sealed class ComplexityAnalyzer
    {
        private readonly ScoreSettings _settings;

        public ComplexityAnalyzer(ScoreSettings settings)
        {
            _settings = settings;
        }

        public ComplexityResult Analyze(WorkflowModel model)
        {
            var items = new List<ScoreItem>();
            var reasons = new List<string>();

            if (model.ParseError != null)
            {
                reasons.Add("The XAML could not be read: " + model.ParseError);
                return new ComplexityResult(0, ComplexityLevel.Redesign, items, reasons);
            }

            var steps = model.AllSteps.ToList();
            void Add(string label, int count, int weight)
            {
                if (count > 0) items.Add(new ScoreItem(label, count, count * weight));
            }

            Add("Automatic steps", steps.Count(IsAutomatic), _settings.AutomaticStep);
            Add("Condition branches", steps.OfType<ConditionStep>().Sum(c => c.Branches.Count), _settings.ConditionBranch);
            Add("Nesting levels beyond the first", Math.Max(0, Depth(model.Steps) - 1), _settings.NestingLevel);
            Add("Related records read", RelatedRecords(steps), _settings.RelatedRecord);
            Add("E-mails from a template", steps.OfType<SendEmailStep>().Count(e => e.UsesTemplate), _settings.EmailTemplate);
            Add("Waits (timeout)", steps.OfType<WaitStep>().Count(w => w.IsTimeout), _settings.WaitTimeout);
            var waitConditions = steps.OfType<WaitStep>().Count(w => !w.IsTimeout);
            Add("Wait conditions", waitConditions, _settings.WaitCondition);
            Add("Child workflows", steps.OfType<ChildWorkflowStep>().Count(), _settings.ChildWorkflow);
            Add("Custom workflow activities", steps.OfType<CustomActivityStep>().Count(), _settings.CustomActivity);
            Add("Actions called", steps.OfType<ActionStep>().Count(), _settings.ActionCall);
            Add("Unknown activities", steps.OfType<UnknownStep>().Count(), _settings.UnknownStep);
            if (model.Mode == WorkflowMode.RealTime) Add("Real-time workflow", 1, _settings.RealTime);

            var score = items.Sum(i => i.Points);

            var level = reasons.Count > 0 || score > _settings.ComplexMax ? ComplexityLevel.Redesign
                : score > _settings.MediumMax ? ComplexityLevel.Complex
                : score > _settings.SimpleMax ? ComplexityLevel.Medium
                : ComplexityLevel.Simple;
            return new ComplexityResult(score, level, items, reasons);
        }

        private static bool IsAutomatic(Step step) =>
            step is CreateStep || step is UpdateStep || step is AssignStep || step is SetStateStep || step is StopStep
            || (step is SendEmailStep email && !email.UsesTemplate);

        /// <summary>Nesting depth of conditions and waits: 0 without any, 1 for a flat condition, 2 for a condition inside a branch…</summary>
        private static int Depth(IEnumerable<Step> steps) =>
            steps.Select(s => s is ConditionStep || s is WaitStep ? 1 + Depth(s.Children) : Depth(s.Children)).DefaultIfEmpty(0).Max();

        /// <summary>Distinct lookups of the primary record whose target is read or updated.</summary>
        private static int RelatedRecords(IEnumerable<Step> steps)
        {
            var lookups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var step in steps)
            {
                foreach (var field in step.Fields.Where(f => f.Record.Kind == RecordKind.Related))
                    lookups.Add(field.Record.LookupAttribute!);
                var record = (step as UpdateStep)?.Record ?? (step as AssignStep)?.Record ?? (step as SetStateStep)?.Record;
                if (record?.Kind == RecordKind.Related) lookups.Add(record.LookupAttribute!);
            }
            return lookups.Count;
        }
    }
}
