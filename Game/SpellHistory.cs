using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LuguanWang.Game
{
    internal sealed record ShopValue(int? Attack, int? Health, int? OldAttack = null, int? OldHealth = null);
    internal sealed record SpellTarget(int Id, string CardId);
    internal sealed record SpellResult(int? Script1, int? Script2, List<SpellTarget> Targets);

    internal sealed partial class PowerLogTailer
    {
        private static readonly Regex NumericEffect = new(@"^TAG_CHANGE Entity=(\d+) tag=(TAG_SCRIPT_DATA_NUM_[12]|ATK|HEALTH|ZONE|CONTROLLER|HAS_DRAG_TO_BUY) value=([A-Z_0-9-]+)$", RegexOptions.Compiled);

        // A generated tavern spell never visits HAND. A creation alone is not a cast:
        // require its own POWER inside the actual creator's activation.
        private Event GeneratedSpell(string type, int id, Ent spell)
        {
            if (type != "POWER" || _gameTurn % 2 != 1 || spell is not { TavernSpell: true, Zone: 5, Creator: > 0 } ||
                string.IsNullOrEmpty(spell.CardId) || spell.Controller <= 0) return null;
            foreach (var owner in _blocks)
            {
                if (owner.Id != spell.Creator || owner.Player != spell.Controller || owner.Kind is not ("TRIGGER" or "POWER" or "PLAY")) continue;
                return new Event { Kind = "autoCast", Node = ++_nextNode, EntityId = id, Player = spell.Controller, CardId = spell.CardId,
                    EffectCardId = owner.Card, Spell = new(Script(spell, 1), Script(spell, 2), new()) };
            }
            return null;
        }

        private static int? Script(Ent e, int index) => e.Tags.TryGetValue(index == 1 ? "TAG_SCRIPT_DATA_NUM_1" : "TAG_SCRIPT_DATA_NUM_2", out int n) ? n : null;

        private static void AddSpellTarget(Event spell, int id, string card)
        {
            if (id > 0 && !spell.Spell.Targets.Exists(t => t.Id == id)) spell.Spell.Targets.Add(new(id, card));
        }

        // A generated spell can cause "when you cast" triggers BEFORE its POWER.
        // Keep the announced entity, scoped to the exact creator activation. The
        // reader also requires a matching completed autoCast before attributing it.
        private bool _expectHistoryTarget;
        private int _announcedBy, _announcedSpell;
        private void ReadCastAnnouncement(string line)
        {
            if (_expectHistoryTarget)
            {
                _expectHistoryTarget = false;
                const string info = "Info[0] = ";
                if (line.StartsWith(info, StringComparison.Ordinal) && int.TryParse(line.AsSpan(info.Length), out int id) &&
                    _blocks.TryPeek(out var owner) && owner.Node > 0 && _ents.TryGetValue(id, out var spell) &&
                    spell.TavernSpell && spell.Creator == owner.Id && spell.Controller == owner.Player)
                {
                    _announcedBy = owner.Node;
                    _announcedSpell = id;
                }
            }
            if (line.StartsWith("META_DATA - Meta=HISTORY_TARGET ", StringComparison.Ordinal))
            {
                _expectHistoryTarget = true;
                _announcedBy = _announcedSpell = 0;
            }
            else if (_announcedSpell > 0 && (line.StartsWith("BLOCK_START BlockType=POWER ", StringComparison.Ordinal) ||
                line == "CREATE_GAME" || line == "BLOCK_END" && _blocks.TryPeek(out var ended) && ended.Node == _announcedBy))
                _announcedBy = _announcedSpell = 0;
        }

        private bool ReadSpellLine(string line)
        {
            if (line.StartsWith("Targets[", StringComparison.Ordinal) && _blocks.TryPeek(out var block) && block.Kind == "POWER")
            {
                var spell = block.Generated;
                if (spell == null && _gameTurn % 2 == 1)
                {
                    var play = _blocks.FirstOrDefault(b => b.Play != null).Play;
                    if (play?.Spell != null && play.EntityId == block.Id && play.Player == block.Player) spell = play;
                }
                if (spell != null && int.TryParse(ReEntityId.Match(line).Groups[1].Value, out int id))
                    AddSpellTarget(spell, id, ReEntityCard.Match(line).Groups[1].Value);
                return true;
            }
            const string prefix = "TAG_CHANGE Entity=";
            if (line.Length <= prefix.Length || !line.StartsWith(prefix, StringComparison.Ordinal) || !char.IsAsciiDigit(line[prefix.Length])) return false;
            var m = NumericEffect.Match(line);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int entity)) return false;
            if (!_ents.TryGetValue(entity, out var e)) return true;
            string tag = m.Groups[2].Value, value = m.Groups[3].Value;
            // During refreshes, shop buffs often arrive as numeric TAG_CHANGE
            // lines after SHOW_ENTITY printed only the minion's base stats.
            if (tag.StartsWith("TAG_SCRIPT", StringComparison.Ordinal)) ReadEffectTag(e, entity, tag, value, false);
            else if (_gameTurn % 2 == 1)
            {
                if (tag == "ZONE")
                {
                    int to = ZoneId(value);
                    if (e.Zone == 1 && e.Type == 4 && to is 3 or 5) ShopDeparture(entity, e, to);
                    if (to != 1) e.ShopOffer = false;
                    e.Zone = to;
                }
                else if (int.TryParse(value, out int n))
                {
                    if (tag == "CONTROLLER") e.Controller = n;
                    else if (tag == "HAS_DRAG_TO_BUY") e.ShopOffer = n == 1;
                    else if (e.Type == 4) e.Tags[tag] = n;
                }
            }
            return true;
        }

        private void ReadEffectTag(Ent entity, int id, string tag, string value, bool initial)
        {
            if (tag == "CARDTYPE") { entity.TavernSpell = value is "BATTLEGROUND_SPELL" or "42"; return; }
            if (tag == "CREATOR") int.TryParse(value, out entity.Creator);
            RecruitTag(entity, id, tag, value, initial);
            if (tag is not ("TAG_SCRIPT_DATA_NUM_1" or "TAG_SCRIPT_DATA_NUM_2") || !int.TryParse(value, out int next)) return;
            bool shop = entity.CardId?.StartsWith("BG_ShopBuff", StringComparison.Ordinal) == true;
            if (!shop && !entity.TavernSpell && entity.Type != 5) return;
            int? prior = entity.Tags.TryGetValue(tag, out int old) ? old : null;
            entity.Tags[tag] = next;
            // _Ench is the copy attached to a minion. Only the player's persistent
            // counter is a gain; initial tags can also be a reconnect snapshot.
            if (!shop || initial || entity.CardId.EndsWith("_Ench", StringComparison.Ordinal) || prior == next ||
                _gameTurn % 2 != 1 || !_blocks.TryPeek(out var owner) || owner.Player != entity.Controller || owner.Player <= 0 ||
                owner.Kind is not ("TRIGGER" or "POWER" or "PLAY") || PlayRecorder.IsEngineTrigger(owner.Card)) return;
            Enqueue(new Event { Kind = "shopBuff", CardId = owner.Card, EntityId = owner.Id, Player = owner.Player,
                TargetCardId = entity.CardId, TargetEntityId = id, TargetPlayer = entity.Controller,
                Tag = tag.EndsWith('1') ? "ATK" : "HEALTH", OldValue = prior, NewValue = next });
        }
    }
}
