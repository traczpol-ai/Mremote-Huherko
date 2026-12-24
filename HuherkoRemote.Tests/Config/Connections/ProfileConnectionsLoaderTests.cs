using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Tests.Properties;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

[SupportedOSPlatform("windows")]
[NonParallelizable]
public class ProfileConnectionsLoaderTests
{
    // Loading nothing would lead to an offer to create new connections, over the ones in the profile.
    [Test]
    public void ConnectionsProtectedWithAPasswordAreRefused()
    {
        string databasePath = Path.Combine(Path.GetTempPath(), $"huherko_profile_loader_{Guid.NewGuid()}.db");
        bool wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        try
        {
            using EncryptedSqliteConnectionProfileProvider provider = new(
                databasePath,
                new AeadCryptographyProvider { KeyDerivationIterations = 10_000 },
                "profile password".ConvertToSecureString(),
                ProfileAccessLevel.Write);
            provider.Save(Properties.Resources.confCons_v2_6_passwordis_Password);

            Assert.That(() => new ProfileConnectionsLoader(provider, () => Optional<SecureString>.Empty).Load(), Throws.TypeOf<EncryptionException>());
        }
        finally
        {
            Runtime.ConnectionsService.IsConnectionsFileLoaded = wasLoaded;
            File.Delete(databasePath);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ConnectionsProtectedWithAPasswordAreOpenedWithIt(int wrongAnswers)
    {
        ConnectionTreeModel loaded = null;
        int prompts = 0;
        KeepingTheLoadedState(() => loaded = new ProfileConnectionsLoader(
            new ProfileStub(Properties.Resources.confCons_v2_6_passwordis_Password),
            Answers([.. Enumerable.Repeat("wrong password", wrongAnswers), "Password"], () => prompts++)).Load());

        RootNodeInfo root = loaded.RootNodes.OfType<RootNodeInfo>().Single();
        Assert.That(root.Children, Is.Not.Empty);
        // The next save protects the profile with the same password.
        Assert.That(root.PasswordString, Is.EqualTo("Password"));
        Assert.That(prompts, Is.EqualTo(wrongAnswers + 1));
    }

    [TestCase("", 0, 1, TestName = "{m}(cancelled)")]
    [TestCase("", 1, 1, TestName = "{m}(empty)")]
    [TestCase("wrong password", 3, 3, TestName = "{m}(wrong)")]
    public void WithoutTheCorrectPasswordTheProfileIsRefusedAndLeftAsItWas(string answer, int answerCount, int expectedPrompts)
    {
        string[] answers = Enumerable.Repeat(answer, answerCount).ToArray();
        ProfileStub profile = new(Properties.Resources.confCons_v2_6_passwordis_Password);
        int prompts = 0;

        KeepingTheLoadedState(() =>
        {
            Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
            Assert.That(() => new ProfileConnectionsLoader(profile, Answers(answers, () => prompts++)).Load(),
                        Throws.TypeOf<EncryptionException>());
            // The connections open until now are still there to be saved.
            Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
        });

        Assert.That(prompts, Is.EqualTo(expectedPrompts));
        Assert.That(profile.Saves, Is.Zero);
    }

    [Test]
    public void ConnectionsWithoutAPasswordAreOpenedWithoutAsking()
    {
        ConnectionTreeModel loaded = null;
        int prompts = 0;
        KeepingTheLoadedState(() => loaded = new ProfileConnectionsLoader(
            new ProfileStub(Properties.Resources.confCons_v2_6), Answers([], () => prompts++)).Load());

        Assert.That(loaded.RootNodes.Single().Children, Is.Not.Empty);
        Assert.That(prompts, Is.Zero);
    }

    private static void KeepingTheLoadedState(Action action)
    {
        bool wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        try
        {
            action();
        }
        finally
        {
            Runtime.ConnectionsService.IsConnectionsFileLoaded = wasLoaded;
        }
    }

    // Answers the prompts in turn; once out of answers, the prompt is cancelled.
    private static Func<Optional<SecureString>> Answers(string[] answers, Action onPrompt)
    {
        Queue<string> remaining = new(answers);
        return () =>
        {
            onPrompt();
            return remaining.Count > 0
                ? new Optional<SecureString>(remaining.Dequeue().ConvertToSecureString())
                : Optional<SecureString>.Empty;
        };
    }

    private sealed class ProfileStub(string connections) : IConnectionProfileDataProvider
    {
        public int Saves { get; private set; }

        public string Load() => connections;

        public void Save(string serializedConnections) => Saves++;
    }
}
