using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using ExternalConnectors.AWS;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Forms
{
    /// <summary>Adds and removes the AWS regions of the user, which are offered besides those the program knows.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class FrmAwsRegions : Form
    {
        private readonly List<(string Code, string Place)> _regions;
        internal readonly ListBox lstRegions = new() { Dock = DockStyle.Fill, IntegralHeight = false };
        internal readonly HuherkoTextBox txtCode = new() { Dock = DockStyle.Fill, MaxLength = 32 };
        internal readonly HuherkoTextBox txtName = new() { Dock = DockStyle.Fill, MaxLength = 100 };
        internal readonly HuherkoLabel lblError = new() { AutoSize = true, Dock = DockStyle.Fill };
        internal readonly HuherkoButton btnAdd = new() { AutoSize = true };
        internal readonly HuherkoButton btnRemove = new() { AutoSize = true, Enabled = false };

        public FrmAwsRegions(IEnumerable<(string Code, string Place)> regions)
        {
            _regions = regions.ToList();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 8.25F);
            Text = Language.Ec2CustomRegions.TrimEnd('.');
            ClientSize = new Size(480, 380);
            MinimumSize = new Size(400, 340);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;

            btnAdd.Text = Language.Add;
            btnAdd.Click += (_, _) => AddRegion();
            btnRemove.Text = Language.Delete;
            btnRemove.Click += (_, _) => RemoveRegion();
            lstRegions.SelectedIndexChanged += (_, _) => btnRemove.Enabled = lstRegions.SelectedIndex >= 0;

            HuherkoButton ok = new() { Text = Language._Ok, DialogResult = DialogResult.OK, AutoSize = true };
            HuherkoButton cancel = new() { Text = Language._Cancel, DialogResult = DialogResult.Cancel, AutoSize = true };
            AcceptButton = ok;
            CancelButton = cancel;
            // Enter in these boxes adds the region instead of closing the window without it.
            foreach (TextBox box in new TextBox[] { txtCode, txtName })
            {
                box.Enter += (_, _) => AcceptButton = btnAdd;
                box.Leave += (_, _) => AcceptButton = ok;
            }

            FlowLayoutPanel buttons = new() { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            buttons.Controls.AddRange([cancel, ok]);

            TableLayoutPanel layout = new() { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            AddRow(new Label { Text = Language.Ec2CustomRegionsHelp, AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 0, 0, 6) }, null, null);
            AddRow(NewLabel(Language.Ec2RegionCode), txtCode, null);
            AddRow(NewLabel(Language.Ec2RegionName), txtName, btnAdd);
            AddRow(lblError, null, null);
            AddRow(lstRegions, null, btnRemove, new RowStyle(SizeType.Percent, 100F));
            AddRow(buttons, null, null);
            Controls.Add(layout);

            ApplyTheme();
            ShowRegions();
            return;

            // A control without one to its right takes the rest of the row, up to the last column if that is used.
            void AddRow(Control left, Control middle, Control right, RowStyle style = null)
            {
                int row = layout.RowCount++;
                layout.RowStyles.Add(style ?? new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(left, 0, row);
                if (middle != null) layout.Controls.Add(middle, 1, row);
                else layout.SetColumnSpan(left, right == null ? 3 : 2);
                if (right != null) layout.Controls.Add(right, 2, row);
            }

            static Label NewLabel(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
        }

        public IReadOnlyList<(string Code, string Place)> Regions => _regions;

        // Apply the dark/light title bar before the window is shown to avoid a white flash.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
        }

        internal void AddRegion()
        {
            string code = AwsRegions.Parse(txtCode.Text);
            if (!AwsRegions.IsCode(code))
            {
                lblError.Text = string.Format(Language.Ec2RegionInvalidOption, code);
                txtCode.Focus();
                return;
            }

            if (AwsRegions.Known.Concat(_regions).Any(region => region.Code == code))
            {
                lblError.Text = string.Format(Language.Ec2RegionListed, code);
                txtCode.Focus();
                return;
            }

            _regions.Add((code, txtName.Text.Trim()));
            lblError.Text = txtCode.Text = txtName.Text = "";
            ShowRegions();
            txtCode.Focus();
        }

        internal void RemoveRegion()
        {
            if (lstRegions.SelectedIndex < 0) return;
            _regions.RemoveAt(lstRegions.SelectedIndex);
            ShowRegions();
        }

        private void ShowRegions()
        {
            lstRegions.Items.Clear();
            lstRegions.Items.AddRange(_regions.Select(region => (object)AwsRegions.Describe(region.Code, (_, text) => text, _regions)).ToArray());
            btnRemove.Enabled = false;
        }

        private void ApplyTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            if (!themeManager.ActiveAndExtended) return;
            ExtendedColorPalette palette = themeManager.ActiveTheme.ExtendedPalette;
            BackColor = palette.getColor("Dialog_Background");
            ForeColor = palette.getColor("Dialog_Foreground");
            lstRegions.BackColor = palette.getColor("TextBox_Background");
            lstRegions.ForeColor = palette.getColor("TextBox_Foreground");
        }
    }
}
