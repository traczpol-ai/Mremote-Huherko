using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.Connection.Protocol.Http;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>The cookies of a web connection are deleted when it is closed, or at the next start.</summary>
public class BrowserProfileFolderTests
{
    private string _root;

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory("huherko browser ").FullName;

    [TearDown]
    public void TearDown() => BrowserProfileFolder.TryDelete(_root);

    [Test]
    public void OnlyFoldersThatAreNotInUseAreDeletedAtTheStart()
    {
        string unused = CreateProfile("unused"), interrupted = CreateProfile("interrupted.deleted"), used = CreateProfile("used");
        using (OpenAsBrowser(used))
        {
            BrowserProfileFolder.DeleteUnused(_root);

            Assert.That(unused, Does.Not.Exist);
            Assert.That(interrupted, Does.Not.Exist);
            Assert.That(Path.Combine(used, "Cookies"), Does.Exist, "The other files of a running browser were deleted.");
        }

        BrowserProfileFolder.DeleteUnused(_root);
        Assert.That(Directory.GetDirectories(_root), Is.Empty);
        Assert.That(() => BrowserProfileFolder.DeleteUnused(Path.Combine(_root, "missing")), Throws.Nothing);
    }

    [Test]
    public async Task TheFolderIsDeletedAsSoonAsTheBrowserHasEnded()
    {
        string profile = CreateProfile("profile");
        Task<bool> deleted;
        using (OpenAsBrowser(profile))
        {
            deleted = BrowserProfileFolder.DeleteWhenUnusedAsync(profile);
            await Task.Delay(1000);
            Assert.That(deleted.IsCompleted, Is.False);
        }

        Assert.That(await deleted, Is.True);
        Assert.That(Directory.GetDirectories(_root), Is.Empty);
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void TheProfileOfARealBrowserIsDeleted()
    {
        string profile = Path.Combine(_root, "real");
        using (Form form = new())
        using (WebView2 browser = new() { Dock = DockStyle.Fill })
        {
            form.Controls.Add(browser);
            form.Show();
            try
            {
                Wait(Start(browser, profile));
            }
            catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException)
            {
                Assert.Ignore("WebView2 does not start here: " + ex.Message);
            }

            Assert.That(BrowserProfileFolder.TryDelete(profile), Is.False, "The browser does not use its folder.");
        }

        Task<bool> deleted = BrowserProfileFolder.DeleteWhenUnusedAsync(profile);
        Wait(deleted);
        Assert.That(deleted.Result, Is.True);
        Assert.That(Directory.GetDirectories(_root), Is.Empty);
    }

    private static async Task Start(WebView2 browser, string profile) =>
        await browser.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, profile));

    // The control needs the messages of its thread.
    private static void Wait(Task task)
    {
        long end = Environment.TickCount64 + 60_000;
        while (!task.IsCompleted)
        {
            Assert.That(Environment.TickCount64, Is.LessThan(end), "Timeout");
            Application.DoEvents();
            Thread.Sleep(10);
        }

        task.GetAwaiter().GetResult();
    }

    private string CreateProfile(string name)
    {
        string folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "Cookies"), "made-up");
        return folder;
    }

    private static FileStream OpenAsBrowser(string profile) =>
        new(Path.Combine(profile, "lockfile"), FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
}
