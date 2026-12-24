namespace HuherkoRemote.PluginContracts;

/// <summary>
/// Optional capability of an <see cref="IPluginContext"/>: where the host keeps its settings.
/// </summary>
public interface IPluginStorageContext
{
    /// <summary>
    /// The directory of the host settings. It is the application directory in the portable edition.
    /// </summary>
    string SettingsDirectory { get; }
}
