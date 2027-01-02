namespace HuherkoRemote.PluginContracts;

/// <summary>
/// Optional capability of an <see cref="IPluginConnection"/>: the login that an SSH session of the connection uses, including
/// one from a password vault and the private key from the settings of PuTTY.
/// </summary>
public interface ISshLoginProvider
{
    /// <summary>
    /// Reads the login. Call it on the UI thread: a vault may have to ask something, and it may take minutes. What goes wrong
    /// is reported to the user, and the login then lacks what could not be read.
    /// </summary>
    /// <returns>Null if the user does not want a secret of the vault to be sent to this server.</returns>
    Task<PluginSshLogin?> ReadSshLoginAsync();
}
