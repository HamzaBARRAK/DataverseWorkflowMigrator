using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DataverseWorkflowMigrator.Core.Audit;

namespace DataverseWorkflowMigrator.Core.Export
{
    /// <summary>
    /// Excel export of the audit: one row per workflow, a summary by level and a summary by table (specification,
    /// "Audit deliverable"). Written by <see cref="XlsxWriter"/>, without any dependency.
    /// </summary>
    public sealed class XlsxAuditExporter : IAuditExporter
    {
        public string Extension => ".xlsx";

        public void Export(AuditReport report, Stream output)
        {
            XlsxWriter.Write(output, new[] { Workflows(report), ByLevel(report), ByTable(report) });
        }

        private static XlsxSheet Workflows(AuditReport report)
        {
            var sheet = new XlsxSheet("Workflows", new[]
            {
                "Name", "Table", "Triggers", "Mode", "Status", "Managed", "Owner", "Modified on", "Level", "Score", "Score details",
                "Runs (30 days)", "Failures (30 days)", "Failure rate", "Runs (90 days)", "Last run", "History", "Recommended target",
                "Effort (days)", "Convertible", "Converted flow", "Workflow id",
            });
            foreach (var row in report.Workflows)
            {
                var definition = row.Definition;
                var stats = row.Statistics;
                sheet.Add(
                    definition.Name,
                    definition.PrimaryEntity,
                    definition.Trigger.ToString(),
                    definition.Mode == Xrm.Workflow.Core.Model.WorkflowMode.RealTime ? "Real-time" : "Background",
                    definition.IsActivated ? "Activated" : "Draft",
                    definition.IsManaged,
                    definition.OwnerName,
                    definition.ModifiedOn,
                    row.Complexity.Level.ToString(),
                    row.Complexity.Score,
                    string.Join("; ", row.Complexity.Items.Select(i => i.ToString()).Concat(row.Complexity.RedesignReasons)),
                    stats?.Runs30Days,
                    stats?.Failures30Days,
                    stats?.FailureRate is double rate ? XlsxNumber.Percent(rate) : (object?)null,
                    stats?.Runs90Days,
                    stats?.LastRun,
                    History(report, row),
                    row.Target.ToString(),
                    row.Target == RecommendedTarget.Deactivate ? 0 : row.EffortDays,
                    row.CanConvert ? "Yes" : row.ConversionBlocker,
                    row.ConvertedFlow == null ? null : row.ConvertedFlow.Name + (row.ConvertedFlow.IsOn ? " (on)" : " (off)"),
                    definition.Id.ToString());
            }
            sheet.Widths[0] = 40;
            sheet.Widths[10] = 50;
            sheet.Widths[19] = 50;
            sheet.Widths[20] = 40;
            return sheet;
        }

        private static string History(AuditReport report, WorkflowAudit row)
        {
            if (!report.StatisticsLoaded) return "Not loaded";
            if (row.Definition.Mode == Xrm.Workflow.Core.Model.WorkflowMode.RealTime) return "Real-time: no system job";
            if (row.Definition.DeletesCompletedJobs) return "Incomplete: completed jobs are deleted";
            if (row.Statistics?.Truncated ?? false) return "Truncated at 50,000 jobs";
            return "Complete";
        }

        private static XlsxSheet ByLevel(AuditReport report)
        {
            var sheet = new XlsxSheet("By level", new[] { "Level", "Workflows", "Activated", "Convertible", "Effort (days)" });
            foreach (ComplexityLevel level in Enum.GetValues(typeof(ComplexityLevel)))
            {
                var rows = report.Workflows.Where(w => w.Complexity.Level == level).ToList();
                sheet.Add(level.ToString(), rows.Count, rows.Count(r => r.Definition.IsActivated), rows.Count(r => r.CanConvert), Effort(rows));
            }
            sheet.Add("Total", report.Workflows.Count, report.Workflows.Count(r => r.Definition.IsActivated), report.Workflows.Count(r => r.CanConvert), Effort(report.Workflows));
            return sheet;
        }

        private static XlsxSheet ByTable(AuditReport report)
        {
            var sheet = new XlsxSheet("By table", new[] { "Table", "Workflows", "Simple", "Medium", "Complex", "Redesign", "Runs (30 days)", "Effort (days)" });
            foreach (var group in report.Workflows.GroupBy(w => w.Definition.PrimaryEntity, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var rows = group.ToList();
                sheet.Add(
                    group.Key,
                    rows.Count,
                    rows.Count(r => r.Complexity.Level == ComplexityLevel.Simple),
                    rows.Count(r => r.Complexity.Level == ComplexityLevel.Medium),
                    rows.Count(r => r.Complexity.Level == ComplexityLevel.Complex),
                    rows.Count(r => r.Complexity.Level == ComplexityLevel.Redesign),
                    report.StatisticsLoaded ? rows.Sum(r => r.Statistics?.Runs30Days ?? 0) : (object?)null,
                    Effort(rows));
            }
            return sheet;
        }

        private static XlsxNumber Effort(IEnumerable<WorkflowAudit> rows) =>
            XlsxNumber.Decimal(rows.Where(r => r.Target != RecommendedTarget.Deactivate).Sum(r => r.EffortDays));
    }
}
