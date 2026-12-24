using System;
using System.ComponentModel;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;


namespace HuherkoRemote.Connection
{
    [SupportedOSPlatform("windows")]
    public class ConnectionIcon : StringConverter
    {
        public static string[] Icons = { };

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            return new StandardValuesCollection(Icons);
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context)
        {
            return true;
        }

        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context)
        {
            return true;
        }

        public static System.Drawing.Icon? FromString(string iconName)
        {
            try
            {
                string iconPath = $"{GeneralAppInfo.HomePath}\\Icons\\{iconName}.ico";

                if (System.IO.File.Exists(iconPath))
                {
                    // Without a size this would be the picture for 32 pixels, which menus and trees make smaller again.
                    return new System.Drawing.Icon(iconPath, System.Windows.Forms.SystemInformation.SmallIconSize);
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg, $"Couldn't get Icon from String" + Environment.NewLine + ex.Message);
            }

            return null;
        }
    }
}