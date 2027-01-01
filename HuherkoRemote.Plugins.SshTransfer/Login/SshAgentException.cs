using System;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

internal sealed class SshAgentException(string message, Exception? innerException = null) : Exception(message, innerException);
