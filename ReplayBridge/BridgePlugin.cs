using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

namespace LuguanWang.ReplayBridge
{
    [BepInPlugin("com.luguanwang.replaybridge", "LuguanWang Replay Bridge", "1.0.0")]
    public sealed class BridgePlugin : BaseUnityPlugin
    {
        private const int Port = 3726;
        private readonly ConcurrentQueue<Request> _requests = new ConcurrentQueue<Request>();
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
                Logger.LogInfo("Replay bridge listening on 127.0.0.1:" + Port);
            }
            catch (Exception ex) { Logger.LogError("Replay bridge could not start: " + ex.Message); }
        }

        private void Receive(IAsyncResult result)
        {
            try
            {
                IPEndPoint sender = new IPEndPoint(IPAddress.Loopback, 0);
                byte[] bytes = _socket.EndReceive(result, ref sender);
                if (sender.Address.Equals(IPAddress.Loopback))
                    _requests.Enqueue(new Request { Text = Encoding.UTF8.GetString(bytes).Trim(), Sender = sender });
            }
            catch (ObjectDisposedException) { return; }
            catch (Exception ex) { Logger.LogWarning("Replay bridge receive failed: " + ex.Message); }
            try { _socket.BeginReceive(Receive, null); } catch { }
        }

        private void Update()
        {
            while (_requests.TryDequeue(out Request request))
            {
                string reply;
                try
                {
                    string[] parts = request.Text.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2 && parts[0] == "watch")
                    {
                        Type library = FindType("HsPuzzleBridge.ReplayLibrary");
                        MethodInfo watch = library?.GetMethod("Watch", BindingFlags.Public | BindingFlags.Static);
                        if (watch == null) reply = "error watcher_not_loaded";
                        else { watch.Invoke(null, new object[] { parts[1] }); reply = "queued " + parts[1]; }
                    }
                    else if (parts.Length == 1 && parts[0] == "leave")
                    {
                        Type library = FindType("HsPuzzleBridge.ReplayLibrary");
                        MethodInfo leave = library?.GetMethod("LeaveDesktop", BindingFlags.Public | BindingFlags.Static);
                        if (leave == null) reply = "error watcher_not_loaded";
                        else { leave.Invoke(null, null); reply = "left"; }
                    }
                    else reply = "error bad_request";
                }
                catch (TargetInvocationException ex) { reply = "error " + Clean(ex.InnerException?.Message ?? ex.Message); }
                catch (Exception ex) { reply = "error " + Clean(ex.Message); }

                try
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(reply);
                    _socket.Send(bytes, bytes.Length, request.Sender);
                }
                catch (Exception ex) { Logger.LogWarning("Replay bridge reply failed: " + ex.Message); }
            }
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }

        private static string Clean(string value) => (value ?? "unknown").Replace('\r', ' ').Replace('\n', ' ');

        private void OnDestroy()
        {
            try { _socket?.Close(); } catch { }
        }
    }
}
