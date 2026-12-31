using System;
using System.Collections.Generic;
using System.Linq;
using LuguanWang.Data;
namespace LuguanWang.Game
{
    internal sealed class CombatPools(CardStore store)
    {
        private readonly CardStore _store = store;
        private IReadOnlyList<Card> _spellSource;
        private Dictionary<int, int[]> _spellValues;
        private IReadOnlyDictionary<int, int[]> SpellValues()
        {
            // CardStore publishes a new immutable list after each local client sync.
            if (!ReferenceEquals(_spellSource, _store.All))
            {
                _spellSource = _store.All;
                _spellValues = _spellSource.Where(c => c.IsSpell && !c.Timewarped && c.Id > 0 &&
                    c.SpellStats is [>= 0 and <= 1000, >= 0 and <= 1000])
                    .DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => c.SpellStats);
            }
            return _spellValues;
        }

        internal CombatSide Build(CombatSide side, MatchState state, bool paired, int anomaly, int round)
        {
            // Automatic casts can occur even without a random summon pool.
            side = side with {
                Counters = side.Counters with { AvailableTribes = CombatTribes.FromNames(state.Available) },
                SpellStats = SpellValues()
            };
            var sources = CombatLog.IncludeStored(side.Minions.Concat(side.Hand)
                .Concat(side.Waiting?.Cards ?? Array.Empty<CombatMinion>())
                .Concat(side.Partner ?? Array.Empty<CombatMinion>())
                .Concat(side.BattlecryHistory ?? Array.Empty<CombatMinion>())
                .Concat(side.Tavern ?? Array.Empty<CombatMinion>()).Append(side.SleepingGod).Append(side.LoadedShot));
            static bool NeedsPool(string card) => CombatNative.RuleStatus(card) is 4 or 11 or 19 or 22 or 24 or 25 or 26 or 33 or 43 or 44 or (>= 49 and <= 56) or 62 or 69 or 70 or 73 or 75 or 76 or 78;
            if (!side.Counters.ShotReady && !side.Effects.Contains("TB_Bacon_Secrets_05") && (side.Continuing || !side.Effects.Contains("TB_BaconShop_HP_103")) &&
                !sources.Any(m => !m.Silenced && (NeedsPool(m.Card) || m.Modifiers?.Any(x => x.Card == "BG36_MidGameEffect_000t3e2" || NeedsPool(x.Card)) == true))) return side;
            // These anomalies extend the shop itself. Reward-only pools below stay independent.
            bool InShop(LuguanWang.Data.Card c) => c.IsMinion && (c.Timewarped
                ? anomaly == 128772 && (c.Tier == 3 && round >= 7 || c.Tier == 5 && round >= 10)
                : c.IsShopMinion || anomaly == 103541 && c.HasCategory("buddy"));
            var pool = _store.All.Where(c => InShop(c) && (paired ? !c.SolosOnly : !c.DuosOnly) &&
                c.Tier is >= 1 and <= 7 && c.Health > 0 && c.Attack.HasValue && !string.IsNullOrEmpty(c.ExternalId) &&
                (state.Available.Count == 0 || c.HasNoTribe || c.IsEveryTribe || state.Available.Any(c.IsTribe)))
                .DistinctBy(c => (c.ExternalId, c.Tier)).ToArray();
            bool needsGifts = sources.Any(m => !m.Silenced && m.Card is "BG37_Giant_895" or "BG37_Giant_895_G") ||
                pool.Any(c => c.ExternalId == "BG37_Giant_895");
            var gifts = needsGifts ? _store.DarkGifts().Where(g => g.OfferedOn(round))
                .Select(g => g.ExternalId).Where(id => id?.StartsWith(DarkGiftRules.Prefix, StringComparison.Ordinal) == true)
                .Distinct().ToArray() : Array.Empty<string>();
            var cards = pool.Select(c =>
            {
                var m = CombatLog.PrintedMinion(c);
                return gifts.Length == 0 ? m : m with {
                    DarkGifts = gifts.Where(id => DarkGiftRules.Eligible(c, m, id[DarkGiftRules.Prefix.Length..], side.Counters.AvailableTribes)).ToArray()
                };
            }).ToList();
            // Reward-only minions and spells must never enter the regular shop pools.
            foreach (var c in _store.All.DistinctBy(c => (c.ExternalId, c.Tier)))
            {
                if (c.IsMinion && c.HasCategory("buddy") && c.Id > 0 && c.Health > 0 && c.Attack.HasValue)
                {
                    if (c.Id == side.BuddyId) cards.Add(CombatLog.PrintedMinion(c) with { RewardPool = "own_buddy" });
                    if (c.Id == side.PartnerBuddyId) cards.Add(CombatLog.PrintedMinion(c) with { RewardPool = "partner_buddy" });
                }
                if (c.ExternalId is "BG31_HERO_811t2" or "BG31_HERO_811t3" or "BG31_HERO_811t4" or "BG31_HERO_811t5" or "BG31_HERO_811t6" or "BG31_HERO_811t7" or "BG31_HERO_811t8" or "BG31_HERO_811t9" or "BG31_HERO_811t10")
                    cards.Add(CombatLog.PrintedMinion(c) with { RewardPool = "zerg" });
                else if (c.ExternalId is "BG31_HERO_802pt" or "BG31_HERO_802pt1" or "BG31_HERO_802pt4" or "BG31_HERO_802pt5")
                    cards.Add(CombatLog.PrintedMinion(c) with { RewardPool = "protoss" });
                else if (c.Timewarped && c.Tier == 3 && c.Cost == 1 && (c.IsMinion || c.IsSpell) &&
                         (paired ? !c.SolosOnly : !c.DuosOnly) && !string.IsNullOrEmpty(c.ExternalId) &&
                         (c.IsSpell || state.Available.Count == 0 || c.HasNoTribe || c.IsEveryTribe || state.Available.Any(c.IsTribe)))
                    cards.Add(CombatLog.PrintedMinion(c) with { RewardPool = c.IsSpell ? "minor_spell" : "minor_minion" });
            }
            // A summoned battlecry can be retriggered later in the same battle.
            // Keep eligible spells separate from minions and Growth's castable list.
            if (sources.Any(m => !m.Silenced && (CombatNative.RuleStatus(m.Card) == 56 || m.Card is "BG36_100" or "BG36_100_G")) ||
                pool.Any(c => c.ExternalId is "BG28_550" or "BG31_HERO_003_Buddy" or "BG36_100"))
            {
                foreach (var spell in _store.TavernSpells().Where(c => !c.Timewarped && c.Tier is >= 1 and <= 7 &&
                             !string.IsNullOrEmpty(c.ExternalId) && (paired ? !c.SolosOnly : !c.DuosOnly))
                             .DistinctBy(c => (c.ExternalId, c.Tier)))
                    cards.Add(CombatLog.PrintedMinion(spell) with { RewardPool = "tavern_spell" });
            }
            var growth = sources
                .Any(m => !m.Silenced && m.Script1 == 136070 && m.Card is "BG33_890t" or "BG33_890t_G");
            // Only standard shop spells, never combat upgrades, rewards or Growth itself.
            var spells = growth ? _store.TavernSpells().Where(c => !c.Timewarped && c.Id > 0 && c.Id != 136070 &&
                c.Tier is >= 1 and <= 6 && (paired ? !c.SolosOnly : !c.DuosOnly))
                .Select(c => c.Id).Distinct().ToArray() : null;
            return side with { RandomShop = cards.ToArray(), RandomSpells = spells };
        }

    }
}
