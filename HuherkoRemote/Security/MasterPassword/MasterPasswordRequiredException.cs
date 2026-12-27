using System;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>The user did not set a master password, so the list was not opened. Nothing was changed.</summary>
    public sealed class MasterPasswordRequiredException(string message) : Exception(message);
}
