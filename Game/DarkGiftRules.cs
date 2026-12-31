namespace LuguanWang.Game
{
    internal static class DarkGiftRules
    {
        internal const string Prefix = "BG36_MidGameEffect_000t";

        // The client supplies turn windows. Restrict each reward to gifts that fit
        // its printed text and tribes; the offer weights are not in the snapshot.
        internal static bool Eligible(LuguanWang.Data.Card c, CombatMinion m, string suffix, CombatTribe available)
        {
            bool typed = !c.HasNoTribe;
            bool Has(CombatTribe tribe) => CombatTribes.Has(m.Tribes, tribe);
            return suffix switch
            {
                "" or "2" or "4" or "12" or "18" or "61" or "64" or "64t" or "82" => typed,
                "3" => !m.Keywords.HasFlag(CombatKeyword.Taunt) && !c.HasKeyword("Avenge"),
                "7" => typed && !Has(CombatTribe.Beast | CombatTribe.Undead),
                "10" => m.Battlecry,
                "11" => m.Battlecry || c.HasKeyword("Choose One"),
                "14" => m.Tier == 1 && !c.HasKeyword("Activate"),
                "15" => m.Keywords.HasFlag(CombatKeyword.Shield),
                "16" => m.Deathrattle,
                "21" => c.HasKeyword("End of Turn"),
                "22" or "81" => !typed,
                "50" => Has(CombatTribe.Dragon),
                "60" => typed && !m.Keywords.HasFlag(CombatKeyword.Taunt),
                "62" => c.HasKeyword("Spellcraft"),
                "65" => Has(CombatTribe.Mech),
                "66" => Has(CombatTribe.Demon),
                "69" => Has(CombatTribe.Murloc) && (m.Keywords & (CombatKeyword.Poisonous | CombatKeyword.Venomous)) == 0,
                "71" => typed && !c.HasKeyword("Avenge"),
                "72" => !Has(CombatTribe.Dragon),
                "74" => !c.HasKeyword("Avenge"),
                "75" => available != CombatTribe.None && !CombatTribes.Has(available, CombatTribe.Quilboar | CombatTribe.Naga),
                "78" => c.HasKeyword("Activate"),
                "79" => c.HasKeyword("Avenge"),
                "80" => Has(CombatTribe.Quilboar),
                "5" or "9" or "13" or "51" or "52" or "73" or "89" or "90" => true,
                // Rust checks lifetime counts plus events before this specific discovery.
                "28" or "29" or "30" or "28t" or "29t" or "30t" or "88" => true,
                _ => false
            };
        }
    }
}
