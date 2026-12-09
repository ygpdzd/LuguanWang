using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TantrumsOverlay.Ui.Codex
{
    /// <summary>
    /// The minion types, their names, and the round icons the game draws them with.
    ///
    /// The icons are the thirteen 64px portraits the old toolkit bundled (one per type plus the
    /// "All" amalgam art). They are drawn as circles because that is how the game draws them, and
    /// because eleven square thumbnails in a row read as a filmstrip instead of a row of types.
    ///
    /// Nothing here is a hard dependency: a build without the files gets the names on plain chips
    /// instead, and the codex still works.
    /// </summary>
    internal static class Tribes
    {
        /// <summary>Two pseudo-types the row also offers: a minion with no type at all (中立), and
        /// one printed with "All" (全能 — the amalgams, which count as every type).</summary>
        public const string Neutral = "Neutral";
        public const string AllTypes = "All";

        /// <summary>Reading order: the tribes a player names first, the newest last.</summary>
        public static readonly string[] Keys =
        {
            "Beast", "Demon", "Dragon", "Elemental", "Mech", "Murloc",
            "Naga", "Pirate", "Quilboar", "Undead", "Aberration"
        };

        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Beast", "野兽" }, { "Demon", "恶魔" }, { "Dragon", "龙" }, { "Elemental", "元素" },
            { "Mech", "机械" }, { "Murloc", "鱼人" }, { "Naga", "纳迦" }, { "Pirate", "海盗" },
            { "Quilboar", "野猪人" }, { "Undead", "亡灵" }, { "Aberration", "畸变怪" },
            { "All", "全能" }, { Neutral, "中立" }
        };

        private static readonly Dictionary<string, ImageBrush> Cache =
            new Dictionary<string, ImageBrush>(StringComparer.OrdinalIgnoreCase);

        public static string Name(string tribe)
        {
            if (string.IsNullOrEmpty(tribe)) return string.Empty;
            return Names.TryGetValue(tribe, out var name) ? name : tribe;
        }

        /// <summary>The canonical key for a tribe, from either the snapshot's spelling or the word
        /// printed under the chip — so a command line can say 野兽, Beast, 中立 or 融合怪.</summary>
        public static string KeyOf(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string t = text.Trim();
            if (string.Equals(t, Neutral, StringComparison.OrdinalIgnoreCase) || t == "中立") return Neutral;
            if (string.Equals(t, AllTypes, StringComparison.OrdinalIgnoreCase) || t == "全能" || t == "融合怪") return AllTypes;
            foreach (var key in Keys)
                if (string.Equals(key, t, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Names[key], t, StringComparison.OrdinalIgnoreCase)) return key;
            return t;
        }

        /// <summary>
        /// Frozen fill for a type circle, or null when the icon files are not shipped. Cached
        /// including misses, so a missing pack costs one directory probe rather than one per chip.
        /// </summary>
        public static ImageBrush Icon(string tribe)
        {
            if (string.IsNullOrEmpty(tribe)) return null;
            lock (Cache)
            {
                if (Cache.TryGetValue(tribe, out var known)) return known;
            }

            ImageBrush brush = null;
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "data", "tribes", tribe + ".jpg");
                if (File.Exists(path))
                {
                    // Decode at 64px — the source is 64px and a chip draws it at 22dip; asking for
                    // the full file and letting WPF downscale costs memory for no visible gain.
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.UriSource = new Uri(path, UriKind.Absolute);
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth = 64;
                    image.EndInit();
                    image.Freeze();

                    brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    brush.Freeze();
                }
            }
            catch
            {
                brush = null;   // a broken icon is a missing icon, never a crash
            }

            lock (Cache) Cache[tribe] = brush;
            return brush;
        }
    }
}
