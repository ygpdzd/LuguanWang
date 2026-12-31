using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using LuguanWang.Diag;

namespace LuguanWang.Data
{
    /// <summary>
    /// The card list loaded from the bundled snapshot or a validated local sync cache.
    ///
    /// System.Text.Json rather than Newtonsoft: same file, roughly a third of the time and a
    /// fraction of the allocations, because it reads UTF-8 bytes instead of transcoding to strings
    /// first. On a 1.4MB snapshot that is the difference between a visible pause and none.
    /// </summary>
    internal sealed class CardStore
    {
        private sealed class Snapshot
        {
            public List<Card> Cards { get; set; }
        }

        public IReadOnlyList<Card> All { get; private set; } = Array.Empty<Card>();
        public string LoadInfo { get; private set; } = "(not loaded)";

        internal ClientCardSync ClientSync { get; set; }

        internal event Action CardsChanged;
        private IReadOnlyDictionary<string, string> _historyNames;
        internal string HistoryName(string id) => !string.IsNullOrEmpty(id) && _historyNames != null &&
            _historyNames.TryGetValue(id, out var name) ? name : null;

        // Synchronization publishes on the UI dispatcher. Existing card instances are never mutated.
        internal void ReplaceCards(IReadOnlyList<Card> cards, IReadOnlyDictionary<string, string> historyNames = null)
        {
            _historyNames = historyNames;
            All = cards;
            LoadInfo = cards.Count + " cards from local Hearthstone data";
            _byExternal = null;
            _giftConds = null;
            _companions = null;
            _powers = null;
            CardsChanged?.Invoke();
        }

        public static CardStore Load(string path)
        {
            var store = new CardStore();
            var watch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var snapshot = JsonSerializer.Deserialize<Snapshot>(stream, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    store.All = snapshot?.Cards ?? new List<Card>();
                    // One row in the upstream Chinese snapshot still uses its internal id as
                    // the display name. Give the codex a readable Chinese fallback.
                    foreach (var card in store.All)
                    {
                        if (card.Id == 104569 && card.Name == "BGDUO_HERO_100p")
                            card.Name = "双打英雄技能";
                        // The upstream snapshot omitted this new keyword from its keywords
                        // array, though the localized rules text already marks it in bold.
                        if (card.Text?.Contains("<b>坚韧</b>", StringComparison.Ordinal) == true)
                        {
                            card.Keywords ??= new List<string>();
                            if (!card.Keywords.Contains("Resilient")) card.Keywords.Add("Resilient");
                        }
                    }
                }

                watch.Stop();
                store.LoadInfo = store.All.Count + " cards in " + watch.ElapsedMilliseconds + " ms";
                Log.Write("card store: " + store.LoadInfo + " from " + path);
            }
            catch (Exception ex)
            {
                // An overlay that refuses to start because a data file is missing is worse than one
                // that starts empty and says so.
                watch.Stop();
                store.LoadInfo = "failed: " + ex.Message;
                Log.Write("card store failed: " + ex);
            }

            return store;
        }

        public IEnumerable<Card> OfType(string type) => All.Where(c => c.IsType(type));

        /// <summary>
        /// The tavern's own stock: the 282 minions a player can actually buy. Everything else the
        /// snapshot calls a minion — the 164 timewarped echoes, 112 hero buddies, 31 hero-power
        /// summons, 11 tokens — is a different question and has its own set.
        /// </summary>
        public IEnumerable<Card> ShopMinions() => All.Where(c => c.IsShopMinion);

        /// <summary>
        /// The spells sold in the tavern: the tiered ones. The Battlecruiser upgrades are not
        /// shop stock — they are what a hero turns the stock into — so they live only in the
        /// 法术 drawer, under the 战列巡航舰 keyword.
        /// </summary>
        public IEnumerable<Card> TavernSpells() =>
            All.Where(c => c.IsSpell && c.HasCategory("tavern"));

        /// <summary>The Battlecruiser upgrades: spells a hero's 战列巡航舰 turns the tavern's
        /// stock into. Not sold, but a player who meets one reads it as a spell, so the 法术
        /// wall carries them under their own kind chip.</summary>
        public IEnumerable<Card> BattlecruiserSpells() =>
            All.Where(c => c.IsSpell && c.HasCategory("battlecruiser"));

        /// <summary>Spells nobody buys: blood gems, bananas, secrets, the spellcraft offers — the
        /// ones an effect hands you.</summary>
        public IEnumerable<Card> PlainSpells() =>
            All.Where(c => c.IsSpell && (c.HasCategory("other") || c.HasCategory("spellcraft")));

        /// <summary>A hero's buddy (伙伴): strong, unique per hero, never in the shop.</summary>
        public IEnumerable<Card> Buddies() => All.Where(c => c.HasCategory("buddy"));

