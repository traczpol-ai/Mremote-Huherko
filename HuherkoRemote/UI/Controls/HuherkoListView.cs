using System.ComponentModel;
using System.Drawing;
using System.Runtime.Versioning;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls.ModelList;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>
    /// A list with the colors of the theme.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal class HuherkoListView : ModelListView
    {
        /// <summary>Whether the lines between the cells have the color of the theme. Must be set before the control is created.</summary>
        [DefaultValue(true)]
        public bool DecorateLines { get; set; } = true;

        public HuherkoListView()
        {
            Font = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point, 0);
            ThemeManager.getInstance().SubscribeUntilDisposed(this, ApplyTheme);
        }

        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            ThemeManager themeManager = ThemeManager.getInstance();
            if (!themeManager.ActiveAndExtended) return;

            ExtendedColorPalette palette = themeManager.ActiveTheme.ExtendedPalette;
            BackColor = palette.getColor("List_Background");
            ForeColor = palette.getColor("List_Item_Foreground");
            SelectedBackColor = palette.getColor("List_Item_Selected_Background");
            SelectedForeColor = palette.getColor("List_Item_Selected_Foreground");
            HeaderBackColor = palette.getColor("List_Header_Background");
            HeaderForeColor = palette.getColor("List_Header_Foreground");

            if (DecorateLines)
            {
                GridLines = false;
                CellBorderColor = palette.getColor("List_Item_Border");
            }

            Invalidate(true);
        }
    }
}
