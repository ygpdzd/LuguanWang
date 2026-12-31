using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;

namespace LuguanWang.Data
{
    /// <summary>
    /// One card, as the site's snapshot describes it. Only the fields the codex actually uses are
    /// mapped: a card carries two dozen properties and deserialising them all costs time and memory
    /// on every start for nothing.
    /// </summary>
    internal sealed class Card
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("slug")] public string Slug { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
        [JsonPropertyName("text")] public string Text { get; set; }
        [JsonPropertyName("image")] public string Image { get; set; }
        [JsonPropertyName("imageGold")] public string ImageGold { get; set; }
        [JsonPropertyName("officialImage")] public string OfficialImage { get; set; }
        [JsonPropertyName("officialImageGold")] public string OfficialImageGold { get; set; }
        [JsonPropertyName("useLiveText")] public bool UseLiveText { get; set; }
        [JsonPropertyName("spellStats")] public int[] SpellStats { get; set; }
        [JsonPropertyName("goldenId")] public int? GoldenId { get; set; }
        [JsonPropertyName("goldenText")] public string GoldenText { get; set; }
        [JsonPropertyName("goldenAttack")] public int? GoldenAttack { get; set; }
        [JsonPropertyName("goldenHealth")] public int? GoldenHealth { get; set; }
        [JsonPropertyName("goldenCost")] public int? GoldenCost { get; set; }
        // Bundled snapshots and client refreshes use different names. Prefer explicit client values.
        [JsonPropertyName("dbfIdGold")] public int? SnapshotGoldId { set => GoldenId ??= value; }
        [JsonPropertyName("textGold")] public string SnapshotGoldText { set => GoldenText ??= value; }
        [JsonPropertyName("attackGold")] public int? SnapshotGoldAttack { set => GoldenAttack ??= value; }
        [JsonPropertyName("healthGold")] public int? SnapshotGoldHealth { set => GoldenHealth ??= value; }
        [JsonPropertyName("manaCost")] public int? Cost { get; set; }
        [JsonPropertyName("attack")] public int? Attack { get; set; }
        [JsonPropertyName("health")] public int? Health { get; set; }
        [JsonPropertyName("cardType")] public string Type { get; set; }
        [JsonPropertyName("tier")] public int? Tier { get; set; }
        [JsonPropertyName("trinketTier")] public string TrinketTier { get; set; }
        [JsonPropertyName("minionTypes")] public List<string> Tribes { get; set; }
        [JsonPropertyName("keywords")] public List<string> Keywords { get; set; }
        [JsonPropertyName("categories")] public List<string> Categories { get; set; }
        [JsonPropertyName("isTimewarped")] public bool Timewarped { get; set; }

        /// <summary>Links a buddy to its hero, in both directions: a hero names its buddy in
        /// <c>companionId</c>, a buddy names its hero in <c>parentId</c>. Eight buddies have no
        /// parent in the snapshot, and a few heroes are the same hero in another skin.</summary>
        [JsonPropertyName("companionId")] public int? CompanionId { get; set; }
        [JsonPropertyName("parentId")] public int? ParentId { get; set; }

        /// <summary>Duos (双打) only, or solos (单打) only. Both false is the common case: the card
        /// is in both queues, and a mode filter must not hide it in either.</summary>
        [JsonPropertyName("isDuosOnly")] public bool DuosOnly { get; set; }
        [JsonPropertyName("isSolosOnly")] public bool SolosOnly { get; set; }

        /// <summary>The game's own card id ("BG31_HERO_800", "BG28_603t8"): the string a Hearthstone
        /// entity's m_cardIdInternal holds. Unique in this snapshot, so it is the bridge between
        /// what the match reader sees in the client and what the codex can draw.</summary>
        [JsonPropertyName("externalId")] public string ExternalId { get; set; }

        /// <summary>
        /// The turn window a Dark Gift can be offered in. The snapshot carries both ends for the 47
        /// gift spells; a null max means "and every turn after", a null min means the record predates
        /// the field.
        /// </summary>
        [JsonPropertyName("darkGiftMinTurn")] public int? GiftMinTurn { get; set; }
        [JsonPropertyName("darkGiftMaxTurn")] public int? GiftMaxTurn { get; set; }

        [JsonIgnore]
        public bool IsDarkGift => HasCategory("darkgift");

        /// <summary>The window as a player says it: 第 3 回合, 第 3–4 回合, 第 7 回合起.</summary>
        [JsonIgnore]
        public string GiftWindow
        {
            get
            {
                if (GiftMinTurn is not int low) return null;
                if (GiftMaxTurn is not int high) return "第 " + low + " 回合起";
                if (high <= low) return "第 " + low + " 回合";
                return "第 " + low + "–" + high + " 回合";
            }
        }

        /// <summary>Is this gift on offer on that turn? Both ends are inclusive.</summary>
        public bool OfferedOn(int turn)
        {
            if (GiftMinTurn is not int low) return false;
            return low <= turn && (GiftMaxTurn is not int high || turn <= high);
        }

        public string CurrentStats(bool golden)
        {
            int? attack = golden ? GoldenAttack : Attack;
            int? health = golden ? GoldenHealth : Health;
            int? cost = golden ? GoldenCost : Cost;
            string stats = attack.HasValue || health.HasValue ? $"{attack?.ToString() ?? "–"} / {health?.ToString() ?? "–"}" : "";
            if (cost > 0) stats += (stats.Length > 0 ? " · " : "") + cost + " 费";
            return stats;
        }

        public string CurrentRules(bool golden) => golden ? StripTags(GoldenText) : PlainText;

        private static string StripTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            bool inTag = false;
            foreach (char c in text)
            {
                if (c == '<') inTag = true;
                else if (c == '>') inTag = false;
                else if (!inTag) sb.Append(c);
            }
            return sb.ToString();
        }

        private string _plain;

        /// <summary>The rules text without the site's &lt;b&gt;/&lt;i&gt; highlights — what a search and
        /// a one-line summary actually want. Computed once, on first use.</summary>
        [JsonIgnore]
        public string PlainText
        {
            get
            {
                return _plain ??= StripTags(Text);
            }
        }

        // Type tests, ordinal and allocation-free: these run once per card per keystroke.

        public bool IsType(string type) => string.Equals(Type, type, StringComparison.OrdinalIgnoreCase);

        public bool IsTrinket => IsType("trinket");
        public bool IsAnomaly => IsType("anomaly");
        public bool IsMinion => IsType("minion");
        public bool IsSpell => IsType("spell");
        [JsonIgnore] public bool IsCodexSpell => IsSpell && (HasCategory("tavern") || HasCategory("other") ||
            HasCategory("spellcraft") || HasCategory("battlecruiser")) && !IsDarkGift;
        public bool IsHero => IsType("hero");
        public bool IsHeroPower => IsType("hero_power");
        public bool IsQuest => IsType("quest");
        public bool IsReward => IsType("reward");

        public bool HasCategory(string category)
        {
            if (Categories == null) return false;
            for (int i = 0; i < Categories.Count; i++)
                if (string.Equals(Categories[i], category, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>
        /// Is this card printed with one of the game's keywords (战吼, 亡语, 回合结束时 …)?
        /// The snapshot's list, not a search of the rules text: the text bolds a keyword whether or
        /// not the card has it, and a filter that trusted the prose would drag in every card that
        /// merely mentions 亡语.
        /// </summary>
        public bool HasKeyword(string keyword)
        {
            if (Keywords == null || string.IsNullOrEmpty(keyword)) return false;
            for (int i = 0; i < Keywords.Count; i++)
                if (string.Equals(Keywords[i], keyword, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>A minion the tavern actually sells: not a timewarped echo, not a hero's buddy,
        /// not something a hero power or a deathrattle put on the board.</summary>
        public bool IsShopMinion => IsMinion && HasCategory("tavern");

        /// <summary>Does this card count as the given minion type? An "All" card counts as every
        /// type — that is what the amalgams are, and a tribe filter that hid them would be wrong.
        /// </summary>
        public bool IsTribe(string tribe)
        {
            if (Tribes == null || string.IsNullOrEmpty(tribe)) return false;
            for (int i = 0; i < Tribes.Count; i++)
            {
                if (string.Equals(Tribes[i], tribe, StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(Tribes[i], "All", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>Printed with the "All" type (the amalgams), which the game shows as 全能.</summary>
        public bool IsEveryTribe
        {
            get
            {
                if (Tribes == null) return false;
                for (int i = 0; i < Tribes.Count; i++)
                    if (string.Equals(Tribes[i], "All", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
        }

        /// <summary>No type at all — 中立. A tribe filter that offered only the eleven tribes could
        /// not reach these 118 cards, which is why 中立 is a chip of its own. Only minions count:
        /// a spell has no types either, but that is not a tribe question at all.</summary>
        public bool HasNoTribe => IsMinion && (Tribes == null || Tribes.Count == 0);

        /// <summary>The type as a player says it. The snapshot only has the site's machine names.</summary>
        [JsonIgnore]
        public string TypeName
        {
            get
            {
                switch ((Type ?? string.Empty).ToLowerInvariant())
                {
                    case "minion": return "随从";
                    case "spell": return "法术";
                    case "trinket": return "饰品";
                    case "hero": return "英雄";
                    case "hero_power": return "英雄技能";
                    case "quest": return "任务";
                    case "reward": return "奖励";
                    case "anomaly": return "畸变";
                    default: return Type ?? string.Empty;
                }
            }
        }
    }
}
