using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

internal interface IPassphrasePrompt
{
    /// <param name="keyName">What the user knows the key by.</param>
    /// <param name="wasWrong">Whether the answer before this one did not open the key.</param>
    /// <returns>Null if the user does not want to go on, or cannot be asked.</returns>
    string? Ask(string keyName, bool wasWrong, CancellationToken cancellationToken);
}
