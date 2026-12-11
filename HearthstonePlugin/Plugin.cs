using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using UnityEngine;

namespace LuguanWang.BepInEx
{
    /// <summary>
    /// The in-client half of LuguanWang.  It owns the local command endpoint so the
    /// desktop process does not need to inspect or manipulate the Hearthstone process.
    /// Commands are deliberately small and text based to keep this plugin dependency free.
    /// </summary>
    [BepInPlugin("com.luguanwang.client", "LuguanWang Client", "1.0.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const int Port = 3725;
        private readonly ConcurrentQueue<Request> _queue = new ConcurrentQueue<Request>();
        private UdpClient _socket;

        private sealed class Request
        {
            public string Text;
            public IPEndPoint Sender;
        }

        private void Awake()
        {
            try
            {
                _socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port));
                _socket.BeginReceive(Receive, null);
                Logger.LogInfo("LuguanWang client endpoint listening on 127.0.0.1:" + Port);
            }
            catch (Exception ex)
            {
                Logger.LogError("LuguanWang client endpoint could not start: " + ex.Message);
            }
        }

        private void Receive(IAsyncResult result)
        {
            try
            {
                var sender = new IPEndPoint(IPAddress.Loopback, 0);
                byte[] data = _socket.EndReceive(result, ref sender);
                if (sender.Address.Equals(IPAddress.Loopback))
                    _queue.Enqueue(new Request { Text = Encoding.UTF8.GetString(data).Trim(), Sender = sender });
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex) { Logger.LogWarning("LuguanWang endpoint receive failed: " + ex.Message); }
            try { _socket.BeginReceive(Receive, null); } catch { }
        }

        private void Update()
        {
            while (_queue.TryDequeue(out Request request))
            {
                string reply;
                try { reply = Handle(request.Text); }
                catch (Exception ex) { reply = "error " + Clean(ex.Message); }
                try
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(reply);
                    _socket.Send(bytes, bytes.Length, request.Sender);
                }
                catch (Exception ex) { Logger.LogWarning("LuguanWang endpoint reply failed: " + ex.Message); }
            }
        }

        private string Handle(string command)
        {
            switch ((command ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "ping": return "pong plugin=1";
                case "status":
                    return "ok;pid=" + Process.GetCurrentProcess().Id;
                case "disconnect":
                    return Disconnect();
                default: return "error bad_request";
            }
        }

        private string Disconnect()
        {
            TcpRowOwnerModule row = GetRows()
                .Where(x => x.ProcessId == (uint)Process.GetCurrentProcess().Id
                    && x.State == TcpStateEstablished && IsPublic(x.RemoteIp))
                .OrderByDescending(x => x.RemotePortNumber == 1119)
                .ThenByDescending(x => x.CreatedUtc)
                .FirstOrDefault();
            if (row.ProcessId == 0) return "error no_game_connection";
            int code = Delete(row);
            return code == 0 ? "disconnected " + row.RemoteAddressText + ":" + row.RemotePortNumber
                : code == 5 ? "error admin_required" : "error tcp_" + code;
        }

        private static bool IsPublic(IPAddress ip)
        {
            byte[] b = ip.GetAddressBytes();
            return b.Length == 4 && b[0] != 0 && b[0] != 10 && b[0] != 127 && b[0] != 169
                && !(b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                && !(b[0] == 192 && b[1] == 168) && b[0] < 224;
        }

        private static int Delete(TcpRowOwnerModule row)
        {
            var native = new TcpRow { State = TcpStateDeleteTcb, LocalAddress = row.LocalAddressRaw,
                LocalPort = row.LocalPortRaw, RemoteAddress = row.RemoteAddressRaw, RemotePort = row.RemotePortRaw };
            IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TcpRow)));
            try { Marshal.StructureToPtr(native, ptr, false); return SetTcpEntry(ptr); }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        private static List<TcpRowOwnerModule> GetRows()
        {
            int length = 0;
            uint first = GetExtendedTcpTable(IntPtr.Zero, ref length, false, AfInet, TcpTableOwnerModuleAll, 0);
            if (length <= 0 && first != 122) return new List<TcpRowOwnerModule>();
            IntPtr table = Marshal.AllocHGlobal(length);
            try
            {
                if (GetExtendedTcpTable(table, ref length, false, AfInet, TcpTableOwnerModuleAll, 0) != 0)
                    return new List<TcpRowOwnerModule>();
                int count = Marshal.ReadInt32(table);
                int size = Marshal.SizeOf(typeof(TcpRowOwnerModule));
                var rows = new List<TcpRowOwnerModule>(count);
                for (int i = 0; i < count; i++)
                    rows.Add((TcpRowOwnerModule)Marshal.PtrToStructure(IntPtr.Add(table, 8 + i * size), typeof(TcpRowOwnerModule)));
                return rows;
            }
            finally { Marshal.FreeHGlobal(table); }
        }

        private static string Clean(string text) => (text ?? string.Empty).Replace(';', '_').Replace('\r', ' ').Replace('\n', ' ');

        private void OnDestroy() { try { _socket?.Close(); } catch { } }

        private const uint TcpStateEstablished = 5, TcpStateDeleteTcb = 12;
        private const int AfInet = 2, TcpTableOwnerModuleAll = 8;

        [DllImport("iphlpapi.dll", SetLastError = true)] private static extern uint GetExtendedTcpTable(
            IntPtr table, ref int length, bool sort, int ipVersion, int tableClass, uint reserved);
        [DllImport("iphlpapi.dll", SetLastError = true)] private static extern int SetTcpEntry(IntPtr row);

        [StructLayout(LayoutKind.Sequential)] private struct TcpRow
        {
            public uint State, LocalAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] LocalPort;
            public uint RemoteAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] RemotePort;
        }

        [StructLayout(LayoutKind.Sequential)] private struct TcpRowOwnerModule
        {
            public uint State, LocalAddressRaw;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] LocalPortRaw;
            public uint RemoteAddressRaw;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public byte[] RemotePortRaw;
            public uint ProcessId;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreateTime;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public ulong[] ModuleInfo;
            public DateTime CreatedUtc { get { try { return DateTime.FromFileTimeUtc(((long)CreateTime.dwHighDateTime << 32) + (uint)CreateTime.dwLowDateTime); } catch { return DateTime.MinValue; } } }
            public IPAddress RemoteIp { get { return new IPAddress(RemoteAddressRaw); } }
            public string RemoteAddressText { get { return RemoteIp.ToString(); } }
            public ushort RemotePortNumber { get { return Port(RemotePortRaw); } }
            private static ushort Port(byte[] value) { return value == null || value.Length < 2 ? (ushort)0 : BitConverter.ToUInt16(new[] { value[1], value[0] }, 0); }
        }
    }
}
