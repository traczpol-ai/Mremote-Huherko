using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.Login;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Support;

/// <summary>Answers with the given passphrases, one after the other, and then gives up.</summary>
internal sealed class FakePassphrasePrompt(params string[] answers) : IPassphrasePrompt
{
    public List<(string Key, bool WasWrong)> Questions { get; } = [];

    public string Ask(string keyName, bool wasWrong, CancellationToken cancellationToken)
    {
        Questions.Add((keyName, wasWrong));
        return answers.ElementAtOrDefault(Questions.Count - 1);
    }
}

internal sealed class FakeAgent(params byte[][] keys) : ISshAgent
{
    public string Failure { get; init; }

    public IReadOnlyList<byte[]> GetKeys(CancellationToken cancellationToken) => Failure is null ? keys : throw new SshAgentException(Failure);

    public byte[] Sign(byte[] publicKey, byte[] data, uint flags, CancellationToken cancellationToken) => throw new NotSupportedException();
}

internal static class Logins
{
    /// <summary>Opens keys without a user and without an agent.</summary>
    public static LoginPreparer Preparer(IPassphrasePrompt prompt = null, IReadOnlyList<ISshAgent> agents = null, Action<string> warn = null) =>
        new(prompt ?? new FakePassphrasePrompt(), agents ?? [], new LoginTexts((_, fallback) => fallback), warn ?? (_ => { }));
}
