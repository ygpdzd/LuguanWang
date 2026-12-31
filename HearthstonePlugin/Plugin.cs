using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

namespace LuguanWang.BepInEx
{
    // Passive game-local presentation and the desktop rating bridge.
    [BepInPlugin("com.luguanwang.client", "LuguanWang Client", "1.2.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const int Port = 3725;
        private readonly ConcurrentQueue<Request> _queue = new ConcurrentQueue<Request>();
        private UdpClient _socket;
        private Canvas _canvas;
        private RecruitLayout _layout;
        private float _resumeAfter, _lastFrame, _nextHealth;
        private bool _recovering, _healthFailed;
        private int _queued;
        private Text _stateText;
        private ReadOnlyStateBridge _readOnly;

        private sealed class Request
        {
            public int At;
            public string Text;
            public IPEndPoint Sender;
        }

        private void Awake()
        {
            _layout = new RecruitLayout(message => Logger.LogInfo(message), CanGuardRecruitLayout);
            _readOnly = new ReadOnlyStateBridge(message => Logger.LogWarning(message));
            if (_layout.Install()) Logger.LogInfo("Recruit layout: before-animation guard enabled");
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
            // Passive display, created on demand. Never install a second input module.
            var panelObject = new GameObject("StatusPanel");
            panelObject.transform.SetParent(_canvas.transform, false);
            var panel = panelObject.AddComponent<Image>();
            panel.color = new Color(0.08f, 0.045f, 0.02f, 0.96f);
            var panelRect = panel.rectTransform;
            panelRect.anchorMin = new Vector2(0, 1);
            panelRect.anchorMax = new Vector2(0, 1);
            panelRect.pivot = new Vector2(0, 1);
            panelRect.anchoredPosition = new Vector2(18, -18);
            panelRect.sizeDelta = new Vector2(210, 84);

            CreateText(panelObject.transform, "炉管王 · 游戏内", 12, new Vector2(12, -10), new Vector2(166, 20));
            _stateText = CreateText(panelObject.transform, "等待对局状态…", 11, new Vector2(12, -31), new Vector2(186, 42));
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

        private void Receive(IAsyncResult result)
        {
            try
            {
                var sender = new IPEndPoint(IPAddress.Loopback, 0);
                byte[] data = _socket.EndReceive(result, ref sender);
                if (data.Length <= 1024 && sender.Address.Equals(IPAddress.Loopback) && Volatile.Read(ref _queued) < 8)
                {
                    Interlocked.Increment(ref _queued);
                    _queue.Enqueue(new Request { At = Environment.TickCount, Text = Encoding.UTF8.GetString(data).Trim(), Sender = sender });
                }
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset) { }
            catch (Exception ex) { Logger.LogWarning("LuguanWang endpoint receive failed: " + ex.Message); }
            try { _socket.BeginReceive(Receive, null); } catch { }
        }

        private float _nextRatingSample;
        private WeakReference _ratedGame;
        private string _ratingSample;
        private long _ratingAt;
        private bool CanGuardRecruitLayout(float now) =>
            !_healthFailed && !_recovering && now >= _resumeAfter &&
            (_lastFrame <= 0 || now - _lastFrame <= 1.5f);

        private void LateUpdate()
        {
            float now = Time.realtimeSinceStartup;
            if (_lastFrame > 0 && now - _lastFrame > 1.5f)
            {
                _layout.Reset();
                _resumeAfter = now + 2f;
                Logger.LogInfo("Frame gap (ms): " + (int)((now - _lastFrame) * 1000));
            }
            _lastFrame = now;
            if (!_healthFailed && now >= _nextHealth && GameState.Get() != null)
            {
                _nextHealth = now + 0.1f;
                try
                {
                    var mgr = ReconnectMgr.Get();
                    bool busy = mgr != null && (mgr.IsReconnectingToGame() || mgr.IsRestoringGameStateFromDatabase());
                    if (busy != _recovering)
                    {
                        _recovering = busy;
                        _layout.Reset();
                        _resumeAfter = now + 2f;
                        Logger.LogInfo(busy ? "Reconnecting: client work suspended" : "Reconnected: settling");
                    }
                }
                catch (Exception ex)
                {
                    _healthFailed = true;
                    Logger.LogWarning("Recruit layout unavailable: " + ex.GetBaseException().Message);
                }
            }
            if (_recovering && GameState.Get() == null) { _recovering = false; _resumeAfter = now + 2f; }
            if (_recovering || now < _resumeAfter) return;
            if (now >= _nextRatingSample)
            {
                _nextRatingSample = now + 0.5f;
                SampleRating();
            }
            // A paused game must not process a burst of expired commands on resume.
            if (!_queue.TryDequeue(out Request request)) return;
            Interlocked.Decrement(ref _queued);
            if (unchecked((uint)(Environment.TickCount - request.At)) > 800) return;
            string reply;
            try { reply = Handle(request.Text); }
            catch (Exception ex) { reply = "error " + Clean(ex.Message); }
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(reply);
                _socket.BeginSend(bytes, bytes.Length, request.Sender, EndReply, _socket);
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        private static void EndReply(IAsyncResult result)
        {
            try { ((UdpClient)result.AsyncState).EndSend(result); }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        }

        private string Handle(string command)
        {
            switch ((command ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "ping": return "pong plugin=1";
                case "rating": return ReadRatingChange();
                case "status":
                    return "ok;pid=" + Process.GetCurrentProcess().Id + ";hud=" + (_canvas != null && _canvas.enabled ? "1" : "0");
                case "snapshot":
                    return _readOnly?.Snapshot() ?? "ok=0;plugin=readonly;error=not_ready";
                case "hud show":
                    SetHud(true); return "hud=1";
                case "hud hide":
                    SetHud(false); return "hud=0";
                case "hud toggle":
                    SetHud(_canvas == null || !_canvas.enabled); return "hud=" + (_canvas != null && _canvas.enabled ? "1" : "0");
                case "disconnect":
                    return "error desktop_control_only";
                default:
                    if (command.StartsWith("hud state ", StringComparison.OrdinalIgnoreCase))
                    {
                        SetState(command.Substring(10));
                        return "state=1";
                    }
                    return "error bad_request";
            }
        }

        private static readonly Assembly ClientAssembly = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
        private const BindingFlags InstanceMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static object ClientSingleton(string name) => ClientAssembly?.GetType(name)?.GetMethod("Get",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null)?.Invoke(null, null);
        private static object Member(object obj, string name) => obj?.GetType().GetProperty(name, InstanceMembers)?.GetValue(obj)
            ?? obj?.GetType().GetField(name, InstanceMembers)?.GetValue(obj);
        private static object Call(object obj, string name) => obj?.GetType().GetMethod(name, InstanceMembers,
            null, Type.EmptyTypes, null)?.Invoke(obj, null);


        private void SampleRating()
        {
            try
            {
                var state = ClientSingleton("GameState");
                var entity = Call(state, "GetGameEntity");
                if (entity == null || ReferenceEquals(_ratedGame?.Target, entity) || Call(ClientSingleton("GameMgr"), "IsSpectator") as bool? != false) return;
                var data = Member(entity, "RatingChangeData");
                if (Member(data, "NewRating") is int after && Member(data, "RatingChange") is int change)
                {
                    _ratedGame = new WeakReference(entity);
                    _ratingAt = DateTime.UtcNow.Ticks;
                    _ratingSample = $";after={after};change={change};at={_ratingAt}";
                }
            }
            catch (Exception ex)
            {
                if (!_warnedRating) { _warnedRating = true; Logger.LogWarning("Rating sample: " + ex.GetBaseException().Message); }
            }
        }
        private bool _warnedRating;

        private string ReadRatingChange()
        {
            string reply = "rating=ok";
            if (_ratingSample != null && DateTime.UtcNow.Ticks - _ratingAt < TimeSpan.FromMinutes(2).Ticks)
                reply += _ratingSample;
            try
            {
                var cache = ClientSingleton("NetCache");
                var infoType = ClientAssembly?.GetType("NetCache+NetCacheBaconRatingInfo");
                if (cache != null && infoType != null)
                {
                    var method = cache.GetType().GetMethod("GetNetObject", InstanceMembers);
                    var info = method?.MakeGenericMethod(infoType).Invoke(cache, null);
                    if (Member(info, "Rating") is int solo) reply += ";solo=" + solo;
                    if (Member(info, "DuosRating") is int duos) reply += ";duos=" + duos;
                }
            }
            catch (Exception ex)
            {
                if (!_warnedRating) { _warnedRating = true; Logger.LogWarning("Rating cache: " + ex.GetBaseException().Message); }
            }
            return reply;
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
            if (enabled && _canvas == null) CreateNativeHud();
            if (_canvas != null) _canvas.enabled = enabled;
        }

        private static string Clean(string text) => (text ?? string.Empty).Replace(';', '_').Replace('\r', ' ').Replace('\n', ' ');

        private void OnDestroy()
        {
            try { _socket?.Close(); } catch { }
            _layout?.Dispose();
            if (_canvas != null) Destroy(_canvas.gameObject);
        }
    }
}
