using System.ComponentModel;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.Themes;

namespace HuherkoRemote.UI.Controls
{
    [SupportedOSPlatform("windows")]
    public partial class HuherkoPictureBox : PictureBox
    {
        private ThemeManager _themeManager;

        public HuherkoPictureBox()
        {
            ThemeManager.getInstance().SubscribeUntilDisposed(this, OnCreateControl);
        }

        public HuherkoPictureBox(IContainer container)
        {
            container.Add(this);

            InitializeComponent();
        }

        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            _themeManager = ThemeManager.getInstance();
            if (!_themeManager.ActiveAndExtended) return;
            ForeColor = _themeManager.ActiveTheme.ExtendedPalette.getColor("TextBox_Foreground");
            BackColor = _themeManager.ActiveTheme.ExtendedPalette.getColor("TextBox_Background");
            Invalidate();
        }
    }
}