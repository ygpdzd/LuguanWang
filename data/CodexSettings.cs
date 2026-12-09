using System;
using System.IO;
using System.Text.Json;

namespace LuguanWang.Data
{
    /// <summary>
    /// The codex's user preferences, persisted at %APPDATA%\LuguanWang\settings.json. Plain
    /// static fields: there is one codex per process and every reader wants the current values,
    /// so a change writes through immediately and the next launch picks the file up at load.
    /// Unknown keys in the file are ignored, and a missing or corrupt file falls back to defaults
    /// — settings must never be the reason the codex does not open.
    /// </summary>
    public static class CodexSettings
    {
        /// <summary>How the compact strip draws its wall: "list" (one row per card, text beside
        /// the art) or "card" (a grid of orig-art tiles with the name under each).</summary>
        public static string View = "list";

        /// <summary>Whether hovering a row or tile pops the full-card preview beside it.</summary>
        public static bool Preview = true;

        /// <summary>The last tavern tier the player picked by hand (0 = never). The 等级 row has
        /// no "全部" chip now: on the next launch the wall opens on this tier when there is no
        /// live match to take the current tier from.</summary>
        public static int LastTier;

        /// <summary>Tiles per row, chosen per wall in the settings window (0 = auto: width
        /// decides, minion walls cap at six and spell walls at four).</summary>
        public static int ColumnsMinion;
        public static int ColumnsSpell;

        /// <summary>The order of the header's filter tabs (关键词 / 种族 / 回合), as a comma
        /// separated list of dimension keys. Any key left out is appended in its default spot.</summary>
        public static string FilterOrder = "keyword,tribe,turn";

        /// <summary>数据共建：局终把对局记录推送到云端、绑在登录账号下。默认关——不开就纯本地。</summary>
        public static bool ShareData;

        private static readonly string Path =
            System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "LuguanWang", "settings.json");

        private static bool _loaded;

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(Path)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(Path));
                if (doc.RootElement.TryGetProperty("view", out var v))
                {
                    string view = v.GetString();
                    if (view == "list" || view == "card") View = view;
                }
                if (doc.RootElement.TryGetProperty("preview", out var p)
                    && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False))
                    Preview = p.GetBoolean();
                if (doc.RootElement.TryGetProperty("tier", out var t)
                    && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out int tier)
                    && tier >= 1 && tier <= 7) LastTier = tier;
                if (doc.RootElement.TryGetProperty("columnsMinion", out var cm)
                    && cm.ValueKind == JsonValueKind.Number && cm.TryGetInt32(out int colsM)
                    && colsM >= 0 && colsM <= 8) ColumnsMinion = colsM;
                if (doc.RootElement.TryGetProperty("columnsSpell", out var cs)
                    && cs.ValueKind == JsonValueKind.Number && cs.TryGetInt32(out int colsS)
                    && colsS >= 0 && colsS <= 8) ColumnsSpell = colsS;
                // One shared count from an older build: it stands for both walls.
                if (doc.RootElement.TryGetProperty("columns", out var c)
                    && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int cols)
                    && cols >= 0 && cols <= 8)
                {
                    if (ColumnsMinion == 0) ColumnsMinion = cols;
                    if (ColumnsSpell == 0) ColumnsSpell = cols;
                }
                if (doc.RootElement.TryGetProperty("filterOrder", out var fo)
                    && fo.ValueKind == JsonValueKind.String)
                {
                    string order = fo.GetString();
                    if (FilterOrderValid(order)) FilterOrder = order;
                }
                if (doc.RootElement.TryGetProperty("shareData", out var sd)
                    && (sd.ValueKind == JsonValueKind.True || sd.ValueKind == JsonValueKind.False))
                    ShareData = sd.GetBoolean();
            }
            catch { /* a corrupt file is a file without opinions */ }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                string json = JsonSerializer.Serialize(new
                {
                    view = View,
                    preview = Preview,
                    tier = LastTier,
                    columnsMinion = ColumnsMinion,
                    columnsSpell = ColumnsSpell,
                    filterOrder = FilterOrder,
                    shareData = ShareData
                });
                File.WriteAllText(Path, json);
            }
            catch { /* a failed save costs the user one toggle, not the tool */ }
        }

        /// <summary>A stored order must name the three dimensions each exactly once; anything
        /// else falls back to the default without complaint.</summary>
        private static bool FilterOrderValid(string order)
        {
            if (string.IsNullOrEmpty(order)) return false;
            var parts = order.Split(',');
            if (parts.Length != 3) return false;
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                string key = part.Trim().ToLowerInvariant();
                if (key != "keyword" && key != "tribe" && key != "turn") return false;
                if (!seen.Add(key)) return false;
            }
            return true;
        }
    }
}
