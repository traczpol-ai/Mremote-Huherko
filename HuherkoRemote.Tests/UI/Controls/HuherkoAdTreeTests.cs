using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.Tools;
using HuherkoRemote.UI.Controls;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls;

[Apartment(ApartmentState.STA)]
public class HuherkoAdTreeTests
{
    private Directory _directory;
    private HuherkoAdTree _control;
    private TreeView _tree;

    [SetUp]
    public void SetUp()
    {
        _directory = new Directory();
        _control = new HuherkoAdTree(_directory);
        _tree = _control.Controls.OfType<TreeView>().Single();
        // Nodes are only expanded and selected in a window that exists.
        Assert.That(_tree.Handle, Is.Not.EqualTo(IntPtr.Zero));
    }

    [TearDown]
    public void TearDown() => _control.Dispose();

    [Test]
    public void ADomainIsShownWithItsFirstLevelOnly()
    {
        _control.LoadDomain("example.com");

        Assert.Multiple(() =>
        {
            Assert.That(_directory.Domain, Is.EqualTo("example.com"));
            Assert.That(_tree.Nodes[0].Text, Is.EqualTo("example.com"));
            Assert.That(_tree.Nodes[0].Nodes.Cast<TreeNode>().Select(node => node.Text), Is.EqualTo(new[] { "Computers", "Servers" }));
            Assert.That(_directory.Read, Is.EqualTo(new[] { "root" }));
        });
    }

    [Test]
    public void AContainerIsReadOnceWhenItIsExpanded()
    {
        _control.LoadDomain("");
        TreeNode servers = _tree.Nodes[0].Nodes[1];

        servers.Expand();
        servers.Collapse();
        servers.Expand();

        Assert.That(servers.Nodes.Cast<TreeNode>().Select(node => node.Text), Is.EqualTo(new[] { "Web" }));
        Assert.That(_directory.Read, Is.EqualTo(new[] { "root", "servers" }));
    }

    [Test]
    public void AContainerWithoutContentIsReadOnce()
    {
        _control.LoadDomain("");
        TreeNode computers = _tree.Nodes[0].Nodes[0];

        computers.Expand();
        computers.Expand();

        Assert.That(computers.Nodes, Is.Empty);
        Assert.That(_directory.Read, Is.EqualTo(new[] { "root", "computers" }));
    }

    [Test]
    public void TheSelectedContainerIsReported()
    {
        int changes = 0;
        _control.AdPathChanged += (_, _) => changes++;
        _control.LoadDomain("");
        Assert.That(_control.AdPath, Is.Null);

        _tree.SelectedNode = _tree.Nodes[0].Nodes[1];

        Assert.That(_control.AdPath, Is.EqualTo("servers"));
        Assert.That(changes, Is.EqualTo(1));
    }

    [Test]
    public void ChangingTheDomainForgetsTheSelection()
    {
        _control.LoadDomain("");
        _tree.SelectedNode = _tree.Nodes[0];

        _directory.IsAvailable = false;
        _control.LoadDomain("other.example");

        Assert.That(_control.AdPath, Is.Null);
        Assert.That(_tree.Nodes, Is.Empty);
    }

    [Test]
    public void AContainerThatCouldNotBeReadCanBeExpandedLater()
    {
        _control.LoadDomain("");
        TreeNode servers = _tree.Nodes[0].Nodes[1];

        _directory.IsAvailable = false;
        servers.Expand();
        Assert.That(servers.IsExpanded, Is.False);

        _directory.IsAvailable = true;
        servers.Expand();
        Assert.That(servers.Nodes[0].Text, Is.EqualTo("Web"));
    }

    [Test]
    public void TheTreeTakesTheColorsOfTheThemeAndHasAName()
    {
        _control.BackColor = Color.Black;
        _control.ForeColor = Color.White;

        Assert.Multiple(() =>
        {
            Assert.That(_tree.BackColor, Is.EqualTo(Color.Black));
            Assert.That(_tree.ForeColor, Is.EqualTo(Color.White));
            Assert.That(_tree.AccessibleName, Is.Not.Empty);
        });
    }

    [TestCase(null, "LDAP://")]
    [TestCase(" ", "LDAP://")]
    [TestCase("example.com", "LDAP://example.com/")]
    [TestCase(" dc1.example.com:3268 ", "LDAP://dc1.example.com:3268/")]
    public void TheDomainIsTheServerOfThePath(string domain, string expected)
    {
        Assert.That(ActiveDirectoryContainerReader.ServerPath(domain), Is.EqualTo(expected));
    }

    [TestCase("example.com/OU=Other")]
    [TestCase("OU=Other,DC=example")]
    [TestCase(@"example\user")]
    public void ADomainCannotAddToThePath(string domain)
    {
        Assert.Throws<ArgumentException>(() => ActiveDirectoryContainerReader.ServerPath(domain));
    }

    [Test]
    public void TheNameOfADomainComesFromItsDistinguishedName()
    {
        Assert.That(ActiveDirectoryContainerReader.DomainName("DC=corp,DC=example,DC=com"), Is.EqualTo("corp.example.com"));
    }

    private sealed class Directory : IDirectoryContainerReader
    {
        public bool IsAvailable { get; set; } = true;
        public string Domain { get; private set; }
        public List<string> Read { get; } = [];

        public DirectoryContainer GetRoot(string domain)
        {
            ThrowIfNotAvailable();
            Domain = domain;
            return new DirectoryContainer("example.com", "root");
        }

        public IReadOnlyList<DirectoryContainer> GetChildren(string path)
        {
            ThrowIfNotAvailable();
            Read.Add(path);
            return path switch
            {
                "root" => [new DirectoryContainer("Computers", "computers"), new DirectoryContainer("Servers", "servers")],
                "servers" => [new DirectoryContainer("Web", "web")],
                _ => []
            };
        }

        private void ThrowIfNotAvailable()
        {
            if (!IsAvailable) throw new InvalidOperationException("The domain is not available.");
        }
    }
}
