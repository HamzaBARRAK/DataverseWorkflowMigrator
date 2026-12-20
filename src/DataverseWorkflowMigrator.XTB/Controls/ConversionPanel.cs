using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.Core.Gaps;
using DataverseWorkflowMigrator.XTB.Localization;

namespace DataverseWorkflowMigrator.XTB.Controls
{
    /// <summary>
    /// Conversion tab: settings on the right, original steps, generated JSON and gap report in the middle. Display only: the
    /// main control generates the flow and writes the files.
    /// </summary>
    internal sealed class ConversionPanel : UserControl
    {
        private readonly Label _header = new Label { Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0), Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };
        private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage _originalPage = new TabPage();
        private readonly TabPage _jsonPage = new TabPage();
        private readonly TabPage _gapsPage = new TabPage();
        private readonly TreeView _original = new TreeView { Dock = DockStyle.Fill, ShowNodeToolTips = true, HideSelection = false };
        private readonly TextBox _json = Code();
        private readonly TextBox _gaps = Code();

        private readonly GroupBox _settingsBox = new GroupBox { Dock = DockStyle.Fill, Padding = new Padding(8) };
        private readonly Label _prefixLabel = FieldLabel();
        private readonly TextBox _prefix = Field();
        private readonly Label _connectionLabel = FieldLabel();
        private readonly TextBox _connection = Field();
        private readonly Label _runAsLabel = FieldLabel();
        private readonly ComboBox _runAs = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Label _solutionLabel = FieldLabel();
        private readonly TextBox _solution = Field();
        private readonly Label _solutionDisplayLabel = FieldLabel();
        private readonly TextBox _solutionDisplay = Field();
        private readonly Label _publisherLabel = FieldLabel();
        private readonly TextBox _publisher = Field();
        private readonly Button _preview = new Button { Dock = DockStyle.Top, Height = 30 };
        private readonly Button _generate = new Button { Dock = DockStyle.Top, Height = 34, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };

        private WorkflowAudit? _workflow;
        private GeneratedFlow? _flow;
        private IReadOnlyList<GeneratedFlow> _flows = Array.Empty<GeneratedFlow>();

        public ConversionPanel()
        {
            Dock = DockStyle.Fill;
            _original.ImageList = StepTree.CreateImages();
            _originalPage.Controls.Add(_original);
            _jsonPage.Controls.Add(_json);
            _gapsPage.Controls.Add(_gaps);
            _tabs.TabPages.Add(_originalPage);
            _tabs.TabPages.Add(_gapsPage);
            _tabs.TabPages.Add(_jsonPage);

            // Docked Top controls stack in reverse order of addition.
            var fields = new Control[]
            {
                _prefixLabel, _prefix, _connectionLabel, _connection, _runAsLabel, _runAs,
                _solutionLabel, _solution, _solutionDisplayLabel, _solutionDisplay, _publisherLabel, _publisher,
                new Panel { Dock = DockStyle.Top, Height = 12 }, _preview, new Panel { Dock = DockStyle.Top, Height = 6 }, _generate,
            };
            for (var i = fields.Length - 1; i >= 0; i--) _settingsBox.Controls.Add(fields[i]);

            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
            split.Panel1.Controls.Add(_tabs);
            split.Panel2.Controls.Add(_settingsBox);
            Controls.Add(split);
            Controls.Add(_header);
            Load += (s, e) => split.SplitterDistance = Math.Max(200, Width - 320);

            _preview.Click += (s, e) => PreviewRequested?.Invoke(this, EventArgs.Empty);
            _generate.Click += (s, e) => GenerateRequested?.Invoke(this, EventArgs.Empty);
            ApplyTexts();
            Show(null, null);
        }

        public event EventHandler? PreviewRequested;
        public event EventHandler? GenerateRequested;

        public WorkflowAudit? Workflow => _workflow;
        public GeneratedFlow? Flow => _flow;

        /// <summary>The flow of the workflow first, then the child flows generated with it.</summary>
        public IReadOnlyList<GeneratedFlow> Flows => _flows;

