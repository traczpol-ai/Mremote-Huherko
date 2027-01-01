using System;
using System.Collections.Generic;
using System.Security;
using System.Security.Cryptography;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;

namespace HuherkoRemote.Tests.Security.MasterPassword;

/// <summary>Answers in the place of the user and keeps what was shown.</summary>
internal sealed class FakeMasterPasswordWindows : IMasterPasswordWindows
{
    /// <summary>The next answers to a question for a password. Null cancels it.</summary>
    public Queue<string> Typed { get; } = [];
    public HelloAnswer HelloAnswer { get; set; } = HelloAnswer.Later;
    public bool DeletesCopy { get; set; }
    public List<string> Shown { get; } = [];
    public string Copy { get; private set; }

    public SecureString AskExisting(ConnectionListIdentity list) => Next("existing");
    public SecureString AskDatabaseLogin(ConnectionListIdentity list, string user) => Next("login");
    public SecureString AskNew(ConnectionListIdentity list, bool isNewList) => Next(isNewList ? "new list" : "new");
    public SecureString AskChanged(ConnectionListIdentity list) => Next("changed");
    public void RefuseDefault() => Shown.Add("default refused");
    public void ShowHelloFailed() => Shown.Add("hello failed");
    public void WarnReadOnly(ConnectionListIdentity list) => Shown.Add("read-only");
    public void ShowNotSaved(ConnectionListIdentity list, Exception error) => Shown.Add("not saved");

    public HelloAnswer OfferHello()
    {
        Shown.Add("hello");
        return HelloAnswer;
    }

    public bool ShowProtected(ConnectionListIdentity list, string copy)
    {
        Shown.Add("protected");
        Copy = copy;
        return DeletesCopy;
    }

    private SecureString Next(string question)
    {
        Shown.Add(question);
        return Typed.TryDequeue(out string password)
            ? password?.ConvertToSecureString()
            : throw new InvalidOperationException($"Nobody should be asked ({question}).");
    }
}

/// <summary>Signs with a key of its own, as Windows Hello does. The real one needs a person and is not tested here.</summary>
internal sealed class FakeWindowsHello : IWindowsHello
{
    public byte[] Key { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsRefused { get; set; }
    public int Checks { get; private set; }

    public HelloSignature Sign(byte[] challenge, bool createKey)
    {
        if (Key == null && !createKey) return new HelloSignature(HelloStatus.KeyMissing);
        Checks++;
        if (IsRefused) return new HelloSignature(HelloStatus.Refused);
        Key ??= RandomNumberGenerator.GetBytes(32);
        return new HelloSignature(HelloStatus.Signed, HMACSHA512.HashData(Key, challenge));
    }
}
