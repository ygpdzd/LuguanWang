using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace LuguanWang.Game
{
    internal sealed record ShopBonus(string Source, int? Attack, int? Health, int? Origin = null);
    internal sealed record ShopMinion(int Id, string CardId, int? Attack, int? Health, List<ShopBonus> Bonuses);
    internal sealed record Meal(int Consumer, string ConsumerCard, ShopMinion Food);
    internal sealed record ShopSpell(int Id, string CardId, int Cost);

    // Keep evidence on the activation itself: a counter update, a generated hand
    // card and a shop departure are not additional plays by the player.
    internal sealed class RecruitResult
    {
        public int? Before { get; set; }
        public int? After { get; set; }
        public int? Required { get; set; }
        public bool Reset { get; set; }
        public List<SpellTarget> Rewards { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ShopSpell> Offers { get; set; }
        public List<Meal> Meals { get; set; }
        public ShopMinion Stolen { get; set; }
        [JsonIgnore] internal int Consumer, Victim;
        [JsonIgnore] internal bool Absorbing;
    }

    internal sealed partial class PowerLogTailer
    {
        private static bool Gardener(string card) => card is "BG37_022" or "BG37_022_G";
        private static bool FodderSource(string card) => card is "BG35_155" or "BG35_155_G" or "BG37_Giant_503" or "BG37_Giant_503_G";
        private static bool ShopAttachment(string card) => card is "BGDUO_121e" or "BG35_152e" ||
            card?.StartsWith("BG_ShopBuff", StringComparison.Ordinal) == true && card.EndsWith("_Ench", StringComparison.Ordinal);

        private static RecruitResult RecruitActivation(string type, string card) =>
            (type == "TRIGGER" && (Gardener(card) || FodderSource(card) || card is "BG31_871" or "BG31_871_G" or "BG37_232" or "BG37_232_G")) ||
            (type == "PLAY" && card == "BG28_512") ? new() : null;

        private ShopMinion ShopSnapshot(int id, Ent entity)
        {
            List<ShopBonus> extras = null;
            if (entity.Modifiers != null)
                foreach (int key in entity.Modifiers)
                    if (_ents.TryGetValue(key, out var mod) && mod.Attached == id && mod.Zone == 1 &&
                        (Script(mod, 1) != null || Script(mod, 2) != null))
                    {
                        // The creator started the running total. Later increments
                        // can come from other cards, so never credit it with all gains.
                        int? origin = mod.CardId == "BG_ShopBuff_Ench" && _ents.TryGetValue(mod.Creator, out var counter) &&
                            counter.CardId == "BG_ShopBuff" && counter.Tags.TryGetValue("CREATOR_DBID", out var dbid) ? dbid : null;
                        (extras ??= new()).Add(new(mod.CardId, Script(mod, 1), Script(mod, 2), origin));
                    }
            return new(id, entity.CardId, entity.Tags.TryGetValue("ATK", out var a) ? a : null, entity.Tags.TryGetValue("HEALTH", out var h) ? h : null, extras);
        }

        private void RecruitTag(Ent entity, int id, string tag, string value, bool initial)
        {
            if (tag == "CREATOR_DBID" && entity.CardId == "BG_ShopBuff" && int.TryParse(value, out int dbid)) entity.Tags[tag] = dbid;
            if (tag == "HAS_DRAG_TO_BUY") entity.ShopOffer = value == "1";
            // Regular reroll spells share CREATOR with the extra bounties. Only
            // the latter are discounted by the hunter in the revealed shop.
            if (initial && entity.TavernSpell && _gameTurn % 2 == 1 &&
                tag is "COST" or "LAST_AFFECTED_BY" or "ZONE" or "CREATOR" or "CONTROLLER")
            {
                if (tag is "COST" or "LAST_AFFECTED_BY" && int.TryParse(value, out int n)) entity.Tags[tag] = n;
                if (entity.Zone == 1 && entity.Controller > 0 && entity.Creator > 0 &&
                    entity.Tags.GetValueOrDefault("LAST_AFFECTED_BY") == entity.Creator &&
                    entity.Tags.TryGetValue("COST", out int price) && !string.IsNullOrEmpty(entity.CardId) &&
                    _blocks.TryPeek(out var hunter) && hunter.Result != null && hunter.Card is "BG37_232" or "BG37_232_G" &&
                    hunter.Id == entity.Creator && hunter.Player != entity.Controller)
                {
                    var offers = hunter.Result.Offers ??= new();
                    if (!offers.Exists(x => x.Id == id)) offers.Add(new(id, entity.CardId, price));
                }
            }
            if (tag == "ATTACHED" && ShopAttachment(entity.CardId) && int.TryParse(value, out entity.Attached) &&
                _ents.TryGetValue(entity.Attached, out var host)) (host.Modifiers ??= new()).Add(id);
            if (tag is "TAG_SCRIPT_DATA_NUM_1" or "TAG_SCRIPT_DATA_NUM_2" &&
                (Gardener(entity.CardId) || entity.CardId == "BG35_150pe" || ShopAttachment(entity.CardId)) && int.TryParse(value, out int next))
            {
                int? old = entity.Tags.TryGetValue(tag, out int prior) ? prior : null;
                entity.Tags[tag] = next;
                if (initial || _gameTurn % 2 != 1 || tag != "TAG_SCRIPT_DATA_NUM_1" || old == next ||
                    !_blocks.TryPeek(out var top) || top.Result == null || top.Player != entity.Controller || top.Player <= 0) return;
                if (Gardener(top.Card) && top.Id == id)
                {
                    if (next == Script(entity, 2) && top.Result.After == 0) { top.Result.Reset = true; return; }
                    top.Result.Required = Script(entity, 2);
                }
                else if (!FodderSource(top.Card) || entity.CardId != "BG35_150pe") return;
                top.Result.Before = old;
                top.Result.After = next;
            }
            if (initial && tag is "ZONE" or "CREATOR" or "CONTROLLER" && entity.Zone == 3 && entity.Creator > 0 &&
                _gameTurn % 2 == 1 && _blocks.TryPeek(out var block) && block.Result != null && Gardener(block.Card) &&
                block.Id == entity.Creator && block.Player == entity.Controller && !string.IsNullOrEmpty(entity.CardId))
            {
                var rewards = block.Result.Rewards ??= new();
                if (!rewards.Exists(x => x.Id == id)) rewards.Add(new(id, entity.CardId));
            }
        }

        // The animation identifies the consumer, not the trigger (which may be
        // a different friendly demon). Require the exact target to leave PLAY.
        private void ReadAbsorb(string line)
        {
            if (!_blocks.TryPeek(out var top) || top.Result is not { } result || top.Card is not ("BG31_871" or "BG31_871_G")) return;
            if (line.StartsWith("SUB_SPELL_START ", StringComparison.Ordinal))
            {
                result.Absorbing = line.Contains("Absorb", StringComparison.OrdinalIgnoreCase);
                result.Consumer = result.Victim = 0;
            }
            else if (line == "SUB_SPELL_END") result.Absorbing = false;
            else if (result.Absorbing && line.StartsWith("Source = ", StringComparison.Ordinal))
                int.TryParse(ReEntityId.Match(line).Groups[1].Value, out result.Consumer);
            else if (result.Absorbing && line.StartsWith("Targets[0] = ", StringComparison.Ordinal) &&
                !int.TryParse(line.AsSpan("Targets[0] = ".Length), out result.Victim))
                int.TryParse(ReEntityId.Match(line).Groups[1].Value, out result.Victim);
        }

        private void ShopDeparture(int id, Ent entity, int to)
        {
            // A just-refreshed offer can still have its pre-reveal SETASIDE
            // descriptor. Only accept it with the explicit shop buy tag.
            if (!_blocks.TryPeek(out var top) || top.Player <= 0 || entity.Controller <= 0 ||
                entity.Controller == top.Player && !entity.ShopOffer) return;
            if (to == 5 && top.Result is { } effect && effect.Victim == id && _ents.TryGetValue(effect.Consumer, out var eater) &&
                eater.Controller == top.Player && eater.Type == 4 && eater.Zone == 1)
            {
                (effect.Meals ??= new()).Add(new(effect.Consumer, eater.CardId, ShopSnapshot(id, entity)));
                effect.Victim = 0;
            }
            if (to == 3 && top.Kind == "POWER" && top.Card == "BG28_512")
            {
                var play = _blocks.FirstOrDefault(b => b.Play != null && b.Id == top.Id && b.Player == top.Player).Play;
                if (play?.Result != null && play.Spell?.Targets?.Any(t => t.Id == id && t.CardId == entity.CardId) == true)
                    play.Result.Stolen = ShopSnapshot(id, entity);
            }
        }
    }
}
