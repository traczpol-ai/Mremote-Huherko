using System;
using System.Collections.Generic;
using System.IO;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>Remembers logins in a file of its own, and answers the questions instead of a user, until it is disposed.</summary>
internal sealed class PersonalLoginsSandbox : IDisposable, ILoginPrompt
{
    private readonly IPersonalLoginStore _store = PersonalLogins.Store;
    private readonly ILoginPrompt _prompt = PersonalLogins.Prompt;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HuherkoPersonalLogins", Guid.NewGuid().ToString("N"));

    public PersonalLoginsSandbox()
    {
        File = Path.Combine(_folder, "logins.json");
        PersonalLogins.Store = NewStore();
        PersonalLogins.Prompt = this;
    }

    public string File { get; }

    public List<LoginQuestion> Questions { get; } = [];

    public List<string> Confirmations { get; } = [];

    /// <summary>What the user types. Null is Cancel.</summary>
    public LoginAnswer Typed { get; set; }

    public DestinationAnswer Confirmed { get; set; } = DestinationAnswer.Cancel;

    public FilePersonalLoginStore NewStore() => new(File, new DpapiCryptographyProvider());

    public LoginAnswer Ask(LoginQuestion question)
    {
        Questions.Add(question);
        return Typed;
    }

    public DestinationAnswer Confirm(string connection, string destination, string login)
    {
        Confirmations.Add($"{connection}|{destination}|{login}");
        return Confirmed;
    }

    public static RootNodeInfo Root(string databaseId = "database") => new(RootNodeType.Connection, "0") { PersonalLoginsDatabaseId = databaseId };

    public static ConnectionInfo Connection(string name, string host = "host.example", ProtocolType protocol = ProtocolType.SSH2)
    {
        ConnectionInfo connection = new() { Name = name, Hostname = host, Protocol = protocol, SSHTunnelConnectionName = "" };
        connection.Inheritance.TurnOffInheritanceCompletely();
        connection.SetDefaultPort();
        return connection;
    }

    public void Dispose()
    {
        PersonalLogins.Store = _store;
        PersonalLogins.Prompt = _prompt;
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
