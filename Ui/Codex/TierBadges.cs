using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TantrumsOverlay.Ui.Codex
{
    /// <summary>
    /// The tavern tiers as the game paints them: a shield with one gold star per tier, the same
    /// seven badges the client stamps on a minion's frame and the toolkit already shipped for
    /// reading opponents' tiers.
    ///
    /// <para>A row of these is what a player recognises from the shop — seven little shields, not
    /// seven clusters of drawn stars. They are the original 96×102 renders, cropped and pressed by
    /// Blizzard, so the shield's own bevel and the star count carry the reading; the only thing this
    /// class does is hand WPF a decoded, frozen copy.</para>
    ///
    /// <para>Nothing here is a hard dependency: without the files the tier chips fall back to the
    /// drawn star rows, exactly as the type chips fall back to their names.</para>
    /// </summary>
    internal static class TierBadges
    {
        /// <summary>The width ÷ height of every file in the set (96×102). The chips ask for it so a
        /// shield is never stretched into a different shield.</summary>
        public const double Aspect = 96.0 / 102.0;

        private static readonly Dictionary<int, ImageSource> Cache = new Dictionary<int, ImageSource>();

        /// <summary>
        /// The tier's shield, or null when the files are not shipped. Cached including misses, so a
        /// failed directory probe costs one look rather than one per chip.
        /// </summary>
        public static ImageSource Icon(int tier)
        {
            if (tier <= 0) return null;
            lock (Cache)
            {
                if (Cache.TryGetValue(tier, out var known)) return known;
            }

            ImageSource image = null;
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "data", "tiers", "Tier" + tier + ".png");
                if (File.Exists(path))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(path, UriKind.Absolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;   // read it now; keep no file handle
                    bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    image = bitmap;
                }
            }
            catch
            {
                image = null;   // a broken icon is a missing icon, never a crash
            }

            lock (Cache) Cache[tier] = image;
            return image;
        }
    }
}
