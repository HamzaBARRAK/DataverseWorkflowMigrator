using System;
using System.ComponentModel;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.XTB.Localization;

namespace DataverseWorkflowMigrator.XTB.Controls
{
    /// <summary>Edits a copy of the score weights, thresholds and effort; the caller keeps it only on OK.</summary>
    internal sealed class ScoreSettingsDialog : Form
    {
        private readonly PropertyGrid _grid = new PropertyGrid { Dock = DockStyle.Fill, ToolbarVisible = false, PropertySort = PropertySort.Categorized };

        public ScoreSettingsDialog(ScoreSettings settings)
        {
            Settings = settings.Clone();
            Text = L.T("Score.Title");
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(520, 640);
            MinimumSize = new Size(420, 420);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(6) };
            var cancel = new Button { Text = L.T("Dialog.Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true };
            var ok = new Button { Text = L.T("Dialog.Ok"), DialogResult = DialogResult.OK, AutoSize = true };
            var reset = new Button { Text = L.T("Score.Reset"), AutoSize = true };
            reset.Click += (s, e) =>
            {
                Settings = new ScoreSettings();
                _grid.SelectedObject = new Localized(Settings);
            };
            buttons.Controls.AddRange(new Control[] { cancel, ok, reset });
            var help = new Label { Dock = DockStyle.Top, Text = L.T("Score.Help"), AutoSize = false, Height = 40, Padding = new Padding(6) };

            _grid.SelectedObject = new Localized(Settings);
            Controls.Add(_grid);
            Controls.Add(help);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public ScoreSettings Settings { get; private set; }

        /// <summary>Shows the score settings with the labels of the screen language (French texts in <see cref="L"/>, English attributes otherwise).</summary>
        private sealed class Localized : CustomTypeDescriptor
        {
            private readonly ScoreSettings _settings;

            public Localized(ScoreSettings settings) : base(TypeDescriptor.GetProvider(settings).GetTypeDescriptor(settings))
            {
                _settings = settings;
            }

            public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) =>
                new PropertyDescriptorCollection(base.GetProperties(attributes).Cast<PropertyDescriptor>().Select(p => (PropertyDescriptor)new Property(p)).ToArray());

            public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

            public override object GetPropertyOwner(PropertyDescriptor? pd) => _settings;

            private sealed class Property : PropertyDescriptor
            {
                private readonly PropertyDescriptor _inner;
                private readonly string[] _french;

                public Property(PropertyDescriptor inner) : base(inner)
                {
                    _inner = inner;
                    _french = L.FrenchOr("Score." + inner.Name, string.Empty).Split('|');
                }

                public override string DisplayName => _french.Length == 2 ? _french[0] : _inner.DisplayName;
                public override string Description => _french.Length == 2 ? _french[1] : _inner.Description;
                public override string Category => L.FrenchOr("Score.Cat." + _inner.Category, _inner.Category);
                public override Type ComponentType => _inner.ComponentType;
                public override bool IsReadOnly => _inner.IsReadOnly;
                public override Type PropertyType => _inner.PropertyType;
                public override bool CanResetValue(object component) => _inner.CanResetValue(component);
                public override object? GetValue(object? component) => _inner.GetValue(component);
                public override void ResetValue(object component) => _inner.ResetValue(component);
                public override void SetValue(object? component, object? value) => _inner.SetValue(component, value);
                public override bool ShouldSerializeValue(object component) => _inner.ShouldSerializeValue(component);
            }
        }
    }
}
