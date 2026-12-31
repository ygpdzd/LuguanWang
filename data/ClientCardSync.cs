using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using LuguanWang.Diag;
using Microsoft.Win32;

namespace LuguanWang.Data
{
    internal sealed class ClientCardSync
    {
        private const int Schema = 4;
        private readonly CardStore _store;
        private readonly System.Collections.Generic.IReadOnlyList<Card> _baseline;
        private readonly string _path, _baselineId;
        private Cache _last;
        private string _state;
        public bool Busy { get; private set; }
        public string GameFolder { get; private set; }
        public event Action StatusChanged;

        public string Status => Busy ? "正在检查本机炉石卡牌数据…" : (_state ?? "等待检查本机炉石")
            + (_last == null ? " · 使用随程序附带的图鉴" : $" · 上次读取：{_last.ReadAt.ToLocalTime():yyyy-MM-dd HH:mm}");

        public ClientCardSync(string baselinePath, CardStore store, string cachePath)
        {
            _store = store;
            _baseline = store.All;
            _path = cachePath;
            try { _baselineId = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(baselinePath))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Log.Write("client codex baseline: " + ex.Message); }
            _last = ReadCache(_path) ?? ReadCache(_path + ".bak");
            if (_last != null) _store.ReplaceCards(_last.Cards, _last.HistoryNames);
        }

        private sealed class Cache
        {
            public int Schema { get; set; }
            public string Baseline { get; set; }
            public string Source { get; set; }
            public long Size { get; set; }
            public long Modified { get; set; }
            public DateTimeOffset ReadAt { get; set; }
            public string DataId { get; set; }
            public List<Card> Cards { get; set; }
            public Dictionary<string, string> HistoryNames { get; set; }
        }

        private static string Hash(List<Card> cards, Dictionary<string, string> names) =>
            Convert.ToHexString(SHA256.HashData(names == null ? JsonSerializer.SerializeToUtf8Bytes(cards)
                : JsonSerializer.SerializeToUtf8Bytes(new { cards, names })));

        private Cache ReadCache(string path)
        {
            try
            {
                if (_baselineId == null || !File.Exists(path)) return null;
                using var stream = File.OpenRead(path);
                var cache = JsonSerializer.Deserialize<Cache>(stream);
                // Version 3 can still supply the codex while the client is offline.
                if ((cache is { Schema: 3, HistoryNames: null } or { Schema: Schema, HistoryNames.Count: > 0 }) &&
                    cache.Baseline == _baselineId && cache.Cards?.Count >= _baseline.Count &&
                    cache.Cards.All(c => c != null && c.Id > 0) && cache.DataId == Hash(cache.Cards, cache.HistoryNames)) return cache;
            }
            catch (Exception ex) { Log.Write("client codex cache: " + ex.Message); }
            return null;
        }

        public async Task CheckAsync(bool manual = false)
        {
            if (Busy) return;
            Busy = true;
            StatusChanged?.Invoke();
            try
            {
                string configured = CodexSettings.HearthstoneFolder;
                string folder = FindFolder(configured, GameFolder);
                GameFolder = folder;
                if (folder == null)
                {
                    _state = "未找到本机炉石卡表，可选择游戏目录";
                    return;
                }
                var file = new FileInfo(BundlePath(folder));
                long size = file.Length, modified = file.LastWriteTimeUtc.Ticks;
                if (!manual && _last?.Schema == Schema && string.Equals(_last.Source, file.FullName, StringComparison.OrdinalIgnoreCase)
                    && _last.Size == size && _last.Modified == modified)
                {
                    _state = "本机炉石卡表已是当前版本";
                    return;
                }
                var next = await Task.Run(() =>
                {
                    var cards = ClientCardReader.Read(file.FullName, _baseline, out var names);
                    if (names.Count == 0) throw new InvalidDataException("Missing Battlegrounds names.");
                    file.Refresh();
                    if (file.Length != size || file.LastWriteTimeUtc.Ticks != modified)
                        throw new IOException("The client bundle changed while being read.");
                    var cache = new Cache { Schema = Schema, Baseline = _baselineId, Source = file.FullName,
                        Size = size, Modified = modified, Cards = cards, HistoryNames = names, DataId = Hash(cards, names), ReadAt = DateTimeOffset.UtcNow };
                    Save(cache);
                    return cache;
                });
                bool changed = _last?.DataId != next.DataId;
                _last = next;
                if (changed) _store.ReplaceCards(next.Cards, next.HistoryNames);
                _state = $"已读取本机炉石 · {next.Cards.Count} 张图鉴卡牌";
                Log.Write($"client codex: {next.Source}, {next.Cards.Count} cards, changed={changed}");
            }
            catch (Exception ex)
            {
                _state = "本机卡表暂时无法读取，已保留可用图鉴";
                Log.Write("client codex: " + ex);
            }
            finally { Busy = false; StatusChanged?.Invoke(); }
        }

        private void Save(Cache cache)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var stream = File.Create(temp)) { JsonSerializer.Serialize(stream, cache); stream.Flush(true); }
                if (ReadCache(_path) != null) File.Replace(temp, _path, _path + ".bak");
                else File.Move(temp, _path, overwrite: true);
            }
            finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        private static string BundlePath(string folder) => Path.Combine(folder, "Data", "Win", "dbf.unity3d");
        internal static bool HasBundle(string folder) => !string.IsNullOrWhiteSpace(folder)
            && File.Exists(Path.Combine(folder, "Hearthstone.exe")) && File.Exists(BundlePath(folder));

        private static string FindFolder(string configured, string known)
        {
            if (!string.IsNullOrWhiteSpace(configured)) return HasBundle(configured) ? configured : null;
            if (HasBundle(known)) return known;
            foreach (var process in Process.GetProcessesByName("Hearthstone"))
            {
                using (process)
                {
                    try { var path = Path.GetDirectoryName(process.MainModule?.FileName); if (HasBundle(path)) return path; }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                }
            }
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (var prefix in new[] { @"SOFTWARE\", @"SOFTWARE\WOW6432Node\" })
            {
                using var uninstall = hive.OpenSubKey(prefix + @"Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;
                foreach (string key in uninstall.GetSubKeyNames())
                {
                    using var entry = uninstall.OpenSubKey(key);
                    var name = entry?.GetValue("DisplayName") as string;
                    if (name == null || (!name.Contains("Hearthstone", StringComparison.OrdinalIgnoreCase) && !name.Contains("炉石传说"))) continue;
                    var path = (entry.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                    if (HasBundle(path)) return path;
                }
            }
            var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Hearthstone");
            return HasBundle(standard) ? standard : null;
        }
    }
}
