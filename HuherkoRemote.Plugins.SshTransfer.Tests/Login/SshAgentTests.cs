using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.Plugins.SshTransfer.Login;
using NUnit.Framework;
using Renci.SshNet.Security;

namespace HuherkoRemote.Plugins.SshTransfer.Tests.Login;

/// <summary>The protocol of the SSH agents, with a made-up agent behind a pipe and behind a window like that of Pageant.</summary>
public class SshAgentTests
{
    private static readonly byte[] RsaKey = [.. Text("ssh-rsa"), 1, 2, 3];
    private static readonly byte[] EdKey = [.. Text("ssh-ed25519"), 4, 5];

    private readonly string _name = "huherko-agent-" + Guid.NewGuid().ToString("N");

    [Test]
    public async Task AnAgentBehindAPipeListsKeysAndSigns()
    {
        List<byte[]> requests = [];
        Task agent = ServePipeAsync(requests, count: 3);
        SshAgentClient client = new(new OpenSshAgentPipe(_name));

        AssertListsAndSigns(client, requests);

        await agent.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [Test]
    public void AnAgentBehindTheWindowOfPageantListsKeysAndSigns()
    {
        List<byte[]> requests = [];
        using FakePageant pageant = new(_name, request =>
        {
            requests.Add(request);
            return Answer(request);
        });

        AssertListsAndSigns(new SshAgentClient(new PageantWindow(_name)), requests);
    }

    private static void AssertListsAndSigns(SshAgentClient client, List<byte[]> requests)
    {
        IReadOnlyList<byte[]> keys = client.GetKeys(CancellationToken.None);
        Assert.That(keys, Is.EqualTo(new[] { RsaKey, EdKey }));

        HostAlgorithm[] rsa = AgentKeySource.Create(client, RsaKey, CancellationToken.None).HostKeyAlgorithms.ToArray();
        Assert.That(rsa.Select(algorithm => algorithm.Name), Is.EqualTo(new[] { "rsa-sha2-512", "rsa-sha2-256" }));
        Assert.That(rsa[0].Data, Is.EqualTo(RsaKey));
        Assert.That(rsa[1].Sign([9, 8]), Is.EqualTo(Signature("rsa-sha2-256")));
        Assert.That(requests[^1], Is.EqualTo((byte[])[13, .. Text(RsaKey), 0, 0, 0, 2, 9, 8, 0, 0, 0, 2]));

        // The made-up agent ignores the flags for this key, as old agents do, and answers with another algorithm.
        HostAlgorithm ed25519 = AgentKeySource.Create(client, EdKey, CancellationToken.None).HostKeyAlgorithms.Single();
        Assert.That(() => ed25519.Sign([9]), Throws.InstanceOf<SshAgentException>());
    }

    [Test]
    public void WithoutAnAgentThereAreNoKeys()
    {
        Assert.That(new SshAgentClient(new OpenSshAgentPipe(_name)).GetKeys(CancellationToken.None), Is.Empty);
        Assert.That(new SshAgentClient(new PageantWindow(_name)).GetKeys(CancellationToken.None), Is.Empty);
    }

    [TestCase(new byte[] { 5 })]
    [TestCase(new byte[0])]
    [TestCase(new byte[] { 12, 0, 0, 0, 9 })]
    [TestCase(new byte[] { 12, 255, 255, 255, 255 })]
    [TestCase(new byte[] { 12, 0, 0, 0, 1, 255, 255, 255, 255, 1 })]
    public void AnAnswerThatIsNotValidIsAnError(byte[] answer)
    {
        SshAgentClient client = new(new FixedTransport(answer));

        Assert.That(() => client.GetKeys(CancellationToken.None), Throws.InstanceOf<SshAgentException>().With.Message.Contains("made-up agent"));
    }

    [Test]
    public async Task WaitingForAnAgentCanBeCancelled()
    {
        await using NamedPipeServerStream silent = NewServer();
        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(1));

        Assert.That(() => new SshAgentClient(new OpenSshAgentPipe(_name)).GetKeys(cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    private NamedPipeServerStream NewServer() => new(_name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private async Task ServePipeAsync(List<byte[]> requests, int count)
    {
        for (int i = 0; i < count; i++)
        {
            await using NamedPipeServerStream pipe = NewServer();
            await pipe.WaitForConnectionAsync();
            byte[] length = new byte[sizeof(uint)];
            await pipe.ReadExactlyAsync(length);
            byte[] request = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
            await pipe.ReadExactlyAsync(request);
            requests.Add(request);
            await pipe.WriteAsync(Text(Answer(request)));
            pipe.WaitForPipeDrain();
        }
    }

    private static byte[] Answer(byte[] request) => request[0] switch
    {
        11 => [12, 0, 0, 0, 2, .. Text(RsaKey), .. Text("first"), .. Text(EdKey), .. Text("second")],
        13 => [14, .. Text(Signature("rsa-sha2-256"))],
        _ => [5],
    };

    private static byte[] Signature(string algorithm) => [.. Text(algorithm), .. Text("made up")];

    private static byte[] Text(string text) => Text(Encoding.ASCII.GetBytes(text));

    private static byte[] Text(byte[] data)
    {
        byte[] length = new byte[sizeof(uint)];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        return [.. length, .. data];
    }

    private sealed class FixedTransport(byte[] answer) : IAgentTransport
    {
        public string Name => "The made-up agent";

        public byte[] Exchange(byte[] request, CancellationToken cancellationToken) => answer;
    }

    /// <summary>A window of its own class on a thread of its own, which answers as PuTTY documents it for Pageant.</summary>
    private sealed class FakePageant : IDisposable
    {
        private const int CopyData = 0x004A;

        private readonly WindowProcedure _procedure;
        private readonly Func<byte[], byte[]> _answer;
        private readonly Thread _thread;
        private nint _window;
        private Exception _failure;

        private delegate nint WindowProcedure(nint window, uint message, nint wParam, nint lParam);

        public FakePageant(string name, Func<byte[], byte[]> answer)
        {
            _answer = answer;
            _procedure = Handle;
            using ManualResetEventSlim ready = new();
            _thread = new Thread(() =>
            {
                try
                {
                    WindowClass windowClass = new() { Size = Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(_procedure), Instance = GetModuleHandle(null), Name = name };
                    if (RegisterClassEx(ref windowClass) != 0)
                    {
                        _window = CreateWindowEx(0, name, name, 0, 0, 0, 0, 0, 0, 0, windowClass.Instance, 0);
                    }

                    if (_window == 0)
                    {
                        _failure = new Win32Exception();
                    }
                }
                finally
                {
                    ready.Set();
                }

                if (_window != 0)
                {
                    Application.Run();
                    DestroyWindow(_window);
                }
            });
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait();
            if (_failure is not null)
            {
                throw _failure;
            }
        }

        private nint Handle(nint window, uint message, nint wParam, nint lParam)
        {
            if (message == EndMessage)
            {
                Application.ExitThread();
                return 0;
            }

            if (message != CopyData)
            {
                return DefWindowProc(window, message, wParam, lParam);
            }

            CopyDataStruct data = Marshal.PtrToStructure<CopyDataStruct>(lParam);
            byte[] name = new byte[data.Length];
            Marshal.Copy(data.Data, name, 0, name.Length);
            if (data.Id != 0x804E50BA || name[^1] != 0)
            {
                return 0;
            }

            using MemoryMappedFile map = MemoryMappedFile.OpenExisting(Encoding.ASCII.GetString(name[..^1]));
            using MemoryMappedViewAccessor view = map.CreateViewAccessor();
            byte[] length = new byte[sizeof(uint)];
            view.ReadArray(0, length, 0, length.Length);
            byte[] request = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
            view.ReadArray(sizeof(uint), request, 0, request.Length);
            byte[] answer = Text(_answer(request));
            view.WriteArray(0, answer, 0, answer.Length);
            return 1;
        }

        public void Dispose()
        {
            PostMessage(_window, EndMessage, 0, 0);
            Assert.That(_thread.Join(TimeSpan.FromSeconds(30)), Is.True);
        }

        private const uint EndMessage = 0x8000;

        [StructLayout(LayoutKind.Sequential)]
        private struct CopyDataStruct
        {
            public nuint Id;
            public int Length;
            public nint Data;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public int Size;
            public uint Style;
            public nint Procedure;
            public int ClassExtra;
            public int WindowExtra;
            public nint Instance;
            public nint Icon;
            public nint Cursor;
            public nint Background;
            public string MenuName;
            public string Name;
            public nint SmallIcon;
        }

        [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern nint GetModuleHandle(string name);

        [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WindowClass windowClass);

        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern nint CreateWindowEx(uint extendedStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool DestroyWindow(nint window);

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true)]
        private static extern nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);

        [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
        private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
    }
}
