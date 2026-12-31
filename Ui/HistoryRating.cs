using System.Globalization;
using System.Windows.Media;

namespace LuguanWang.Ui
{
    // Older records may contain only two of the three numbers. Never infer a score
    // from a different game: the user can change accounts or play off the tracker.
    internal readonly record struct HistoryRating(int? Before, int? After, int? Change)
    {
        internal static HistoryRating From(int? before, int? after, int? change) =>
            new(before ?? after - change, after ?? before + change, change ?? after - before);

        internal string Delta => Change?.ToString("+0;-0;0", CultureInfo.InvariantCulture) ?? "—";
        internal Brush Color => Change > 0 ? Skin.Gain : Change < 0 ? Skin.Loss : Skin.Muted;
        internal string Score => After?.ToString(CultureInfo.InvariantCulture) ?? "—";
        internal string Progress => Before.HasValue && After.HasValue ? $"{Before} → {After}" : Score;
    }
}
