using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Controls
{
    /// <summary>
    /// A context menu for tabs. The theme keeps every such menu until the program ends. A menu that is disposed still keeps the
    /// items that it showed last, and their events lead to the closed panel, which would stay in memory with them.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class TabMenuStrip : ContextMenuStrip
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                DisplayedItems.Clear();
        }
    }
}
