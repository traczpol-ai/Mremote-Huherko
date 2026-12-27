using System.IO;
using System.Runtime.Versioning;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Properties;
using HuherkoRemote.Security.MasterPassword;

namespace HuherkoRemote.App.Initialization
{
    [SupportedOSPlatform("windows")]
    public class CredsAndConsSetup
    {
        public void LoadCredsAndCons()
        {
            Runtime.ConnectionsService.MasterPassword = MasterPasswordGate.ForApplication();
            new SaveConnectionsOnEdit(Runtime.ConnectionsService);

            if (Properties.App.Default.FirstStart && !Properties.OptionsBackupPage.Default.LoadConsFromCustomLocation && !File.Exists(Runtime.ConnectionsService.GetStartupConnectionFileName()))
                Runtime.ConnectionsService.NewConnectionsFile(Runtime.ConnectionsService.GetStartupConnectionFileName());

            // User profiles are an opt-in, still experimental storage backend. Off by default so that
            // existing installations keep loading their connection file without a startup password prompt.
            if (Properties.OptionsAdvancedPage.Default.UseUserProfiles)
                Runtime.TryInitializeUserProfile();

            Runtime.LoadConnections();
            SessionLock.Start();
        }
    }
}