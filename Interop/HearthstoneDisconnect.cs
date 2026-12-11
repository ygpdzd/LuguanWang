using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;

namespace LuguanWang.Interop
{
    /// <summary>
    /// Drops an established IPv4 TCP connection owned by Hearthstone.
    ///
    /// This follows HDT's "一键拔线" approach: it does not disable a network adapter and it
    /// does not affect other applications. It finds Hearthstone's established game-server
    /// connections and asks Windows TCP/IP to delete those connections (DELETE_TCB).
    /// </summary>
    internal static class HearthstoneDisconnect
    {
        private const uint TcpStateEstablished = 5;
        private const uint TcpStateDeleteTcb = 12;
        private const int AfInet = 2;
        private const int TcpTableOwnerModuleAll = 8;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(
            IntPtr tcpTable, ref int bufferLength, bool sort, int ipVersion,
            int tableClass, uint reserved);

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern int SetTcpEntry(IntPtr tcpRow);

        public static Result Disconnect()
        {
            try
            {
                var processes = Process.GetProcessesByName("Hearthstone")
                    .Concat(Process.GetProcessesByName("HearthstoneBeta"))
                    .GroupBy(p => p.Id)
                    .Select(g => g.First())
                    .ToList();

                if (processes.Count == 0)
                    return Result.Fail("未找到正在运行的炉石进程");

                var pids = new HashSet<uint>(processes.Select(p => (uint)p.Id));
                // A local proxy socket can be newer than the game socket. Dropping it reports
                // success but does not disconnect the match, and may break the next reconnect.
                // Keep the operation to one public server connection (game traffic uses 1119).
                var candidates = GetRows()
                    .Where(row => pids.Contains(row.ProcessId)
                        && row.State == TcpStateEstablished
                        && IsRemoteServer(row))
                    .OrderByDescending(row => row.RemotePortNumber == 1119)
                    .ThenByDescending(row => row.CreatedUtc)
                    .ToList();
                var row = candidates.FirstOrDefault();

                if (row.ProcessId == 0)
                    return Result.Fail("未找到炉石的远程服务器连接；本机代理连接不会作为拔线目标");

                int code = Delete(row);
                if (code == 0)
                    return Result.Ok($"已断开 {row.LocalAddressText}:{row.LocalPortNumber} → {row.RemoteAddressText}:{row.RemotePortNumber}");

                return code == 5
                    ? Result.Fail("需要管理员权限才能拔线")
                    : Result.Fail("拔线失败（系统错误 " + code + "）");
            }
            catch (Exception ex)
            {
                return Result.Fail(ex.Message);
            }
        }

        private static bool IsRemoteServer(TcpRowOwnerModule row)
        {
            var ip = row.RemoteIp;
            if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any)
                || ip.Equals(IPAddress.Broadcast)) return false;
            byte[] bytes = ip.GetAddressBytes();
            return bytes.Length == 4 && bytes[0] != 0 && bytes[0] != 10
                && bytes[0] != 127 && bytes[0] != 169
                && !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                && !(bytes[0] == 192 && bytes[1] == 168)
                && !(bytes[0] >= 224);
        }

        private static int Delete(TcpRowOwnerModule row)
        {
            var tcpRow = new TcpRow
            {
                State = TcpStateDeleteTcb,
                LocalAddress = row.LocalAddressRaw,
                LocalPort = row.LocalPortRaw,
                RemoteAddress = row.RemoteAddressRaw,
                RemotePort = row.RemotePortRaw
            };

            IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf<TcpRow>());
            try
            {
                Marshal.StructureToPtr(tcpRow, ptr, false);
                return SetTcpEntry(ptr);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static List<TcpRowOwnerModule> GetRows()
        {
            int length = 0;
            uint first = GetExtendedTcpTable(IntPtr.Zero, ref length, false, AfInet,
                TcpTableOwnerModuleAll, 0);
            if (length <= 0 && first != 122) return new List<TcpRowOwnerModule>();

            IntPtr table = Marshal.AllocHGlobal(length);
            try
            {
                uint error = GetExtendedTcpTable(table, ref length, false, AfInet,
                    TcpTableOwnerModuleAll, 0);
                if (error != 0) return new List<TcpRowOwnerModule>();

                int count = Marshal.ReadInt32(table);
                // MIB_TCPTABLE_OWNER_MODULE aligns its first row to 8 bytes because each row
                // contains a 64-bit creation timestamp. The DWORD row count is followed by
                // four bytes of padding; starting at byte 4 reads the local address as state
                // and silently filters out every connection.
                int offset = 8;
                int size = Marshal.SizeOf<TcpRowOwnerModule>();
                var rows = new List<TcpRowOwnerModule>(Math.Max(0, count));
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(table, offset + i * size);
                    rows.Add(Marshal.PtrToStructure<TcpRowOwnerModule>(item));
                }
                return rows;
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TcpRow
        {
            public uint State;
            public uint LocalAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] LocalPort;
            public uint RemoteAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] RemotePort;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TcpRowOwnerModule
        {
            public uint State;
            public uint LocalAddressRaw;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] LocalPortRaw;
            public uint RemoteAddressRaw;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] RemotePortRaw;
            public uint ProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreateTime;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public ulong[] ModuleInfo;

            public DateTime CreatedUtc
            {
                get
                {
                    long fileTime = ((long)CreateTime.dwHighDateTime << 32) +
                        (uint)CreateTime.dwLowDateTime;
                    try { return DateTime.FromFileTimeUtc(fileTime); }
                    catch { return DateTime.MinValue; }
                }
            }

            public IPAddress LocalIp => new IPAddress(LocalAddressRaw);
            public IPAddress RemoteIp => new IPAddress(RemoteAddressRaw);
            public string LocalAddressText => LocalIp.ToString();
            public string RemoteAddressText => RemoteIp.ToString();
            public ushort LocalPortNumber => Port(LocalPortRaw);
            public ushort RemotePortNumber => Port(RemotePortRaw);

            // These aliases keep the call site readable while retaining the native field layout.
            private static ushort Port(byte[] value) => value == null || value.Length < 2
                ? (ushort)0
                : BitConverter.ToUInt16(new[] { value[1], value[0] }, 0);
        }

        internal readonly struct Result
        {
            public readonly bool Success;
            public readonly string Message;

            private Result(bool success, string message)
            {
                Success = success;
                Message = message;
            }

            public static Result Ok(string endpoint) => new Result(true, endpoint);
            public static Result Fail(string message) => new Result(false, message);
        }
    }
}
