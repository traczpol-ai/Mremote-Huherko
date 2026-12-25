using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HuherkoRemote.App.Info;
using Microsoft.Win32;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// Administrator policies for one test. They are read by the production code from HKEY_LOCAL_MACHINE, which
/// Windows redirects, for this process only and only during <see cref="Read{T}"/>, to a throwaway key of the
/// current user. That needs no administrator rights and does not touch the policies of the computer.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class PolicyRegistry : IDisposable
{
    private static readonly IntPtr LocalMachine = new(unchecked((int)0x80000002));

    private readonly string _path = @"Software\HuherkoRemoteTest\Policies-" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _root;

    public PolicyRegistry() => _root = Registry.CurrentUser.CreateSubKey(_path);

    /// <param name="path">The key of the policy below the one of the program, e.g. "Appearance\Options".</param>
    /// <param name="name">The name of the value.</param>
    /// <param name="value">A string is stored as REG_SZ, a number as REG_DWORD.</param>
    public void Set(string path, string name, object value)
    {
        using RegistryKey key = _root.CreateSubKey($@"{WindowsRegistryInfo.RootKey}\{path}");
        key.SetValue(name, value);
    }

    public T Read<T>(Func<T> read)
    {
        Check(RegOverridePredefKey(LocalMachine, _root.Handle.DangerousGetHandle()));
        try
        {
            return read();
        }
        finally
        {
            Check(RegOverridePredefKey(LocalMachine, IntPtr.Zero));
        }
    }

    public void Dispose()
    {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, false);
    }

    private static void Check(int error)
    {
        if (error != 0) throw new Win32Exception(error);
    }

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int RegOverridePredefKey(IntPtr key, IntPtr newKey);
}