        /// <summary>What hero powers and deathrattles put on the board: tokens and summons.</summary>
        public IEnumerable<Card> Summons() =>
            All.Where(c => c.HasCategory("token") || c.HasCategory("heroPower"));

        /// <summary>The Darkmoon Prize offers — three to pick from on a prize turn.</summary>
        public IEnumerable<Card> DarkmoonPrizes() => All.Where(c => c.HasCategory("darkmoon"));

        public IEnumerable<Card> Trinkets(string tier) =>
            All.Where(c => c.IsTrinket && (tier == null || string.Equals(c.TrinketTier, tier, StringComparison.OrdinalIgnoreCase)));

        public IEnumerable<Card> Anomalies() => All.Where(c => c.IsAnomaly);

        /// <summary>The timewarped set. Two marks for it in the snapshot — a flag and a category —
        /// and they disagree on exactly one card, so both are honoured.</summary>
        public IEnumerable<Card> Timewarped() => All.Where(c => c.Timewarped || c.HasCategory("timewarped"));

        /// <summary>The Dark Gift spells: the offers a Dark Gift turn presents, as cards.</summary>
        public IEnumerable<Card> DarkGifts() => All.Where(c => c.HasCategory("darkgift"));

        private Dictionary<string, Card> _byExternal;
        /// <summary>The card behind the game's own id ("BG31_HERO_800"): how a minion or hero read
        /// out of the client's memory finds its picture and its codex sheet. Null when unknown.</summary>
        public Card ByExternalId(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_byExternal == null)
            {
                _byExternal = new Dictionary<string, Card>(StringComparer.Ordinal);
                foreach (var card in All)
                    if (!string.IsNullOrEmpty(card.ExternalId) && !_byExternal.ContainsKey(card.ExternalId))
                        _byExternal.Add(card.ExternalId, card);
            }
            return _byExternal.TryGetValue(id, out var hit) ? hit : null;
        }

        // ------------------------------------------------------------------ dark gift notes

        /// <summary>One row of <c>data/dark-gifts.zh.json</c>: the gift's name, the turn it starts
        /// being offered, and the kind of minion it is meant for.</summary>
        private sealed class GiftRow
        {
            public string Name { get; set; }
            public string En { get; set; }
            public int Min { get; set; }
            public string Cond { get; set; }
            public string Text { get; set; }
        }

        private Dictionary<int, string> _giftConds;

        /// <summary>
        /// The minion note behind a Dark Gift — "亡语随从", "非嘲讽/复仇随从", "普通" — which is not in
        /// the card snapshot at all: it is the condition the site's gift page prints beside the
        /// effect, shipped as <c>data/dark-gifts.zh.json</c>.
        ///
        /// <para>Rows are matched by name, and then, for the one gift whose name the two files spell
        /// differently (双重幻象 / 双重幻像), by the rules text, which is identical. Null when the
        /// file is missing: the wall then shows the turn window alone.</para>
        /// </summary>
        public string GiftCondition(Card card)
        {
            if (card == null || !card.IsDarkGift) return null;
            var map = _giftConds ?? (_giftConds = BuildGiftConds());
            return map.TryGetValue(card.Id, out string cond) ? cond : null;
        }

        private Dictionary<int, string> BuildGiftConds()
        {
            var map = new Dictionary<int, string>();
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "data", "dark-gifts.zh.json");
                if (!File.Exists(path)) return map;

                var rows = JsonSerializer.Deserialize<List<GiftRow>>(File.ReadAllBytes(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<GiftRow>();

                var byName = new Dictionary<(string, int), string>();
                var byText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in rows)
                {
                    if (string.IsNullOrEmpty(row?.Cond)) continue;
                    if (!string.IsNullOrEmpty(row.Name)) byName[(row.Name, row.Min)] = row.Cond;
                    if (!string.IsNullOrEmpty(row.Text)) byText[row.Text.Trim()] = row.Cond;
                }

                foreach (var card in All)
                {
                    if (!card.IsDarkGift) continue;
                    string cond = null;
                    if (!string.IsNullOrEmpty(card.Name)) byName.TryGetValue((card.Name, card.GiftMinTurn ?? 0), out cond);
                    if (cond == null && !string.IsNullOrEmpty(card.PlainText))
                        byText.TryGetValue(card.PlainText.Trim(), out cond);
                    cond = card.ExternalId switch
                    {
                        "BG36_MidGameEffect_000t78" => "发动随从",
                        "BG36_MidGameEffect_000t88" => "本局已弃牌，效果随弃牌数变化",
                        "BG36_MidGameEffect_000t14" => "一星、无发动效果的随从",
                        _ => cond == "普通" ? "任意随从" : cond
                    };
                    if (cond != null) map[card.Id] = cond;
                }

                Log.Write("dark gifts: " + map.Count + " of " + rows.Count + " notes matched to cards");
            }
            catch (Exception ex)
            {
                Log.Write("dark gift notes failed: " + ex.Message);
            }
            return map;
        }

        private Dictionary<int, Card> _companions;

        /// <summary>
        /// The buddy of a hero, or null. Both directions of the link are used: 113 heroes name a
        /// buddy in <c>companionId</c>, and 8 buddies point at a hero in <c>parentId</c> whose own
        /// record has no companion — dropping either would lose cards.
        ///
        /// <para>Built once, on first use: the codex asks for it per hero on the hero wall, and a
        /// scan of 1484 cards per hero would be 1484 × 124.</para>
        /// </summary>
        public Card CompanionOf(Card hero)
        {
            var map = _companions ?? (_companions = BuildCompanions());
            return hero != null && map.TryGetValue(hero.Id, out var buddy) ? buddy : null;
        }

        private Dictionary<int, Card> BuildCompanions()
        {
            var byId = new Dictionary<int, Card>(All.Count);
            foreach (var card in All)
            {
                if (!byId.ContainsKey(card.Id)) byId[card.Id] = card;
            }

            var map = new Dictionary<int, Card>();
            foreach (var card in All)
            {
                if (card.IsHero && card.CompanionId is int buddyId && byId.TryGetValue(buddyId, out var buddy))
                    map[card.Id] = buddy;
            }
            foreach (var card in All)
            {
                if (card.HasCategory("buddy") && card.ParentId is int heroId && !map.ContainsKey(heroId))
                    map[heroId] = card;
            }

            Log.Write("companions: " + map.Count + " heroes paired with a buddy");
            return map;
        }

        private Dictionary<int, List<Card>> _powers;

        /// <summary>
        /// The hero powers a hero brings to the table: its own one, then the alternatives printed
        /// behind it. 123 heroes own exactly one power; a dozen own a small tree — 布鲁坎's 拥抱元素
        /// opens 大地/火焰/闪电/流水祈咒 — and those four are <c>parentId</c>-ed to the power, not to
        /// the hero, so the link is walked up until a hero turns up. Anything whose chain ends at an
        /// anomaly is not a hero's and is not returned here.
        /// </summary>
        public IReadOnlyList<Card> PowersOf(Card hero)
        {
            var map = _powers ?? (_powers = BuildPowers());
            return hero != null && map.TryGetValue(hero.Id, out var list)
                ? list
                : (IReadOnlyList<Card>)Array.Empty<Card>();
        }

        /// <summary>The four hero powers the snapshot hangs off an anomaly instead of a hero: they
        /// belong to no unit, so the wall has to show them on their own or not at all.</summary>
        public IEnumerable<Card> OrphanPowers()
        {
            var map = _powers ?? (_powers = BuildPowers());
            var owned = new HashSet<int>();
            foreach (var list in map.Values) foreach (var card in list) owned.Add(card.Id);
            return All.Where(c => c.IsHeroPower && !owned.Contains(c.Id));
        }

        private Dictionary<int, List<Card>> BuildPowers()
        {
            var byId = new Dictionary<int, Card>(All.Count);
            foreach (var card in All)
            {
                if (!byId.ContainsKey(card.Id)) byId[card.Id] = card;
            }

            var map = new Dictionary<int, List<Card>>();
            var depth = new Dictionary<int, int>();   // card id -> hops from its hero, for ordering
            foreach (var card in All)
            {
                if (!card.IsHeroPower) continue;

                int hops = 0;
                var cursor = card;
                Card hero = null;
                while (hops < 8 && cursor.ParentId is int parentId && byId.TryGetValue(parentId, out var parent))
                {
                    hops++;
                    if (parent.IsHero) { hero = parent; break; }
                    if (!parent.IsHeroPower) break;    // an anomaly, or something stranger
                    cursor = parent;
                }
                if (hero == null) continue;

                if (!map.TryGetValue(hero.Id, out var list))
                {
                    map[hero.Id] = list = new List<Card>(2);
                }
                list.Add(card);
                depth[card.Id] = hops;
            }

            // The hero's own power first, then the alternatives from nearest to farthest — the tree
            // reads outward from the button a player actually clicks. Name breaks ties so the order
            // is stable between starts.
            foreach (var list in map.Values)
            {
                list.Sort((a, b) =>
                {
                    int byDepth = depth[a.Id].CompareTo(depth[b.Id]);
                    return byDepth != 0 ? byDepth : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
                });
            }

            Log.Write("hero powers: " + depth.Count + " attached to " + map.Count + " heroes");
            return map;
        }

        /// <summary>Name or rules text, case-insensitive, both scripts. A blank query matches all.</summary>
        public static bool Matches(Card card, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            string q = query.Trim();
            return (card.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                || card.PlainText.Contains(q, StringComparison.OrdinalIgnoreCase);
        }
    }
}
