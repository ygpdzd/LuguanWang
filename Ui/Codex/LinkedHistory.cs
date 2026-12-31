using System;
using System.Collections.Generic;
using System.Linq;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        // Older files have no zone transitions. Infer Bob only from the local
        // reroll button; in combat that same controller can represent an opponent.
        private static void CleanShopChanges(List<StepDoc> steps, int localId)
        {
            if (localId <= 0) return;
            var changes = steps.Where(s => s is { Action: "change", Phase: "recruit", TargetPlayer: > 0, TargetEntityId: > 0 } &&
                s.PlayerId == localId && s.TargetPlayer != localId).ToList();
            var shops = changes.Where(s => s.TargetShop || s.CardId == "TB_BaconShop_8p_Reroll_Button")
                .Select(s => s.TargetPlayer).ToHashSet();
            var resets = new HashSet<StepDoc>();
            foreach (var s in changes)
            {
                if (shops.Contains(s.TargetPlayer)) s.TargetShop = true;
                // The button itself only replaces offers. Real buffs have their own source.
                if (s.CardId == "TB_BaconShop_8p_Reroll_Button") resets.Add(s);
            }
            foreach (var group in changes.Where(s => s.Chain > 0 && s.EntityId > 0 && !string.IsNullOrEmpty(s.At) &&
                (s.TargetShop || s.CardId is "BG37_232" or "BG37_232_G"))
                .GroupBy(s => (s.Chain, s.Parent, s.EntityId, s.CardId, s.TargetPlayer, s.TargetEntityId, s.TargetCardId, s.Tag, s.At)))
            {
                StepDoc previous = null;
                foreach (var s in group)
                {
                    if (previous is { OldValue: > 0, NewValue: 0 } && s.OldValue == 0 && s.NewValue == previous.OldValue)
                    {
                        resets.Add(previous);
                        resets.Add(s);
                    }
                    previous = s;
                }
            }
            if (resets.Count > 0) steps.RemoveAll(resets.Contains);
        }

        // Only a recorded PLAY scope establishes causality. Equal timestamps are
        // common for unrelated effects and are never enough to combine them.
        private static void LinkActions(TurnDoc turn, int localId)
        {
            var steps = turn.Steps;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (s.Action != "shopBuff") continue;
                var next = i + 1 < steps.Count ? steps[i + 1] : null;
                bool pair = next?.Action == "shopBuff" && s.TargetEntityId == next.TargetEntityId && s.EntityId == next.EntityId &&
                    s.PlayerId == next.PlayerId && s.Tag != next.Tag && s.Chain == next.Chain && s.Parent == next.Parent && s.Phase == next.Phase && s.At == next.At;
                var attack = s.Tag == "ATK" ? s : pair ? next : null;
                var health = s.Tag == "HEALTH" ? s : pair ? next : null;
                s.Shop = new(attack?.NewValue, health?.NewValue, attack?.OldValue, health?.OldValue);
                if (pair) steps.RemoveAt(i + 1);
            }
            if (localId <= 0) return;
            foreach (var chain in steps.Where(s => s.Chain > 0 && s.Phase == "recruit" && s.PlayerId == localId).GroupBy(s => s.Chain))
            {
                var roots = chain.Where(s => s.Action is "played" or "cast" or "sold" or "bought").Take(2).ToList();
                if (roots.Count != 1) continue;
                var root = roots[0];
                var linked = chain.Where(s => s != root).ToList();
                if (linked.Count == 0 && root.Outcome?.Stolen == null) continue;
                AttributeSpellChanges(root, linked);
                AttributeDeepwater(root, linked);
                root.Linked = linked;
                foreach (var child in linked) child.Root = root;
            }
        }

        // Some final ATK/HEALTH tags are flushed after the generated POWER
        // has closed. Only relabel a unique target + exact stat delta match.
        private static void AttributeSpellChanges(StepDoc root, List<StepDoc> linked)
        {
            foreach (var spell in linked.Where(s => s.Action == "autoCast" && s.CardId == "BG33_817" && s.Spell?.Targets?.Count > 0))
            {
                int start = linked.IndexOf(spell) + 1;
                var pending = linked.Skip(start).TakeWhile(s => s.Action != "autoCast")
                    .Where(s => s.Action == "change" && s.EntityId == root.EntityId && s.OldValue.HasValue).ToLookup(s => s.TargetEntityId);
                foreach (var target in spell.Spell.Targets)
                {
                    var matches = pending[target.Id].Where(s => s.TargetCardId == target.CardId &&
                        (s.Tag == "ATK" && s.NewValue - s.OldValue == spell.Spell.Script1 ||
                         s.Tag == "HEALTH" && s.NewValue - s.OldValue == spell.Spell.Script2)).ToList();
                    if (matches.Count != 2 || matches[0].Tag == matches[1].Tag) continue;
                    foreach (var change in matches)
                    {
                        change.CardId = spell.CardId;
                        change.EntityId = spell.EntityId;
                        change.Parent = spell.Node;
                    }
                }
            }
        }

        // Deepwater's second wave is applied during its own POWER, but its stat
        // updates may arrive inside a later trigger. Use the spell's explicit hits,
        // not whichever block was open when the final numbers were flushed.
        private static void AttributeDeepwater(StepDoc root, List<StepDoc> linked)
        {
            if (root is not { Action: "cast", CardId: "BG35_149", Spell: { Targets.Count: > 0 } spell } ||
                spell.Script1 == null || spell.Script2 == null) return;
            var byTarget = linked.Where(s => IsStat(s) && s.TargetPlayer == root.PlayerId && s.OldValue.HasValue)
                .ToLookup(s => s.TargetEntityId);
            foreach (var target in spell.Targets)
            {
                if (target.Id == root.TargetEntityId) continue;
                var matches = byTarget[target.Id].Where(s => s.TargetCardId == target.CardId &&
                    s.NewValue - s.OldValue == (s.Tag == "ATK" ? spell.Script1 : spell.Script2)).ToList();
                if (matches.Count != 2 || matches[0].Tag == matches[1].Tag || matches[0].EntityId != matches[1].EntityId ||
                    matches[0].Parent != matches[1].Parent || linked.Any(x => x.Action == "autoCast" &&
                    (x.EntityId == matches[0].EntityId || x.Spell?.Targets?.Any(t => t.Id == target.Id) == true))) continue;
                foreach (var change in matches)
                {
                    change.EntityId = root.EntityId;
                    change.CardId = root.CardId;
                    change.Parent = 0;
                }
            }
        }

        private static string Pair(int? attack, int? health)
        {
            static string Value(int? n) => n?.ToString("+0;-0;0") ?? "?";
            return Value(attack) + "/" + Value(health);
        }

        private static string ShopText(ShopValue value) => value.OldAttack == null && value.OldHealth == null
            ? "累计 " + Pair(value.Attack, value.Health)
            : Pair(value.OldAttack, value.OldHealth) + " → " + Pair(value.Attack, value.Health);

        private string SpellText(StepDoc step)
        {
            var spell = step.Spell;
            // These counters represent stats for Sanctify. Other spells use the
            // same tags for unrelated purposes (gold, tiers, discovery counts...).
            string amount = step.CardId == "BG33_817" && spell.Script1 != null && spell.Script2 != null
                ? Pair(spell.Script1, spell.Script2) : "";
            if (spell.Targets is not { Count: > 0 }) return amount;
            string targets = string.Join("、", spell.Targets.Select(t => NameOf(t.CardId)));
            return targets + (amount.Length == 0 ? "" : (spell.Targets.Count > 1 ? "  各 " : "  ") + amount);
        }
    }
}
