using System.IO;
using DataverseWorkflowMigrator.Core.Audit;

namespace DataverseWorkflowMigrator.Core.Export
{
    /// <summary>Writes an audit to a file format (Excel today).</summary>
    public interface IAuditExporter
    {
        /// <summary>File extension, with the dot (".xlsx").</summary>
        string Extension { get; }

        void Export(AuditReport report, Stream output);
    }
}