        public void ApplyTexts()
        {
            _originalPage.Text = L.T("Conv.Original");
            _jsonPage.Text = L.T("Conv.Json");
            _gapsPage.Text = L.T("Conv.Gaps");
            _settingsBox.Text = L.T("Conv.Settings");
            _prefixLabel.Text = L.T("Conv.Prefix");
            _connectionLabel.Text = L.T("Conv.ConnectionReference");
            _runAsLabel.Text = L.T("Conv.RunAs");
            _solutionLabel.Text = L.T("Conv.Solution");
            _solutionDisplayLabel.Text = L.T("Conv.SolutionDisplay");
            _publisherLabel.Text = L.T("Conv.Publisher");
            _preview.Text = L.T("Conv.Preview");
            _generate.Text = L.T("Conv.Generate");

            var runAs = _runAs.SelectedIndex;
            _runAs.Items.Clear();
            _runAs.Items.AddRange(new object[] { L.T("Conv.RunAs.Same"), L.T("Conv.RunAs.TriggeringUser"), L.T("Conv.RunAs.RecordOwner"), L.T("Conv.RunAs.FlowOwner") });
            _runAs.SelectedIndex = Math.Max(0, runAs);
            Show(_workflow, _flows);
        }

        public void LoadSettings(PluginSettings settings)
        {
            _prefix.Text = settings.NamePrefix;
            _connection.Text = settings.ConnectionReferenceLogicalName;
            _runAs.SelectedIndex = settings.RunAs >= 0 && settings.RunAs <= 3 ? settings.RunAs : 0;
            _solution.Text = settings.SolutionUniqueName;
            _solutionDisplay.Text = settings.SolutionDisplayName;
            _publisher.Text = settings.PublisherPrefix;
        }

        public void SaveSettings(PluginSettings settings)
        {
            settings.NamePrefix = _prefix.Text;
            settings.ConnectionReferenceLogicalName = _connection.Text.Trim();
            settings.RunAs = Math.Max(0, _runAs.SelectedIndex);
            settings.SolutionUniqueName = _solution.Text.Trim();
            settings.SolutionDisplayName = _solutionDisplay.Text.Trim();
            settings.PublisherPrefix = _publisher.Text.Trim();
        }

        /// <summary>Shows a workflow and, once generated, its flow and gap report.</summary>
        public void Show(WorkflowAudit? workflow, IReadOnlyList<GeneratedFlow>? flows)
        {
            _workflow = workflow;
            _flows = flows ?? Array.Empty<GeneratedFlow>();
            var flow = _flow = _flows.FirstOrDefault();
            _preview.Enabled = _generate.Enabled = workflow != null;
            if (workflow == null)
            {
                _header.Text = L.T("Conv.Empty");
                StepTree.Fill(_original, null, StepTree.Classify);
                _json.Text = _gaps.Text = string.Empty;
                return;
            }

            if (flow == null)
            {
                _header.Text = workflow.Definition.Name;
                StepTree.Fill(_original, workflow.Model, StepTree.Classify);
                _json.Text = _gaps.Text = string.Empty;
                return;
            }

            var gaps = flow.Gaps;
            _header.Text = L.F("Conv.Rate", flow.Name, gaps.Converted, gaps.Steps.Count, gaps.Partial, gaps.NotConverted)
                + (_flows.Count > 1 ? " " + L.F("Conv.Children", _flows.Count - 1) : string.Empty);
            StepTree.Fill(_original, workflow.Model, StepTree.FromOutcomes(gaps.Steps));
            // Every flow of the conversion: the flow of the workflow first, then its child flows.
            _json.Text = string.Join(Environment.NewLine + Environment.NewLine, _flows.Select(f =>
                    (_flows.Count > 1 ? "=== " + f.Name + " ===" + Environment.NewLine : string.Empty) + f.ClientData.ToString(Newtonsoft.Json.Formatting.Indented)))
                .Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _gaps.Text = Reports(_flows, L.Language).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }

        /// <summary>The gap reports of the flows of one conversion, in the language of the screens.</summary>
        public static string Reports(IEnumerable<GeneratedFlow> flows, string language) =>
            string.Join(Environment.NewLine + "---" + Environment.NewLine + Environment.NewLine, flows.Select(f =>
            {
                f.Gaps.Language = language;
                return GapReportWriter.ToMarkdown(f.Gaps);
            }));

        private static TextBox Code() => new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font(FontFamily.GenericMonospace, 9f),
            BackColor = SystemColors.Window,
        };

        private static Label FieldLabel() => new Label { Dock = DockStyle.Top, Height = 20, TextAlign = ContentAlignment.BottomLeft };

        private static TextBox Field() => new TextBox { Dock = DockStyle.Top };
    }
}
