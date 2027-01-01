using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HuherkoRemote.Tools
{
    internal enum LocalPortState
    {
        /// <summary>Nothing listens on the port yet.</summary>
        Free,

        /// <summary>Only the expected process gets connections to the port of this computer.</summary>
        Expected,

        /// <summary>Another process listens there, alone or beside the expected one.</summary>
        Other
    }

    /// <summary>
    /// Says which process gets a connection to a port of this computer. Connecting alone does not: on a server with
    /// several users the port can belong to a program of someone else.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class LocalPortListeners
    {
        private const uint NoError = 0;
        private const uint ErrorInsufficientBuffer = 122;
        private const int OwnerPidListener = 3;

        internal readonly record struct Listener(IPAddress Address, int Port, int ProcessId);

        internal static LocalPortState GetState(int port, int processId) =>
            GetState(Read(AddressFamily.InterNetwork).Concat(Read(AddressFamily.InterNetworkV6)), port, processId);

        // "localhost" can mean 127.0.0.1 and ::1, and Windows prefers the listener with the narrower address. So every
        // listener that could get the connection has to be the expected one.
        internal static LocalPortState GetState(IEnumerable<Listener> listeners, int port, int processId)
        {
            LocalPortState state = LocalPortState.Free;
            foreach (Listener listener in listeners)
            {
                if (listener.Port != port || !IsReachedByLocalhost(listener.Address)) continue;
                if (listener.ProcessId != processId) return LocalPortState.Other;
                state = LocalPortState.Expected;
            }

            return state;
        }

        private static bool IsReachedByLocalhost(IPAddress address) =>
            address.Equals(IPAddress.Loopback) || address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.IPv6Loopback) || address.Equals(IPAddress.IPv6Any);

        internal static List<Listener> Read(AddressFamily family)
        {
            int size = 0;
            byte[] table = [];
            uint result;
            // The table can grow between the two calls.
            while ((result = GetExtendedTcpTable(table, ref size, false, (int)family, OwnerPidListener, 0)) == ErrorInsufficientBuffer)
                table = new byte[size];
            if (result != NoError) throw new Win32Exception((int)result);

            return Parse(table, family);
        }

        // MIB_TCPTABLE_OWNER_PID and MIB_TCP6TABLE_OWNER_PID: the number of rows, then the rows
        internal static List<Listener> Parse(ReadOnlySpan<byte> table, AddressFamily family)
        {
            bool isIPv6 = family == AddressFamily.InterNetworkV6;
            (int rowSize, int addressOffset, int addressSize, int portOffset, int processOffset) =
                isIPv6 ? (56, 0, 16, 20, 52) : (24, 4, 4, 8, 20);
            List<Listener> listeners = [];
            if (table.Length < sizeof(int)) return listeners;

            int count = BinaryPrimitives.ReadInt32LittleEndian(table);
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> row = table.Slice(sizeof(int) + i * rowSize, rowSize);
                listeners.Add(new Listener(new IPAddress(row.Slice(addressOffset, addressSize)),
                                           BinaryPrimitives.ReadUInt16BigEndian(row[portOffset..]),
                                           BinaryPrimitives.ReadInt32LittleEndian(row[processOffset..])));
            }

            return listeners;
        }

        [DllImport("iphlpapi.dll")]
        private static extern uint GetExtendedTcpTable([Out] byte[] table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order,
                                                       int addressFamily, int tableClass, uint reserved);
    }
}
