using System;
using System.Collections.Generic;
using System.Linq;

namespace LuguanWang.Game
{
    /// <summary>A match-long effect read from the local player or an attached enchantment.</summary>
    public sealed class MatchEffectInfo
    {
        public string Id;
        public string Label;
        public string Text;
    }

    /// <summary>
    /// Effect counters supported by the reference toolkit, computed from this reader's own
    /// player tags, enchantments and owned cards. Zero-value effects are omitted.
    /// </summary>
    internal static class MatchEffects
    {
        internal sealed class Enchantment
        {
            public string CardId;
            public Dictionary<int, int> Tags;
        }

        private const int Script1 = 2, Script2 = 3, Script3 = 2889;
        private static readonly HashSet<string> EffectCards = new HashSet<string>(StringComparer.Ordinal)
        {
            "BG28_884e", "Bacon_Free_Refresh_Player_Ench", "BG35_150pe",
            "BG_ShopBuff", "BG_ShopBuff_Elemental", "BG30_MagicItem_544pe",
            "BG34_854pe", "BG34_402pe", "BG34_689e2", "BG25_011pe", "BG31_808pe"
        };
        private static readonly string[] Volumizer = { "BG34_170", "BG34_171", "BG34_173", "BG34_176", "BG34_PreMadeChamp_038" };
        private static readonly string[] Lobster = { "BG36_202", "BG36_210" };
        private static readonly string[] Beetle = { "BG28_603", "BG31_801", "BG31_803", "BG31_807", "BG31_808", "BG31_809", "BG32_204", "BG36_209", "BG34_Giant_687", "BG32_MagicItem_860" };

        public static bool IsEffectCard(string id) => id != null && EffectCards.Contains(id);
        public static bool IsRelevantOwnedCard(string id) =>
            id != null && (Matches(id, Volumizer) || Matches(id, Lobster) || Matches(id, Beetle));

        public static List<MatchEffectInfo> Read(MatchState match, Dictionary<int, int> player,
            IList<Enchantment> enchantments, ICollection<string> owned, ICollection<string> board,
            bool deityOnBoard, ICollection<string> keep)
        {
            var found = new List<MatchEffectInfo>();
            if (player == null) return found;

            void Add(string id, string label, int attack, int health)
            {
                if (attack == 0 && health == 0) return;
                found.Add(new MatchEffectInfo { Id = id, Label = label, Text = Signed(attack) + "/" + Signed(health) });
            }
            void AddCount(string id, string label, int count)
            {
                if (count == 0) return;
                found.Add(new MatchEffectInfo { Id = id, Label = label, Text = Signed(count) });
            }

            Add("spell", "法强", Get(player, 3989), Get(player, 3990));

            int nextGold = Get(player, 4286);
            int possibleGold = 3 * Count(enchantments, "BG28_884e");
            if (nextGold != 0)
                found.Add(new MatchEffectInfo
                {
                    Id = "gold", Label = "下回合金币",
                    Text = Signed(nextGold) + (possibleGold > 0 ? "（可能 " + Signed(nextGold + possibleGold) + "）" : "")
                });

            int cap = Get(player, 3148);
            if (cap > 10 && cap > Get(player, 26))
                found.Add(new MatchEffectInfo { Id = "maxGold", Label = "金币上限", Text = cap.ToString() });

            AddCount("refresh", "免费刷新", Sum(enchantments, "Bacon_Free_Refresh_Player_Ench", 4536));
            int fodder = (Sum(enchantments, "BG35_150pe", Script1) > 0 ? 1 : 0)
                + (Sum(enchantments, "BG35_150pe", Script2) > 0 ? 1 : 0)
                + (Sum(enchantments, "BG35_150pe", Script3) > 0 ? 1 : 0);
            AddCount("fodder", "饲料刷新", fodder);

            Add("shop", "商店随从", Sum(enchantments, "BG_ShopBuff", Script1),
                Sum(enchantments, "BG_ShopBuff", Script2));
            Add("shopOne", "随机商店随从", Sum(enchantments, "BG34_854pe", Script1),
                Sum(enchantments, "BG34_854pe", Script2));
            Add("barrage", "宝石弹幕", Sum(enchantments, "BG34_689e2", Script1),
                Sum(enchantments, "BG34_689e2", Script2));

            if (match.Available.Contains("Quilboar")
                && (Get(player, 1844) != 0 || Get(player, 2827) != 0))
                Add("gem", "宝石", 1 + Get(player, 1844), 1 + Get(player, 2827));
            if (match.Available.Contains("Undead"))
                AddCount("undead", "亡灵攻击", Sum(enchantments, "BG25_011pe", Script1));
            if (match.Available.Contains("Elemental"))
            {
                Add("elemental", "元素", Get(player, 4002), Get(player, 4001));
                Add("elementalShop", "商店元素",
                    Sum(enchantments, "BG_ShopBuff_Elemental", Script1) + Sum(enchantments, "BG30_MagicItem_544pe", Script1),
                    Sum(enchantments, "BG_ShopBuff_Elemental", Script2) + Sum(enchantments, "BG30_MagicItem_544pe", Script2));
            }
            Add("whelp", "幼龙", Sum(enchantments, "BG34_402pe", Script1),
                Sum(enchantments, "BG34_402pe", Script2));

            int deityAttack = Get(player, 4914), deityHealth = Get(player, 4915);
            if (match.Available.Contains("Aberration") && (deityAttack > 1 || deityHealth > 1)
                && (deityOnBoard || keep.Contains("deity")))
                found.Add(new MatchEffectInfo { Id = "deity", Label = "古神", Text = deityAttack + "/" + deityHealth });

            if (MatchesAny(owned, Volumizer) || keep.Contains("volumizer"))
                Add("volumizer", "增幅器", Get(player, 4468), Get(player, 4469));
            int lobster = Get(player, 4803);
            if (lobster != 0 && (MatchesAny(owned, Lobster) || keep.Contains("lobster")))
                Add("lobster", "龙虾", 2 * (1 + lobster), 1 + lobster);
            int beetleAttack = Sum(enchantments, "BG31_808pe", Script1);
            int beetleHealth = Sum(enchantments, "BG31_808pe", Script2);
            if ((beetleAttack != 0 || beetleHealth != 0)
                && (MatchesAny(board, Beetle) || keep.Contains("beetle")))
                found.Add(new MatchEffectInfo { Id = "beetle", Label = "甲虫",
                    Text = (2 + beetleAttack) + "/" + (2 + beetleHealth) });
            return found;
        }

        private static int Get(Dictionary<int, int> tags, int key) =>
            tags != null && tags.TryGetValue(key, out int value) ? value : 0;
        private static int Sum(IList<Enchantment> list, string id, int tag) =>
            list.Where(e => e.CardId == id).Sum(e => Get(e.Tags, tag));
        private static int Count(IList<Enchantment> list, string id) =>
            list.Count(e => e.CardId == id);
        private static bool Matches(string id, string[] prefixes) =>
            prefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal));
        private static bool MatchesAny(ICollection<string> cards, string[] prefixes) =>
            cards.Any(id => Matches(id, prefixes));
        private static string Signed(int value) => value >= 0 ? "+" + value : value.ToString();
    }
}
