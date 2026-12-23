using System.ComponentModel;
using Xrm.Workflow.Core.Analysis;

namespace DataverseWorkflowMigrator.Core.Audit
{
    /// <summary>
    /// Weights and thresholds of the complexity score (specification, "Audit and complexity score"). Starting values, adjustable
    /// in the "Score settings" screen. The attributes label the properties in that screen.
    /// </summary>
    public sealed class ScoreSettings
    {
        private const string Weights = "1. Points per element";
        private const string Levels = "2. Level thresholds (score)";
        private const string Effort = "3. Indicative effort (days per workflow)";

        [Category(Weights), DisplayName("Automatic step"), Description("Create, update, assign, change status, stop, send e-mail."), DefaultValue(1)]
        public int AutomaticStep { get; set; } = 1;

        [Category(Weights), DisplayName("Condition branch"), Description("Each branch of a Check condition (If, Otherwise if, Otherwise)."), DefaultValue(2)]
        public int ConditionBranch { get; set; } = 2;

        [Category(Weights), DisplayName("Nesting level"), Description("Each nesting level beyond the first."), DefaultValue(3)]
        public int NestingLevel { get; set; } = 3;

        [Category(Weights), DisplayName("Related record"), Description("Each distinct related record read (one Get a row action)."), DefaultValue(2)]
        public int RelatedRecord { get; set; } = 2;

        [Category(Weights), DisplayName("E-mail template"), Description("Each e-mail sent from a template."), DefaultValue(3)]
        public int EmailTemplate { get; set; } = 3;

        [Category(Weights), DisplayName("Wait (timeout)"), Description("Each wait for a duration or until a date."), DefaultValue(3)]
        public int WaitTimeout { get; set; } = 3;

        [Category(Weights), DisplayName("Wait condition"), Description("Each wait until a column changes (no flow equivalent)."), DefaultValue(8)]
        public int WaitCondition { get; set; } = 8;

        [Category(Weights), DisplayName("Child workflow"), Description("Each child workflow started."), DefaultValue(4)]
        public int ChildWorkflow { get; set; } = 4;

        [Category(Weights), DisplayName("Custom workflow activity"), Description("Each custom workflow activity (to port to a Custom API)."), DefaultValue(10)]
        public int CustomActivity { get; set; } = 10;

        /// <summary>"Perform action" step: the flow action is generated; its parameters may need a check.</summary>
        [Category(Weights), DisplayName("Action called"), Description("Each Perform action step (action or Custom API)."), DefaultValue(4)]
        public int ActionCall { get; set; } = 4;

        [Category(Weights), DisplayName("Real-time workflow"), Description("Added once for a real-time (synchronous) workflow."), DefaultValue(5)]
        public int RealTime { get; set; } = 5;

        /// <summary>Not in the specification: an activity the parser does not know is counted like a partial conversion.</summary>
        [Category(Weights), DisplayName("Unknown activity"), Description("Each activity the parser does not recognise."), DefaultValue(5)]
        public int UnknownStep { get; set; } = 5;

        [Category(Levels), DisplayName("Simple up to"), Description("Highest score of the Simple level."), DefaultValue(10)]
        public int SimpleMax { get; set; } = 10;

        [Category(Levels), DisplayName("Medium up to"), Description("Highest score of the Medium level."), DefaultValue(25)]
        public int MediumMax { get; set; } = 25;

        [Category(Levels), DisplayName("Complex up to"), Description("Highest score of the Complex level; above it, Redesign."), DefaultValue(50)]
        public int ComplexMax { get; set; } = 50;

        /// <summary>Indicative effort per workflow, in days (Simple: tests only; Redesign: a design workshop).</summary>
        [Category(Effort), DisplayName("Simple"), Description("Days per Simple workflow (tests only)."), DefaultValue(0.25d)]
        public double SimpleDays { get; set; } = 0.25;

        [Category(Effort), DisplayName("Medium"), Description("Days per Medium workflow."), DefaultValue(0.5d)]
        public double MediumDays { get; set; } = 0.5;

        [Category(Effort), DisplayName("Complex"), Description("Days per Complex workflow."), DefaultValue(1.5d)]
        public double ComplexDays { get; set; } = 1.5;

        [Category(Effort), DisplayName("Redesign"), Description("Days per workflow to redesign (design workshop included)."), DefaultValue(3d)]
        public double RedesignDays { get; set; } = 3;

        /// <summary>Workflows without any run over this period are proposed for deactivation.</summary>
        [Browsable(false)]
        public int UnusedAfterDays { get; set; } = 90;

        public ScoreSettings Clone() => (ScoreSettings)MemberwiseClone();

        /// <summary>The same values for the shared analysis of Xrm.Workflow.Core.</summary>
        public AnalysisSettings ToAnalysisSettings() => new AnalysisSettings
        {
            AutomaticStep = AutomaticStep,
            ConditionBranch = ConditionBranch,
            NestingLevel = NestingLevel,
            RelatedRecord = RelatedRecord,
            EmailTemplate = EmailTemplate,
            WaitTimeout = WaitTimeout,
            WaitCondition = WaitCondition,
            ChildWorkflow = ChildWorkflow,
            CustomActivity = CustomActivity,
            ActionCall = ActionCall,
            RealTime = RealTime,
            UnknownStep = UnknownStep,
            SimpleMax = SimpleMax,
            MediumMax = MediumMax,
            ComplexMax = ComplexMax,
            SimpleDays = SimpleDays,
            MediumDays = MediumDays,
            ComplexDays = ComplexDays,
            RedesignDays = RedesignDays,
            UnusedAfterDays = UnusedAfterDays,
        };
    }
}
