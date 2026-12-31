using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace LuguanWang.Game
{
    internal static class ReplayWatcher
    {
        internal sealed class Recording
        {
            public string Id { get; set; }
            public string Path { get; set; }
        }

        internal static Recording Find(string startedAt, string hero, int place)
        {
            try
            {
                // Read the install path from the running client so this also works when installed outside D:.
                string hs = null;
                foreach (var process in Process.GetProcessesByName("Hearthstone"))
                    try { hs = System.IO.Path.GetDirectoryName(process.MainModule.FileName); if (hs != null) break; } catch { }
                var configs = new[] {
                    hs == null ? null : System.IO.Path.Combine(hs, "BepInEx", "config", "com.tantrumua.replaywatcher.cfg"),
                    Environment.GetEnvironmentVariable("HEARTHSTONE_DIR") is string env && !string.IsNullOrWhiteSpace(env)
                        ? System.IO.Path.Combine(env, "BepInEx", "config", "com.tantrumua.replaywatcher.cfg") : null,
                    @"D:\xxxy\Hearthstone\BepInEx\config\com.tantrumua.replaywatcher.cfg",
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Hearthstone", "BepInEx", "config", "com.tantrumua.replaywatcher.cfg")
                }.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string saved = configs.Select(c => ReadConfig(c, "SavedDir")).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                string recordings = configs.Select(c => ReadConfig(c, "Directory")).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                string[] roots = new[] {
                    string.IsNullOrWhiteSpace(recordings) ? null : recordings,
                    string.IsNullOrWhiteSpace(saved) ? null : System.IO.Path.Combine(saved, "Recent"),
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HS Replay Watcher", "Recordings"),
                }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (!DateTime.TryParse(startedAt, out DateTime matchStart)) return null;
                string targetMinute = matchStart.ToString("yyyyMMdd_HHmm");
                var matches = roots.SelectMany(root => Catalog(root))
                    .Where(x => x.Id.StartsWith(targetMinute, StringComparison.Ordinal))
                    .Where(x => string.IsNullOrEmpty(x.Hero) || string.Equals(x.Hero, hero, StringComparison.Ordinal))
                    .Where(x => x.Place <= 0 || place <= 0 || x.Place == place)
                    .GroupBy(x => x.Id, StringComparer.Ordinal).Select(g => g.First()).ToList();
                // Older Watcher versions may have a recording that has not reached the catalog yet.
                // A timestamp-prefixed filename is still a safe match when it is unique.
                if (matches.Count == 0)
                    matches = roots.SelectMany(root => Directory.EnumerateFiles(root, targetMinute + "_game*.jsonl*"))
                        .Select(file => new CatalogEntry
                        {
                            Id = System.IO.Path.GetFileNameWithoutExtension(file).Replace(".jsonl", ""),
                            Path = file
                        })
                        .GroupBy(x => x.Id, StringComparer.Ordinal).Select(g => g.First()).ToList();
                if (matches.Count != 1)
                {
                    // Several games can start in the same minute. Prefer the recording whose
                    // filename timestamp is closest to the local match start, but only when the
                    // nearest candidate is clearly identifiable.
                    var ranked = matches.Select(x => new { Entry = x, Distance = RecordingDistance(x.Id, matchStart) })
                        .Where(x => x.Distance >= 0 && x.Distance <= 180)
                        .OrderBy(x => x.Distance).ToList();
                    if (ranked.Count == 0 || (ranked.Count > 1 && ranked[0].Distance == ranked[1].Distance)) return null;
                    matches = new List<CatalogEntry> { ranked[0].Entry };
                }
                return new Recording { Id = matches[0].Id, Path = matches[0].Path };
            }
            catch { return null; }
        }

        private static int RecordingDistance(string id, DateTime start)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length < 15) return -1;
            return DateTime.TryParseExact(id.Substring(0, 15), "yyyyMMdd_HHmmss",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var value)
                ? (int)Math.Abs((value - start).TotalSeconds) : -1;
        }

        private sealed class CatalogEntry { public string Id, Hero, Path; public int Place; }

        private static System.Collections.Generic.IEnumerable<CatalogEntry> Catalog(string root)
        {
            string catalog = System.IO.Path.Combine(root, ".catalog.json");
            if (!File.Exists(catalog)) yield break;
            JsonDocument doc;
            try { doc = JsonDocument.Parse(File.ReadAllText(catalog)); } catch { yield break; }
            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object) yield break;
                foreach (var file in files.EnumerateObject())
                {
                    if (!file.Name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)
                        && !file.Name.EndsWith(".jsonl.gz", StringComparison.OrdinalIgnoreCase)) continue;
                    string id = System.IO.Path.GetFileNameWithoutExtension(file.Name);
                    if (id.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) id = id.Substring(0, id.Length - 6);
                    string hero = null; int place = 0;
                    if (file.Value.TryGetProperty("game", out var game) && game.ValueKind == JsonValueKind.Object)
                    {
                        if (game.TryGetProperty("id", out var idNode)) id = idNode.GetString() ?? id;
                        if (game.TryGetProperty("hero", out var heroNode)) hero = heroNode.GetString();
                        if (game.TryGetProperty("place", out var placeNode)) placeNode.TryGetInt32(out place);
                    }
                    yield return new CatalogEntry { Id = id, Hero = hero, Place = place,
                        Path = System.IO.Path.Combine(root, file.Name) };
                }
            }
        }

        private static string ReadConfig(string file, string key)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return null;
            string prefix = key + " = ";
            foreach (string line in File.ReadLines(file))
                if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    string value = line.Substring(prefix.Length).Trim();
                    return value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"'
                        ? value.Substring(1, value.Length - 2) : value;
                }
            return null;
        }

        internal static async Task<string> StartAsync(string id)
        {
            using var udp = new UdpClient();
            byte[] command = Encoding.UTF8.GetBytes("watch " + id);
            await udp.SendAsync(command, command.Length, "127.0.0.1", 3726).ConfigureAwait(false);
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(2500)).ConfigureAwait(false) != receive)
                throw new TimeoutException("回放桥接无响应");
            var reply = await receive.ConfigureAwait(false);
            return Encoding.UTF8.GetString(reply.Buffer);
        }

        internal static async Task<string> ControlAsync(string command)
        {
            using var udp = new UdpClient();
            byte[] bytes = Encoding.UTF8.GetBytes(command);
            await udp.SendAsync(bytes, bytes.Length, "127.0.0.1", 3725).ConfigureAwait(false);
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(1500)).ConfigureAwait(false) != receive)
                throw new TimeoutException("回放服务器无响应");
            var reply = await receive.ConfigureAwait(false);
            return Encoding.UTF8.GetString(reply.Buffer);
        }

        /// <summary>Send a command to the in-client LuguanWang plugin.</summary>
        internal static async Task<string> InternalAsync(string command)
        {
            using var udp = new UdpClient();
            byte[] bytes = Encoding.UTF8.GetBytes(command);
            await udp.SendAsync(bytes, bytes.Length, "127.0.0.1", 3725).ConfigureAwait(false);
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(900)).ConfigureAwait(false) != receive)
                throw new TimeoutException("炉石内插件无响应");
            var reply = await receive.ConfigureAwait(false);
            return Encoding.UTF8.GetString(reply.Buffer);
        }

        /// <summary>Gets the optional read-only game-local snapshot. A missing client plugin
        /// remains a normal condition; callers should continue using the log reader.</summary>
        internal static async Task<string> ReadOnlySnapshotAsync()
        {
            try { return await InternalAsync("snapshot").ConfigureAwait(false); }
            catch { return null; }
        }

        internal static async Task PushInternalHudAsync(string payload)
        {
            try { await InternalAsync("hud state " + payload).ConfigureAwait(false); }
            catch { }
        }

        internal static async Task<string> LeaveAsync()
        {
            using var udp = new UdpClient();
            byte[] command = Encoding.UTF8.GetBytes("leave");
            await udp.SendAsync(command, command.Length, "127.0.0.1", 3726).ConfigureAwait(false);
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(1500)).ConfigureAwait(false) != receive)
                throw new TimeoutException("回放桥接无响应");
            var reply = await receive.ConfigureAwait(false);
            return Encoding.UTF8.GetString(reply.Buffer);
        }
    }
}
