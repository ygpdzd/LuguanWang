using System;
using System.Collections.Generic;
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

        /// <summary>Card face width in the standalone codex, independent of window width.</summary>
        public static int CardWidth = 160;
        public static event Action CardWidthChanged;
        /// <summary>Width of one full-card hover preview in DIPs.</summary>
        public static int HoverWidth = 260;
        public static event Action HoverWidthChanged;

        public static void SetHoverWidth(int width)
        {
            HoverWidth = Math.Clamp(width, 180, 380);
            Save();
            HoverWidthChanged?.Invoke();
        }

        public static void SetCardWidth(int width)
        {
            CardWidth = Math.Clamp(width, 100, 240);
            Save();
            CardWidthChanged?.Invoke();
        }

        /// <summary>The order of the header's filter tabs (关键词 / 种族 / 回合), as a comma
        /// separated list of dimension keys. Any key left out is appended in its default spot.</summary>
        public static string FilterOrder = "keyword,tribe,turn";

        /// <summary>数据共建：局终把对局记录推送到云端、绑在登录账号下。默认关——不开就纯本地。</summary>
        public static bool ShareData;
        /// <summary>Separate explicit consent for publishing one's own finished games.</summary>
        public static bool ShareHistory;
        public static bool PublicSyncPending;
        public static string PublicAlias = "";

        // HUD block offsets, stored relative to Hearthstone's client rectangle.  Nullable values
        // keep old settings files compatible and let the UI distinguish an unset position from
        // the legitimate offset (0, 0).
        public static double? HudHeroesX, HudHeroesY;
        public static double? HudScoreX, HudScoreY;
        public static double? HudStatsX, HudStatsY;
        public static double? HudEffectsX, HudEffectsY;
        public static double? HudPillX, HudPillY;
        private static readonly Dictionary<string, double[]> EffectPositions =
            new Dictionary<string, double[]>(StringComparer.Ordinal);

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
                if (doc.RootElement.TryGetProperty("cardWidth", out var cw)
                    && cw.ValueKind == JsonValueKind.Number && cw.TryGetInt32(out int width)
                    && width >= 100 && width <= 240) CardWidth = width;
                if (doc.RootElement.TryGetProperty("hoverWidth", out var hw)
                    && hw.ValueKind == JsonValueKind.Number && hw.TryGetInt32(out int hoverWidth)
                    && hoverWidth >= 180 && hoverWidth <= 380) HoverWidth = hoverWidth;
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
                if (doc.RootElement.TryGetProperty("shareHistory", out var sh)
                    && (sh.ValueKind == JsonValueKind.True || sh.ValueKind == JsonValueKind.False))
                    ShareHistory = sh.GetBoolean();
                if (doc.RootElement.TryGetProperty("publicSyncPending", out var pending)
                    && (pending.ValueKind == JsonValueKind.True || pending.ValueKind == JsonValueKind.False))
                    PublicSyncPending = pending.GetBoolean();
                if (doc.RootElement.TryGetProperty("publicAlias", out var alias)
                    && alias.ValueKind == JsonValueKind.String)
                    PublicAlias = alias.GetString() ?? "";

                LoadPosition(doc.RootElement, "heroes", out HudHeroesX, out HudHeroesY);
                LoadPosition(doc.RootElement, "score", out HudScoreX, out HudScoreY);
                LoadPosition(doc.RootElement, "stats", out HudStatsX, out HudStatsY);
                LoadPosition(doc.RootElement, "effects", out HudEffectsX, out HudEffectsY);
                LoadPosition(doc.RootElement, "pill", out HudPillX, out HudPillY);
                if (doc.RootElement.TryGetProperty("effectPositions", out var positions)
                    && positions.ValueKind == JsonValueKind.Object)
                    foreach (var entry in positions.EnumerateObject())
                    {
                        if (entry.Value.ValueKind != JsonValueKind.Array || entry.Value.GetArrayLength() != 2)
                            continue;
                        var px = entry.Value[0];
                        var py = entry.Value[1];
                        if (px.ValueKind != JsonValueKind.Number || py.ValueKind != JsonValueKind.Number
                            || !px.TryGetDouble(out double x) || !py.TryGetDouble(out double y)
                            || double.IsNaN(x) || double.IsInfinity(x)
                            || double.IsNaN(y) || double.IsInfinity(y)) continue;
                        EffectPositions[entry.Name] = new[] { x, y };
                    }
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
                    cardWidth = CardWidth,
                    hoverWidth = HoverWidth,
                    filterOrder = FilterOrder,
                    shareData = ShareData,
                    shareHistory = ShareHistory,
                    publicSyncPending = PublicSyncPending,
                    publicAlias = PublicAlias,
                    heroes = new { x = HudHeroesX, y = HudHeroesY },
                    score = new { x = HudScoreX, y = HudScoreY },
                    stats = new { x = HudStatsX, y = HudStatsY },
                    effects = new { x = HudEffectsX, y = HudEffectsY },
                    pill = new { x = HudPillX, y = HudPillY },
                    effectPositions = EffectPositions
                });
                File.WriteAllText(Path, json);
            }
            catch { /* a failed save costs the user one toggle, not the tool */ }
        }

        public static bool TryGetHudPosition(string key, out double x, out double y)
        {
            if (key != null && key.StartsWith("effect.", StringComparison.Ordinal))
            {
                if (EffectPositions.TryGetValue(key.Substring(7), out var offset))
                {
                    x = offset[0]; y = offset[1];
                    return true;
                }
                x = y = 0;
                return false;
            }
            double? px = null, py = null;
            switch (key)
            {
                case "heroes": px = HudHeroesX; py = HudHeroesY; break;
                case "score": px = HudScoreX; py = HudScoreY; break;
                case "stats": px = HudStatsX; py = HudStatsY; break;
                case "effects": px = HudEffectsX; py = HudEffectsY; break;
                case "pill": px = HudPillX; py = HudPillY; break;
            }
            x = px ?? 0;
            y = py ?? 0;
            return px.HasValue && py.HasValue;
        }

        public static void SetHudPosition(string key, double x, double y)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) return;
            if (key != null && key.StartsWith("effect.", StringComparison.Ordinal))
            {
                EffectPositions[key.Substring(7)] = new[] { x, y };
                Save();
                return;
            }
            switch (key)
            {
                case "heroes": HudHeroesX = x; HudHeroesY = y; break;
                case "score": HudScoreX = x; HudScoreY = y; break;
                case "stats": HudStatsX = x; HudStatsY = y; break;
                case "effects": HudEffectsX = x; HudEffectsY = y; break;
                case "pill": HudPillX = x; HudPillY = y; break;
                default: return;
            }
            Save();
        }

        private static void LoadPosition(JsonElement root, string key, out double? x, out double? y)
        {
            x = null; y = null;
            if (!root.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Object) return;
            if (value.TryGetProperty("x", out var xv) && xv.ValueKind == JsonValueKind.Number && xv.TryGetDouble(out double dx)
                && value.TryGetProperty("y", out var yv) && yv.ValueKind == JsonValueKind.Number && yv.TryGetDouble(out double dy)
                && !double.IsNaN(dx) && !double.IsInfinity(dx) && !double.IsNaN(dy) && !double.IsInfinity(dy))
            {
                x = dx; y = dy;
            }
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
