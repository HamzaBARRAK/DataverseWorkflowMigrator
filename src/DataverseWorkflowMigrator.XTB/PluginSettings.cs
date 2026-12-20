using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;

namespace DataverseWorkflowMigrator.XTB
{
    /// <summary>Settings saved by XrmToolBox for this tool (XML serialised: public, parameterless constructor).</summary>
    public class PluginSettings
    {
        /// <summary>"en" or "fr" once picked in the toolbar; empty before: the language of Windows is used (French for a French Windows, English otherwise).</summary>
        public string? Language { get; set; }

        public string EffectiveLanguage =>
            Language == "en" || Language == "fr" ? Language!
            : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";
        public bool IncludeDrafts { get; set; } = true;
        public bool LoadHistory { get; set; } = true;

        public string NamePrefix { get; set; } = "[DWM] ";
        public string ConnectionReferenceLogicalName { get; set; } = "dwm_sharedcommondataserviceforapps";

        /// <summary>0: closest to the workflow; otherwise a <see cref="FlowRunAs"/> value.</summary>
        public int RunAs { get; set; }

        public string SolutionUniqueName { get; set; } = "DWMConvertedFlows";
        public string SolutionDisplayName { get; set; } = "Converted flows (Dataverse Workflow Migrator)";
        public string PublisherPrefix { get; set; } = "dwm";

        /// <summary>Weights, thresholds and effort of the complexity score, edited in the Score settings screen.</summary>
        public ScoreSettings Score { get; set; } = new ScoreSettings();

        /// <param name="language">Language of the screens: the gap report and the Manual step texts follow it.</param>
        public FlowGenerationSettings ToFlowSettings(string language) => new FlowGenerationSettings
        {
            Language = language,
            CustomApiPrefix = string.IsNullOrWhiteSpace(PublisherPrefix) ? "dwm" : PublisherPrefix,
            NamePrefix = NamePrefix ?? string.Empty,
            ConnectionReferenceLogicalName = ConnectionReferenceLogicalName,
            RunAs = RunAs == 0 ? (FlowRunAs?)null : (FlowRunAs)RunAs,
        };

        public SolutionSettings ToSolutionSettings() => new SolutionSettings
        {
            UniqueName = SolutionUniqueName,
            DisplayName = SolutionDisplayName,
            PublisherPrefix = PublisherPrefix,
            PublisherUniqueName = PublisherPrefix,
        };
    }
}
