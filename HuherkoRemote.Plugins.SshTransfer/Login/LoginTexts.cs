using System;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>The texts about private keys.</summary>
/// <param name="get">Returns the text of a key in the language of the application, or the given one.</param>
internal sealed class LoginTexts(Func<string, string, string> get)
{
    public string PrivateKey => get("SshPrivateKey", "Private key");

    public string KeyFromVault => get("SshKeyFromVault", "from the password vault");

    public string KeyFiles => get("SshKeyFiles", "Private keys (*.ppk;*.pem;id_*)|*.ppk;*.pem;id_*|All files (*.*)|*.*");

    public string PassphraseTitle => get("SshPassphraseTitle", "Passphrase of the private key");

    public string PassphraseQuestion => get("SshPassphraseQuestion", "Passphrase for {0}. It is not saved.");

    public string PassphraseWrong => get("SshPassphraseWrong", "The passphrase is wrong, or the file is damaged.");

    public string KeyUnreadable => get("SshKeyUnreadable", "The private key {0} cannot be used: {1}");

    public string NotAKey => get("SshNotAKey", "The file is not a private key that is supported.");

    public string ReadingLogin => get("SshReadingLogin", "Reading the login from the password vault...");

    public string Ok => get("_Ok", "OK");

    public string Cancel => get("_Cancel", "Cancel");
}
