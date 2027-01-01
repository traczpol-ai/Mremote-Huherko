using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>
/// The window of Pageant, which every version has. It gets the name of a shared memory with the request, and writes its answer
/// into the same memory.
/// </summary>
internal sealed class PageantWindow(string windowName = PageantWindow.DefaultWindow) : IAgentTransport
{
    private const string DefaultWindow = "Pageant";
    private const int CopyData = 0x004A;
    private const uint AbortIfHung = 0x0002;

    // Fixed by Pageant.
    private const nuint CopyDataId = 0x804E50BA;

    /// <summary>Pageant may ask for the passphrase of a key.</summary>
    private const uint AnswerTimeoutMilliseconds = 120_000;

    public string Name => "Pageant";

    public byte[]? Exchange(byte[] request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        nint window = FindWindow(windowName, windowName);
        if (window == 0)
        {
            return null;
        }

        string mapName = "PageantRequest" + Guid.NewGuid().ToString("N");
        using MemoryMappedFile map = MemoryMappedFile.CreateNew(mapName, SshAgentClient.MaxMessage);
        using MemoryMappedViewAccessor view = map.CreateViewAccessor(0, SshAgentClient.MaxMessage);
        view.WriteArray(0, request, 0, request.Length);

        byte[] name = Encoding.ASCII.GetBytes(mapName + "\0");
        GCHandle handle = GCHandle.Alloc(name, GCHandleType.Pinned);
        try
        {
            CopyDataStruct data = new() { Id = CopyDataId, Length = name.Length, Data = handle.AddrOfPinnedObject() };
            if (SendMessageTimeout(window, CopyData, 0, ref data, AbortIfHung, AnswerTimeoutMilliseconds, out nint result) == 0 || result == 0)
            {
                throw new SshAgentException($"{Name} did not answer.");
            }
        }
        finally
        {
            handle.Free();
        }

        byte[] length = new byte[sizeof(uint)];
        view.ReadArray(0, length, 0, length.Length);
        uint count = BinaryPrimitives.ReadUInt32BigEndian(length);
        if (count > SshAgentClient.MaxMessage - sizeof(uint))
        {
            throw new SshAgentException($"The answer of {Name} is not valid.");
        }

        byte[] answer = new byte[count];
        view.ReadArray(sizeof(uint), answer, 0, answer.Length);
        return answer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyDataStruct
    {
        public nuint Id;
        public int Length;
        public nint Data;
    }

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindow(string className, string windowName);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
    private static extern nint SendMessageTimeout(nint window, int message, nint wParam, ref CopyDataStruct lParam, uint flags, uint timeout, out nint result);
}
