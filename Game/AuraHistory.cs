using System;
using System.Linq;

namespace LuguanWang.Game
{
    // The client marks extra activations, but does not identify their provider.
    // The provider is inferred only from the active board, never from the final lineup.
    internal sealed record AuraCredit(string Source, string Kind, int Extra, int Base = 0, int Attack = 0, int Health = 0);

    internal sealed partial class CombatLog
    {
        internal (int Player, string Tag, int Delta) CounterGain { get; private set; }
        internal bool ExtraPower(int id) => _entities.TryGetValue(id, out var e) && e.Get("IS_EXTRA_TRIGGERED_POWER") == 1;
        internal bool HasBattlecry(int id) => _entities.TryGetValue(id, out var e) && e.Type == "MINION" &&
            e.Get("BATTLECRY") > 0 && e.Get("SILENCED") == 0;

        internal string TriggerProvider(int player, string kind)
        {
            if (player <= 0 || _turn <= 0) return null;
            if (_duos && _turn % 2 == 0 && (Latest?.Round != _turn / 2 ||
                Latest.Sides.FirstOrDefault(s => s.Controller == player)?.Seat != player)) return null;
            string provider = null;
            foreach (var e in _entities.Values)
            {
                if (e.Controller != player || e.Zone is not ("PLAY" or "SECRET") || e.Get("SILENCED") != 0) continue;
                if (e.Type == "MINION" && (e.Zone != "PLAY" || e.Get("ZONE_POSITION") is < 1 or > 7 ||
                    e.Get("HEALTH") <= e.Get("DAMAGE"))) continue;
                // Conditional first-use / tribe effects require additional evidence.
                if (kind == "battlecry" && e.Card is ("BG32_MagicItem_416" or "BG36_MagicItem_215") ||
                    kind == "deathrattle" && e.Card == "BG30_MagicItem_700") return null;
                string family = e.Card switch
                {
                    "BG_LOE_077" or "TB_BaconUps_045" or "BG_LOE_077_G" or "BG27_Reward_802" => "battlecry",
                    "BG26_ICC_901" or "BG26_ICC_901_G" or "TB_BaconShop_HERO_11_Buddy" or
                        "TB_BaconShop_HERO_11_Buddy_G" or "BG24_Reward_130" or "BG32_MagicItem_367" => "end",
                    "BG25_354" or "BG25_354_G" or "BG27_Reward_803" => "deathrattle",
                    _ => null
                };
                if (family != kind) continue;
                if (provider != null) return null;
                provider = e.Card;
            }
            return provider;
        }
    }

    internal sealed partial class PowerLogTailer
    {
        // A POWER sequence belongs to the enclosing play or artificial battlecry
        // (1724). Its blocks may span multiple polls, especially during Discover.
        private sealed class BattlecryRun
        {
            public int Natural;
            private int _powers, _marked;
            private string _provider;
            private bool _invalid;
            public void Observe(CombatLog log, int player, int id)
            {
                if (_powers++ == 0) _provider = log.TriggerProvider(player, "battlecry");
                bool extra = log.ExtraPower(id);
                if (extra) _marked++;
                if (extra != (_powers > 1)) _invalid = true;
            }
            public AuraCredit Credit()
            {
                if (_invalid || _provider == null || _marked == 0 || Natural <= 0) return null;
                int multiplier = _provider is "TB_BaconUps_045" or "BG_LOE_077_G" ? 3 : 2;
                // Golden Murk-Eye and golden Rylak supply two natural battlecries.
                // The client marks every POWER after the first, including that second base.
                return _powers == Natural * multiplier ? new(_provider, "battlecry", _powers - Natural, Natural) : null;
            }
        }

        // Do not charge a shop refresh, transfer, UI resync or incidental enclosing
        // action for a change to a shared counter. Require a known matching effect.
        private void RecordCounterGain(int player, string tag, int delta)
        {
            if (!_blocks.TryPeek(out var owner) || owner.Player <= 0 || (player != 0 && owner.Player != player) || string.IsNullOrEmpty(owner.Card) ||
                owner.Kind is not ("PLAY" or "TRIGGER" or "POWER")) return;
            string card = owner.Card.EndsWith("_G", StringComparison.Ordinal) ? owner.Card[..^2] : owner.Card;
            string kind = card switch
            {
                "BG23_017" or "BG26_159" or "BG26_160" or "BG30_123" or "BG30_123t" or "BG33_885" or
                "BG34_Giant_069" or "BG34_Giant_305" or "BG34_Giant_306" or "BG34_Giant_644" or "BG37_037" => "gemStats",
                "BG32_860" or "BG32_237" or "BG32_821" or "BG33_924" or "BG37_178" or "BG34_Giant_320" or
                "BG37_Giant_806" or "BG37_516" or "BG37_Giant_823" or "BG37_323" => "spellStats",
                "BG35_341" or "BG34_Giant_066" when owner.Kind == "PLAY" => "temporaryStats",
                _ => null
            };
            if (kind == null || (kind == "gemStats") != tag.StartsWith("Gem", StringComparison.Ordinal)) return;
            bool attack = tag.EndsWith("Attack", StringComparison.Ordinal);
            Enqueue(new Event { Kind = "gain", CardId = owner.Card, EntityId = owner.Id, Player = owner.Player,
                Aura = new(owner.Card, kind, 0, Attack: attack ? delta : 0, Health: attack ? 0 : delta) });
        }

        private AuraCredit TriggerCredit(string rest, int player, int id)
        {
            if (_combat?.ExtraPower(id) != true) return null;
            string kind = rest.Contains("TriggerKeyword=END_OF_TURN_TRIGGER", StringComparison.Ordinal) ? "end" :
                rest.Contains("TriggerKeyword=DEATHRATTLE", StringComparison.Ordinal) ? "deathrattle" : null;
            if (kind == null) return null;
            var source = _combat.TriggerProvider(player, kind);
            return source == null ? null : new(source, kind, 1);
        }
    }
}
