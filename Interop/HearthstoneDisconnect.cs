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
        private const int KnownGameServerPort = 3724;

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

                IPEndPoint gameServer = FindGameServer(processes);
                var pids = new HashSet<uint>(processes.Select(p => (uint)p.Id));
                var rows = GetRows();
                TcpRowOwnerModule row;
                if (gameServer != null)
                {
                    // Match Hearthstone's own GotoGameServe endpoint whenever the log is readable.
                    row = rows
                        .Where(candidate => pids.Contains(candidate.ProcessId)
                            && candidate.State == TcpStateEstablished
                            && candidate.RemoteIp.Equals(gameServer.Address)
                            && candidate.RemotePortNumber == gameServer.Port)
                        .OrderByDescending(candidate => candidate.CreatedUtc)
                        .FirstOrDefault();
                    if (row.ProcessId == 0)
                        return Result.Fail($"炉石日志中的本局服务器 {gameServer.Address}:{gameServer.Port} 没有对应的炉石 TCP 连接；未断开其他连接");
                }
                else
                {
                    // Current Hearthstone clients use 3724 for their game-server TCP socket.
                    // If their log cannot be read, this owner-PID + game-port check is a narrow
                    // fallback; Battle.net's reconnect/session socket on 1119 is never selected.
                    row = rows
                        .Where(candidate => pids.Contains(candidate.ProcessId)
                            && candidate.State == TcpStateEstablished
                            && candidate.RemotePortNumber == KnownGameServerPort)
                        .OrderByDescending(candidate => candidate.CreatedUtc)
                        .FirstOrDefault();
                    if (row.ProcessId == 0)
                        return Result.Fail("未读到本局服务器日志，且未找到炉石持有的 3724 游戏连接；未断开战网连接");
                }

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

        private static IPEndPoint FindGameServer(IEnumerable<Process> processes)
        {
            foreach (Process process in processes)
            {
                string directory;
                try { directory = System.IO.Path.GetDirectoryName(process.MainModule.FileName); }
                catch { continue; }
                string logs = System.IO.Path.Combine(directory, "Logs");
                if (!System.IO.Directory.Exists(logs)) continue;
                try
                {
                    foreach (string session in System.IO.Directory.GetDirectories(logs, "Hearthstone_*")
                        .OrderByDescending(path => System.IO.Directory.GetLastWriteTimeUtc(path)).Take(3))
                    {
                        foreach (string file in new[] { "GameNetLogger.log", "Hearthstone.log" })
                        {
                            string path = System.IO.Path.Combine(session, file);
                            if (!System.IO.File.Exists(path)) continue;
                            string[] lines;
                            // Hearthstone keeps its network log open while playing. Read with
                            // sharing enabled; ReadAllLines uses an exclusive open here and
                            // silently hid the 1119 game endpoint, leaving only the obsolete
                            // 3724 fallback (and falsely reporting that no game socket exists).
                            try
                            {
                                using var stream = new System.IO.FileStream(path, System.IO.FileMode.Open,
                                    System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete);
                                using var reader = new System.IO.StreamReader(stream);
                                lines = reader.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                            }
                            catch { continue; }
                            for (int i = lines.Length - 1; i >= 0; i--)
                            {
                                if (!lines[i].Contains("Network.GotoGameServe()")) continue;
                                // GameNetLogger writes GotoGameServe and address= on separate lines.
                                for (int j = i; j < lines.Length && j <= i + 4; j++)
                                {
                                        int marker = lines[j].IndexOf("address=", StringComparison.Ordinal);
                                    if (marker < 0) continue;
                                    string endpoint = lines[j].Substring(marker + 8).Trim().Split(' ', '\t')[0].TrimEnd(',');
                                    int colon = endpoint.LastIndexOf(':');
                                    if (colon <= 0 || !IPAddress.TryParse(endpoint.Substring(0, colon), out IPAddress address)
                                        || !ushort.TryParse(endpoint.Substring(colon + 1), out ushort port)) continue;
                                    return new IPEndPoint(address, port);
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            return null;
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
