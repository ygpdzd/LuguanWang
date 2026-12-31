using System;
using System.Collections.Generic;

namespace LuguanWang.Game
{
    /// <summary>
    /// Explicitly verified combat effects. Card text is descriptive metadata only; simulation
    /// rules must be registered here after their timing, golden behavior, and board-cap behavior
    /// have been checked. Rules are keyed by the non-golden card ID.
    /// </summary>
    internal static class CombatRuleBook
    {
        internal const int SchemaVersion = 1;

        internal enum Trigger
        {
            Deathrattle
        }

        // A small enum keeps Unit blittable so each simulated board remains stack allocated.
        internal enum NestedRule : byte
        {
            None, SewerRat
        }

        internal readonly record struct Spawn(
            int Count, int Attack, int Health, CombatKeyword Keywords,
            int BuffFriendlyAttack = 0, NestedRule ChildRule = NestedRule.None, bool ChildGolden = false,
            CombatTribe Tribes = CombatTribe.None, CombatTribe BuffTribe = CombatTribe.None,
            int BuffAttack = 0, int BuffHealth = 0, bool BuffRandom = false,
            bool BuffDeity = false, int BuffMaxSourceStats = 0)
        {
            internal bool HasEffect => Count > 0 || BuffTribe != CombatTribe.None || BuffFriendlyAttack != 0 || BuffDeity;
        }

        internal sealed record Rule(
            string CardId,
            NestedRule RuleId,
            Trigger Trigger,
            Spawn Normal,
            Spawn Golden,
            string Note);

        private static readonly IReadOnlyDictionary<string, Rule> Rules = Build();

        private static IReadOnlyDictionary<string, Rule> Build()
        {
            var rules = new Dictionary<string, Rule>(StringComparer.Ordinal);
            Add("BG26_800", Trigger.Deathrattle,
                new Spawn(2, 0, 1, CombatKeyword.Taunt, Tribes: CombatTribe.Beast), new Spawn(4, 0, 1, CombatKeyword.Taunt, Tribes: CombatTribe.Beast),
                "Summon Taunt tokens");
            Add("BG37_Giant_900", Trigger.Deathrattle,
                new Spawn(2, 1, 1, CombatKeyword.None), new Spawn(4, 1, 1, CombatKeyword.None),
                "Summon Plants");
            Add("BG35_604", Trigger.Deathrattle,
                new Spawn(2, 3, 2, CombatKeyword.None, ChildRule: NestedRule.SewerRat, Tribes: CombatTribe.Beast),
                new Spawn(2, 6, 4, CombatKeyword.None, ChildRule: NestedRule.SewerRat, ChildGolden: true, Tribes: CombatTribe.Beast),
                "Summon Sewer Rats with their own Deathrattle");
            Add("BG36_116", Trigger.Deathrattle,
                new Spawn(1, 1, 1, CombatKeyword.None, 1, Tribes: CombatTribe.Aberration), new Spawn(2, 1, 1, CombatKeyword.None, 2, Tribes: CombatTribe.Aberration),
                "Summon Tentacles and buff friendly minions' Attack");
            Add("BG29_611", Trigger.Deathrattle,
                new Spawn(1, 1, 1, CombatKeyword.None, Tribes: CombatTribe.Mech), new Spawn(1, 2, 2, CombatKeyword.None, Tribes: CombatTribe.Mech),
                "Summon a Microbot");
            Add("BG28_300", Trigger.Deathrattle,
                new Spawn(2, 1, 1, CombatKeyword.None, Tribes: CombatTribe.Undead),
                new Spawn(4, 1, 1, CombatKeyword.None, Tribes: CombatTribe.Undead),
                "Summon small tokens");
            Add("BG19_010", Trigger.Deathrattle,
                new Spawn(1, 2, 3, CombatKeyword.Taunt, Tribes: CombatTribe.Beast), new Spawn(1, 4, 6, CombatKeyword.Taunt, Tribes: CombatTribe.Beast),
                "Summon a Taunt token", NestedRule.SewerRat);
            Add("BG25_010", Trigger.Deathrattle,
                new Spawn(1, 2, 1, CombatKeyword.Reborn, Tribes: CombatTribe.Undead), new Spawn(2, 2, 1, CombatKeyword.Reborn, Tribes: CombatTribe.Undead),
                "Summon Reborn tokens");
            // The tentacle's attack is the dying source's current attack, not its printed value.
            Add("BG37_051", Trigger.Deathrattle,
                new Spawn(2, -1, 1, CombatKeyword.None, Tribes: CombatTribe.Aberration),
                new Spawn(4, -1, 1, CombatKeyword.None, Tribes: CombatTribe.Aberration),
                "Summon Tentacles with attack equal to the dying minion's Attack");
            Add("BG25_022", Trigger.Deathrattle,
                new Spawn(0, 0, 0, CombatKeyword.None, BuffTribe: CombatTribe.Undead, BuffAttack: 1, BuffHealth: 2, BuffRandom: true),
                new Spawn(0, 0, 0, CombatKeyword.None, BuffTribe: CombatTribe.Undead, BuffAttack: 2, BuffHealth: 4, BuffRandom: true),
                "Give a random friendly Undead +1/+2, or +2/+4 when Golden");
            Add("BG36_113", Trigger.Deathrattle,
                new Spawn(0, 0, 0, CombatKeyword.None, BuffAttack: 2, BuffHealth: 1, BuffDeity: true),
                new Spawn(0, 0, 0, CombatKeyword.None, BuffAttack: 4, BuffHealth: 2, BuffDeity: true),
                "Give friendly Deities +2/+1, or +4/+2 when Golden");
            Add("BG37_Giant_531", Trigger.Deathrattle,
                new Spawn(0, 0, 0, CombatKeyword.None, BuffDeity: true, BuffMaxSourceStats: 1),
                new Spawn(0, 0, 0, CombatKeyword.None, BuffDeity: true, BuffMaxSourceStats: 2),
                "Give friendly Deities stats equal to this minion's highest stat");
            return rules;

            void Add(string cardId, Trigger trigger, Spawn normal, Spawn golden, string note, NestedRule ruleId = NestedRule.None)
            {
                rules.Add(cardId, new Rule(cardId, ruleId, trigger, normal, golden, note));
            }
        }

        internal static bool TryGetDeathrattle(string card, bool golden, bool silenced, out Spawn spawn)
        {
            spawn = default;
            if (silenced || string.IsNullOrWhiteSpace(card)) return false;

            string id = CombatLog.PrintedId(card);
            if (!Rules.TryGetValue(id, out Rule rule) || rule.Trigger != Trigger.Deathrattle)
                return false;

            spawn = golden || id != card ? rule.Golden : rule.Normal;
            return spawn.HasEffect;
        }

        internal static bool TryGetDeathrattle(NestedRule ruleId, bool golden, out Spawn spawn)
        {
            spawn = default;
            if (ruleId == NestedRule.None) return false;
            foreach (Rule rule in Rules.Values)
            {
                if (rule.RuleId != ruleId || rule.Trigger != Trigger.Deathrattle) continue;
                spawn = golden ? rule.Golden : rule.Normal;
                return spawn.HasEffect;
            }
            return false;
        }

        internal static bool HasRule(string card)
        {
            if (string.IsNullOrWhiteSpace(card)) return false;
            string id = CombatLog.PrintedId(card);
            return Rules.ContainsKey(id);
        }
    }
}
