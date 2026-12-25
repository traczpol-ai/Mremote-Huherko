using System;
using HuherkoRemote.UI.Controls.ModelList;
using HuherkoRemote.Connection;
using System.Runtime.Versioning;

namespace HuherkoRemote.UI.Controls.ConnectionTree
{
    [SupportedOSPlatform("windows")]
    public class NameColumn : ModelListColumn
    {
        public NameColumn(Func<object, object> imageGetterDelegate)
        {
            AspectName = "Name";
            AspectGetter = item => ((ConnectionInfo)item).Name;
            ImageGetter = imageGetterDelegate;
        }
    }
}