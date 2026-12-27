using System;
using System.Collections.Generic;
using System.Security;
using HuherkoRemote.Security;
using HuherkoRemote.Security.MasterPassword;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security.MasterPassword;

public class SessionLockTests
{
    private FakeWindows _windows;
    private bool _isEnabled;
    private string _fromHello;
    private bool _hasPassword;
    private SessionLock _lock;

    [SetUp]
    public void SetUp()
    {
        _windows = new FakeWindows();
        _isEnabled = true;
        _fromHello = null;
        _hasPassword = true;
        _lock = new SessionLock(_windows, () => _isEnabled,
            () => _hasPassword ? new SessionLock.Key("list", password => password.ConvertToUnsecureString() == "right", () => _fromHello?.ConvertToSecureString()) : null);
    }

    [Test]
    public void TheWindowsComeBackAfterTheRightPassword()
    {
        _windows.Typed.Enqueue("wrong");
        _windows.Typed.Enqueue("right");

        _lock.Lock();
        Assert.That((_lock.IsLocked, _windows.Log), Is.EqualTo((true, new List<string> { "hide" })));
        _lock.Unlock();

        Assert.That(_lock.IsLocked, Is.False);
        Assert.That(_windows.Log, Is.EqualTo(new[] { "hide", "ask", "ask", "show" }));
    }

    [Test]
    public void WindowsHelloTakesThePlaceOfTyping()
    {
        _fromHello = "right";
        _lock.Lock();
        _lock.Unlock();

        Assert.That(_windows.Log, Is.EqualTo(new[] { "hide", "show" }));
    }

    [Test]
    public void AnOutdatedPasswordFromWindowsHelloDoesNotUnlock()
    {
        _fromHello = "former";
        _windows.Typed.Enqueue("right");
        _lock.Lock();
        _lock.Unlock();

        Assert.That(_windows.Log, Is.EqualTo(new[] { "hide", "ask", "show" }));
    }

    [Test]
    public void CancellingNeverShowsTheWindows()
    {
        _windows.Typed.Enqueue(null);
        _windows.WantsToClose = true;
        _lock.Lock();
        _lock.Unlock();

        Assert.That(_lock.IsLocked, Is.True);
        Assert.That(_windows.Log, Is.EqualTo(new[] { "hide", "ask", "close?", "close" }));
    }

    // The question about open connections was answered with no.
    [Test]
    public void ACancelledCloseAsksAgain()
    {
        _windows.Typed.Enqueue(null);
        _windows.Typed.Enqueue("right");
        _windows.WantsToClose = true;
        _windows.IsCloseCancelled = true;
        _lock.Lock();
        _lock.Unlock();

        Assert.That(_windows.Log, Is.EqualTo(new[] { "hide", "ask", "close?", "close", "ask", "show" }));
    }

    [Test]
    public void ItDoesNotLockWhenTurnedOffOrWithoutAPassword([Values] bool isEnabled)
    {
        _isEnabled = isEnabled;
        _hasPassword = !isEnabled;

        _lock.Lock();
        _lock.Unlock();

        Assert.That(_windows.Log, Is.Empty);
    }

    private sealed class FakeWindows : ISessionLockWindows
    {
        public List<string> Log { get; } = [];
        public Queue<string> Typed { get; } = [];
        public bool WantsToClose { get; set; }
        public bool IsCloseCancelled { get; set; }

        public void Hide() => Log.Add("hide");
        public void Show() => Log.Add("show");

        public SecureString AskPassword(string name)
        {
            Log.Add("ask");
            return Typed.Dequeue()?.ConvertToSecureString();
        }

        public bool AskToClose()
        {
            Log.Add("close?");
            return WantsToClose;
        }

        public bool CloseApplication()
        {
            Log.Add("close");
            return !IsCloseCancelled;
        }
    }
}
