using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.XTB.Localization;
using Xrm.Workflow.Core.Analysis;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.XTB.Controls
{
    /// <summary>Audit tab: summary band, sortable grid of workflows, steps and details of the selected one. Display only.</summary>
    internal sealed class AuditPanel : UserControl
    {
        private readonly Label _summary = new Label { Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0), Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };
        private readonly Label _filterLabel = new Label { AutoSize = true, Margin = new Padding(6, 7, 3, 0) };
        private readonly TextBox _filter = new TextBox { Width = 260 };
        private readonly DataGridView _grid = new DataGridView();
        private readonly TreeView _steps = new TreeView { Dock = DockStyle.Fill, ShowNodeToolTips = true, HideSelection = false };
        private readonly TextBox _details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        private readonly GroupBox _stepsBox = new GroupBox { Dock = DockStyle.Fill };
        private readonly GroupBox _detailsBox = new GroupBox { Dock = DockStyle.Fill };
        private readonly ContextMenuStrip _menu = new ContextMenuStrip();
        private readonly ToolStripMenuItem _open = new ToolStripMenuItem();
        private readonly ToolStripMenuItem _copy = new ToolStripMenuItem();

        private AuditReport? _report;
        private List<WorkflowAudit> _rows = new List<WorkflowAudit>();
        private string _sortColumn = "Name";
        private bool _sortDescending;
        private bool _binding;

        public AuditPanel()
        {
            Dock = DockStyle.Fill;

            var filterBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, WrapContents = false };
            filterBar.Controls.Add(_filterLabel);
            filterBar.Controls.Add(_filter);
            _filter.TextChanged += (s, e) => Bind();

            ConfigureGrid();

            _steps.ImageList = StepTree.CreateImages();
            _stepsBox.Controls.Add(_steps);
            _detailsBox.Controls.Add(_details);

            var right = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            right.Panel1.Controls.Add(_stepsBox);
            right.Panel2.Controls.Add(_detailsBox);

            var split = new SplitContainer { Dock = DockStyle.Fill };
            split.Panel1.Controls.Add(_grid);
            split.Panel2.Controls.Add(right);

            Controls.Add(split);
            Controls.Add(filterBar);
            Controls.Add(_summary);

            Load += (s, e) =>
            {
                split.SplitterDistance = Math.Max(200, (int)(Width * 0.6));
                right.SplitterDistance = Math.Max(100, (int)(right.Height * 0.6));
            };

            _menu.Items.Add(_open);
            _menu.Items.Add(_copy);
            _open.Click += (s, e) => { var row = SelectedAudits.FirstOrDefault(); if (row != null) OpenRequested?.Invoke(this, row); };
            _copy.Click += (s, e) => { var row = SelectedAudits.FirstOrDefault(); if (row != null) Clipboard.SetText(row.Definition.Name); };
            _grid.ContextMenuStrip = _menu;

            ApplyTexts();
        }

        public event EventHandler? SelectionChanged;

        /// <summary>"Open in Dataverse" on a row.</summary>
        public event EventHandler<WorkflowAudit>? OpenRequested;

        public IReadOnlyList<WorkflowAudit> SelectedAudits =>
            _grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r => r.Index).Select(r => r.Tag as WorkflowAudit).Where(a => a != null).Select(a => a!).ToList();

        public AuditReport? Report => _report;

        public void SetReport(AuditReport? report)
        {
            _report = report;
            Bind();
        }

        public void ApplyTexts()
        {
            _filterLabel.Text = L.T("Audit.Filter");
            _stepsBox.Text = L.T("Audit.Steps");
            _detailsBox.Text = L.T("Audit.Details");
            _open.Text = L.T("Audit.OpenInDataverse");
            _copy.Text = L.T("Audit.CopyName");
            foreach (DataGridViewColumn column in _grid.Columns) column.HeaderText = L.T("Col." + column.Name);
            Bind();
        }

        private void ConfigureGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = true;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.BackgroundColor = SystemColors.Window;
            _grid.BorderStyle = BorderStyle.None;
            foreach (var name in new[] { "Name", "Table", "Triggers", "Mode", "Status", "Level", "Score", "Runs30", "FailureRate", "LastRun", "Target", "Convertible", "ConvertedFlow" })
            {
                var column = new DataGridViewTextBoxColumn { Name = name, SortMode = DataGridViewColumnSortMode.Programmatic, Width = name == "Name" ? 260 : name == "Triggers" || name == "Target" || name == "ConvertedFlow" ? 150 : 85 };
                if (name == "Score" || name == "Runs30" || name == "FailureRate") column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                _grid.Columns.Add(column);
            }
            _grid.ColumnHeaderMouseClick += (s, e) =>
            {
                var name = _grid.Columns[e.ColumnIndex].Name;
                _sortDescending = name == _sortColumn && !_sortDescending;
                _sortColumn = name;
                Bind();
            };
            _grid.SelectionChanged += (s, e) =>
            {
                if (_binding) return;
                ShowDetails(SelectedAudits.FirstOrDefault());
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            };
            _grid.CellMouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
                if (!_grid.Rows[e.RowIndex].Selected)
                {
                    _grid.ClearSelection();
                    _grid.Rows[e.RowIndex].Selected = true;
                }
            };
        }

        private void Bind()
        {
            var selected = new HashSet<Guid>(SelectedAudits.Select(a => a.Definition.Id));
            _binding = true;
            try
            {
                BindRows(selected);
            }
            finally
            {
                _binding = false;
            }
            ShowDetails(SelectedAudits.FirstOrDefault());
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        private void BindRows(HashSet<Guid> selected)
        {
            _grid.Rows.Clear();
            if (_report == null)
            {
                _summary.Text = L.T("Audit.Empty");
                return;
            }

            var filter = _filter.Text.Trim();
            _rows = Sort(_report.Workflows.Where(w => filter.Length == 0
                || w.Definition.Name.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) >= 0
                || w.Definition.PrimaryEntity.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();

            _summary.Text = L.F("Audit.Summary", _report.Workflows.Count,
                _report.Count(ComplexityLevel.Simple), _report.Count(ComplexityLevel.Medium), _report.Count(ComplexityLevel.Complex), _report.Count(ComplexityLevel.Redesign),
                _report.Workflows.Count(w => w.CanConvert), _report.TotalEffortDays);

            foreach (var row in _rows)
            {
                var stats = row.Statistics;
                var index = _grid.Rows.Add(
                    row.Definition.Name,
                    row.Definition.PrimaryEntity,
                    row.Definition.Trigger.ToString(),
                    L.T(row.Definition.Mode == WorkflowMode.RealTime ? "Mode.RealTime" : "Mode.Background"),
                    L.T(row.Definition.IsActivated ? "Status.Activated" : "Status.Draft"),
                    L.T("Level." + row.Complexity.Level),
                    row.Complexity.Score,
                    stats == null ? string.Empty : stats.Runs30Days.ToString("N0", CultureInfo.CurrentCulture) + (row.HistoryIncomplete ? " *" : string.Empty),
                    stats?.FailureRate is double rate ? rate.ToString("P0", CultureInfo.CurrentCulture) : string.Empty,
                    stats?.LastRun?.ToString("g", CultureInfo.CurrentCulture) ?? string.Empty,
                    L.T("Target." + row.Target),
                    L.T(row.CanConvert ? "Yes" : "No"),
                    row.ConvertedFlow == null ? string.Empty : L.T(row.ConvertedFlow.IsOn ? "Flow.On" : "Flow.Off"));
                var gridRow = _grid.Rows[index];
                gridRow.Tag = row;
                gridRow.Cells["Level"].Style.BackColor = LevelColor(row.Complexity.Level);
                if (!row.Definition.IsActivated) gridRow.DefaultCellStyle.ForeColor = SystemColors.GrayText;
                if (selected.Contains(row.Definition.Id)) gridRow.Selected = true;
            }
            foreach (DataGridViewColumn column in _grid.Columns)
                column.HeaderCell.SortGlyphDirection = column.Name == _sortColumn ? (_sortDescending ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
            if (selected.Count == 0) _grid.ClearSelection();
        }

        private IEnumerable<WorkflowAudit> Sort(IEnumerable<WorkflowAudit> rows)
        {
            Func<WorkflowAudit, IComparable?> key;
            switch (_sortColumn)
            {
                case "Table": key = w => w.Definition.PrimaryEntity; break;
                case "Triggers": key = w => w.Definition.Trigger.ToString(); break;
                case "Mode": key = w => w.Definition.Mode; break;
                case "Status": key = w => w.Definition.IsActivated; break;
                case "Level": key = w => w.Complexity.Level; break;
                case "Score": key = w => w.Complexity.Score; break;
                case "Runs30": key = w => w.Statistics?.Runs30Days ?? -1; break;
                case "FailureRate": key = w => w.Statistics?.FailureRate ?? -1; break;
                case "LastRun": key = w => w.Statistics?.LastRun ?? DateTime.MinValue; break;
                case "Target": key = w => w.Target; break;
                case "Convertible": key = w => w.CanConvert; break;
                case "ConvertedFlow": key = w => w.ConvertedFlow?.Name ?? string.Empty; break;
                default: key = w => w.Definition.Name; break;
            }
            var ordered = _sortDescending ? rows.OrderByDescending(key) : rows.OrderBy(key);
            return ordered.ThenBy(w => w.Definition.Name, StringComparer.CurrentCultureIgnoreCase);
        }

        private void ShowDetails(WorkflowAudit? row)
        {
            StepTree.Fill(_steps, row?.Model, StepTree.Classify);
            if (row == null)
            {
                _details.Text = string.Empty;
                return;
            }

            var text = new StringBuilder();
            text.AppendLine(row.Definition.Name);
            text.AppendLine(row.Definition.PrimaryEntity + " · " + row.Definition.Trigger + " · " + (row.Definition.OwnerName ?? string.Empty));
            text.AppendLine();
            text.AppendLine(L.F("Details.Score", row.Complexity.Score, L.T("Level." + row.Complexity.Level)));
            foreach (var item in row.Complexity.Items) text.AppendLine("  " + WorkflowAudit.Describe(item));
            if (row.Complexity.RedesignMessage != null) text.AppendLine("  ! " + row.Complexity.RedesignMessage);
            text.AppendLine(L.F("Details.Effort", row.EffortDays));
            text.AppendLine();
            text.AppendLine(row.CanConvert ? L.T("Details.Convertible") : L.F("Details.NotConvertible", row.ConversionBlocker));
            if (row.ConvertedFlow != null)
                text.AppendLine(L.F("Details.ConvertedFlow", row.ConvertedFlow.Name, L.T(row.ConvertedFlow.IsOn ? "Flow.On" : "Flow.Off")));
            text.AppendLine();
            if (row.Definition.Mode == WorkflowMode.RealTime) text.AppendLine(L.T("Details.RealTimeHistory"));
            else if (row.Statistics == null) text.AppendLine(L.T("Details.HistoryNotLoaded"));
            else
            {
                var stats = row.Statistics;
                text.AppendLine(L.F("Details.History", stats.Runs30Days, stats.Failures30Days, stats.Waiting30Days, stats.Runs90Days,
                    stats.LastRun?.ToString("g", CultureInfo.CurrentCulture) ?? L.T("Details.Never")));
            }
            if (row.Definition.DeletesCompletedJobs) text.AppendLine(L.T("Details.HistoryIncomplete"));
            _details.Text = text.ToString().Replace("\n", Environment.NewLine).Replace("\r\r", "\r");
        }

        private static Color LevelColor(ComplexityLevel level)
        {
            switch (level)
            {
                case ComplexityLevel.Simple: return Color.FromArgb(0xDF, 0xF2, 0xE3);
                case ComplexityLevel.Medium: return Color.FromArgb(0xFF, 0xF4, 0xD6);
                case ComplexityLevel.Complex: return Color.FromArgb(0xFD, 0xE4, 0xCF);
                default: return Color.FromArgb(0xF8, 0xD7, 0xDA);
            }
        }
    }
}
