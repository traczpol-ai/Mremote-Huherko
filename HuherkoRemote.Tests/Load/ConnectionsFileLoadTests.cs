using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.UI.Controls.ConnectionTree;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Load;

[TestFixture]
[Apartment(ApartmentState.STA)]
[SupportedOSPlatform("windows")]
public class ConnectionsFileLoadTests : LoadTest
{
    private string _folder;
    private bool _animations;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"huherko-load-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
        _animations = OptionsAppearancePage.Default.EnableConnectionTreeAnimations;
        OptionsAppearancePage.Default.EnableConnectionTreeAnimations = false;
    }

    [TearDown]
    public void TearDown()
    {
        OptionsAppearancePage.Default.EnableConnectionTreeAnimations = _animations;
        Directory.Delete(_folder, true);
    }

    // The last one has all connections in very few folders, as an import from another program makes them.
    [TestCase(1_000, 50)]
    [TestCase(10_000, 50)]
    [TestCase(50_000, 50)]
    [TestCase(10_000, 5_000)]
    public void ALargeFileIsSavedLoadedSearchedAndFiltered(int count, int folderSize)
    {
        string scenario = $"File, {count} nodes, {folderSize} in a folder";
        int limit = 20 + count / 500;
        string file = Path.Combine(_folder, "confCons.xml");
        ConnectionTreeModel saved = ConnectionTrees.Create(count, folderSize);
        ConnectionTreeModel loaded = null;

        Time(scenario, "save", limit, () => new XmlConnectionsSaver(file, new SaveFilter()).Save(saved));
        Report(scenario, "file", new FileInfo(file).Length / 1048576.0, "MB");
        double before = ProcessUsage.Now().ManagedMb;
        Time(scenario, "load", limit, () => loaded = new XmlConnectionsLoader(file).Load());
        Report(scenario, "memory of the loaded list", ProcessUsage.Now().ManagedMb - before, "MB", 20 + count / 50.0);

        Assert.That(loaded.GetRecursiveChildList(), Has.Count.EqualTo(count));
        ConnectionInfo[] connections = ConnectionTrees.ConnectionsOf(loaded);
        Assert.That(ConnectionTrees.Summary(connections).SequenceEqual(ConnectionTrees.Summary(ConnectionTrees.ConnectionsOf(saved))), Is.True,
                    "The loaded connections differ from the saved ones");

        ConnectionInfo last = connections[^1];
        int databases = connections.Count(connection => connection.Description == "database");
        NodeSearcher searcher = new(loaded);
        Time(scenario, "search for one name", 5, () => Assert.That(searcher.SearchByName(last.Name), Is.EqualTo(new[] { last })));
        Time(scenario, "search with many matches", 5, () => Assert.That(searcher.SearchByName("SERVER-").Count(), Is.EqualTo(connections.Length)));

        using Form form = CreateForm();
        ConnectionTree tree = new() { Dock = DockStyle.Fill };
        form.Controls.Add(tree);
        form.Show();
        Time(scenario, "show in the tree", limit, () =>
        {
            tree.ConnectionTreeModel = loaded;
            tree.ExpandAll();
            Application.DoEvents();
        });
        Time(scenario, "filter with one match", limit, () => tree.ApplyFilter(last.Name));
        Assert.That(tree.FilteredObjects.OfType<ConnectionInfo>().Where(node => node is not ContainerInfo), Is.EqualTo(new[] { last }));
        Time(scenario, "filter with 1% matches", limit, () => tree.ApplyFilter("database"));
        Assert.That(tree.FilteredObjects.OfType<ConnectionInfo>().Count(node => node is not ContainerInfo), Is.EqualTo(databases));
        Time(scenario, "remove the filter", limit, tree.RemoveFilter);
        AssertNoErrorMessages();
    }

    [TestCase(10_000, SaveFormat.mRXML)]
    [TestCase(10_000, SaveFormat.mRCSV)]
    public void ALargeListIsExportedAndImported(int count, SaveFormat format)
    {
        string scenario = $"Export and import, {format}, {count} nodes";
        string file = Path.Combine(_folder, "export");
        ConnectionTreeModel model = ConnectionTrees.Create(count);
        ConnectionInfo[] connections = ConnectionTrees.ConnectionsOf(model);
        ContainerInfo target = new() { Name = "Target" };
        model.RootNodes[0].AddChild(target);
        using Form form = CreateForm();
        ConnectionTree tree = new() { Dock = DockStyle.Fill, ConnectionTreeModel = model };
        form.Controls.Add(tree);
        form.Show();

        Time(scenario, "export", 60, () => Export.SaveExportFile(file, format, new SaveFilter(), model.RootNodes[0]));
        IConnectionImporter<string> importer = format == SaveFormat.mRXML ? new NativeXmlImporter() : new NativeCsvImporter();
        Time(scenario, "import into the tree", 60, () => importer.Import(file, target));

        Assert.That(ConnectionTrees.Summary(ConnectionTrees.ConnectionsOf(target)).SequenceEqual(ConnectionTrees.Summary(connections)), Is.True,
                    "The imported connections differ from the exported ones");
        AssertNoErrorMessages();
    }

    [Test]
    public void SavingManyTimesLeavesNothingBehind()
    {
        const int warmUp = 20, saves = 200;
        const string scenario = "200 saves of 1000 nodes";
        string file = Path.Combine(_folder, "confCons.xml");
        ConnectionTreeModel model = ConnectionTrees.Create(1_000);
        ConnectionInfo changed = ConnectionTrees.ConnectionsOf(model)[^1];
        XmlConnectionsSaver saver = new(file, new SaveFilter());
        void Save(int number)
        {
            changed.Description = $"change {number}";
            saver.Save(model);
        }

        for (int i = 0; i < warmUp; i++)
            Save(i);
        ProcessUsage before = ProcessUsage.Now();
        Time(scenario, "all saves", 300, () =>
        {
            for (int i = 0; i < saves; i++)
                Save(warmUp + i);
        });
        ProcessUsage after = ProcessUsage.Now();

        Report(scenario, "more handles", after.Handles - before.Handles, "", 50);
        Report(scenario, "more threads", after.Threads - before.Threads, "", 15);
        Report(scenario, "more managed memory", after.ManagedMb - before.ManagedMb, "MB", 10);
        // Every save but the first keeps the file before it. Another name would be a temporary file that stayed.
        string[] files = Directory.GetFiles(_folder).Select(Path.GetFileName).ToArray();
        Assert.That(files.Count(name => name.EndsWith(".backup")), Is.EqualTo(warmUp + saves - 1));
        Assert.That(files, Has.Length.EqualTo(warmUp + saves));
        ConnectionInfo loaded = ConnectionTrees.ConnectionsOf(new XmlConnectionsLoader(file).Load())[^1];
        Assert.That(loaded.Description, Is.EqualTo($"change {warmUp + saves - 1}"));
        AssertNoErrorMessages();
    }

    [Test]
    public void ReplacedConnectionListsAreReleased()
    {
        const string scenario = "Open 20 lists of 2000 nodes in turn";
        using Form form = CreateForm();
        ConnectionTree tree = new() { Dock = DockStyle.Fill };
        form.Controls.Add(tree);
        form.Show();

        ShowNewList(tree);
        ProcessUsage before = ProcessUsage.Now();
        WeakReference[] lists = Enumerable.Range(0, 20).Select(_ => ShowNewList(tree)).ToArray();
        ProcessUsage after = ProcessUsage.Now();

        // The one that is shown now, and at most the one before it.
        Report(scenario, "lists still in memory", lists.Count(list => list.IsAlive), "", 2);
        Report(scenario, "more GDI objects", after.Gdi - before.Gdi, "", 10);
        Report(scenario, "more USER objects", after.User - before.User, "", 10);
        Report(scenario, "more managed memory", after.ManagedMb - before.ManagedMb, "MB", 20);
    }

    // Not inlined, so that no local variable keeps the list.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowNewList(ConnectionTree tree)
    {
        ConnectionTreeModel model = ConnectionTrees.Create(2_000);
        tree.ConnectionTreeModel = model;
        tree.ExpandAll();
        tree.ApplyFilter("database");
        tree.RemoveFilter();
        Application.DoEvents();
        return new WeakReference(model.RootNodes[0]);
    }

    private static Form CreateForm() => new()
    {
        ClientSize = new System.Drawing.Size(400, 700),
        ShowInTaskbar = false,
        StartPosition = FormStartPosition.Manual,
        Location = new System.Drawing.Point(-10000, -10000)
    };
}
