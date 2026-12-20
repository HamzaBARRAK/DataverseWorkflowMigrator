using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Export;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.Core.Gaps;
using DataverseWorkflowMigrator.Dataverse;
using DataverseWorkflowMigrator.XTB.Controls;
using DataverseWorkflowMigrator.XTB.Localization;
using McTools.Xrm.Connection;
using Microsoft.Xrm.Sdk;
using XrmToolBox.Extensibility;
using SolutionInfo = DataverseWorkflowMigrator.Core.Abstractions.SolutionInfo;

namespace DataverseWorkflowMigrator.XTB
{
    /// <summary>
    /// Main screen: Audit and Conversion tabs. Only orchestration lives here; the work is done by the core libraries.
    /// The tool is read-only: it sends read requests only, and the conversion produces files.
    /// </summary>
    public class DataverseWorkflowMigratorControl : PluginControlBase
    {
        private readonly ToolStrip _toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };
        private readonly ToolStripButton _load = new ToolStripButton { DisplayStyle = ToolStripItemDisplayStyle.Text };
        private readonly ToolStripLabel _solutionLabel = new ToolStripLabel();
        private readonly ToolStripComboBox _solution = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = 260 };
        private readonly ToolStripButton _drafts = new ToolStripButton { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text };
        private readonly ToolStripButton _history = new ToolStripButton { CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Text };
        private readonly ToolStripButton _export = new ToolStripButton { DisplayStyle = ToolStripItemDisplayStyle.Text, Enabled = false };
        private readonly ToolStripButton _convert = new ToolStripButton { DisplayStyle = ToolStripItemDisplayStyle.Text, Enabled = false };
        private readonly ToolStripButton _score = new ToolStripButton { DisplayStyle = ToolStripItemDisplayStyle.Text };
        private readonly ToolStripDropDownButton _language = new ToolStripDropDownButton { Alignment = ToolStripItemAlignment.Right, DisplayStyle = ToolStripItemDisplayStyle.Text };
        private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage _auditPage = new TabPage();
        private readonly TabPage _conversionPage = new TabPage();
        private readonly AuditPanel _audit = new AuditPanel();
        private readonly ConversionPanel _conversion = new ConversionPanel();

        private PluginSettings _settings;
        private IMetadataSource? _metadata;

        public DataverseWorkflowMigratorControl()
        {
            if (!SettingsManager.Instance.TryLoad(GetType(), out _settings) || _settings == null) _settings = new PluginSettings();
            L.Language = _settings.EffectiveLanguage;

            _toolbar.Items.AddRange(new ToolStripItem[]
            {
                _load, new ToolStripSeparator(), _solutionLabel, _solution, _drafts, _history, new ToolStripSeparator(),
                _export, new ToolStripSeparator(), _convert, new ToolStripSeparator(), _score, _language,
            });
            _language.DropDownItems.Add(new ToolStripMenuItem("English", null, (s, e) => SetLanguage("en")));
            _language.DropDownItems.Add(new ToolStripMenuItem("Français", null, (s, e) => SetLanguage("fr")));
            _drafts.Checked = _settings.IncludeDrafts;
            _history.Checked = _settings.LoadHistory;

            _auditPage.Controls.Add(_audit);
            _conversionPage.Controls.Add(_conversion);
            _tabs.TabPages.Add(_auditPage);
            _tabs.TabPages.Add(_conversionPage);
            Controls.Add(_tabs);
            Controls.Add(_toolbar);

            _conversion.LoadSettings(_settings);
            _load.Click += (s, e) => ExecuteMethod(LoadWorkflows);
            _export.Click += (s, e) => Export();
            _convert.Click += (s, e) => StartConversion();
            _score.Click += (s, e) => EditScoreSettings();
            _audit.SelectionChanged += (s, e) => _convert.Enabled = _audit.SelectedAudits.Count == 1;
            _audit.OpenRequested += (s, row) => OpenInDataverse(row);
            _conversion.PreviewRequested += (s, e) => ExecuteMethod(Preview);
            _conversion.GenerateRequested += (s, e) => ExecuteMethod(Generate);

            ApplyTexts();
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            _metadata = null;
            _audit.SetReport(null);
            _conversion.Show(null, null);
            _export.Enabled = false;
            ExecuteMethod(LoadSolutions);
        }

        public override void ClosingPlugin(PluginCloseInfo info)
        {
            SaveSettings();
            base.ClosingPlugin(info);
        }

        // ----- Audit -----

        private void LoadSolutions()
        {
            var source = new DataverseWorkflowSource(Service);
            WorkAsync(new WorkAsyncInfo
            {
                Message = L.T("Work.Solutions"),
                Work = (worker, args) => args.Result = source.GetSolutions(CancellationToken.None),
                PostWorkCallBack = args =>
                {
                    _solution.Items.Clear();
                    _solution.Items.Add(L.T("Toolbar.AllSolutions"));
                    if (args.Error == null)
                        foreach (var solution in (IReadOnlyList<SolutionInfo>)args.Result) _solution.Items.Add(solution);
                    _solution.SelectedIndex = 0;
                },
            });
        }

        private void LoadWorkflows()
        {
            SaveSettings();
            var query = new WorkflowQuery
            {
                IncludeDeactivated = _drafts.Checked,
                SolutionId = (_solution.SelectedItem as SolutionInfo)?.Id,
            };
            var loadHistory = _history.Checked;
            var service = new AuditService(new DataverseWorkflowSource(Service), (_settings.Score ??= new ScoreSettings()).Clone());

            WorkAsync(new WorkAsyncInfo
            {
                Message = L.T("Work.Loading"),
                IsCancelable = true,
                Work = (worker, args) =>
                {
                    using (var cancellation = new CancellationTokenSource())
                    using (new System.Threading.Timer(_ => { if (worker.CancellationPending) cancellation.Cancel(); }, null, 200, 200))
                        args.Result = service.Run(query, loadHistory, text => worker.ReportProgress(0, text), cancellation.Token);
                },
                ProgressChanged = e => SetWorkingMessage(e.UserState as string ?? L.T("Work.Loading")),
                PostWorkCallBack = args =>
                {
                    if (args.Cancelled || args.Error is OperationCanceledException || args.Error?.InnerException is OperationCanceledException)
                    {
                        SetWorkingMessage(L.T("Work.Cancelled"));
                        return;
                    }
                    if (args.Error != null)
                    {
                        ShowErrorDialog(args.Error, L.T("Error.Load"));
                        return;
                    }
                    _audit.SetReport((AuditReport)args.Result);
                    _export.Enabled = true;
                    _tabs.SelectedTab = _auditPage;
                },
            });
        }

        private void Export()
        {
            var report = _audit.Report;
            if (report == null) return;
            IAuditExporter exporter = new XlsxAuditExporter();
            using (var dialog = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = Safe("Workflow audit - " + EnvironmentName() + " - " + report.CreatedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) + exporter.Extension,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var file = File.Create(dialog.FileName)) exporter.Export(report, file);
                }
                catch (Exception ex)
                {
                    ShowErrorDialog(ex, L.T("Error.Export"));
                    return;
                }
                if (MessageBox.Show(this, L.F("Work.Exported", dialog.FileName), L.T("Toolbar.Export"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
            }
        }

        /// <summary>Edits the score settings; a loaded audit is scored again at once, without reading the environment.</summary>
        private void EditScoreSettings()
        {
            using (var dialog = new ScoreSettingsDialog(_settings.Score ??= new ScoreSettings()))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _settings.Score = dialog.Settings;
            }
            SaveSettings();

            var report = _audit.Report;
            if (report == null) return;
            var service = new AuditService(new DataverseWorkflowSource(Service), _settings.Score.Clone());
            var statistics = report.Workflows.Where(w => w.Statistics != null).ToDictionary(w => w.Definition.Id, w => w.Statistics!);
            _audit.SetReport(new AuditReport(report.Workflows.Select(w =>
            {
                var row = service.Audit(w.Definition, report.StatisticsLoaded ? statistics : null);
                row.ConvertedFlow = w.ConvertedFlow;
                return row;
            }), report.CreatedOn, report.StatisticsLoaded));
        }

        private void OpenInDataverse(WorkflowAudit row)
        {
            var url = ConnectionDetail?.WebApplicationUrl;
            if (string.IsNullOrEmpty(url)) return;
            Process.Start(new ProcessStartInfo(url!.TrimEnd('/') + "/sfa/workflow/edit.aspx?id=%7b" + row.Definition.Id.ToString("D") + "%7d") { UseShellExecute = true });
        }

        // ----- Conversion -----

        private void StartConversion()
        {
            var selected = _audit.SelectedAudits;
            if (selected.Count != 1)
            {
                MessageBox.Show(this, L.T("Conv.SelectOne"), L.T("Toolbar.Convert"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var row = selected[0];
            if (!row.CanConvert)
            {
                MessageBox.Show(this, L.F("Conv.NotAllowed", row.ConversionBlocker), L.T("Toolbar.Convert"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (row.ConvertedFlow != null
                && MessageBox.Show(this, L.F("Conv.AlreadyConverted", row.ConvertedFlow.Name, L.T(row.ConvertedFlow.IsOn ? "Flow.On" : "Flow.Off")), L.T("Toolbar.Convert"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            _conversion.Show(row, null);
            _tabs.SelectedTab = _conversionPage;
            ExecuteMethod(Preview);
        }

        private void Preview() => GenerateFlow(null);

        private void Generate() => GenerateFlow(SaveSolution);

        /// <summary>
        /// Generates the flow and the child flows it calls (reads table metadata and, when needed, the child workflows), shows them,
        /// then runs <paramref name="then"/> on the UI thread.
        /// </summary>
        private void GenerateFlow(Action<IReadOnlyList<GeneratedFlow>>? then)
        {
            var row = _conversion.Workflow;
            if (row == null) return;
            SaveSettings();
            var metadata = _metadata ??= new DataverseMetadataSource(Service);
            var generator = new FlowGenerator(metadata, _settings.ToFlowSettings(L.Language));
            var source = new DataverseWorkflowSource(Service);
            var loaded = (_audit.Report?.Workflows ?? Array.Empty<WorkflowAudit>()).ToDictionary(w => w.Definition.Id, w => w.Model);
            WorkAsync(new WorkAsyncInfo
            {
                Message = L.T("Work.Metadata"),
                Work = (worker, args) => args.Result = FlowBundle.Build(generator, row.Model, id =>
                {
                    if (loaded.TryGetValue(id, out var model)) return model;
                    var definition = source.GetWorkflows(new WorkflowQuery { Ids = new[] { id }, IncludeDeactivated = true }, CancellationToken.None).FirstOrDefault();
                    return definition == null ? null : AuditService.BuildModel(definition);
                }),
                PostWorkCallBack = args =>
                {
                    if (args.Error != null)
                    {
                        ShowErrorDialog(args.Error, L.T("Error.Conversion"));
                        return;
                    }
                    var flows = (IReadOnlyList<GeneratedFlow>)args.Result;
                    _conversion.Show(row, flows);
                    then?.Invoke(flows);
                },
            });
        }

        /// <summary>Writes the solution zip (the flow and its child flows) and the gap report next to it. Nothing is sent to the environment.</summary>
        private void SaveSolution(IReadOnlyList<GeneratedFlow> flows)
        {
            var flow = flows[0];
            using (var dialog = new SaveFileDialog
            {
                Filter = "Solution (*.zip)|*.zip",
                FileName = Safe(_settings.SolutionUniqueName + " - " + flow.Source.Name) + ".zip",
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var reportPath = Path.ChangeExtension(dialog.FileName, null) + " - gap report.md";
                try
                {
                    using (var file = File.Create(dialog.FileName))
                        SolutionPackageWriter.Write(file, _settings.ToSolutionSettings(), _settings.ConnectionReferenceLogicalName, flows);
                    File.WriteAllText(reportPath, ConversionPanel.Reports(flows, L.Language), new UTF8Encoding(false));
                }
                catch (Exception ex)
                {
                    ShowErrorDialog(ex, L.T("Error.Conversion"));
                    return;
                }
                if (MessageBox.Show(this, L.F("Conv.Saved", dialog.FileName, reportPath), L.T("Conv.Generate"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + dialog.FileName + "\"") { UseShellExecute = true });
            }
        }

        // ----- Texts and settings -----

        private void SetLanguage(string language)
        {
            _settings.Language = language;
            L.Language = language;
            SaveSettings();
            ApplyTexts();
        }

        private void ApplyTexts()
        {
            _load.Text = L.T("Toolbar.Load");
            _solutionLabel.Text = L.T("Toolbar.Solution");
            _drafts.Text = L.T("Toolbar.Drafts");
            _history.Text = L.T("Toolbar.History");
            _export.Text = L.T("Toolbar.Export");
            _convert.Text = L.T("Toolbar.Convert");
            _score.Text = L.T("Toolbar.Score");
            _language.Text = L.T("Toolbar.Language") + ": " + (L.IsFrench ? "FR" : "EN");
            _auditPage.Text = L.T("Tab.Audit");
            _conversionPage.Text = L.T("Tab.Conversion");
            if (_solution.Items.Count > 0 && !(_solution.Items[0] is SolutionInfo))
            {
                var index = _solution.SelectedIndex;
                _solution.Items[0] = L.T("Toolbar.AllSolutions");
                _solution.SelectedIndex = index;
            }
            _audit.ApplyTexts();
            _conversion.ApplyTexts();
        }

        private void SaveSettings()
        {
            _settings.IncludeDrafts = _drafts.Checked;
            _settings.LoadHistory = _history.Checked;
            _conversion.SaveSettings(_settings);
            SettingsManager.Instance.Save(GetType(), _settings);
        }

        private string EnvironmentName() => ConnectionDetail?.ConnectionName ?? ConnectionDetail?.Organization ?? "environment";

        private static string Safe(string fileName)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string(fileName.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }
    }
}
