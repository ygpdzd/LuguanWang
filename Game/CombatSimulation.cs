using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

namespace LuguanWang.Game
{
    [Flags]
    internal enum CombatKeyword
    {
        None = 0, Taunt = 1, Shield = 2, Windfury = 4, MegaWindfury = 8, Reborn = 16,
        Venomous = 32, Poisonous = 64, Stealth = 128, Immune = 256, Resilient = 512, CantAttack = 1024
    }
    [Flags]
    internal enum CombatTribe : uint
    {
        None = 0, Beast = 1 << 0, Mech = 1 << 1, Demon = 1 << 2, Murloc = 1 << 3,
        Dragon = 1 << 4, Elemental = 1 << 5, Naga = 1 << 6, Pirate = 1 << 7,
        Quilboar = 1 << 8, Undead = 1 << 9, Aberration = 1 << 10, All = 1 << 11
    }
    internal static class CombatTribes
    {
        internal static CombatTribe FromNames(IEnumerable<string> tribes)
        {
            CombatTribe result = CombatTribe.None;
            if (tribes == null) return result;
            foreach (string tribe in tribes)
                if (Enum.TryParse(tribe, true, out CombatTribe parsed)) result |= parsed;
            return result;
        }
        internal static bool Has(CombatTribe tribes, CombatTribe tribe) =>
            (tribes & (tribe | CombatTribe.All)) != 0;
    }
    internal sealed record ModifierOrigin(int EffectId, int HostId, int CreatorId, string CreatorCard, int AttachedId);
    internal sealed record CombatModifier(string Card, int Value, int? HealthValue = null)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public ModifierOrigin Origin { get; init; }
    }
    internal sealed record CombatMinion(string Card, int Attack, int Health, int Tier, CombatKeyword Keywords,
        bool Golden, bool Deathrattle, bool Silenced, CombatTribe Tribes = CombatTribe.None, bool Deity = false,
        int? BaseAttack = null, int? BaseHealth = null, CombatKeyword? BaseKeywords = null, bool Rally = false, int? Script1 = null, int? Script2 = null, int? GoldenAttack = null, int? GoldenHealth = null, bool Battlecry = false, bool Magnetic = false, int? GrowthStep = null, string RewardPool = null, CombatMinion StoredMinion = null, CombatModifier[] Modifiers = null, int? ManaCost = null, CombatMinion[] Crew = null, int? RewardAttack = null, int? RewardHealth = null, bool DragonOnly = false, string[] DarkGifts = null, bool Timewarped = false);
    internal sealed record CombatCounters(int? GemAttack, int? GemHealth, int? SpellAttack, int? SpellHealth, int UndeadAttack, int? Automatons, int? WaxBonus = null, int? FangAttack = null, int? FangHealth = null, int? ElementalsPlayed = null, int? OozeStep = null, CombatTribe AvailableTribes = CombatTribe.None, int? KnightsLost = null, int? Armor = null, int? ScribesLost = null, int[] Fodder = null, int[] ShopBuff = null, int[] ElementalShopBuff = null, bool PartnerPending = false, int? PartnerFreeSlots = null, int?[] GiftHistory = null, int[] BeastBuff = null, bool ShotReady = false, int? Tentacle = null, bool ReserveUsed = false, int AttackedPrefix = 0, bool BeforeRelayHand = false, bool BeforeRelayBoard = false, int ChestEntity = 0, int ChestRemaining = 0, bool ReplayChestScout = false, int? DiscardCount = null);
    internal sealed record WaitingHand(CombatMinion[] Cards, int[] Slots, bool Incomplete);
    internal sealed record CombatSide(int Controller, int Seat, bool Copy, int Health, int Tier,
        IReadOnlyList<CombatMinion> Minions, IReadOnlyList<string> Effects, int HeroPower,
        IReadOnlyList<CombatMinion> Hand, bool HandIncomplete, CombatCounters Counters, int[] HandSlots,
        CombatMinion[] RandomShop = null, bool Continuing = false, bool ReserveUsed = false, bool Ghost = false, IReadOnlyList<CombatMinion> Partner = null, CombatMinion[] Tavern = null, CombatMinion[] BattlecryHistory = null, CombatMinion SleepingGod = null, int[] RandomSpells = null, int BuddyId = 0, int PartnerBuddyId = 0, IReadOnlyDictionary<int, int[]> SpellStats = null, CombatMinion LoadedShot = null, WaitingHand Waiting = null, string HeroCard = null);
    internal sealed record CombatOpening(int Match, int Round, DateTime At, bool Duos, int? Cap, int Anomaly,
        IReadOnlyList<CombatSide> Sides, int PerspectiveController = 0, int Exchange = 1)
    {
        internal CombatAudit Audit { get; } = new();
        internal int Revision { get; init; }
        internal CombatOpening Original { get; init; }
        // A log perspective can be a spectator. Never write it back to the match recorder.
        internal static bool DamageKnown(CombatSide winner, CombatSide loser, bool paired) =>
            !paired || (loser.ReserveUsed && (winner.ReserveUsed ||
                (winner.Counters.PartnerPending && winner.Partner != null &&
                 winner.Partner.All(m => m.Tier is >= 1 and <= 7))));

        internal CombatSide Perspective(int localId) =>
            Sides.FirstOrDefault(s => s.Controller == localId) ??
            Sides.FirstOrDefault(s => s.Controller == PerspectiveController) ??
            (Sides.Count(s => !s.Copy) == 1 ? Sides.First(s => !s.Copy) : null);
    }
    internal readonly record struct DamageRange(long Total, int Min, int Max)
    {
        public string Format(int count) => count <= 0 ? "—" : Min == Max ? $"{Min}" : $"{Total / (double)count:0.#}（{Min}–{Max}）";
    }
    internal readonly record struct PartnerGifts(long Minions, long Coins, long Other, long Unknown, long Attack, long Health, long ReserveAttack, long ReserveHealth, long Overflow)
    {
        public long Total => Minions + Coins + Other + Unknown;
    }
    internal sealed record CombatEstimate(int Wins, int Ties, int Losses, int OurDeaths, int TheirDeaths, int Unresolved, long Milliseconds, DamageRange Dealt, DamageRange Taken, PartnerGifts Gifts, ulong MissingPools = 0, long IncompleteSamples = 0, long IncompleteWins = 0)
    {
        public int FirstSamples { get; init; }
        public int FirstWins { get; init; }
        public int Samples => Wins + Ties + Losses;
        internal bool ShouldRefine => Samples == 10000 && Uncertain == 0 && MissingPools == 0 &&
            Milliseconds <= 300 && (Wins is >= 3500 and <= 6500 || Losses is >= 3500 and <= 6500);

        public int Attempts => Samples + Unresolved;
        public long Uncertain => IncompleteSamples + Unresolved;

        internal bool ShowRanges => Uncertain > 0 && Uncertain * 100 >= Attempts;
        internal static string Percent(int count,int total)
        {
            if(total<=0)return "—";
            if(count==0)return "0%";
            if(count==total)return "100%";
            double p=count*100d/total;
            return p<0.1?"<0.1%":p>99.9?">99.9%":p.ToString("0.#")+"%";
        }
        internal string Rate(int count,bool win=false,bool forceRange=false)
        {
            if(Attempts<=0)return "—";
            if(!forceRange && !ShowRanges)return Percent(count,Samples);
            var bounds=OutcomeBounds(count,win);
            return $"{bounds.Low*1000L/Attempts/10d:0.#}–{((bounds.High*1000L+Attempts-1)/Attempts)/10d:0.#}%";
        }

        // Missing pool results are a subset of resolved trials. Their wins are known;
        // for ties and losses only the combined number of affected non-wins is known.
        internal (int Low, int High) OutcomeBounds(int count, bool win)
        {
            int nonWins = (int)(IncompleteSamples - IncompleteWins);
            int other = Ties + Losses - count;
            int mostAffected = win ? (int)IncompleteWins : Math.Min(count, nonWins);
            int leastAffected = win ? (int)IncompleteWins : Math.Max(0, nonWins - other);
            return (count - mostAffected, count - leastAffected + (int)Uncertain);
        }

    }
    internal static class CombatSimulation
    {
        public static CombatEstimate Estimate(CombatSide ours, CombatSide theirs, int? cap, int iterations,
            int seed, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!CombatNative.TryEstimate(ours, theirs, cap, iterations, seed, out var native))
                throw new NotSupportedException("Rust combat engine missing or incompatible");
            return native;
        }
    }
}
