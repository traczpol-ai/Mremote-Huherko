namespace HuherkoRemote.PluginContracts;

/// <summary>
/// An <see cref="IConnectionAddressResolverPlugin"/> throws it when a connection must not be opened, because its address
/// could not be looked up. The user sees the message as it is.
/// </summary>
public sealed class ConnectionAddressException(string message, Exception? innerException = null) : Exception(message, innerException);
