using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace LuguanWang.Cloud
{
    /// <summary>
    /// 数据共建：把每局的终局记录推送到 Supabase，绑在登录账号下。
    ///
    /// 数据走一个发件箱（outbox）目录：局终先把 games/*.json 复制进 outbox，再由后台线程
    /// 逐个上传，成功即删。断网、掉线、没登录都无所谓——文件留在 outbox，下次启动或下次
    /// 开共建时补传。上传按 (user, started_at) 幂等去重，重传不会造出重复对局。
    ///
    /// 账号是 Supabase Auth 的邮箱注册；会话（token，不含密码）落在
    /// %APPDATA%\LuguanWang\cloud.json，过期自动续。开关在 CodexSettings.ShareData。
    /// </summary>
    internal static class CloudSync
    {
        // 发布密钥本来就要打进分发的客户端（Supabase 的匿名公开键），写入权限由登录+行级规则守着。
        public const string Url = "https://ewisgoljkhesdianufvl.supabase.co";
        public const string Key = "sb_publishable_vkezi1jrUOqXUZUeuunThg_vDLXVkfk";

        public static bool Enabled;                       // mirrors CodexSettings.ShareData

        private static readonly HttpClient Http = MakeClient();
        private static readonly object Gate = new object();
        private static Session _session;
        private static bool _flushing;

        public static Action<string> Log = line =>
        {
            try { File.AppendAllText(SessionFilePath() + ".log",
                DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine); }
            catch { /* 日志写不进去就算了 */ }
        };

        public static bool SignedIn => _session?.AccessToken != null;
        public static string Account => _session?.Email;

        public static string StatusText
        {
            get
            {
                if (!Enabled) return "未开启";
                if (!SignedIn) return "未绑定账号";
                int n = Queued();
                return n > 0 ? "已绑定 " + Account + "（待传 " + n + " 局）" : "已绑定 " + Account;
            }
        }

        public static int Queued()
        {
            try { return Directory.GetFiles(OutboxDir(), "*.json").Length; }
            catch { return 0; }
        }

        // ── 启动 ────────────────────────────────────────────────────────────────────────

        /// <summary>Read the saved session, then quietly drain whatever the outbox holds.</summary>
        public static void Load()
        {
            try
            {
                if (File.Exists(SessionFilePath()))
                {
                    _session = JsonSerializer.Deserialize<Session>(File.ReadAllText(SessionFilePath()));
                    Log("cloud: session loaded for " + _session?.Email);
                }
            }
            catch (Exception e) { Log("cloud: session load failed " + e.Message); _session = null; }
            try { Directory.CreateDirectory(OutboxDir()); } catch { }
            if (Enabled && SignedIn) KickFlush();
        }

        // ── 账号 ────────────────────────────────────────────────────────────────────────

        /// <summary>Sign in. `done(null)` on success, `done(errorText)` otherwise — on a worker thread.</summary>
        public static void SignIn(string email, string password, Action<string> done) => Run(async () =>
        {
            var (s, err) = await AuthAsync("/auth/v1/token?grant_type=password",
                JsonSerializer.Serialize(new { email, password }));
            if (err != null) { done(err); return; }
            _session = s; SaveSession();
            Log("cloud: signed in " + s.Email);
            done(null);
            KickFlush();
        });

        public static void SignUp(string email, string password, Action<string> done) => Run(async () =>
        {
            var (s, err) = await AuthAsync("/auth/v1/signup",
                JsonSerializer.Serialize(new { email, password }));
            if (err != null) { done(err); return; }
            _session = s; SaveSession();
            Log("cloud: signed up " + s.Email);
            done(null);
            KickFlush();
        });

        public static void SignOut()
        {
            _session = null;
            SaveSession();
            Log("cloud: signed out");
        }

        /// <summary>My games from the cloud, newest first. Each item is one game's raw payload
        /// JSON (the same document the local games/*.json files hold) — the caller parses it
        /// itself. done(null, error) on failure. Runs on a worker thread.</summary>
        public static void FetchMyGames(Action<List<string>, string> done) => Run(async () =>
        {
            if (!await EnsureSessionAsync()) { done(null, "未绑定账号或会话过期"); return; }
            var (body, status) = await RestGetAsync("/rest/v1/games?select=payload&order=started_at.desc&limit=200");
            if (status >= 300) { done(null, "HTTP " + status); return; }
            var list = new List<string>();
            using var d = JsonDocument.Parse(body);
            foreach (var row in d.RootElement.EnumerateArray())
                if (row.TryGetProperty("payload", out var p) && p.ValueKind == JsonValueKind.Object)
                    list.Add(p.GetRawText());
            done(list, null);
        });

        // ── 上传 ────────────────────────────────────────────────────────────────────────

        /// <summary>A finalized game file joined the outbox. Called from the recorder's thread.</summary>
        public static void EnqueueGame(string gameJsonPath)
        {
            if (!Enabled) return;                      // 共建没开：本地 JSON 照旧，不入队
            try
            {
                Directory.CreateDirectory(OutboxDir());
                string dest = Path.Combine(OutboxDir(), Path.GetFileName(gameJsonPath));
                File.Copy(gameJsonPath, dest, overwrite: true);
                Log("cloud: queued " + Path.GetFileName(gameJsonPath));
                if (SignedIn) KickFlush();
            }
            catch (Exception e) { Log("cloud: enqueue failed " + e.Message); }
        }

        /// <summary>Drain the outbox in the background. Safe to call any number of times.</summary>
        public static void KickFlush()
        {
            lock (Gate) { if (_flushing) return; _flushing = true; }
            Task.Run(async () =>
            {
                try
                {
                    string[] files;
                    try { files = Directory.GetFiles(OutboxDir(), "*.json"); }
                    catch { return; }
                    foreach (string file in files)
                    {
                        if (!Enabled || !SignedIn) break;
                        if (!await EnsureSessionAsync()) break;            // 网络或会话问题，下轮再说
                        try
                        {
                            if (await UploadGameAsync(file))
                            {
                                TryDelete(file);
                                Log("cloud: uploaded " + Path.GetFileName(file));
                            }
                        }
                        catch (RestException rx) when (rx.Status == 404)
                        {
                            Log("cloud: table missing — 在 Supabase SQL Editor 里执行 supabase_schema.sql");
                            break;
                        }
                        catch (RestException rx) when (rx.Status == 400 || rx.Status == 422)
                        {
                            TryRenameBad(file);
                            Log("cloud: rejected " + Path.GetFileName(file) + " (HTTP " + rx.Status + ")");
                        }
                        catch (Exception e)
                        {
                            Log("cloud: upload failed " + Path.GetFileName(file) + " " + e.Message);
                            break;                                          // 网络/5xx：留着下轮补传
                        }
                    }
                }
                finally { lock (Gate) _flushing = false; }
            });
        }

        /// <summary>One game file: POST the games row (upsert), then its play lines.</summary>
        private static async Task<bool> UploadGameAsync(string path)
        {
            string text = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(text))
            {
                var root = doc.RootElement;
                DateTime started = DateTime.Parse(
                    root.GetProperty("startedAt").GetString(),
                    System.Globalization.CultureInfo.InvariantCulture);
                var row = new Dictionary<string, object>
                {
                    ["started_at"] = started.ToUniversalTime().ToString("o"),
                    ["hero"] = root.TryGetProperty("hero", out var h) ? h.GetString() : "",
                    ["duos"] = root.TryGetProperty("duos", out var dd) && dd.ValueKind == JsonValueKind.True,
                    ["place"] = Num(root, "place"),
                    ["tier"] = Num(root, "tier"),
                    ["payload"] = root
                };
                if (root.TryGetProperty("turns", out var tn) && tn.ValueKind == JsonValueKind.Array)
                    row["turns"] = tn.GetArrayLength();

                string gamesPath = "/rest/v1/games?on_conflict=user_id,started_at";
                var (body, status) = await RestAsync(gamesPath, JsonSerializer.Serialize(row),
                    "resolution=merge-duplicates,return=representation");
                if (status == 401)
                {
                    // token 半路死了：强制续一次，再试一次
                    if (!await RefreshAsync()) return false;
                    (body, status) = await RestAsync(gamesPath, JsonSerializer.Serialize(row),
                        "resolution=merge-duplicates,return=representation");
                }
                if (status >= 300) throw new RestException(status);

                using var res = JsonDocument.Parse(body);
                string gameId = res.RootElement[0].GetProperty("id").GetString();

                var plays = new List<Dictionary<string, object>>();
                int ord = 0;
                if (root.TryGetProperty("turns", out var turns) && turns.ValueKind == JsonValueKind.Array)
                    foreach (var t in turns.EnumerateArray())
                    {
                        int turn = Num(t, "Turn");
                        if (t.TryGetProperty("Steps", out var steps)
                            && steps.ValueKind == JsonValueKind.Array && steps.GetArrayLength() > 0)
                        {
                            // 有 Steps：ord 就是发生顺序，云端按它复现先打了什么后卖了什么
                            foreach (var st in steps.EnumerateArray())
                                plays.Add(new Dictionary<string, object>
                                {
                                    ["game_id"] = gameId,
                                    ["ord"] = ord++,
                                    ["turn"] = turn,
                                    ["action"] = st.TryGetProperty("Action", out var a) && a.ValueKind == JsonValueKind.String
                                        ? a.GetString() : "",
                                    ["card_id"] = st.TryGetProperty("CardId", out var cid) && cid.ValueKind == JsonValueKind.String
                                        ? cid.GetString() : "",
                                    ["cost"] = Num(st, "Cost")
                                });
                            continue;
                        }
                        foreach (var (listName, action) in new[]
                                 { ("Played", "played"), ("Sold", "sold"), ("Cast", "cast"), ("Golden", "golden") })
                        {
                            if (!t.TryGetProperty(listName, out var arr) || arr.ValueKind != JsonValueKind.Array)
                                continue;
                            foreach (var c in arr.EnumerateArray())
                                plays.Add(new Dictionary<string, object>
                                {
                                    ["game_id"] = gameId,
                                    ["ord"] = ord++,
                                    ["turn"] = turn,
                                    ["action"] = action,
                                    ["card_id"] = c.TryGetProperty("CardId", out var cid) && cid.ValueKind == JsonValueKind.String
                                        ? cid.GetString() : "",
                                    ["cost"] = Num(c, "Cost")
                                });
                        }
                    }
                if (plays.Count == 0) return true;
                var (_, pStatus) = await RestAsync("/rest/v1/plays?on_conflict=game_id,ord",
                    JsonSerializer.Serialize(plays), "resolution=merge-duplicates");
                if (pStatus >= 300) throw new RestException(pStatus);
            }
            return true;
        }

        // ── 会话 ────────────────────────────────────────────────────────────────────────

        /// <summary>True when a usable access token exists (refreshing it first if needed).</summary>
        private static async Task<bool> EnsureSessionAsync()
        {
            var s = _session;
            if (s == null) return false;
            if (DateTime.UtcNow < s.ExpiresAtUtc) return true;
            return await RefreshAsync();
        }

        private static async Task<bool> RefreshAsync()
        {
            var s = _session;
            if (s?.RefreshToken == null) return false;
            var (ns, err) = await AuthAsync("/auth/v1/token?grant_type=refresh_token",
                JsonSerializer.Serialize(new { refresh_token = s.RefreshToken }));
            if (err != null)
            {
                Log("cloud: session refresh failed " + err);
                return false;
            }
            _session = ns; SaveSession();
            return true;
        }

        /// <summary>One auth call. Returns a session, or an error message worth showing a human.</summary>
        private static async Task<(Session, string)> AuthAsync(string path, string body)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, Url + path);
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using var res = await Http.SendAsync(req);
                string text = await res.Content.ReadAsStringAsync();
                using var d = JsonDocument.Parse(text);
                var r = d.RootElement;
                if (!res.IsSuccessStatusCode)
                {
                    string msg = Str(r, "msg") ?? Str(r, "error_description") ?? Str(r, "error")
                        ?? "HTTP " + (int)res.StatusCode;
                    return (null, msg);
                }
                string access = Str(r, "access_token");
                if (access == null)
                    return (null, "邮箱需要确认：去邮箱点确认链接；或在 Supabase 控制台 "
                        + "Authentication → Sign In / Providers 关闭 Confirm email 后重新注册");
                int expiresIn = 3600;
                if (r.TryGetProperty("expires_in", out var ei) && ei.ValueKind == JsonValueKind.Number)
                    expiresIn = ei.GetInt32();
                string uid = Str(r, "id"), email = Str(r, "email");
                if (r.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object)
                {
                    uid = Str(u, "id") ?? uid;
                    email = Str(u, "email") ?? email;
                }
                return (new Session
                {
                    AccessToken = access,
                    RefreshToken = Str(r, "refresh_token"),
                    Email = email,
                    UserId = uid,
                    ExpiresAtUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60))
                }, null);
            }
            catch (Exception e) { return (null, e.Message); }
        }

        // ── 杂项 ────────────────────────────────────────────────────────────────────────

        private static HttpClient MakeClient()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            http.DefaultRequestHeaders.Add("apikey", Key);
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return http;
        }

        private static async Task<(string Body, int Status)> RestAsync(string path, string body, string prefer)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Url + path);
            if (_session != null)
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _session.AccessToken);
            if (prefer != null) req.Headers.TryAddWithoutValidation("Prefer", prefer);
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var res = await Http.SendAsync(req);
            return (await res.Content.ReadAsStringAsync(), (int)res.StatusCode);
        }

        private static async Task<(string Body, int Status)> RestGetAsync(string path)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Url + path);
            if (_session != null)
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _session.AccessToken);
            using var res = await Http.SendAsync(req);
            return (await res.Content.ReadAsStringAsync(), (int)res.StatusCode);
        }

        private static void Run(Func<Task> body) => _ = Task.Run(async () =>
        {
            try { await body(); }
            catch (Exception e) { Log("cloud: " + e.Message); }
        });

        private static int Num(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;

        private static string Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() : null;

        private static void SaveSession()
        {
            try
            {
                if (_session == null)
                {
                    if (File.Exists(SessionFilePath())) File.Delete(SessionFilePath());
                    return;
                }
                Directory.CreateDirectory(DataDir());
                File.WriteAllText(SessionFilePath(), JsonSerializer.Serialize(_session));
            }
            catch (Exception e) { Log("cloud: session save failed " + e.Message); }
        }

        private static void TryDelete(string file) { try { File.Delete(file); } catch { } }

        /// <summary>The server understood us but refused the data — park it so we never loop on it.</summary>
        private static void TryRenameBad(string file)
        {
            try { File.Move(file, file + ".bad", overwrite: true); } catch { }
        }

        private static string DataDir() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuguanWang");

        private static string SessionFilePath() => Path.Combine(DataDir(), "cloud.json");

        private static string OutboxDir() => Path.Combine(DataDir(), "outbox");

        private sealed class RestException : Exception
        {
            public int Status;
            public RestException(int status) : base("HTTP " + status) { Status = status; }
        }

        /// <summary>What persists between runs: tokens only, never the password.</summary>
        private sealed class Session
        {
            public string Email { get; set; }
            public string UserId { get; set; }
            public string AccessToken { get; set; }
            public string RefreshToken { get; set; }
            public DateTime ExpiresAtUtc { get; set; }
        }
    }
}
