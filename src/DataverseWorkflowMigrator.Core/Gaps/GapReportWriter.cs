using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DataverseWorkflowMigrator.Core.Flow;

namespace DataverseWorkflowMigrator.Core.Gaps
{
    /// <summary>
    /// Writes gap reports as Markdown, readable as plain text and on GitHub or Azure DevOps, in the language of the report
    /// (<see cref="GapReport.Language"/>).
    /// </summary>
    public static class GapReportWriter
    {
        public static string ToMarkdown(GapReport report)
        {
            var language = report.Language;
            var french = GapText.IsFrench(language);
            string L(string text) => GapText.Label(language, text);
            string T(string text) => GapText.Translate(language, text);

            var md = new StringBuilder();
            md.AppendLine("# " + L("Gap report") + (french ? " : " : ": ") + Escape(report.WorkflowName));
            md.AppendLine();
            md.AppendLine(L("Generated flow") + (french ? " : **" : ": **") + Escape(report.FlowName) + "** (" + L("delivered off, to review before use") + ").");
            md.AppendLine();
            md.AppendLine("## " + L("Conversion rate"));
            md.AppendLine();
            var total = report.Steps.Count;
            md.AppendLine(french
                ? report.Converted + (total <= 1 ? " étape sur " : " étapes sur ") + total + (report.Converted <= 1 ? " convertie" : " converties")
                    + " automatiquement, " + report.Partial + " partiellement, " + report.NotConverted + (report.NotConverted <= 1 ? " non convertie." : " non converties.")
                : report.Converted + " of " + total + (total == 1 ? " step" : " steps") + " converted automatically, " + report.Partial + " partially, " + report.NotConverted + " not converted.");
            md.AppendLine();

            md.AppendLine("## " + L("Steps"));
            md.AppendLine();
            md.AppendLine("| " + L("Step") + " | " + L("Kind") + " | " + L("Result") + " | " + L("Flow action") + " | " + L("Notes") + " |");
            md.AppendLine("| --- | --- | --- | --- | --- |");
            foreach (var step in report.Steps)
            {
                md.AppendLine("| " + Cell(step.StepId + (step.Description == null ? string.Empty : ": " + step.Description))
                    + " | " + Cell(L(step.Kind))
                    + " | " + L(Label(step.Support))
                    + " | " + Cell(step.ActionName ?? "-")
                    + " | " + Cell(string.Join(" ", step.Notes.Select(T))) + " |");
            }
            md.AppendLine();

            Section(md, L("Behaviour differences"), report.BehaviourDifferences.Select(T).ToList());
            Section(md, L("Assumptions"), report.Assumptions.Select(T).ToList());
            Section(md, L("Actions to do"), report.ActionsToDo.Select(T).ToList());
            Section(md, L("Suggested tests"), report.SuggestedTests.Select(T).ToList());
            return md.ToString();
        }

        /// <summary>English result label; translate with <see cref="GapText.Label"/>.</summary>
        public static string Label(StepSupport support)
        {
            switch (support)
            {
                case StepSupport.Automatic: return "Converted";
                case StepSupport.Partial: return "Partial";
                default: return "Not converted";
            }
        }

        private static void Section(StringBuilder md, string title, IReadOnlyCollection<string> lines)
        {
            if (lines.Count == 0) return;
            md.AppendLine("## " + title);
            md.AppendLine();
            foreach (var line in lines.Distinct(StringComparer.Ordinal)) md.AppendLine("- " + Escape(line));
            md.AppendLine();
        }

        private static string Cell(string text) => Escape(text).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

        private static string Escape(string text) => text.Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
