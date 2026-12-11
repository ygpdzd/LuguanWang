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
using UnityEngine.UI;
using UnityEngine.EventSystems;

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
        private Canvas _canvas;
        private Text _statusText;
        private Text _stateText;
        private Button _disconnectButton;

        private sealed class Request
        {
            public string Text;
            public IPEndPoint Sender;
        }

        private void Awake()
        {
            CreateNativeHud();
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

        private void CreateNativeHud()
        {
            var root = new GameObject("LuguanWang.NativeHud");
            DontDestroyOnLoad(root);
            _canvas = root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 32000;
            root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<EventSystem>() == null)
            {
                var events = new GameObject("LuguanWang.EventSystem");
                DontDestroyOnLoad(events);
                events.AddComponent<EventSystem>();
                events.AddComponent<StandaloneInputModule>();
            }

            var panelObject = new GameObject("DisconnectPanel");
            panelObject.transform.SetParent(_canvas.transform, false);
            var panel = panelObject.AddComponent<Image>();
            panel.sprite = LoadSprite("wood.png");
            panel.type = panel.sprite == null ? Image.Type.Simple : Image.Type.Sliced;
            panel.color = panel.sprite == null ? new Color(0.08f, 0.045f, 0.02f, 0.96f) : new Color(1f, 1f, 1f, 0.94f);
            var panelRect = panel.rectTransform;
            panelRect.anchorMin = new Vector2(0, 1);
            panelRect.anchorMax = new Vector2(0, 1);
            panelRect.pivot = new Vector2(0, 1);
            panelRect.anchoredPosition = new Vector2(18, -18);
            panelRect.sizeDelta = new Vector2(210, 118);

            _statusText = CreateText(panelObject.transform, "炉管王 · 游戏内", 12, new Vector2(12, -10), new Vector2(166, 20));
            _stateText = CreateText(panelObject.transform, "等待对局状态…", 11, new Vector2(12, -31), new Vector2(186, 42));
            _disconnectButton = CreateButton(panelObject.transform, "一键拔线", new Vector2(12, -78), new Vector2(186, 28));
            _disconnectButton.onClick.AddListener(() => StartCoroutine(DisconnectFromHud()));
        }

        private static Text CreateText(Transform parent, string value, int size, Vector2 position, Vector2 dimensions)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = position; rect.sizeDelta = dimensions;
            return text;
        }

        private static Button CreateButton(Transform parent, string label, Vector2 position, Vector2 dimensions)
        {
            var go = new GameObject("DisconnectButton");
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = LoadSprite("goldbtn.png");
            image.type = image.sprite == null ? Image.Type.Simple : Image.Type.Sliced;
            image.color = image.sprite == null ? new Color(0.46f, 0.23f, 0.05f, 1f) : Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            var rect = image.rectTransform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = position; rect.sizeDelta = dimensions;
            CreateText(go.transform, label, 12, new Vector2(8, -3), new Vector2(dimensions.x - 16, dimensions.y - 6)).alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private static Sprite LoadSprite(string name)
        {
            try
            {
                string path = System.IO.Path.Combine(Paths.PluginPath, "LuguanWang", "Assets", name);
                if (!System.IO.File.Exists(path))
                    path = System.IO.Path.Combine(Paths.PluginPath, name);
                if (!System.IO.File.Exists(path)) return null;
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                var loader = typeof(Texture2D).Assembly.GetType("UnityEngine.ImageConversion")
                    ?.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
                if (loader == null) return null;
                object loaded = loader.Invoke(null, new object[] { texture, bytes, false });
                if (loaded is bool ok && !ok) return null;
                texture.name = "LuguanWang." + name;
                return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(16, 16, 16, 16));
            }
            catch { return null; }
        }

        private System.Collections.IEnumerator DisconnectFromHud()
        {
            if (_disconnectButton != null) _disconnectButton.interactable = false;
            if (_statusText != null) _statusText.text = "正在拔线…";
            yield return null;
            string result = Disconnect();
            if (_statusText != null) _statusText.text = result.StartsWith("disconnected ", StringComparison.Ordinal) ? "已拔线" : "拔线失败";
            if (_disconnectButton != null) _disconnectButton.interactable = true;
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
                    return "ok;pid=" + Process.GetCurrentProcess().Id + ";hud=" + (_canvas != null && _canvas.enabled ? "1" : "0");
                case "hud show":
                    SetHud(true); return "hud=1";
                case "hud hide":
                    SetHud(false); return "hud=0";
                case "hud toggle":
                    SetHud(_canvas == null || !_canvas.enabled); return "hud=" + (_canvas != null && _canvas.enabled ? "1" : "0");
                case "disconnect":
                    return Disconnect();
                default:
                    if (command.StartsWith("hud state ", StringComparison.OrdinalIgnoreCase))
                    {
                        SetState(command.Substring(10));
                        return "state=1";
                    }
                    return "error bad_request";
            }
        }

        private void SetState(string value)
        {
            if (_stateText == null) return;
            var fields = value.Split(';');
            string turn = Field(fields, "turn", "-");
            string tier = Field(fields, "tier", "-");
            string spell = Field(fields, "spell", "0/0");
            string gem = Field(fields, "gem", "0/0");
            string elemental = Field(fields, "elemental", "0/0");
            string combat = Field(fields, "combat", "0") == "1" ? "战斗" : "酒馆";
            _stateText.text = combat + "  回合 " + turn + "\n等级 " + tier + "   法强 " + spell + "\n宝石 " + gem + "   元素 " + elemental;
        }

        private static string Field(string[] fields, string key, string fallback)
        {
            foreach (string field in fields)
                if (field.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return field.Substring(key.Length + 1);
            return fallback;
        }

        private void SetHud(bool enabled)
        {
            if (_canvas != null) _canvas.enabled = enabled;
        }

        private string Disconnect()
        {
            Process process = Process.GetCurrentProcess();
            IPEndPoint endpoint = FindGameServer(process);
            if (endpoint == null) return "error game_server_not_found";
            TcpRowOwnerModule row = GetRows()
                .Where(x => x.ProcessId == (uint)process.Id && x.State == TcpStateEstablished
                    && x.RemoteIp.Equals(endpoint.Address) && x.RemotePortNumber == endpoint.Port)
                .OrderByDescending(x => x.CreatedUtc)
                .FirstOrDefault();
            if (row.ProcessId == 0) return "error no_matching_game_connection";
            int code = Delete(row);
            return code == 0 ? "disconnected " + row.RemoteAddressText + ":" + row.RemotePortNumber
                : code == 5 ? "error admin_required" : "error tcp_" + code;
        }

        private static IPEndPoint FindGameServer(Process process)
        {
            string directory;
            try { directory = System.IO.Path.GetDirectoryName(process.MainModule.FileName); }
            catch { return null; }
            string logs = System.IO.Path.Combine(directory, "Logs");
            if (!System.IO.Directory.Exists(logs)) return null;
            try
            {
                foreach (string session in System.IO.Directory.GetDirectories(logs, "Hearthstone_*")
                    .OrderByDescending(path => System.IO.Directory.GetLastWriteTimeUtc(path)).Take(3))
                {
                    foreach (string file in new[] { "GameNetLogger.log", "Hearthstone.log" })
                    {
                        string path = System.IO.Path.Combine(session, file);
                        if (!System.IO.File.Exists(path)) continue;
                        string[] lines = System.IO.File.ReadAllLines(path);
                        for (int i = lines.Length - 1; i >= 0; i--)
                        {
                            if (!lines[i].Contains("Network.GotoGameServe()") || !lines[i].Contains("address=")) continue;
                            int start = lines[i].IndexOf("address=", StringComparison.Ordinal) + 8;
                            string value = lines[i].Substring(start).Trim().Split(' ', '\t')[0].TrimEnd(',');
                            int colon = value.LastIndexOf(':');
                            IPAddress address; ushort port;
                            if (colon > 0 && IPAddress.TryParse(value.Substring(0, colon), out address)
                                && ushort.TryParse(value.Substring(colon + 1), out port))
                                return new IPEndPoint(address, port);
                        }
                    }
                }
            }
            catch { }
            return null;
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
