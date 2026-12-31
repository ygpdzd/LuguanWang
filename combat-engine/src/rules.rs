use super::*;
#[path = "scope.rs"]
mod scope;
const BEAST: u32 = 1;
const DEMON: u32 = 4;
const MECH: u32 = 2;
const DRAGON: u32 = 16;
const ELEMENTAL: u32 = 32;
const NAGA: u32 = 64;
// The reward was definitely generated in this trial. Its identity is hidden,
// but it still occupies a known position and can be discarded or copied.
const UNKNOWN_REWARD: i32 = -10;
const UNDEAD: u32 = 512;
const ABERRATION: u32 = 1024;
const ALL: u32 = 2048;
use Effect::*;
#[path = "dark_gifts.rs"]
mod dark_gifts;
use dark_gifts::Gift;
macro_rules! effects {
 ($($($id:literal)|+ => $name:ident),* $(,)?)=>{
 #[derive(Default,Clone,Copy,PartialEq,Eq,Debug)] enum Effect{#[default] Plain,UnknownRattle,SpawnNightmare,PhylacteryGift,PiggyGems,FrostGlobe,RitualSkeleton,GiftAttack,GiftHealth,GiftSpell,GiftGolem,GiftRefresh,$($name),*}
 fn effect(id:&str)->Effect{match id {$($($id)|+ => $name,)* _=>Plain}}
 };
}
effects! {
 "BG30_850"=>MuseumMummy,"BG34_177"=>SiegeEngine,
 "BG34_Giant_074t"=>NellieShip,
 "TB_BaconShop_HERO_40_Buddy"=>SellOwnBuddy,"BGDUO_HERO_100_Buddy"=>SellPartnerBuddy,
 "BG35_150"=>FodderCry,"BG37_Giant_304"=>FodderCryRally,"BG36_730"=>FodderDeath,
 "BG35_155"=>FodderSale,"BG37_Giant_503"=>FodderSpell,
 "BG37_232"=>SellRefresh,"BG37_Giant_233"=>BountyOffers,
 "BG31_HERO_811_Buddy"=>SellZerg,"TB_BaconShop_HERO_38_Buddy"=>SellBananas,
 "TB_BaconShop_HERO_94_Buddy"=>SellPrize,"BG24_HERO_100_Buddy"=>SellQuest,
 "BG37_Giant_170"=>SellSatellite,"BG37_Giant_895"=>SellDarkScout,
 "BGDUO_115"=>SellDoll,"TB_BaconShop_HERO_91_Buddy"=>SellSingleton,
 "TB_BaconShop_HERO_36_Buddy"=>SaleHatter,
 "BG22_202"=>SellMurloc,
 "BG24_715"=>SellScout,
 "BG32_860"=>SellSpellPower,
 "BG34_Giant_333"=>SellSeven,
 "BG36_098"=>SellTentacle,
 "BG36_100"=>SellSpells,
 "BG36_308"=>SellAberration,
 "BG37_013"=>SellInvocation,
 "BGDUO31_201"=>SellCoins,
 "BGS_115"=>SellWater,
 "BGDUO_121"=>ShopMessenger,"BG34_865"=>ShopDjinni,
 "BG27_016"=>ShopChampion,
 "BG28_707"=>ShopAzerite,
 "BG31_815"=>ShopDune,
 "TB_BaconShop_HERO_02_Buddy"=>ShopAscend,"TB_BaconShop_HERO_55_Buddy"=>ShopFish,
 "BG20_HERO_242_Buddy"=>ShopTiers,"BGDUO33_150"=>PartnerFeast,
 "BG35_152"=>ShopPup,
 "BG36_762"=>ShopInterferer,
 "BG23_HERO_306_Buddy"=>Nathanos,"BG31_816"=>FirePitcher,"BG31_818"=>FrostPitcher,
 "BG34_Giant_072"=>SaleFish,"BG34_Giant_320"=>SaleMystic,"BG34_Giant_676"=>SaleTrumpeter,
 "BG22_HERO_001_Buddy"=>SpiritRaptor,"BG31_HERO_801pt"=>Cruiser,"BG37_321"=>RattleMimic,
 "BG33_890t"=>SpellStudent,"BG22_HERO_001p_t1e"=>EarthMemory,
 "BGFYM_000"=>Cthun,
 "TB_BaconShop_HP_022t"|"TB_BaconShop_HP_022t_SKIN_C"=>Shudderling,
 "BGDUO_108"=>MirrorMonster,"BGDUO31_203"=>PartnerRattle,"BGDUO_104"=>PartnerCoin,"BGDUO_112"=>PartnerAvenge,"BGDUO_700"=>PartnerDiscard,
 "BG31_871"=>BatGuard,"BG34_Giant_311"=>DevourWatcher,"BG31_HERO_005_Buddy"=>ShopMorph,
 "BG25_HERO_100_Buddy"|"BG34_Giant_590"=>Putricide,
 "BG26_RLK_117"=>Frail,"BG_ICC_099"=>Exploder,"BG33_115"=>UndeadRider,
 "BG25_003"=>Sentry,"BG32_324"=>Butcher,"BG_GIL_655"=>RottenGiant,"BG26_ICC_065"=>BoneBaron,
 "BG26_ICC_027"=>BoneDrake,"BG25_009"=>KnightCaller,"BG25_008"=>EternalKnight,
 "BG25_005"=>Jelly,"BG25_014"=>Abomination,"BG26_GIL_513"=>LostSpirit,
 "BG28_304"=>Moroes,"BG28_306"=>Steadfast,"BG26_RLK_833"=>Egg,"BG_RLK_957"=>Banshee,
 "BG26_RLK_824"=>Dealer,"BG33_113"=>CampShade,"BG26_tt_004"=>Carrion,
 "BG33_111"|"BG26_LOOT_534"|"BG_LOE_012"=>ConstructSpell,
 "BG36_333"=>GolemRally, "BG34_320"=>TribeRally, "BG22_402"=>Mantid,
 "BG37_304"=>Roar, "BG37_521"=>OozeRally, "BG37_514"=>OozeCryDr,
 "BG36_520"=>ChestCry, "BG36_521"=>ChestDr, "BG37_Giant_230"=>ChestAll,
 "BG34_Giant_801"=>HandMurloc, "BG34_Giant_208"=>TripleKill,
 "TB_BaconShop_HP_033t"=>Amalgam, "TB_BaconShop_HERO_33_Buddy"=>AmalgamCopy,
 "TB_BaconShop_HERO_29_Buddy"=>GainBuddy, "BG35_814"=>ShieldQuest, "BG37_400"=>BoardQuest,
 "BG26_148"=>MagneticDr,"BG34_319"=>SixGift,"BG34_Giant_302"=>MechAvenge,
 "BG34_Giant_584"|"TB_BaconShop_HERO_37_Buddy"=>DemonDr,"BG34_Giant_585"|"TB_BaconShop_HERO_56_Buddy"=>DragonRally,
 "BG36_204"=>BeastRally,"BGS_121"=>ElementDr,"BGS_123"=>ElementCry,
 "TB_BaconShop_HERO_23_Buddy"=>DrawCry,"BG22_HERO_201_Buddy"=>OddCry,
 "BG34_Giant_328"=>PirateFleet,"BG31_835"=>UndeadReserve,
 "BG37_Giant_825"=>GraveRobber,"BG28_590"=>EmeraldWhelp,"BG37_886"=>SurpriseQuest,"BG34_633"=>WhelpKeeper,
 "BG34_634t"=>BlueWhelp,"BG34_635t"=>BlackWhelp,"BG34_636t"=>GreenWhelp,"BG34_637t"=>BronzeWhelp,"BG34_638t"=>RedWhelp,
 "BG36_763"=>TouchQuest,"BG37_516"=>HandQuest,"BG37_Giant_523"=>DiscardDuke,"BG37_Giant_529"=>DiscardCopy,
 "BG37_Giant_811"=>GemResilience,"BG37_037"=>WitchQuest,"BG37_110"=>BoneSpell,"BG37_173"=>ShieldSpellcast,
 "BG37_328"=>OwlSpell,"BG37_Giant_524"=>OozeSpell,"BG37_Giant_896"=>ReflectSpell,
 "BG29_503"=>DiscoverMagnet,"BG26_149"=>Boxer,"BG31_177"=>MechReader,"BG34_175"=>ScrapLancer,
 "BG34_Giant_120"=>WarpReader,"BG37_170"=>FitnessQuest,"BG31_HERO_802_Buddy"=>Probius,
 "BG34_Giant_677"=>MagnetDouble,"BG36_344"=>PirateDiscover,"TB_BaconShop_HERO_90_Buddy"=>DiscoverBuff,
 "BG35_341"=>SpellSentry,"BG34_Giant_066"=>WarpSpellAura,
 "BG22_HERO_305_Buddy"=>WhelpPack,"BG22_HERO_305t"=>Whelp,
 "BGDUO_125"=>SandMirage,"BGFYM_009"=>Nzoth,"BG34_Giant_201"=>WarpBoar,
 "BG20_HERO_103_Buddy"=>GemCopy,"BG20_100"=>TwoGemCry,"BG20_101"=>GemHandRally,
 "BG35_432"=>TauntGemDr,"BG37_Giant_816"=>SpecialGemCryDr,"BG33_888"=>ShieldGemCry,
 "BG26_159"=>GemHealthCry,"BG26_814"=>PirateHealthCry,"BGDUO_119"=>OrcCry,
 "BG31_148"=>HackerCry,"BG31_149"=>BubbleCry,"BG37_035"=>KeywordBoarCry,
 "BG25_HERO_105_Buddy"=>GoldBuddy,"BG28_550"|"BG31_HERO_003_Buddy"=>DiscoverSpell,
 "BGS_020"=>DiscoverFish,"TB_BaconShop_HERO_28_Buddy"=>DiscoverHigher,"BG23_016"=>DiscoverMissing,
 "BG28_303"=>CopyUndead,"BG32_340"=>SacrificeUndead,
 "BG34_Giant_598"=>Mothership,"BG34_Giant_605"=>Traveler,"BG32_HERO_002_Buddy"=>UsefulDr,
 "BG28_HERO_800_Buddy"=>SpellCopy,"BG34_PreMadeChamp_200"=>TripleCopy,"BG31_HERO_801_Buddy"=>ShipUpgrade,
 "BG31_300"=>EchoDragon,"BG35_883"=>RepeatTarget,"BG36_640"=>TeaAmalgam,"BG36_704"=>Tidecaller,
 "BG32_892"=>DemonJudge,"BG26_174"=>SoulRewinder,"BG26_523"=>Tichondrius,
 "BG32_873"=>ShopRewinder,"BG34_Giant_596"=>DiscountRewinder,"BG34_Giant_300"=>DemonRewinder,
 "TB_BaconShop_HERO_25_Buddy"=>BuddyRewinder,"BG37_007"=>PainCollector,"BG26_525"=>DiscoverDemon,
 "BG35_602"=>DeepBeast,"BG34_PreMadeChamp_004"=>Lion,"BGDUO_701"=>DuoDeity,
 "BG37_863"=>HurtQuest,"BGDUO31_208"=>Scribe,"TB_BaconShop_HERO_39_Buddy"=>TitanKeeper,
 "BG34_Giant_593"|"TB_BaconShop_HERO_45_Buddy"=>SecondKill,
 "BG37_042"=>CryptQuest,"BG37_180"=>MagnetQuest,"BG37_008"=>ImpQuest,"BG37_324"=>DamageQuest,
 "BG37_326"=>BananaDr,"BGDUO_111"=>DuoGemDr,"BG37_864"=>RecruitCry,
 "BG37_006"=>SpellDefend,"BG37_Giant_812"=>GemTeamCry,
 "BG37_176"=>ShieldDamage,"BG20_HERO_100_Buddy"=>KillHealth,"BG31_HERO_811t6"=>KillAttack,
 "TB_BaconShop_HERO_22_Buddy"=>RebornAttack,"BG34_692"=>SpellUndead,
 "BG25_032"=>HandPirate,"BG34_Giant_327"=>HandPirates,"BG36_109"=>HandDeity,
 "BG32_891"|"BG33_809"|"BG34_694"|"BG34_Giant_204"|"BG36_731"|"BG37_Giant_302"=>SpellDr,
 "BG32_336"|"BG32_820"|"BG33_821"|"BG35_143"|"BG35_881"|"BG36_854"|"BG37_016"|"BG37_Giant_535"|"BG37_Giant_830"=>SpellCryDr,
 "BG33_822"|"BG37_327"=>SpellRally,
 "TB_BaconShop_HERO_18_Buddy"|"BG37_Giant_400"=>SpellCryDrRally,
 "BG34_PreMadeChamp_031"=>TempestAvengeDr,"BG27_000"|"BG37_325"=>TwoSpellCry,"BG37_041"|"BG37_322"=>OneSpellCry,
 "BG26_800"=>Cubs,"BG37_Giant_900"=>Plants,"BG35_604"=>Rats,"BG19_010"=>Turtle,"BG36_116"=>Tentacle,"BG29_611"=>Microbot,
 "BG28_300"=>Skeletons,"BG25_010"=>Hand,"BG37_051"=>StrongTentacles,"BG25_022"=>UndeadGift,"BG36_113"=>DeityGift,"BG37_Giant_531"=>Inheritance,
 "BG34_Giant_618"=>Caretaker,"BG28_309"=>GiveReborn,"BG34_Giant_370"=>Roadrunner,
 "BG23_318"=>Leeroy,"BG31_HERO_811t5"=>Bomb,"BG34_Giant_331"=>Adjacent,"BGS_078"=>Macaw,"BG34_Giant_609"=>Party,"BG34_Giant_202"=>Lizard,
 "BG34_690"=>Walker,"BGS_018"=>Goldrinn,"BG37_876"=>Fiend,"TB_BaconShop_HERO_76_Buddy"=>Air,"BG25_354"=>Titus,
 "BG26_805"=>BeastStart,"BG26_963"=>DragonStart,"BG24_500"=>DragonShield,"BG33_300"=>Edges,"BG31_HERO_802pt4"=>Neighbors,
 "BG20_HERO_201_Buddy"=>Guard,"BG31_HERO_811t2"=>CloneSelf,"BG31_HERO_811t10"=>BigCleave,"BG26_817"=>Cleave,"BG34_Giant_680"=>GoldenCleave,
 "BG31_HERO_811t4"=>TierAttack,"BG37_182"=>ShieldFriend,"TB_BaconShop_HERO_95_Buddy"=>TauntGuard,"BG37_181"=>Recharge,
 "BG31_HERO_811t7"=>Grow,"BG37_054"=>DeityAvenge,"BG37_510"=>Snipe,"BGS_071"=>Deflect,"BG37_050"=>DeitySummon,
 "BG26_802"=>BeastDouble,"BG23_HERO_201_Buddy"=>Double,"BG34_Giant_595"=>WarpDouble,"BG30_124"=>UndeadGrow,"BG30_129"=>Overflow,
 "BG37_039"=>Tall,"TB_BaconShop_HERO_92_Buddy"=>SameTier,"BG34_322"=>Transfer,"TB_BaconShop_HERO_17_Buddy"=>MechBomb,
 "BGS_012"=>Apprentice,"BGFYM_011"=>OldGod,"BG31_HERO_802pt5"=>AttackBuff,
 "BG20_HERO_282_Buddy"=>InheritAttack,"BG25_HERO_103_Buddy"=>InheritStats,"BG31_HERO_811t8"=>SafeAttack,
 "BG34_604"=>StealAttack,"BG34_Giant_110"=>Multiply,"BG34_Giant_342"=>FullReborn,"BG36_620"=>Blast,
 "BG37_Giant_172"=>Barrier,"BG37_Giant_534"=>CopyDeity,"TB_BaconShop_HERO_08_Buddy"=>SafeFirst,
 "BG31_999"=>Stitch,"BG25_016"=>Strip,"BGS_126"=>Overkill,"BG27_017"=>Splash,
 "BG26_354"=>Choral,"BG34_142"=>HandAttack,"BG34_Giant_321"=>ChoralNeighbors,"BG32_330"=>Scout,
 "BG21_HERO_030t"=>Shredder,"BG34_Giant_071"=>Bass,"BG34_Giant_017"=>HandGift,"BG27_556"=>Forager,
 "BG34_Giant_580"=>OpeningShot,"BG34_Giant_597"=>WarpNeighbors,"BG34_Giant_362"=>Blessing,"BG37_Giant_303"=>BlessAttack,"BG36_245"=>Ring,
 "BG37_Giant_300"=>Wyvern,"BG34_Giant_041"=>Rightmost,"BG36_110"=>DeityCry,"BG25_011"=>UndeadCry,
 "BG_CFM_315"=>Cat,"BG_LOE_077"=>Brann,"BGS_041"=>DragonListener,
 "BGS_008"=>RandomDr,"TB_BaconShop_HERO_702_Buddy"=>RandomUndead,"TB_BaconShop_HERO_43_Buddy"=>RandomCry,
 "BG28_583"=>GemRelay,"BG20_104"=>GemFriends,"BG34_Giant_102"=>WarpGemFriends,"BG33_883"=>FourGems,"BG33_886"=>OneGem,"BG33_884"=>GemRally,
 "BG26_867"=>BoarGems,"BG34_Giant_608"=>WarpBoarGems,"BG23_017"=>GemCry,"BG33_885"=>GemGrowth,"BG26_160"=>GemPower,
 "BG34_Giant_306"=>GemHealth,"BG34_Giant_069"=>HurtGem,"BG34_Giant_644"=>ShieldGem,"BG34_Giant_305"=>AvengeGem,
 "BG37_178"=>ShieldSpell,"BG33_924"=>HealthSpell,"BG37_Giant_806"=>RallySpell,"BG37_Giant_823"=>DeathSpell,"BG37_323"=>AvengeSpell,
 "BG34_Giant_581"=>Hyena,"BG37_Giant_822"=>Nightmare,"BG21_HERO_030_Buddy"=>Hurricane,"TB_BaconShop_HP_105t"=>Fish,"TB_BaconShop_HP_105t_SKIN_A"=>FishSkin,
 "BG_TTN_401"=>Automaton,"BG32_172"=>Assembler,"BG37_018"=>Prototype,
 "BG37_014"=>Earth,"BG32_822"=>DragonScale,"BG37_330"=>Ape,"BG37_019"=>ShieldScale,
 "BG37_049"=>Tormentor,"BG37_Giant_528"=>DeityScale,"BG37_Giant_820"=>LifeGift,
 "BG37_887"=>ElementGain,"BG37_888"=>ElementTeam,"BG37_034"=>KeywordGems,
 "BG34_Giant_081"=>HurtUndead,"BG34_Giant_042"=>Chameleon,"BG36_111"=>SpellTeam,

 "BG34_Giant_064"=>Smuggler,"TB_BaconShop_HERO_52_Buddy"=>AttackHealth,"BG37_Giant_521"=>StatMirror,

 "BG37_515"=>Replicator,"BG36_097"=>DiscardFriends,"BG36_106"=>DiscardDeity,"BG37_Giant_525"=>DiscardStats,
 "BG36_305"=>Ooze,"BGFYM_005"=>DiscardGrowth,"BG29_300"=>HurtHand,"BG34_Giant_207"=>KillHand,
 "BG27_005"=>SpellAttack,"BG33_826"=>SpellPirate,"TB_BaconShop_HERO_53_Buddy"=>DragonArrives,
 "BG34_Giant_684"=>Mythrax,"BG34_Giant_679"=>Chimera,"BG37_Giant_894"=>Menagerie,"TB_BaconShop_HERO_14_Buddy"=>Elder,
 "BG31_HERO_802pt"=>Colossus,"BG31_HERO_802pt1"=>Carrier,

 "TB_BaconShop_HERO_41_Buddy"=>GoldRight,"TB_BaconShop_HERO_93_Buddy"=>GoldDr,"BG25_034"=>GoldLow,"BG37_Giant_801"=>GoldFish,

}
// Match the client IDs recorded by Power.log, including pre-suffix golden cards.
pub(super) fn printed_id(id: &str) -> &str {
    if let Some(base) = id.strip_suffix("_G") { return base; }
    if !id.starts_with("TB_BaconUps_") && !id.ends_with("_Gt") { return id; }
    static ALIASES: std::sync::LazyLock<std::collections::HashMap<&str, &str>> =
        std::sync::LazyLock::new(|| include_str!("golden-ids.tsv").lines()
            .map(|row| row.split_once('\t').expect("golden id pair")).collect());
    ALIASES.get(id).copied().unwrap_or(id)
}
pub(super) fn rule_status(id: &str) -> u32 {
    match effect(id) {
        Plain | Whelp | EmeraldWhelp => scope::reviewed_scope(id),
        PartnerRattle | PartnerAvenge | MirrorMonster => 19,
        PartnerCoin => 20,
        PartnerDiscard => 21,
        Shudderling => 22,
        Nathanos => 25,
        NellieShip => 27,
        SellPartnerBuddy => 26,
        SellRefresh | BountyOffers => 76,
        ShopAscend | ShopFish | ShopTiers => 78,
        PartnerFeast => 79,
        FodderCry | FodderCryRally | FodderDeath | FodderSale | FodderSpell => 77,
        SellOwnBuddy | SellSeven | SaleFish | SellMurloc | SaleTrumpeter => 44,
        SellPrize | SellQuest => 26,
        SellBananas | SaleHatter => 68,
        SellZerg | SellSingleton => 69,
        SellSpells | SellAberration => 70,
        SellSatellite => 30,
        SellDarkScout | SellDoll => 26,
        SellScout => 53,
        SellCoins => 26,
        SellSpellPower => 1,
        SellTentacle | SellWater | SellInvocation => 30,
        ShopChampion | ShopMessenger | ShopDjinni | ShopAzerite | ShopDune | ShopPup | ShopInterferer | ShopRewinder
        | BatGuard => 42,
        FirePitcher | FrostPitcher => 31,
        SaleMystic => 39,
        SpiritRaptor | Cruiser => 71,
        RattleMimic | SpellStudent => 24,
        DevourWatcher => 18,
        Putricide => 73,
        BoneDrake => 50,
        CampShade | ConstructSpell => 10,
        SurpriseQuest | TouchQuest | HandQuest | HurtQuest => 29,
        WhelpKeeper => 3,
        DiscardDuke | PainCollector => 41,
        DiscardCopy | OozeSpell | TripleCopy | ShipUpgrade => 37,
        GemResilience | BoneSpell => 38,
        WitchQuest => 40,
        Tidecaller => 41,
        OwlSpell | PirateDiscover => 8,
        Probius | MagnetDouble => 28, // Magnetic only; anomaly and turn gate the incoming pool.
        DiscoverMagnet => 11,
        Boxer => 66,
        WhelpPack => 1,
        SandMirage => 2,
        Nzoth => 72,
        Cthun | OldGod => 63,
        WarpBoar => 51,
        GemCopy => 3,
        TwoGemCry | GemHandRally | TauntGemDr | SpecialGemCryDr | ShieldGemCry => 3,
        OrcCry => 2,
        KeywordBoarCry => 74,
        DiscoverSpell => 56,
        CopyUndead | SecondKill | Apprentice => 46,
        GraveRobber => 48,
        TempestAvengeDr => 49,
        DiscoverFish | DiscoverHigher | SacrificeUndead => 55,
        DiscoverMissing => 75,
        DemonJudge | DiscountRewinder | BuddyRewinder => 65,
        DiscoverBuff => 47,
        DiscoverDemon => 55,
        Mothership | Traveler => 33,
        SoulRewinder | DemonRewinder | PirateHealthCry => 34,
        FitnessQuest => 35,
        TribeRally => 36,
        HackerCry | MechReader | WarpReader | ScrapLancer | Tichondrius | SpellTeam
        | SpellPirate => 8,
        SpellAttack | SpellUndead => 9,
        SpellSentry | WarpSpellAura => 6,
        UsefulDr => 10,
        SpellCopy => 64,
        EchoDragon => 57,
        ShieldSpellcast | ReflectSpell | RepeatTarget | TeaAmalgam => 61,
        DeepBeast | Lion => 8,
        DuoDeity => 2,
        Scribe => 10,
        TitanKeeper => 3,
        CryptQuest => 8,
        MagnetQuest | ImpQuest => 51,
        DamageQuest | SixGift | OddCry => 43,
        BananaDr => 3,
        DuoGemDr => 10,
        RecruitCry => 3,
        GolemRally => 1,
        ShieldQuest | BoardQuest => 32,
        Mantid | GainBuddy | BubbleCry => 1,
        ChestCry | ChestDr | ChestAll => 62,
        OozeRally | OozeCryDr | Ooze => 45,
        Roar | HandMurloc | TripleKill => 3,
        RandomDr | RandomUndead => 52,
        MagneticDr | DemonDr | DragonRally | BeastRally | ElementDr | ElementCry | DrawCry => 50,
        MechAvenge | UndeadReserve => 51,
        PirateFleet | RandomCry => 54,
        SpellDefend => 3,
        GemTeamCry => 5,
        Wyvern | Rightmost | Fish | FishSkin | Hurricane => 59,
        HandPirate | HandPirates | HandDeity => 3,
        AvengeGem | SpellDr | SpellCryDr | SpellRally | SpellCryDrRally | TwoSpellCry
        | OneSpellCry => 3,
        GemRelay | GemFriends | WarpGemFriends | FourGems | OneGem | GemRally | BoarGems
        | WarpBoarGems => 5,
        Ring | Blessing | BlessAttack => 6,
        Automaton | Assembler | Prototype => 7,
        Earth | DragonScale | Ape | ShieldScale => 8,
        Tormentor | DeityScale | LifeGift => 9,
        KeywordGems => 5,
        GoldRight | GoldDr | GoldLow | GoldFish | GoldBuddy => 58,
        Chameleon | ShopMorph => 67,
        DiscardGrowth => 41,
        Carrier => 60,
        Replicator | DiscardFriends | DiscardDeity | DiscardStats | HurtHand | KillHand => 3,
        Menagerie => 8,
        Colossus => 9,
        Choral | HandAttack | ChoralNeighbors | Shredder | Bass | HandGift | Forager => 3,
        _ => 1,
    }
}
// Magnetized text belongs to the enchantment: an exact copy keeps it, an ordinary
// rebirth drops it, and upgrading the host never doubles an existing attachment.
#[derive(Clone, Copy, Default)]
struct MagneticText {
    deflect: u8,
    automatons: u8,
    light: u8,
    protect: u8,
    protect_gold: u8,
    sanctuary: u8,
    tea: u8,
    effects: u16,
    rallies: u16,
    magnets: u16,
    absorbed: u16, // Only this host, unlike global magnetic listeners.
    boxer: u8,
    prototype: [u8; 2],
    quests: [u8; 5], // Indexed by remaining shield losses minus one.
    has_rally: bool,
}
// Immutable event descriptions are shared by exact copies. The counters above are
// local to each host, so subsequent attacks and attachments cannot mutate a copy.
#[derive(Clone, Copy)]
struct MagneticBonus {
    kind: Effect,
    attack: i32,
    health: i32,
    start: u16,
    step: i32,
    repeats: i32,
}
impl MagneticBonus {
    fn from_part(part: Unit, host: MagneticText) -> Option<Self> {
        let ((attack, health), start, step, repeats) = match part.kind {
            MechReader => (part.scaled(3, 1), 0, 0, 1),
            WarpReader => (part.scaled(6, 6), 0, 0, 1),
            ScrapLancer => (part.scaled(5, 5), 0, 0, 1),
            FitnessQuest => {
                let left = part
                    .script
                    .0
                    .unwrap_or_else(|| part.script.1.filter(|&n| n > 0).unwrap_or(3));
                if left <= 0 {
                    return None;
                }
                ((0, 0), host.absorbed, left, part.mult())
            }
            ShieldScale => (part.scaled(1, 1), host.magnets, part.mult(), 1),
            TribeRally => {
                let step = part.growth_step.max(1);
                (part.amounts(step, step), host.rallies, step, part.mult())
            }
            _ => return None,
        };
        Some(Self {
            kind: part.kind,
            attack,
            health,
            start,
            step,
            repeats,
        })
    }
    fn values(self, counter: u16, repeat: i32) -> (i32, i32) {
        let times = i32::from(counter.saturating_sub(self.start)) * self.repeats + repeat;
        let gain = times.saturating_mul(self.step);
        (
            self.attack.saturating_add(gain),
            self.health.saturating_add(gain),
        )
    }
}
impl MagneticText {
    fn add(&mut self, part: Unit) {
        let slot = match part.kind {
            Deflect => &mut self.deflect,
            Automaton => &mut self.automatons,
            ShieldSpell => &mut self.light,
            ShieldFriend if part.gold => &mut self.protect_gold,
            ShieldFriend => &mut self.protect,
            ShieldSpellcast => &mut self.sanctuary,
            TeaAmalgam => &mut self.tea,
            Boxer => &mut self.boxer,
            Prototype => &mut self.prototype[part.gold as usize],
            MagnetQuest => {
                let remaining = part.script.0.unwrap_or(5);
                if !(1..=5).contains(&remaining) {
                    return;
                }
                &mut self.quests[remaining as usize - 1]
            }
            _ => return,
        };
        *slot = slot.saturating_add(if matches!(part.kind, ShieldFriend | Prototype) {
            1
        } else {
            part.mult() as u8
        });
    }
}
// Opening-owned upgrade lists preserve separate hits without allocating in each trial.
#[derive(Default)]
pub(super) struct ShipUpgrades {
    cannons: Vec<i32>,
    volleys: Vec<i32>,
}
#[derive(Clone, Copy, Default)]
pub(super) struct Unit {
    magnetic_text: MagneticText,
    pub(super) attack: i32,
    pub(super) health: i32,
    pub(super) tier: i32,
    mana_cost: Option<u8>,
    card_key: u32,
    hats: u16,
    pub(super) flags: u32,
    pub(super) attacked: bool,
    attached_aura: i32,
    ship: u16,
    part_cry: PartCry,
    active_gifts: u64,
    gift_options: u64,
    double_cannon: bool,
    growth_applied: i32,
    gem_stats: (i32, i32),
    max_health: i32,
    tribes: u32,
    buddy: bool,
    deity: bool,
    kind: Effect,
    gold: bool,
    dr: bool,
    id: u32,
    killer: u32,
    lethal_order: u32,
    counter: u8,
    layers: u8,
    full_reborn: bool,
    allied_killer: bool,
    stored: u16,
    rally: bool,
    cry: bool,
    unknown_cry: bool,
    dragon_only: bool,
    timewarped: bool,
    extra: u16,
    printed_dr: bool,
    silenced_text: Option<(Effect, bool, bool)>,
    keyword_baseline: Option<u8>,
    script: (Option<i32>, Option<i32>),
    growth_step: i32,
    reward: (i32, i32),
    premium: (i32, i32),
    base: (i32, i32, u32),
}
impl Unit {
    pub(super) fn gift_stats(self) -> (i32, i32) {
        (self.attack, self.health)
    }
    // All sources use the same team-local handles. Snapshot lists are immutable across trials.
    pub(super) fn compile_snapshot(
        m: &Minion,
        stored: &mut Vec<[Unit; 2]>,
        prepared: &mut Vec<Vec<Rattle>>,
        ships: &mut Vec<ShipUpgrades>,
        depth: usize,
    ) -> Self {
        let mut v = Self::from_card(m);
        if m.silenced {
            return v;
        }
        // An immutable linked list in the same arena as saved deathrattles. The
        // second slot only holds the next handle; copied rattles share the list.
        if v.kind == NellieShip {
            for pirate in m.crew.as_deref().unwrap_or_default().iter().take(32).rev() {
                let card = Self::from_card(pirate);
                if card.health > 0 && card.is(128) && card.kind != NellieShip && stored.len() < 1024
                {
                    stored.push([
                        card,
                        Self {
                            stored: v.stored,
                            ..Default::default()
                        },
                    ]);
                    v.stored = stored.len() as u16;
                }
            }
        }
        if matches!(v.kind, GraveRobber | SandMirage) && depth < 8 {
            if let Some(saved) = m
                .stored_minion
                .as_ref()
                .filter(|x| x.health > 0 && !x.card.is_empty())
            {
                let child = Self::compile_snapshot(saved, stored, prepared, ships, depth + 1);
                if stored.len() < 1024 {
                    stored.push([child, Self::default()]);
                    v.stored = stored.len() as u16;
                    if v.kind == GraveRobber { v.dr = true; }
                }
            }
        }
        let mut items = Vec::new();
        if v.kind == Cruiser && ships.len() < 1024 {
            let mut ship = ShipUpgrades::default();
            for e in m.modifiers.iter().flatten().filter(|e| e.value > 0) {
                match e.card.as_str() {
                    "BG31_HERO_801ptce" => ship.cannons.push(e.value),
                    "BG31_HERO_801ptde" => ship.volleys.push(e.value),
                    _ => {}
                }
            }
            v.rally |= !ship.volleys.is_empty();
            ships.push(ship);
            v.ship = ships.len() as u16;
        }
        let mut remaining = if v.kind == RattleMimic { v.mult() } else { 0 };
        for modifier in m.modifiers.iter().flatten() {
            if let Some(gift) = Gift::enchant(&modifier.card) {
                v.install_gift(gift, false);
                if let Some(rattle) = gift.rattle() { items.push(rattle); }
                continue;
            }
            // Stats and keywords are already on the logged host. Only import ongoing effects.
            let mut gold = matches!(modifier.card.as_str(), "BG32_172_Ge" | "BG35_341_Ge");
            let mut cunning = false;
            let kind = match modifier.card.as_str() {
                "TB_BaconShop_HP_042e" | "TB_BaconShop_HERO_36_Buddy_e" => {
                    v.hats = v.hats.saturating_add(modifier.value.clamp(1, 65535) as u16);
                    continue;
                }
                "BG20_GEMe2" => {
                    // This is a running total, already included in opening stats.
                    if let Some(h) = modifier.health_value.filter(|&h| h > 0) {
                        v.gem_stats = (modifier.value.max(0), h);
                    }
                    continue;
                }
                "BG32_172e" | "BG32_172_Ge" => {
                    // Three observed 4/4 normal attachments each fired twice. These are
                    // aggregate stats, not an unrestricted count (a buffed part can be huge).
                    if !gold && modifier.value == 4 && modifier.health_value == Some(4)
                        && m.modifiers.iter().flatten().filter(|e| e.card == "BG32_172e").count() == 1
                    {
                        items.push(Rattle { cunning: false, kind: Assembler, gold: false, stored: 0, script: (None, None) });
                    }
                    Assembler
                }
                "BG35_341e" | "BG35_341_Ge" => {
                    v.attached_aura += 1 + gold as i32;
                    continue;
                }
                "BG31_HERO_801ptee" if v.kind == Cruiser && modifier.value > 0 => {
                    items.push(Rattle { cunning: false, kind: Cruiser, gold: false, stored: 0, script: (None, Some(modifier.value)) });
                    continue;
                }
                "BG37_900e" => RitualSkeleton,
                "BG30_MagicItem_952e" => FrostGlobe,
                "BG20_HERO_282e2" => PhylacteryGift,
                "BG30_MagicItem_411e" => PiggyGems,
                "BG22_HERO_001p_t1e" => EarthMemory,
                // Control markers are consumed by Objective::compile, not discoveries.
                "BGDUO_HERO_101pe2" | "BG25_HERO_103pe" | "BG25_HERO_100pt" => continue,
                id if remaining > 0 => {
                    let source = printed_id(id);
                    gold = source != id;
                    let kind = effect(source);
                    // Preserve a hidden attachment in order, including when another
                    // minion inherits it. Do not invent the second golden discovery.
                    if !Self::innate_rattle(kind) && source != "BG37_321e" && modifier.value <= 0 { continue; }
                    remaining -= 1;
                    cunning = Self::innate_rattle(kind) && kind != Stitch;
                    if cunning { kind } else { UnknownRattle }
                }
                _ => continue,
            };
            items.push(Rattle {
                cunning,
                kind,
                gold,
                stored: 0,
                script: (None, None),
            });
        }
        if v.kind == RattleMimic && m.deathrattle && items.is_empty() {
            items.push(Rattle { cunning: false, kind: UnknownRattle, gold: false, stored: 0, script: (None, None) });
        }
        if !items.is_empty() && prepared.len() < 1024 {
            prepared.push(items);
            v.extra = prepared.len() as u16;
            v.dr = true;
        }
        v
    }
    fn innate_rattle(kind: Effect) -> bool {
        matches!(
            kind,
            SpiritRaptor
                | NellieShip
                | ShopChampion
                | PartnerRattle
                | Putricide
                | FodderDeath
                | Exploder | KnightCaller | BoneBaron | BoneDrake
                | LostSpirit
                | Moroes
                | Steadfast
                | Egg
                | Banshee
                | ConstructSpell
                | Roar
                | OozeCryDr
                | ChestDr
                | ChestAll
                | MagneticDr
                | UsefulDr
                | WhelpKeeper
                | Nzoth
                | TauntGemDr
                | SpecialGemCryDr
                | BananaDr
                | DuoGemDr
                | DemonDr
                | ElementDr
                | SixGift
                | PirateFleet
                | UndeadReserve
                | SpellDr
                | SpellCryDr
                | SpellCryDrRally
                | DuoDeity
                | TempestAvengeDr
                | Cubs
                | Plants
                | Rats
                | Turtle
                | Tentacle
                | Microbot
                | Skeletons
                | Hand
                | StrongTentacles
                | UndeadGift
                | DeityGift
                | Inheritance
                | Caretaker
                | GiveReborn
                | RandomDr
                | RandomUndead
                | RandomCry
                | GoldRight
                | Replicator
                | Menagerie
                | Assembler
                | Earth
                | Ape
                | DeityScale
                | LifeGift
                | GemCry
                | GemPower
                | GemHealth
                | BoarGems
                | WarpBoarGems
                | Nightmare
                | Stitch
                | Shredder
                | Bass
                | HandGift
                | Blessing
                | Wyvern
                | Leeroy
                | Bomb
                | Adjacent
                | Walker
                | Goldrinn
                | Air
                | MechBomb
                | Apprentice
                | OldGod
        )
    }
    // Client CARD_TAG 2355 identifies Whelps. The five Chromatic tokens
    // have tag 4689 instead. Identity survives silence and golden upgrades.
    fn is_whelp(self) -> bool {
        ["BG22_HERO_305t", "BG24_300", "BG28_590", "BG33_924", "BG34_630t",
         "BG34_402", "BG34_Giant_091", "BG22_HERO_305_Buddy"]
            .iter().any(|id| self.card_key == Self::printed_key(id))
    }
    fn printed_key(id: &str) -> u32 {
        if id.is_empty() {
            return 0;
        }
        id.bytes()
            .fold(2166136261u32, |h, b| (h ^ b as u32).wrapping_mul(16777619))
    }
    pub(super) fn from_card(m: &Minion) -> Self {
        let id = printed_id(&m.card);
        // BG37_035 changed from Battlecry to a recruit-phase activation. Only
        // historical snapshots with an explicit Battlecry tag can replay it.
        let kind = effect(id);
        let mut v = Self {
            script: (m.script1, m.script2),
            reward: (m.reward_attack.unwrap_or(0), m.reward_health.unwrap_or(0)),
            growth_step: m.growth_step.filter(|&x| x > 0).unwrap_or(8),
            premium: (m.golden_attack.unwrap_or(0), m.golden_health.unwrap_or(0)),
            attack: m.attack,
            health: m.health,
            max_health: m.health,
            tier: m.tier,
            // Keep separate printed identities even for cards with the same effect.
            card_key: Self::printed_key(id),
            mana_cost: m.mana_cost.and_then(|n| u8::try_from(n).ok()),
            flags: m.keywords,
            // Older logs omit the race of generated Chromatic Whelps.
            tribes: if m.tribes==0 && matches!(kind, BlueWhelp|BlackWhelp|GreenWhelp|BronzeWhelp|RedWhelp) {DRAGON} else {m.tribes},
            buddy: id.ends_with("_Buddy"),
            dragon_only: m.dragon_only,
            timewarped: m.timewarped || m.reward_pool.as_deref() == Some("minor_minion"),
            // Older snapshots lost the deity flag when the localized markup changed.
            // A sleeping N'Zoth must never gain wake progress from another god.
            deity: m.deity || matches!(kind, Cthun | Nzoth | OldGod),
            kind,
            unknown_cry: m.battlecry && kind == Plain && scope::reviewed_scope(id) == 0,
            cry: (m.battlecry
                || matches!(
                    kind,
                    SpellStudent
                        | ShopChampion
                        | FodderCry
                        | FodderCryRally
                        | ShopMessenger
                        | ShopDjinni
                        | ShopDune
                        | ShopAscend | ShopFish | ShopTiers
                        | ShopPup
                        | Nathanos
                        | Shudderling
                        | PartnerCoin
                        | ShopMorph
                        | ChestCry
                        | ChestAll
                        | OozeCryDr
                        | SpellCryDr
                        | SpellCryDrRally
                        | DuoDeity
                        | OneSpellCry
                        | TwoGemCry
                        | ShieldGemCry
                        | SpecialGemCryDr
                        | TwoSpellCry
                        | GemHealthCry
                        | PirateHealthCry
                        | OrcCry
                        | BubbleCry
                        | HackerCry
                        | GoldBuddy
                        | DiscoverSpell
                        | DiscoverFish
                        | DiscoverHigher
                        | DiscoverMissing
                        | CopyUndead
                        | SacrificeUndead
                        | WhelpKeeper
                        | BlueWhelp
                        | BlackWhelp
                        | GreenWhelp
                        | BronzeWhelp
                        | RedWhelp
                        | DiscoverMagnet | MuseumMummy
                        | EchoDragon
                        | DiscoverDemon
                        | RecruitCry
                        | DragonStart
                        | DeityCry
                        | UndeadCry
                        | Cat
                        | GemCry
                        | GoldDr
                        | GoldLow
                        | GoldFish
                        | SixGift
                        | ElementCry
                        | DrawCry
                        | OddCry
                        | GemTeamCry
                )),
            rally: (m.rally
                || matches!(
                    kind,
                    CampShade
                        | GolemRally
                        | FodderCryRally
                        | TribeRally
                        | Roar
                        | OozeRally
                        | ChestAll
                        | GemHandRally
                        | SpellRally
                        | SpellCryDrRally
                        | DuoDeity
                        | SixGift
                        | DragonRally
                        | BeastRally
                )),
            gold: m.golden || id != m.card,
            dr: !m.silenced && (m.deathrattle || Self::innate_rattle(kind)),
            base: (
                m.base_attack.unwrap_or(m.attack),
                m.base_health.unwrap_or(m.health),
                m.base_keywords.unwrap_or(m.keywords),
            ),
            ..Default::default()
        };
        // Pre-62 logs could not join exceptional golden IDs to the printed
        // catalog. Restore missing tribes, never overwrite a recorded type.
        if v.tribes == 0 && id != m.card && !m.card.ends_with("_G") {
            v.tribes = match id {
                "BGS_004" => DEMON,
                "BGS_008" | "BGS_018" | "BGS_078" | "TB_BaconShop_HP_105t" | "BG_CFM_315"
                    | "BG_CFM_315t" | "BG19_010t" | "BG26_800t" | "BG37_330t" => BEAST,
                "BGS_020" => 8,
                "BGS_041" => DRAGON,
                "BGS_071" | "BG_BOT_911" | "BG_BOT_312t" => MECH,
                "BGS_115" | "BGS_119" | "BGS_121" | "BGS_123" | "BGS_126" => ELEMENTAL,
                "BG25_010t" => UNDEAD,
                _ => 0,
            };
        }
        if let Some(part) = m.modifiers.iter().flatten().find(|e| e.card == "BG25_HERO_100pt") {
            if let Some(original) = observed_construct(id, part.value) {
                // The log already includes both halves in the displayed stats. Restore only
                // the printed template and text so that a later rebirth uses the whole body.
                v.base = original.base;
                v.tribes = original.tribes;
                v.rally |= original.rally;
                v.part_cry = original.part_cry;
                v.cry |= original.cry;
                if v.tier <= 0 { v.tier = original.tier; }
            }
        }
        if m.silenced {
            // Silence applies to this entity, not a later unenchanted copy of the card.
            v.silenced_text = Some((kind, v.cry, v.rally));
            v.kind = Plain;
            v.cry = false;
            v.rally = false;
            v.dr = false;
            v.script = (None, None);
            return v;
        }
        if kind == SpiritRaptor {
            v.script = (Some(0), None);
            for e in m.modifiers.iter().flatten() {
                let element = match e.card.as_str() {
                    "BG22_HERO_001_Buddy_e1" => 1,
                    "BG22_HERO_001_Buddy_e2" => 2,
                    "BG22_HERO_001_Buddy_e3" => 3,
                    "BG22_HERO_001_Buddy_e4" => 4,
                    // Only decode a generic memory if it contains a known DBF id.
                    "BG22_HERO_001_Buddy_e" => match e.value {
                        79721..=79724 => e.value - 79720,
                        80867..=80870 => e.value - 80866,
                        82344..=82347 => e.value - 82343,
                        _ => continue,
                    },
                    _ => continue,
                };
                v.remember_element(element);
            }
        }
        if kind == Cruiser {
            v.script = (None, None);
            for e in m.modifiers.iter().flatten() {
                match e.card.as_str() {
                    "BG31_HERO_801ptie" => v.double_cannon = true,
                    "BG31_HERO_801ptje" => v.full_reborn = true,
                    _ => {}
                }
            }
        }
        v.printed_dr = Self::innate_rattle(kind);
        v
    }
    fn remember_element(&mut self, element: i32) {
        let memory = self.script.0.unwrap_or(0);
        if !(1..=4).contains(&element) || !(0..1000).contains(&memory) { return; }
        if ![1, 10, 100].iter().any(|d| memory / d % 10 == element) {
            self.script.0 = Some(memory * 10 + element);
        }
    }
    // Script1 is remaining progress. An explicit zero must survive snapshot reloads.
    fn use_charge(&mut self, limit: i32) -> bool {
        let cap = match self.kind {
            DiscardCopy | GemResilience | BoneSpell | OozeSpell | TripleCopy => {
                self.script.1.filter(|&n| n > 0).unwrap_or(limit)
            }
            _ => limit,
        };
        let remaining = self.script.0.unwrap_or(cap);
        if remaining <= 0 {
            return false;
        }
        self.script.0 = Some(remaining - 1);
        true
    }
    // For these missions script 1 is remaining progress and script 2 is the live target.
    // Other cards use script 2 for the reward instead, so keep advance() separate.
    fn mission(&mut self, fallback: i32, amount: i32) -> bool {
        self.advance(self.script.1.filter(|&n| n > 0).unwrap_or(fallback), amount)
    }
    fn cycle(&mut self, fallback: i32) -> bool {
        let goal = self.script.1.filter(|&n| n > 0).unwrap_or(fallback);
        if !self.advance(goal, 1) {
            return false;
        }
        self.script.0 = Some(goal);
        true
    }
    fn mission_reward(self, a: i32, h: i32) -> (i32, i32) {
        (
            if self.reward.0 > 0 {
                self.reward.0
            } else {
                a * self.mult()
            },
            if self.reward.1 > 0 {
                self.reward.1
            } else {
                h * self.mult()
            },
        )
    }
    fn shield_target(&self) -> i32 {
        self.script.0.filter(|&n| n > 0).unwrap_or(6)
    }
    fn advance(&mut self, fallback: i32, amount: i32) -> bool {
        let left = self.script.0.unwrap_or(fallback);
        if left <= 0 || amount <= 0 {
            return false;
        }
        self.script.0 = Some((left - amount).max(0));
        left <= amount
    }
    // A golden repeat runs two independent events at the printed amount. A scaled
    // effect instead receives its already-doubled script values from the client.
    fn amounts(&self, a: i32, h: i32) -> (i32, i32) {
        (
            self.script.0.filter(|&n| n > 0).unwrap_or(a),
            self.script.1.filter(|&n| n > 0).unwrap_or(h),
        )
    }
    fn scaled(&self, a: i32, h: i32) -> (i32, i32) {
        self.amounts(a * self.mult(), h * self.mult())
    }
    fn avenge(&mut self, default: u8) -> bool {
        let threshold = self
            .script
            .0
            .filter(|n| (1..=255).contains(n))
            .map_or(default, |n| n as u8);
        self.counter = self.counter.saturating_add(1);
        if self.counter < threshold {
            return false;
        }
        self.counter = 0;
        true
    }
    fn mult(self) -> i32 {
        1 + self.gold as i32
    }
    fn spell_aura(self) -> i32 {
        (match self.kind {
            SpellSentry => self.mult(),
            WarpSpellAura => 2 * self.mult(),
            _ => 0,
        }) + self.attached_aura
    }
    fn hit_amount(&self, amount: i32, direct: bool) -> i32 {
        if direct && has(self.flags, Keyword::Resilient) {
            amount / 2 + amount % 2
        } else {
            amount
        }
    }
    fn shares_tribe(self, tribes: u32) -> bool {
        self.tribes != 0 && tribes != 0 && (tribes & ALL != 0 || self.is(tribes))
    }
    fn is(self, tribe: u32) -> bool {
        self.tribes & (tribe | ALL) != 0
    }
    fn buff(&mut self, a: i32, h: i32) {
        self.attack = self.attack.saturating_add(a);
        self.health = self.health.saturating_add(h);
        self.max_health = self.max_health.saturating_add(h)
    }
    fn pitcher(&self) -> Option<(usize, i32)> {
        let (index, value) = match self.kind {
            FirePitcher => (0, self.script.0),
            FrostPitcher => (1, self.script.1),
            _ => return None,
        };
        Some((index, value.unwrap_or(0).max(0) / self.mult()))
    }
    fn sync_pitcher(&mut self, steps: [i32; 2]) {
        if let Some((i, current)) = self.pitcher() {
            if steps[i] > current {
                let value = Some(steps[i].saturating_mul(self.mult()));
                if i == 0 {
                    self.script.0 = value;
                } else {
                    self.script.1 = value;
                }
            }
        }
    }
    fn ooze_step(&self) -> i32 {
        if self.kind != Ooze {
            return 0;
        }
        match self.script {
            (Some(a), Some(h)) if h > 0 && h.checked_mul(2) == Some(a) => h,
            (Some(a), None) if a > 0 && a % 2 == 0 => a / 2,
            (None, Some(h)) if h > 0 => h,
            _ => 1,
        }
    }
    fn growth_stats(&self, n: i32) -> (i32, i32) {
        let (a, h) = match self.kind {
            PainCollector => self.scaled(1, 2),
            DiscardDuke => self.scaled(4, 4),
            Scribe => (4 * self.mult(), 4 * self.mult()),
            EternalKnight | Automaton => (4 * self.mult(), 2 * self.mult()),
            _ => (0, 0),
        };
        (a.saturating_mul(n), h.saturating_mul(n))
    }
    fn can_upgrade(self) -> bool {
        !self.gold && !matches!(self.kind, Ooze | SpellStudent)
    }
    fn upgrade(&mut self) {
        if !self.can_upgrade() {
            return;
        }
        let (a, h) = if self.premium.1 > 0 {
            self.premium
        } else {
            (self.base.0.saturating_mul(2), self.base.1.saturating_mul(2))
        };
        self.buff(a.saturating_sub(self.base.0), h.saturating_sub(self.base.1));
        self.base.0 = a;
        self.base.1 = h;
        if self.growth_applied > 0 {
            let (a, h) = self.growth_stats(self.growth_applied);
            self.buff(a, h);
        }
        self.gold = true;
        if self.kind == OrcCry {
            self.script.0 = self.script.0.map(|n| n.saturating_mul(2));
            self.script.1 = self.script.1.map(|n| n.saturating_mul(2));
        }
        if matches!(self.kind, SellSeven | SellRefresh | KeywordBoarCry) {
            self.script.0 = self.script.0.map(|n| n.saturating_mul(2));
        }
        if self.kind == PartnerDiscard {
            self.script.0 = self.script.0.map(|left| left.clamp(0, 1) + 1);
        }
        if matches!(self.kind, DiscardCopy | GemResilience) {
            // Double the cap, preserving the number already spent this turn.
            let cap = self.script.1.filter(|&n| n > 0).unwrap_or(3);
            self.script.0 = self.script.0.map(|left| left.saturating_add(cap));
            self.script.1 = Some(cap.saturating_mul(2));
        }
        if matches!(self.kind, WitchQuest | SaleMystic) {
            self.reward = (
                self.reward.0.saturating_mul(2),
                self.reward.1.saturating_mul(2),
            );
        }
        if self.kind == DiscardGrowth {
            // Becoming golden increases the base, not the growth already earned.
            let boost = |n: Option<i32>| Some(n.unwrap_or(1).max(1).saturating_add(1));
            self.script = (boost(self.script.0), boost(self.script.1));
        }
        if self.kind == OldGod {
            self.script.1 = Some(4);
        }
        // Quest progress is independent of the golden reward.
        if matches!(
            self.kind,
            CryptQuest | BoardQuest | SoulRewinder | DemonRewinder | SellBananas | DiscoverBuff
        ) {
            self.script.1 = self.script.1.map(|v| v.saturating_mul(2));
        }
        if matches!(
            self.kind,
            DragonScale
                | RecruitCry
                | FirePitcher
                | FrostPitcher
                | Ape
                | ShieldScale
                | Tormentor
                | DeityScale
                | LifeGift
                | Menagerie
                | Carrier
                | Tichondrius
                | HackerCry
                | SpellTeam
                | SpellUndead
                | Tidecaller
                | OwlSpell
                | ShopChampion
                | ShopMessenger
                | ShopPup
                | ShopInterferer
                | ShopRewinder
                | MechReader
                | WarpReader
                | ScrapLancer
                | PirateFleet
                | RandomDr
                | PirateDiscover
                | HandDeity
                | DiscardDuke
                | PainCollector
                | DeepBeast
                | Lion
                | Colossus
        ) {
            self.script.0 = self.script.0.map(|n| n.saturating_mul(2));
            self.script.1 = self.script.1.map(|n| n.saturating_mul(2));
        }
    }
    fn has_source_rattle(self) -> bool {
        self.printed_dr
            || self.stored != 0
            || self.extra == 0
    }
    fn plain_copy(self) -> Self {
        let mut copy = self.original();
        copy.id = 0;
        copy.attacked = false;
        copy.script = (None, None);
        copy.keyword_baseline = None;
        copy
    }
    fn original(mut self) -> Self {
        if let Some((kind, cry, rally)) = self.silenced_text.take() {
            self.kind = kind;
            self.cry = cry;
            self.rally = rally;
            self.printed_dr = Self::innate_rattle(kind);
        }
        (self.attack, self.health, self.flags) = self.base;
        self.max_health = self.health;
        self.killer = 0;
        self.lethal_order = 0;
        self.counter = 0;
        self.hats = 0;
        self.attached_aura = 0;
        self.magnetic_text = MagneticText::default();
        if self.has_gift(Gift::AllTribes) { self.tribes = 0; }
        self.active_gifts = 0;
        if self.kind == Cruiser {
            self.ship = 0;
            self.rally = false;
            self.double_cannon = false;
            self.dr = false;
            self.printed_dr = false;
            self.script = (None, None);
        }
        if matches!(self.kind, SpiritRaptor | SpellCopy | DiscardGrowth | SellBananas | SellDarkScout | SellScout) {
            self.script = (None, None);
        }
        if self.kind == RattleMimic {
            self.dr = false;
            self.printed_dr = false;
        }
        self.growth_applied = 0;
        self.gem_stats = (0, 0);
        self.layers = 0;
        self.full_reborn = false;
        self.allied_killer = false;
        self.stored = 0;
        self.dr = self.printed_dr;
        self.extra = 0;
        self
    }
}
#[derive(Clone, Copy)]
pub(super) struct Rattle {
    cunning: bool,
    stored: u16,
    kind: Effect,
    gold: bool,
    script: (Option<i32>, Option<i32>),
}
// The two creation pools are independent of the lobby tribes. Printed stats and
// tiers come from the client DBF. Keep both lists sorted by tier for partition_point.
#[derive(Clone, Copy, Default, PartialEq, Eq)]
enum PartCry {
    #[default] None, Veteran, Swap, BoneHelper, ShatteredSun, Skeletons, Embalm, Banshee, Neighbors, Mummy, Ritual,
}
type CreationBody = (&'static str, i32, i32, i32, u32);
// Bob's Buddy 1.112.1 used the mummy as a body. Accept that logged
// configuration without giving the current component a second random slot.
const LEGACY_MUMMY: CreationBody = ("BG30_850", 5, 1, 2, 0);
const LEGACY_WINTERGHOUL: CreationBody = ("BG34_694", 5, 3, 5, 0);
const BODIES: &[CreationBody] = &[
    ("BG26_RLK_833", 0, 2, 1, 0), ("BG28_300", 1, 1, 1, 0),
    ("BG26_RLK_117", 5, 5, 1, 0), ("BG_ICC_099", 5, 6, 1, 0),
    ("BG_RLK_957", 2, 1, 1, 0), ("BG26_RLK_824", 1, 2, 1, 0),
    ("BG26_GIL_513", 1, 1, 1, 0), ("BG26_tt_004", 3, 3, 2, 0),
    ("BG_GIL_681", 3, 4, 2, 0),
    ("BG33_115", 3, 2, 2, 16), ("BG34_697", 2, 5, 2, 0),
    ("BG26_LOOT_534", 2, 2, 3, 0), ("BG25_010", 2, 1, 3, 0),
    ("BG25_005", 2, 3, 3, 0), ("BG25_003", 6, 1, 3, 0),
    ("BG33_113", 4, 2, 4, 0), ("BG26_361", 2, 7, 4, 32),
    ("BG28_306", 3, 1, 4, 16), ("BG_LOE_012", 5, 4, 4, 0),
    ("BG33_111", 6, 3, 5, 0), ("BG32_324", 2, 7, 5, 0),
    ("BG_GIL_655", 2, 7, 5, 0), ("BG25_014", 4, 5, 5, 0),
    ("BG28_304", 6, 4, 5, 16), ("BG25_009", 8, 1, 5, 16),
    ("BG34_694", 5, 3, 5, 0),
    ("BG26_ICC_065", 5, 5, 6, 0), ("BG26_ICC_027", 6, 5, 6, 0),
];
const PARTS: &[(i32, i32, i32, i32, u32, PartCry)] = &[
    (99576, 2, 1, 1, 0, PartCry::Veteran), (98735, 2, 2, 1, 0, PartCry::Swap),
    (95246, 2, 1, 1, 17, PartCry::None), (99120, 1, 2, 1, 0, PartCry::BoneHelper),
    (99578, 2, 1, 1, 0, PartCry::ShatteredSun), (99159, 1, 5, 2, 0, PartCry::None),
    (113913, 5, 1, 2, 0, PartCry::Mummy), (134593, 3, 3, 2, 0, PartCry::Ritual),
    (99577, 3, 2, 2, 16, PartCry::None), (99524, 2, 5, 3, 17, PartCry::None),
    (99201, 2, 4, 3, 0, PartCry::Skeletons), (99160, 2, 2, 3, 128, PartCry::None),
    (99161, 5, 4, 3, 0, PartCry::Neighbors), (99121, 3, 4, 4, 0, PartCry::Embalm),
    (95253, 2, 7, 4, 0, PartCry::Banshee), (99162, 5, 1, 4, 128, PartCry::None),
    (103579, 7, 5, 5, 128, PartCry::None), (102938, 11, 11, 5, 0, PartCry::None),
    (98867, 9, 9, 6, 18, PartCry::None), (99527, 2, 5, 6, 64, PartCry::None),
    (99163, 4, 2, 6, 144, PartCry::None),
];
pub(super) fn construct_tier(body: &str, part: i32) -> i32 {
    observed_construct(body, part).map_or(0, |unit| unit.tier)
}
fn observed_construct(body: &str, part: i32) -> Option<Unit> {
    let template = BODIES.iter().chain([&LEGACY_MUMMY, &LEGACY_WINTERGHOUL]).find(|b| b.0 == body)?;
    if body == LEGACY_MUMMY.0 && matches!(part, 113913 | 134593) { return None; }
    let component = PARTS.iter().position(|p| p.0 == part)?;
    Some(construct_from(*template, component))
}
fn random_construct(tier: i32, rng: &mut Rng) -> Option<Unit> {
    let bodies: Vec<CreationBody> = BODIES.iter().copied()
        .map(|b| if b.0 == "BG34_694" { LEGACY_MUMMY } else { b })
        .filter(|b| b.3 <= tier).collect();
    // 113913 and 134593 are retained only for old observed snapshots. They
    // are not in Bob's Buddy's current component pool.
    let parts: Vec<usize> = PARTS.iter().enumerate()
        .filter(|(_, p)| p.3 <= tier && !matches!(p.0, 113913 | 134593))
        .map(|(i, _)| i).collect();
    if bodies.is_empty() || parts.is_empty() { return None; }
    Some(construct_from(bodies[rng.next(bodies.len())], parts[rng.next(parts.len())]))
}
fn construct(body: usize, part: usize) -> Unit {
    construct_from(BODIES[body], part)
}
fn construct_from((id, a, h, tier, flags): CreationBody, part: usize) -> Unit {
    let (_, b, g, part_tier, extra, part_cry) = PARTS[part];
    let kind = effect(id);
    let dr = Unit::innate_rattle(kind);
    let tribes = match id {
        "BG_GIL_681" => ALL, "BG26_361" => UNDEAD | 8, "BG26_ICC_027" => UNDEAD | DRAGON,
        _ => UNDEAD,
    };
    Unit {
        kind, card_key: Unit::printed_key(id),
        attack: a + b, health: h + g, max_health: h + g,
        base: (a + b, h + g, flags | extra), flags: flags | extra,
        tier: tier.max(part_tier), dr, printed_dr: dr, tribes, part_cry,
        cry: kind == MuseumMummy || part_cry != PartCry::None,
        rally: kind == CampShade,
        ..Default::default()
    }
}
#[derive(Clone, Copy)]
// Stable bit positions in ResultData.missing_pools; append only.
#[repr(u8)]
enum Pool {
    Rattle,
    Serpent,
    Undead,
    Cry,
    Magnetic,
    Demon,
    Dragon,
    Beast,
    Element,
    Mech,
    Pirate,
    Murloc,
    Aberration,
    One,
    Three,
    Five,
    Six,
    Seven,
    Shop,
    Protoss,
    EffigyCost,
    RageTier,
    Zerg,
    OwnBuddy,
    PartnerBuddy,
    MinorWarp,
    TavernSpell,
    CostlySpell,
    DarkGift,
    LoadedShot,
    SpellEffect,
    BattlecryHistory,
    BattlecryEffect,
    CopiedRattle,
    HiddenReward,
    QuestProgress,
    PartnerState,
    GiftHistory,
    TavernSnapshot,
    RelayHand,
    RelayCoin,
    RelayMinion,
    RelayGem,
    RelaySpell,
    PartnerBoard,
    OrcProgress,
}
// Later bits describe missing information only. They are not candidate arrays.
pub(super) const POOL_COUNT: usize = Pool::LoadedShot as usize + 1;
pub(super) fn load_shot(pools: &mut [Vec<Unit>; POOL_COUNT], card: Unit) {
    pools[Pool::LoadedShot as usize].push(card);
}
// Compile once per snapshot. No card text parsing or tribe scans inside a trial.
pub(super) fn compile_pools(shop: &[Minion]) -> [Vec<Unit>; POOL_COUNT] {
    let mut pools: [Vec<Unit>; POOL_COUNT] = Default::default();
    // A repeated snapshot record must not give a card extra selection weight.
    // Named reward pools remain independent of shop membership.
    let mut seen = std::collections::HashSet::with_capacity(shop.len());
    for m in shop {
        if m.golden || m.silenced || printed_id(&m.card) != m.card {
            continue;
        }
        if !m.card.is_empty()
            && (m.health > 0 || matches!(m.reward_pool.as_deref(), Some("minor_spell" | "tavern_spell")))
            && (m.reward_pool.is_some() || (1..=7).contains(&m.tier))
            && !seen.insert((m.card.as_str(), m.reward_pool.as_deref(), m.tier))
        {
            continue;
        }
        if let Some(reward) = m.reward_pool.as_deref() {
            match reward {
                "own_buddy" | "partner_buddy" if m.health > 0 && m.card.ends_with("_Buddy") => {
                    let pool = if reward == "own_buddy" {
                        Pool::OwnBuddy
                    } else {
                        Pool::PartnerBuddy
                    };
                    pools[pool as usize].push(Unit::from_card(m));
                }
                "zerg"
                    if m.health > 0
                        && matches!(
                            m.card
                                .strip_prefix("BG31_HERO_811t")
                                .and_then(|n| n.parse::<u8>().ok()),
                            Some(2..=10)
                        ) =>
                {
                    pools[Pool::Zerg as usize].push(Unit::from_card(m))
                }
                "protoss" if m.health > 0 => pools[Pool::Protoss as usize].push(Unit::from_card(m)),
                "minor_minion" if m.tier == 3 && m.health > 0 => {
                    pools[Pool::MinorWarp as usize].push(Unit::from_card(m))
                }
                "tavern_spell" if (1..=7).contains(&m.tier) && !m.card.is_empty() => {
                    let spell = Unit::from_card(m);
                    pools[Pool::TavernSpell as usize].push(spell);
                    if spell.mana_cost.is_some_and(|cost| cost >= 3) {
                        pools[Pool::CostlySpell as usize].push(spell);
                    }
                }
                "minor_spell" if m.tier == 3 => {
                    pools[Pool::MinorWarp as usize].push(Unit::default())
                }
                _ => {}
            }
            continue;
        }
        if !(1..=7).contains(&m.tier) || m.health <= 0 {
            continue;
        }
        let mut u = Unit::from_card(m);
        u.gift_options = Gift::candidates(m.dark_gifts.as_deref().unwrap_or_default());
        if m.tier == 7 {
            pools[Pool::Seven as usize].push(u);
            continue;
        }
        for (pool, eligible) in [
            (Pool::Shop, true),
            (Pool::Rattle, u.dr),
            (Pool::Serpent, u.dr && u.kind != RandomDr),
            (Pool::Cry, u.cry),
            (Pool::Undead, u.is(UNDEAD)),
            (Pool::Magnetic, m.magnetic && u.is(MECH)),
            (Pool::Mech, u.is(MECH)),
            (Pool::Demon, u.is(4)),
            (Pool::Dragon, u.is(DRAGON)),
            (Pool::Beast, u.is(BEAST)),
            (Pool::Element, u.is(ELEMENTAL)),
            (Pool::Pirate, u.is(128)),
            (Pool::Murloc, u.is(8)),
            (Pool::Aberration, u.is(ABERRATION)),
            (Pool::One, u.tier == 1),
            (Pool::Three, u.tier == 3),
            (Pool::Five, u.tier == 5),
            (Pool::Six, u.tier == 6),
        ] {
            if eligible {
                pools[pool as usize].push(u);
            }
        }
    }
    pools
}
#[derive(Clone, Copy)]
enum ShopGroup {
    All,
    Elementals,
    LowTier,
}
impl ShopGroup {
    fn accepts(self, card: Unit) -> bool {
        match self {
            Self::All => true,
            Self::Elementals => card.is(ELEMENTAL),
            Self::LowTier => card.tier <= 3,
        }
    }
}
const SHOP_GROUPS: [ShopGroup; 3] = [ShopGroup::All, ShopGroup::Elementals, ShopGroup::LowTier];
#[derive(Clone, Copy)]
enum Delivery { Minion(Unit), Coin, Spell, Gem, Unknown }
#[derive(Clone, Copy)]
enum WaitingEvent { Card(usize), Feast(usize,i32,i32), Deity(i32), ScribeDeath }
#[derive(Default)]
struct Team<'h> {
    trace_side: u8,
    waiting_events: Vec<WaitingEvent>,
    available_tribes: u32,
    spell_stats: Option<&'h SpellStats>,
    devour_claws: u8,
    fodder_shields: u8,
    fodder: [u8; 3],
    missing_pools: u64,
    damage_sequence: u32,
    knights_lost: i32,
    // Only the entity awakened by the sigil can return to it. Store sigil stats
    // separately from damage and ordinary combat-only buffs on the living body.
    awake_nzoth: Option<(u32, i32, i32)>,
    traps: Traps,
    revival: Option<(Unit, usize)>,
    fermented: Vec<Unit>,
    fang_active: bool,
    elementals_played: i32,
    tavern: &'h [Unit],
    tavern_hidden: bool,
    modified_offers: Option<Vec<Unit>>,
    shop_growth: [(i32, i32); 3],
    tribe_growth: Vec<(u32, i32, i32)>,
    refresh_buffs: Vec<(i32, i32)>,
    eaten: u8,
    history: &'h [Unit],
    history_unknown: bool,
    random_spells: &'h [i32],
    partner: &'h [Unit],
    partner_known: bool,
    partner_at_entry: bool,
    partner_pending: bool,
    partner_free_slots: Option<u8>,
    partner_sales: u8,
    gift_history: [Option<i32>; 4],
    gift_events: [i32; 4],
    gifts: Gifts,
    deliveries: Vec<Delivery>,
    gift_seed: u64,
    sleeping: Vec<(Unit, usize, u8)>,
    pending_tentacle: Option<i32>,
    hand: &'h [Unit],
    slots: &'h [i32],
    consumed: u32,
    adjusted_slots: Option<Vec<i32>>,
    chest_discount: u8,
    partial_chest: i32,
    replay_chest_scout: bool,
    pending_scouts: u32,
    hand_incomplete: bool,
    generated_slots: Vec<i32>,
    changed_hand: Vec<Unit>,
    discard_count: i32,
    ooze_step: i32,
    pitchers: [i32; 2],
    pools: [&'h [Unit]; POOL_COUNT],
    reserves: Vec<(u32, usize)>,
    spent: u32,
    gem_seed: u64,
    gems: (i32, i32),
    spells: (i32, i32),
    casts_since_snapshot: i32,
    prepared: &'h [Vec<Rattle>],
    ships: &'h [ShipUpgrades],
    relay_ships: Vec<&'h ShipUpgrades>,
    inherited: Vec<Vec<Rattle>>,
    magnetic_bonuses: Vec<Vec<MagneticBonus>>,
    trigger_depth: u8,
    // Active rattles append at their own gap. Earlier reborns keep priority
    // over a later death that summons into the same gap.
    rattle_gaps: [u8; 12],
    reborn_gaps: [u8; BOARD],
    pending_reborns: usize,
    exhausted: bool,
    b: [Unit; BOARD],
    n: usize,
    tier: i32,
    serial: u32,
    flank_attacked: bool,
    last_regular_attacker: u32,
    beast: (i32, i32),
    hand_beast: (i32, i32),
    opening_undead: i32,
    opening_beast: (i32, i32),
    shot_ready: bool,
    // Net change relative to opening health + armor; armor gains can make this negative.
    hero_loss: i32,
    armor: Option<i32>,
    pain_points: i32,
    scribe_deaths: i32,
    scribe_history_known: bool,
    undead: i32,
    automatons: i32,
    mechs: usize,
    first_mechs: [Unit; 4],
    aberrations: usize,
    first_aberrations: [Unit; 4],
    // A combat-start victim can be consumed only once. Keep copies out of Unit itself.
    stored: Vec<[Unit; 2]>,
}
impl<'h> Team<'h> {
    fn new(units: &[Unit], tier: i32) -> Self {
        let mut t = Self {
            tier,
            n: units.len(),
            serial: units.len() as u32,
            ..Default::default()
        };
        t.b[..t.n].copy_from_slice(units);
        // A full opening board has already received the recruitment reward.
        for v in &mut t.b[..t.n] {
            if (v.kind == BoardQuest && (t.n == BOARD || v.script.0 == Some(0)))
                || (v.kind == ShieldQuest
                    && (v.script.1 == Some(1) || v.attack >= v.shield_target()))
            {
                v.counter = 1;
            }
        }
        for i in 0..t.n {
            if t.b[i].kind == KeywordBoarCry && t.b[i].script.0.is_some_and(|n| n > 0) {
                t.b[i].keyword_baseline = Some(t.bonus_count() as u8);
            }
            t.b[i].id = i as u32 + 1;
            let v = t.b[i];
            if v.kind == Nzoth && t.awake_nzoth.is_none() {
                t.awake_nzoth = Some((v.id, v.attack, v.max_health));
            }
        }
        t
    }
    fn resume_anklet(&mut self, c: Counters) {
        // The survivor snapshot already includes the aura; only fresh summons need it again.
        if let (Some(a), Some(h)) = (c.fang_attack, c.fang_health) {
            if a > 0 && h > 0 {
                self.beast.0 = self.beast.0.saturating_add(a);
                self.beast.1 = self.beast.1.saturating_add(h);
                self.fang_active = true;
            }
        }
    }
    fn counters(&mut self, c: Counters) {
        self.available_tribes = c.available_tribes & (ALL - 1);
        self.tavern_hidden = c.tavern_hidden;
        self.partner_pending = c.partner_pending;
        self.partner_at_entry = c.partner_at_entry;
        self.partner_free_slots = c.partner_free_slots.filter(|&n| n <= 10);
        self.gift_history = c.gift_history.unwrap_or_default().map(|v| v.filter(|&n| n >= 0));
        self.devour_claws = c.devour_claws;
        self.fodder_shields = c.fodder_shields;
        self.fodder = c.fodder.unwrap_or_default().map(|n| n.clamp(0, BOARD as i32) as u8);
        for (group, stats) in [(ShopGroup::All, c.shop_buff), (ShopGroup::Elementals, c.elemental_shop_buff)] {
            let [a, h] = stats.unwrap_or_default();
            self.shop_growth[group as usize] = (a.max(0), h.max(0));
        }
        self.ooze_step = c.ooze_step.unwrap_or(1).max(1);
        self.elementals_played = c.elementals_played.unwrap_or(0).max(0);
        self.gems = (c.gem_attack.unwrap_or(0), c.gem_health.unwrap_or(0));
        // Logged counters already include live auras. Infer them only for missing fields.
        let bonus = self.live().iter().map(|v| v.spell_aura()).sum::<i32>();
        self.spells = (
            c.spell_attack.unwrap_or(bonus),
            c.spell_health.unwrap_or(bonus),
        );
        self.undead = c.undead_attack;
        self.opening_undead = self.undead;
        let [ba, bh] = c.beast_buff.unwrap_or_default();
        self.opening_beast = (ba.max(0), bh.max(0));
        self.beast = self.opening_beast;
        self.hand_beast = self.opening_beast;
        self.shot_ready = c.shot_ready;
        // Opening stats already include the player's lifetime aura. Record its
        // baseline so exact copies, upgrades and later summons apply only deltas.
        self.armor = c.armor.filter(|&n| n >= 0);
        self.discard_count = c.discard_count.unwrap_or(0).max(0);
        self.knights_lost = c.knights_lost.unwrap_or(0).max(0);
        self.scribe_history_known = c.scribes_lost.is_some();
        self.scribe_deaths = c.scribes_lost.unwrap_or(0).max(0);
        for v in &mut self.b[..self.n] {
            if v.kind == DiscardDuke { v.growth_applied = self.discard_count; }
            if v.kind == EternalKnight { v.growth_applied = self.knights_lost; }
            if v.kind == Scribe { v.growth_applied = self.scribe_deaths; }
        }
        self.automatons = c
            .automatons
            .unwrap_or(0)
            .max(self.live().iter().filter(|u| u.kind == Automaton).count() as i32);
    }
    // Combat-only self damage: a rewind cancels the loss once, not the damage event.
    // The end-of-combat attack bypasses these listeners and is capped separately.
    fn hurt_hero(&mut self, amount: i32) {
        if amount <= 0 || self.traps.immune {
            return;
        }
        if self.traps.final_hit(self.hero_loss, amount) == 0 {
            self.traps.immune = true;
            return;
        }
        let mut rewound = false;
        self.pain_points = self.pain_points.saturating_add(amount);
        for i in 0..self.n {
            let w = self.b[i];
            if w.health <= 0 {
                continue;
            }
            let k = w.mult();
            match w.kind {
                SoulRewinder => {
                    rewound = true;
                    self.gain(i, 0, w.script.1.filter(|&n| n > 0).unwrap_or(2 * k));
                }
                DiscountRewinder => rewound = true,
                ShopRewinder => {
                    rewound = true;
                    let (a, h) = w.scaled(1, 1);
                    self.grow_shop(ShopGroup::All, a, h);
                }
                DemonRewinder => {
                    rewound = true;
                    self.buff(0, w.script.1.filter(|&n| n > 0).unwrap_or(k), |u| {
                        u.is(DEMON)
                    });
                }
                BuddyRewinder => {
                    rewound = true;
                    let n = amount.saturating_mul(k);
                    self.gain(i, n, n);
                }
                Tichondrius => self.buff(
                    w.script.0.filter(|&n| n > 0).unwrap_or(2 * k),
                    w.script.1.filter(|&n| n > 0).unwrap_or(2 * k),
                    |u| u.is(DEMON),
                ),
                PainCollector => {
                    self.b[i].growth_applied = self.pain_points;
                    let (a, h) = w.growth_stats(amount);
                    self.gain(i, a, h);
                }
                _ => {}
            }
        }
        if !rewound {
            self.hero_loss = self.hero_loss.saturating_add(amount);
            self.armor = self.armor.map(|n| n.saturating_sub(amount).max(0));
        }
        for i in 0..self.held().len() {
            let v = self.held()[i];
            if v.kind == PainCollector && self.spent & (1 << i) == 0 {
                let (a, h) = v.growth_stats(amount);
                self.mark_hand_growth(i, self.pain_points);
                self.gain_hand(i, a, h, 0);
            }
        }
    }
    // Echoing Roar grants an end-of-turn effect. Only the cast and its listeners
    // matter in this fight. A repeated targeted cast keeps the same entity.
    fn echo_roar(&mut self, target: u32, rng: &mut Rng) {
        self.targeted_spell(104440, target, rng);
    }
    fn spell_base(&self, id: i32, fallback: [i32; 2]) -> [i32; 2] {
        self.spell_stats.and_then(|stats| stats.get(&id)).copied()
            .filter(|pair| pair.iter().all(|v| (0..=1000).contains(v)))
            .unwrap_or(fallback)
    }
    fn spell_buff(&self, id: i32, fallback: [i32; 2]) -> (i32, i32) {
        // Even a printed +0/+N or +N/+0 receives both components of the aura.
        let [a, h] = self.spell_base(id, fallback);
        (a + self.spells.0, h + self.spells.1)
    }
    fn targeted_spell(&mut self, spell: i32, target: u32, rng: &mut Rng) {
        let casts = self
            .live()
            .iter()
            .filter(|u| u.health > 0 && u.kind == RepeatTarget)
            .map(|u| 1 + u.mult())
            .max()
            .unwrap_or(1);
        for _ in 0..casts {
            let reflected = self
                .live()
                .iter()
                .filter(|u| u.kind == ReflectSpell && u.health > 0)
                .map(|u| u.mult())
                .sum::<i32>();
            self.targeted_once(spell, target, rng);
            // Resolve the original cast first. A sale or transfer removes its
            // target, and a golden reflection must keep the same living neighbor.
            if reflected == 0 { continue; }
            let left = self.pos(target).and_then(|i| self.live()[..i].iter().rev()
                .find(|v| v.health > 0).map(|v| v.id));
            if let Some(other) = left {
                for _ in 0..reflected {
                    self.targeted_once(spell, other, rng);
                }
            }
        }
    }
    fn evolve_target(&mut self, i: usize, rng: &mut Rng) {
        let old = self.b[i];
        if !(1..=6).contains(&old.tier) {
            return;
        }
        let pool = if old.tier == 6 {
            Pool::Seven
        } else {
            Pool::Shop
        };
        let Some(mut next) = self.roll(pool, rng, |v| v.tier == old.tier + 1) else { return };
        next.attack = old.attack;
        next.health = old.health;
        next.max_health = old.health;
        self.reserves.retain(|&(id, _)| id != old.id);
        self.replace_body(i, next);
    }
    fn targeted_once(&mut self, spell: i32, target: u32, rng: &mut Rng) {
        let Some(i) = self.pos(target) else { return };
        let dst = self.b[i];
        let (a, h) = self.spells;
        // A spell that reads the shop or casts children must expose its own
        // cast triggers first. Reject invalid reflections before counting them.
        let early_cast = match spell {
            130311 if !dst.is(ELEMENTAL) => return,
            132903 | 110407 if !dst.is(DEMON) => return,
            130311 | 132903 | 110407 | 136070 => true,
            _ => false,
        };
        if early_cast { self.begin_cast(); }
        match spell {
            120900 => {
                let [x, y] = self.spell_base(120900, [1, 1]);
                for _ in 0..if dst.is(NAGA) { 4 } else { 2 } {
                    self.gain(i, x + a, y + h);
                }
            }
            130311 => {
                // Copy stats without removing the offer or triggering devour listeners.
                let mut best = None::<Unit>;
                let mut ties = 0;
                for (slot, &v) in self.modified_offers.as_deref().unwrap_or(self.tavern).iter().enumerate() {
                    if self.eaten & (1 << slot) != 0 || best.is_some_and(|b| b.health > v.health) {
                        continue;
                    }
                    if best.is_none_or(|b| b.health < v.health) { ties = 0; }
                    ties += 1;
                    if ties == 1 || rng.next(ties) == 0 { best = Some(v); }
                }
                if let Some(v) = best {
                    self.gain(i, v.attack / 2 + v.attack % 2 + a, v.health / 2 + v.health % 2 + h);
                }
            }
            100911 if dst.tribes != 0 => self.refresh_shop(dst.tribes, rng),
            100911 => return,
            136070 => {
                if self.random_spells.is_empty() {
                    self.missing(Pool::TavernSpell);
                } else {
                    for _ in 0..2 {
                        let next = self.random_spells[rng.next(self.random_spells.len())];
                        if next != 136070 {
                            self.cast_preferred(next, Some(target), rng);
                        }
                    }
                }
            }
            117585 => {
                let (x, y) = self.spell_buff(spell, [6, 6]);
                for _ in 0..2 {
                    self.gain(i, x, y);
                }
            }
            100899 => {
                let sold = self.sell(i, rng);
                if let Some(j) = self.pick(rng, |_| true) {
                    self.gain(j, sold.attack, sold.health);
                }
            }
            113901 if (1..=6).contains(&dst.tier) => self.evolve_target(i, rng),
            113901 => return,
            119471 if !dst.gold => {
                let passed = self.leave_play(i);
                self.pass_minion(passed);
            }
            119471 => return,
            110642 => {
                self.gems_on(i, 3, 0);
                self.steal_gems(i);
            }
            104601 => {
                self.b[i].gem_stats = (0, 0);
                let [attack, health] = self.spell_base(spell, [20, 20]);
                self.b[i].attack = attack;
                self.b[i].health = health;
                self.b[i].max_health = health;
            }
            130312 if dst.tribes != 0 => {
                let [x, y] = self.spell_base(130312, [3, 3]);
                self.tribe_growth.push((dst.tribes, x + a, y + h));
                self.buff_offers(x + a, y + h, |v| v.shares_tribe(dst.tribes));
            }
            130312 => return,
            120940 => {
                let (x, y) = self.spell_buff(spell, [1, 1]);
                for _ in 0..=self.bonus_count() {
                    self.gain(i, x, y);
                }
            }
            132903 | 110407 => {
                let inherit = spell == 132903;
                for _ in 0..if inherit { 2 } else { 3 } {
                    if !self.devour(i, 1, inherit, rng) {
                        break;
                    }
                }
            }
            105664 => {
                if dst.tribes == 0 {
                    return;
                }
                if self.room_for_reward() {
                    let card = self.roll(Pool::Shop, rng, |v| v.shares_tribe(dst.tribes));
                    if card.is_some() || self.pools[Pool::Shop as usize].is_empty() {
                        self.add_slots(1, card, -9, rng);
                    }
                }
            }
            103791 | 100596 | 105752 | 133369 | 133711 | 104445 | 105667 => {
                let base = match spell {
                    103791 => [0, 3],
                    100596 => [4, 0],
                    105752 => [2, 2],
                    133369 => [2, 3],
                    133711 => [4, 8],
                    104445 => [7, 7],
                    _ => [1, 2],
                };
                let (x, y) = self.spell_buff(spell, base);
                self.gain(i, x, y);
                if spell == 105667 && has(dst.flags, Keyword::Taunt) {
                    self.b[i].flags &= !(Keyword::Taunt as u32);
                } else if matches!(spell, 103791 | 104445 | 105667) {
                    self.grant(i, Keyword::Taunt as u32);
                }
            }
            103796 => self.grant(i, 2),
            135222..=135225 => {
                let (n, f) = match spell {
                    135223 => (3, 1),
                    135224 => (4, 16),
                    135225 => (5, 4),
                    _ => (6, 2),
                };
                let (x, y) = self.spell_buff(spell, [n, n]);
                self.gain(i, x, y);
                if dst.is(ELEMENTAL) {
                    self.grant(i, f);
                }
            }
            135260 if dst.is(UNDEAD) => self.attach(
                i,
                &[Rattle {
                    cunning: false,
                    kind: RitualSkeleton,
                    gold: false,
                    stored: 0,
                    script: (None, None),
                }],
            ),
            135260 => return,
            131218 => {
                let (x, y) = self.spell_buff(spell, [2, 2]);
                self.gain(i, x, y);
                self.buff(x, y, |u| u.is(8));
            }
            104472 => {
                let (x, y) = self.spell_buff(spell, [2, 2]);
                self.buff(x, y, |u| u.shares_tribe(dst.tribes));
            }
            100601 if dst.tier <= 4 && dst.can_upgrade() => self.upgrade_body(i),
            100601 => return,
            _ => {}
        }
        if dst.kind == ShopInterferer {
            let (a, h) = dst.scaled(1, 2);
            self.grow_shop(ShopGroup::All, a, h);
        }
        if !early_cast { self.begin_cast(); }
        self.finish_cast(rng);
        if dst.is(8) {
            for j in 0..self.n {
                let w = self.b[j];
                if w.kind != Tidecaller || w.health <= 0 {
                    continue;
                }
                let (attack, health) = w.scaled(3, 4);
                self.buff(attack, health, |u| u.is(8));
                for h in 0..self.held().len() {
                    if self.spent & (1 << h) == 0 && self.held()[h].is(8) {
                        self.gain_hand(h, attack, health, 0);
                    }
                }
            }
        }
        let Some(i) = self.pos(target) else { return };
        if self.b[i].kind != dst.kind {
            return;
        }
        let k = dst.mult();
        match dst.kind {
            WitchQuest if self.b[i].mission(8, 1) => {
                let (a, h) = dst.mission_reward(2, 3);
                self.gems.0 = self.gems.0.saturating_add(a);
                self.gems.1 = self.gems.1.saturating_add(h);
            }
            OwlSpell => {
                let (a, h) = dst.scaled(3, 3);
                self.grow_all_beasts(a, h)
            }
            OozeSpell if self.b[i].use_charge(2) => {
                self.add_oozes(k, rng);
            }
            BoneSpell if self.b[i].use_charge(3) => {
                let sk = Unit {
                    card_key: Unit::printed_key("BG_ICC_026t"),
                    attack: 1,
                    health: 1,
                    max_health: 1,
                    base: (1, 1, 0),
                    tier: 1,
                    tribes: UNDEAD,
                    attacked: dst.attacked,
                    ..Default::default()
                };
                for n in 0..k {
                    self.summon(i + 1 + n as usize, sk, true, rng);
                }
            }
            _ => {}
        }
        for _ in
            0..(dst.magnetic_text.sanctuary as i32 + k * i32::from(dst.kind == ShieldSpellcast))
        {
            self.student_spell(122899, rng);
        }
        for _ in 0..(dst.magnetic_text.tea as i32 + k * i32::from(dst.kind == TeaAmalgam)) {
            self.student_spell(105271, rng);
        }
    }
    fn queue_fodder(&mut self, count: i32, rolls: usize) {
        for slot in self.fodder.iter_mut().take(rolls) {
            *slot = (i32::from(*slot) + count).min(BOARD as i32) as u8;
        }
    }
    fn apply_shop_growth(&self, v: &mut Unit) {
        for group in SHOP_GROUPS {
            if group.accepts(*v) {
                let (a, h) = self.shop_growth[group as usize];
                v.buff(a, h);
            }
        }
        for &(tribes, a, h) in &self.tribe_growth {
            if v.shares_tribe(tribes) { v.buff(a, h); }
        }
    }
    fn feed_on_refresh(&mut self, rng: &mut Rng) {
        // BG35_150pe holds the quantities for the next three rolls, not a duration.
        let [now, second, third] = self.fodder;
        self.fodder = [second, third, 0];
        if now == 0 { return; }
        let mut meal = Unit { attack: 2, health: 2, max_health: 2, tier: 1, tribes: DEMON,
            card_key: Unit::printed_key("BG35_150t"), ..Default::default() };
        self.apply_shop_growth(&mut meal);
        for _ in 0..now {
            let Some(j) = self.pick(rng, |u| u.is(DEMON)) else { break };
            // Fodder fills its own vacancy. It does not consume an ordinary offer.
            self.eat_meal(j, meal, 1, false);
        }
    }
    fn refresh_shop(&mut self, tribes: u32, rng: &mut Rng) {
        self.refresh_offers(tribes, self.tavern.len().min(BOARD), rng);
    }
    fn refresh_offers(&mut self, tribes: u32, slots: usize, rng: &mut Rng) {
        // The old offers are invalid even if the new row is hidden. Keep bounty
        // spells out of the minion row used by devour and theft effects.
        self.feed_on_refresh(rng);
        let tier = self.tier;
        let candidates = self.pools[Pool::Shop as usize].iter().filter(|v| {
            v.tier <= tier
                && (tribes == 0 || v.is(tribes) || tribes & ALL != 0 && v.tribes != 0)
        });
        let count = candidates.clone().count();
        let replace_through = self.live().iter()
            .filter(|v| v.kind == BountyOffers && v.health > 0)
            .map(|v| 1 + v.mult()).max().unwrap_or(0);
        let mut row = Vec::with_capacity(slots);
        if count == 0 && slots > 0 {
            self.missing(Pool::Shop);
        }
        if count > 0 {
            for _ in 0..slots {
                if let Some(mut v) = candidates.clone().nth(rng.next(count)).copied() {
                    // A replaced offer becomes a bounty, not a reroll of the same slot.
                    if replace_through > 0 && v.tier <= replace_through { continue; }
                    self.apply_shop_growth(&mut v);
                    row.push(v);
                }
            }
        }
        self.finish_refresh(row, rng);
    }
    fn finish_refresh(&mut self, mut row: Vec<Unit>, rng: &mut Rng) {
        if !row.is_empty() {
            for &(x, y) in &self.refresh_buffs {
                let i = rng.next(row.len());
                row[i].buff(x, y);
            }
        }
        self.modified_offers = Some(row);
        self.eaten = 0;
    }
    // A transformation consumes neither refresh timers nor previously emptied slots.
    // Resolve against the old row. Never let a replacement become another input.
    fn transform_offers(&mut self, fish: bool, levels: i32, rng: &mut Rng) {
        if self.tavern_hidden && self.tavern.is_empty() && self.modified_offers.is_none() { self.missing(Pool::TavernSnapshot); return; }
        let old = self.modified_offers.take().unwrap_or_else(|| self.tavern.to_vec());
        let mut row = Vec::with_capacity(old.len());
        for (slot, offer) in old.into_iter().enumerate() {
            if self.eaten & (1 << slot) != 0 { continue; }
            if !(1..=7).contains(&offer.tier) { self.missing(Pool::Shop); continue; }
            let tier = (offer.tier + levels).min(7);
            let pool = if tier == 7 { Pool::Seven } else if fish { Pool::Murloc } else { Pool::Shop };
            if let Some(mut card) = self.roll(pool, rng, |u| u.tier == tier && (!fish || u.is(8))) {
                self.apply_shop_growth(&mut card);
                row.push(card);
            }
        }
        self.modified_offers = Some(row);
        self.eaten = 0;
    }
    fn refresh_each_tier(&mut self, rng: &mut Rng) {
        self.feed_on_refresh(rng);
        let replace_through = self.live().iter().filter(|v| v.kind == BountyOffers && v.health > 0)
            .map(|v| 1 + v.mult()).max().unwrap_or(0);
        let mut row = Vec::with_capacity(BOARD);
        for tier in 1..=self.tier.min(7) {
            if tier <= replace_through { continue; }
            let pool = if tier == 7 { Pool::Seven } else { Pool::Shop };
            if let Some(mut card) = self.roll(pool, rng, |u| u.tier == tier) {
                self.apply_shop_growth(&mut card);
                row.push(card);
            }
        }
        self.finish_refresh(row, rng);
    }
    fn tavern_pick(&mut self, rng: &mut Rng) -> Option<(usize, Unit)> {
        if self.tavern_hidden && self.tavern.is_empty() && self.modified_offers.is_none() { self.missing(Pool::TavernSnapshot); return None; }
        let eligible = self
            .modified_offers
            .as_deref()
            .unwrap_or(self.tavern)
            .iter()
            .copied()
            .enumerate()
            .filter(|(i, _)| self.eaten & (1 << i) == 0);
        let n = eligible.clone().count();
        if n == 0 {
            None
        } else {
            eligible.into_iter().nth(rng.next(n))
        }
    }
    // Log deltas only: the opening row already includes any pre-combat growth.
    fn grow_shop(&mut self, group: ShopGroup, a: i32, h: i32) {
        let delta = &mut self.shop_growth[group as usize];
        delta.0 = delta.0.saturating_add(a);
        delta.1 = delta.1.saturating_add(h);
        self.buff_offers(a, h, |v| group.accepts(v));
    }
    // Copy only on the first mutation; never leak a roll's shop into other trials.
    fn buff_offers(&mut self, a: i32, h: i32, matches: impl Fn(Unit) -> bool) {
        if self.modified_offers.as_deref().unwrap_or(self.tavern).is_empty() {
            return;
        }
        let row = self
            .modified_offers
            .get_or_insert_with(|| self.tavern.to_vec());
        for (slot, card) in row.iter_mut().enumerate() {
            if self.eaten & (1 << slot) == 0 && matches(*card) {
                card.buff(a, h);
            }
        }
    }
    fn upgrade_offer(&mut self, rng: &mut Rng) {
        let row = self.modified_offers.get_or_insert_with(|| self.tavern.to_vec());
        let mut selected = None;
        let mut choices = 0;
        for (slot, card) in row.iter().enumerate() {
            if self.eaten & (1 << slot) == 0 && card.can_upgrade() {
                choices += 1;
                if rng.next(choices) == 0 { selected = Some(slot); }
            }
        }
        if let Some(slot) = selected { row[slot].upgrade(); }
    }
    fn take_offer(&mut self, rng: &mut Rng) -> Option<Unit> {
        let (slot, meal) = self.tavern_pick(rng)?;
        self.eaten |= 1 << slot;
        Some(meal)
    }
    fn devour(&mut self, j: usize, mult: i32, keywords: bool, rng: &mut Rng) -> bool {
        if j >= self.n || self.b[j].health <= 0 { return false; }
        let Some(meal) = self.take_offer(rng) else { return false };
        self.eat_meal(j, meal, mult, keywords);
        true
    }
    fn eat_meal(&mut self, j: usize, meal: Unit, mult: i32, keywords: bool) {
        self.gain(
            j,
            meal.attack.saturating_mul(mult),
            meal.health.saturating_mul(mult),
        );
        let claws = if self.b[j].is(DEMON) { self.devour_claws } else { 0 };
        if keywords || claws != 0 {
            self.grant(j, bonus_flags(meal.flags));
        }
        for _ in 0..claws { self.gain(j, 5, 5); }
        // The watcher sees the meal, not the eater's multiplier or trinket buffs.
        for q in 0..self.n {
            let w = self.b[q];
            if w.kind == DevourWatcher && w.health > 0 {
                self.gain(
                    q,
                    meal.attack.saturating_mul(w.mult()),
                    meal.health.saturating_mul(w.mult()),
                );
            }
        }
    }
    // Keep the logged script immutable: copies, reborns and replayed cries all
    // share the same opening baseline and see later casts exactly once.
    fn cast_scaled(&self, src: Unit, base: i32) -> (i32, i32) {
        let step = base * src.mult();
        let delta = step.saturating_mul(self.casts_since_snapshot);
        let value = |v: Option<i32>| v.filter(|&x| x > 0).unwrap_or(step).saturating_add(delta);
        (value(src.script.0), value(src.script.1))
    }
    fn spell_cast(&mut self, rng: &mut Rng) {
        self.begin_cast();
        self.finish_cast(rng);
    }
    fn begin_cast(&mut self) {
        self.gift_event(Gift::Spells);
        self.queue_fodder(i32::from(self.fodder_shields), 1);
        self.casts_since_snapshot = self.casts_since_snapshot.saturating_add(1);
        // Resolve "whenever cast" shop growth before any "after cast" devour.
        for i in 0..self.n {
            let v = self.b[i];
            if v.health <= 0 { continue; }
            if v.kind == DemonJudge {
                for _ in 0..v.mult() {
                    self.hurt_hero(1);
                    let (a, h) = v.amounts(1, 1);
                    self.buff(a, h, |u| u.is(DEMON));
                }
            }
            if v.kind == ShopAzerite {
                let (a, h) = v.amounts(3, 3);
                for _ in 0..v.mult() {
                    self.grow_shop(ShopGroup::Elementals, a, h);
                }
            }
        }
    }
    fn finish_cast(&mut self, rng: &mut Rng) {
        for i in 0..self.n {
            let v = self.b[i];
            if v.health <= 0 {
                continue;
            }
            match v.kind {
                Lion => {
                    // Update only live listeners, not a future summon or a copy in hand.
                    let k = v.mult();
                    let grow = |n: Option<i32>, base: i32| {
                        Some(n.filter(|&x| x > 0).unwrap_or(base * k).saturating_add(k))
                    };
                    self.b[i].script = (grow(v.script.0, 4), grow(v.script.1, 4));
                }
                FodderSpell => self.queue_fodder(2 * v.mult(), 1),
                TripleCopy if self.b[i].use_charge(3) => self.add_spells(v.mult(), rng),
                SpellCopy if v.counter == 0 && v.script.0 != Some(0) => {
                    self.b[i].counter = 1;
                    self.add_spells(v.mult(), rng);
                }
                BatGuard if !self.modified_offers.as_deref().unwrap_or(self.tavern).is_empty() => {
                    if let Some(j) = self.pick(rng, |u| u.id != v.id && u.is(DEMON)) {
                        self.devour(j, v.mult(), false, rng);
                    }
                }
                SellBananas => {
                    // A zero in a combat copy is a reset between cycles, not a completed one-shot quest.
                    if self.b[i].script.0.is_some_and(|n| n <= 0) {
                        self.b[i].script.0 = Some(2);
                    }
                    if self.b[i].advance(2, 1) {
                        self.b[i].script = (
                            Some(2),
                            Some(v.script.1.filter(|&n| n > 0).unwrap_or(v.mult()).saturating_add(v.mult())),
                        );
                    }
                }
                ShipUpgrade => {
                    if self.b[i].advance(2, 1) {
                        self.b[i].script.0 = Some(2);
                        self.add_spells(v.mult(), rng);
                    }
                }
                _ => {}
            }
            if v.kind == SpellAttack {
                for _ in 0..v.mult() {
                    let (a, _) = v.amounts(1, 0);
                    self.buff(a, 0, |_| true)
                }
            }
            if v.kind == SpellPirate {
                for _ in 0..v.mult() {
                    let (a, h) = v.amounts(3, 2);
                    self.buff(a, h, |u| u.is(128))
                }
            }
            if v.kind == SpellUndead {
                let (a, _) = v.scaled(3, 0);
                self.aura(UNDEAD, a, 0)
            }
            if v.kind == SpellTeam {
                let (a, h) = v.scaled(3, 3);
                self.buff(a, h, |_| true);
                for (god, _, _) in &mut self.sleeping {
                    god.buff(a, h);
                }
            }
        }
    }
    fn grant(&mut self, i: usize, flags: u32) {
        let before = self.b[i].flags;
        self.b[i].flags |= flags;
        if self.b[i].has_gift(Gift::Shield) && flags & 2 != 0 && before & 2 == 0 { self.b[i].layers = 2; }
        let gained = bonus_flags(self.b[i].flags) & !bonus_flags(before);
        if gained == 0 {
            return;
        }
        for j in 0..self.n {
            let w = self.b[j];
            if w.health <= 0 {
                continue;
            }
            let n = w.mult() * gained.count_ones() as i32;
            match w.kind {
                SurpriseQuest if self.b[j].mission(8, gained.count_ones() as i32) => {
                    let card = Unit {
                        card_key: Unit::printed_key("BG26_175"),
                        attack: 8,
                        health: 8,
                        max_health: 8,
                        flags: 2,
                        base: (8, 8, 2),
                        tier: 6,
                        tribes: ELEMENTAL,
                        ..Default::default()
                    };
                    let mut r = Rng(self.gem_seed.max(1));
                    self.add_cards(w.mult(), Some(card), &mut r);
                    self.gem_seed = r.0;
                }
                ElementGain | ElementTeam => {
                    let (a, h) = if w.kind == ElementGain { w.amounts(3, 4) } else { w.amounts(6, 6) };
                    for _ in 0..n {
                        if w.kind == ElementGain {
                            self.gain(j, a, h);
                        } else {
                            self.buff(a, h, |_| true);
                        }
                    }
                }
                KeywordGems => self.play_gems(2 * n, |v| v.id != w.id),
                _ => {}
            }
        }
    }
    fn machine(&mut self, at: usize, src: Unit, flags: u32, rng: &mut Rng) -> bool {
        let k = src.mult();
        let v = Unit {
            card_key: Unit::printed_key("BG_TTN_401"),
            kind: Automaton,
            attack: 3 * k,
            health: 4 * k,
            max_health: 4 * k,
            base: (3 * k, 4 * k, 0),
            tier: 2,
            tribes: MECH,
            gold: src.gold,
            attacked: src.attacked,
            ..Default::default()
        };
        if !self.summon(at, v, true, rng) {
            return false;
        }
        self.grant(at.min(self.n - 1), flags);
        true
    }
    fn steal_gems(&mut self, target: usize) {
        let neighbors = [
            (0..target).rev().find(|&i| self.b[i].health > 0),
            (target + 1..self.n).find(|&i| self.b[i].health > 0),
        ];
        for j in neighbors.into_iter().flatten() {
            let donor = &mut self.b[j];
            let (a, h) = std::mem::take(&mut donor.gem_stats);
            let a = a.min(donor.attack.max(0));
            let h = h.min((donor.max_health - 1).max(0));
            if a == 0 && h == 0 {
                continue;
            }
            donor.attack -= a;
            donor.max_health -= h;
            donor.health = donor.health.min(donor.max_health);
            // Move the enchantment, not a fresh play at today's gem strength.
            self.gain_gem_stats(target, a, h);
        }
    }
    fn gain_gem_stats(&mut self, i: usize, a: i32, h: i32) {
        let stats = &mut self.b[i].gem_stats;
        stats.0 = stats.0.saturating_add(a);
        stats.1 = stats.1.saturating_add(h);
        self.gain(i, a, h);
    }
    fn play_gems(&mut self, n: i32, filter: impl Fn(Unit) -> bool) {
        for i in 0..self.n {
            if self.b[i].health > 0 && filter(self.b[i]) {
                self.gems_on(i, n, 0);
            }
        }
    }
    // Each gem is a separate gain event. Allow another relay to receive gems,
    // but don't let a relay fire twice along the same chain.
    fn gems_on(&mut self, i: usize, n: i32, seen: u8) {
        for _ in 0..n {
            self.gain_gem_stats(
                i,
                self.gems.0.saturating_add(1),
                self.gems.1.saturating_add(1),
            );
            let src = self.b[i];
            for j in 0..self.n {
                let w = self.b[j];
                if w.kind == GemResilience && w.health > 0 && self.b[j].use_charge(3 * w.mult()) {
                    self.grant(i, Keyword::Resilient as u32);
                }
            }
            if src.kind == GemRelay && seen & (1 << i) == 0 {
                let mut r = Rng(self.gem_seed.max(1));
                let target = self.pick(&mut r, |v| v.id != src.id);
                self.gem_seed = r.0;
                if let Some(j) = target {
                    self.gems_on(j, src.mult(), seen | (1 << i));
                }
            }
        }
    }
    fn live(&self) -> &[Unit] {
        &self.b[..self.n]
    }
    fn pos(&self, id: u32) -> Option<usize> {
        self.live().iter().position(|u| u.id == id && u.health > 0)
    }
    fn ids(&self) -> [u32; BOARD] {
        std::array::from_fn(|i| if i < self.n { self.b[i].id } else { 0 })
    }
    fn pick(&self, rng: &mut Rng, f: impl Fn(Unit) -> bool) -> Option<usize> {
        let mut choices = [0; BOARD];
        let mut n = 0;
        for i in 0..self.n {
            if self.b[i].health > 0 && f(self.b[i]) {
                choices[n] = i;
                n += 1
            }
        }
        (n > 0).then(|| choices[rng.next(n)])
    }
    // Keep entity ids stable even when a listener summons in the middle of the board.
    fn sample_ids(&self, count: usize, rng: &mut Rng) -> [u32; BOARD] {
        let mut ids = [0; BOARD];
        let mut n = 0;
        for u in self.live().iter().filter(|u| u.health > 0) {
            ids[n] = u.id;
            n += 1;
        }
        for i in 0..count.min(n) {
            ids.swap(i, i + rng.next(n - i));
        }
        ids[count.min(n)..].fill(0);
        ids
    }
    fn ship_upgrades(&self, u: Unit) -> Option<&'h ShipUpgrades> {
        let i = u.ship.checked_sub(1)? as usize;
        self.ships.get(i).or_else(|| self.relay_ships.get(i.checked_sub(self.ships.len())?).copied())
    }
    fn highest(&self, rng: &mut Rng) -> Option<usize> {
        let h = self.live().iter().map(|u| u.health).max()?;
        self.pick(rng, |u| u.health == h)
    }
    // Applied stat deltas, not opening stats, cause gain listeners. Mirror forwards once to each deity.
    fn gain(&mut self, i: usize, a: i32, h: i32) {
        self.gain_from(i, a, h, 0)
    }
    // A listener can respond once per gain chain, even with two copies on the board.
    fn gain_from(&mut self, i: usize, a: i32, h: i32, visited: u8) {
        if self.b[i].health <= 0 {
            return;
        }
        let mut health = h;
        if a > 0 {
            for w in self.live() {
                if w.health > 0 {
                    let extra = match w.kind {
                        Smuggler => 3 * w.mult(),
                        AttackHealth => w.mult(),
                        _ => 0,
                    };
                    health = health.saturating_add(extra)
                }
            }
        }
        self.b[i].buff(a, health);
        let src = self.b[i];
        if a <= 0 && health <= 0 {
            return;
        }
        let seen = visited | (1 << i);
        if src.is(8) && !self.held().is_empty() {
            for j in 0..self.held().len() {
                let held = self.held()[j];
                if held.kind == HandMurloc && self.spent & (1 << j) == 0 {
                    self.gain_hand(j, 3 * held.mult(), 2 * held.mult(), seen);
                }
            }
        }
        if src.kind == ShieldQuest
            && src.counter == 0
            && src.script.1 != Some(1)
            && src.attack >= src.shield_target()
            && src.attack.saturating_sub(a) < src.shield_target()
        {
            self.b[i].counter = 1;
            self.b[i].script.1 = Some(1);
            self.grant(i, 2);
        }
        for j in 0..self.n {
            if seen & (1 << j) != 0 {
                continue;
            }
            let w = self.b[j];
            match w.kind {
                TitanKeeper if health > 0 && src.kind != TitanKeeper => {
                    self.gain_from(j, 0, health.saturating_mul(w.mult()), seen)
                }
                GainBuddy if src.kind != GainBuddy => self.gain_from(j, w.mult(), w.mult(), seen),
                AmalgamCopy if src.kind == Amalgam => self.gain_from(
                    j,
                    a.saturating_mul(w.mult()),
                    health.saturating_mul(w.mult()),
                    seen,
                ),
                _ => {}
            }
        }
        if src.kind == StatMirror && !src.deity {
            let k = src.mult();
            self.grow_sigil(a.saturating_mul(k), health.saturating_mul(k));
            for (v, _, _) in &mut self.sleeping {
                v.buff(a.saturating_mul(k), health.saturating_mul(k));
            }
            for j in 0..self.n {
                if self.b[j].deity {
                    if seen & (1 << j) == 0 {
                        self.gain_from(j, a.saturating_mul(k), health.saturating_mul(k), seen)
                    }
                }
            }
        }
    }
    fn grow_sigil(&mut self, a: i32, h: i32) {
        if let Some((_, attack, health)) = &mut self.awake_nzoth {
            *attack = attack.saturating_add(a);
            *health = health.saturating_add(h);
        }
    }
    fn buff_gods(&mut self, a: i32, h: i32, include: u32) {
        self.grow_sigil(a, h);
        for (v, _, _) in &mut self.sleeping {
            v.buff(a, h);
        }
        self.buff(a, h, |u| u.deity || u.id == include);
    }
    fn buff(&mut self, a: i32, h: i32, f: impl Fn(Unit) -> bool) {
        for i in 0..self.n {
            if f(self.b[i]) {
                self.gain(i, a, h)
            }
        }
    }
    fn grow_all_beasts(&mut self, a: i32, h: i32) {
        self.hand_beast.0 = self.hand_beast.0.saturating_add(a);
        self.hand_beast.1 = self.hand_beast.1.saturating_add(h);
        self.aura(BEAST, a, h);
    }
    fn aura(&mut self, t: u32, a: i32, h: i32) {
        if t == BEAST {
            self.beast.0 = self.beast.0.saturating_add(a);
            self.beast.1 = self.beast.1.saturating_add(h)
        } else {
            self.undead = self.undead.saturating_add(a)
        }
        self.buff(a, h, |u| u.is(t))
    }
    // Opening stats already include earlier deaths. Track only the delta since this snapshot.
    fn scribe_died(&mut self) {
        if self.partner_pending { self.waiting_events.push(WaitingEvent::ScribeDeath); }
        self.apply_scribe_death(true,true);
    }
    fn apply_scribe_death(&mut self, board:bool, hand:bool) {
        self.scribe_deaths = self.scribe_deaths.saturating_add(1);
        for i in 0..self.n {
            if board && self.b[i].kind == Scribe {
                self.b[i].growth_applied = self.scribe_deaths;
                let n = 4 * self.b[i].mult();
                self.gain(i, n, n);
            }
        }
        if !hand { return; }
        for j in 0..self.held().len() {
            let u = self.held()[j];
            if u.kind == Scribe && self.spent & (1 << j) == 0 {
                let n = 4 * u.mult();
                self.mark_hand_growth(j, self.scribe_deaths);
                self.gain_hand(j, n, n, 0);
            }
        }
    }
    fn summon(&mut self, at: usize, mut u: Unit, fresh: bool, rng: &mut Rng) -> bool {
        if self.n == BOARD {
            for i in 0..self.n {
                let w = self.b[i];
                if w.health <= 0 { continue; }
                match w.kind {
                    UndeadGrow if u.is(UNDEAD) => {
                        let (a, h) = w.scaled(3, 3);
                        self.gain(i, a.saturating_mul(3), h.saturating_mul(3));
                    }
                    Overflow => {
                        let (a, h) = w.scaled(3, 2);
                        self.buff(a, h, |_| true);
                    }
                    Tall => {
                        if let Some(j) = self.highest(rng) {
                            let (a, h) = w.scaled(12, 12);
                            self.gain(j, a, h)
                        }
                    }
                    _ => {}
                }
            }
            return false;
        }
        // A full rebirth keeps previous buffs but still observes its own death.
        if fresh || matches!(u.kind, EternalKnight | Scribe) { self.sync_growth(&mut u); }
        if fresh {
            if u.is(BEAST) {
                u.buff(self.beast.0, self.beast.1)
            }
            if u.is(UNDEAD) {
                u.buff(self.undead, 0)
            }
        }
        if u.kind == Automaton {
            // A summoned body excludes itself. Hand and attached copies see the new summon.
            for other in &mut self.b[..self.n] {
                if other.health <= 0 { continue; }
                let stacks = i32::from(other.magnetic_text.automatons)
                    + if other.kind == Automaton { other.mult() } else { 0 };
                if stacks > 0 { other.buff(4 * stacks, 2 * stacks); }
            }
            // On-board upgrades use the team counter minus self, not the hand watermark.
            u.growth_applied = 0;
            self.automatons = self.automatons.saturating_add(1);
            for i in 0..self.held().len() {
                if self.spent & (1 << i) != 0 || self.held()[i].kind != Automaton { continue; }
                let mut held = self.held()[i];
                self.sync_growth(&mut held);
                if self.changed_hand.is_empty() { self.changed_hand = self.hand.to_vec(); }
                self.changed_hand[i] = held;
            }
        }
        self.spells.0 += u.spell_aura();
        self.spells.1 += u.spell_aura();
        self.serial += 1;
        u.id = self.serial;
        u.lethal_order = 0;
        let at = at.min(self.n);
        for gap in &mut self.rattle_gaps[..self.trigger_depth as usize] {
            *gap += u8::from(at <= *gap as usize);
        }
        for gap in &mut self.reborn_gaps[..self.pending_reborns] {
            *gap += u8::from(at < *gap as usize);
        }
        self.b.copy_within(at..self.n, at + 1);
        self.b[at] = u;
        self.n += 1;
        // Capture both sides of the summon resolution. The first snapshot lets
        // replay animate the token entering; the second includes immediate
        // summon listeners (auras, tribe triggers, and board-wide buffs).
        if self.trace_side != 0 { trace::one(self,"summon",u.id); }
        if u.kind == UndeadRider { self.rider_aura(u.id, u.mult()); }
        for i in 0..self.n {
            if i == at {
                continue;
            }
            let w = self.b[i];
            let k = w.mult();
            if u.is(MECH) && w.magnetic_text.deflect > 0 && w.health > 0 {
                for _ in 0..w.magnetic_text.deflect {
                    self.gain(i, 2, 0);
                }
                self.grant(i, 2);
            }
            match w.kind {
                WhelpPack if w.health > 0 && u.is_whelp() => self.gain(i, 2 * k, 2 * k),
                UndeadRider if u.is(UNDEAD) && w.health > 0 => self.b[at].buff(k, 0),
                Dealer if u.is(UNDEAD) => self.gain(at, k, 0),
                Deflect if u.is(MECH) => {
                    self.gain(i, 2 * k, 0);
                    self.grant(i, 2)
                }
                UndeadGrow if u.is(UNDEAD) && w.health > 0 => {
                    let (a, h) = w.scaled(3, 3);
                    self.gain(i, a, h);
                }
                DragonArrives if u.is(DRAGON) => self.gain(i, k, k),
                Tormentor if u.is(ABERRATION) => self.gain(at, w.script.0.unwrap_or(3 * k), 0),
                DeitySummon if u.is(ABERRATION) => self.buff_gods(2 * k, k, w.id),
                SameTier if u.tier == self.tier => self.buff(k, k, |_| true),
                DeepBeast if u.is(BEAST) && w.health > 0 => {
                    // Script 2 is the bonus displayed on the card, not a multiplier.
                    let current = w.script.1.filter(|&x| x > 0).unwrap_or(3 * k);
                    self.gain(at, current, 0);
                    self.b[i].script.1 = Some(current.saturating_add(k));
                }
                Lion if u.is(BEAST) && w.health > 0 => {
                    self.gain(
                        at,
                        w.script.0.filter(|&x| x > 0).unwrap_or(4 * k),
                        w.script.1.filter(|&x| x > 0).unwrap_or(4 * k),
                    );
                }
                Double | WarpDouble => {
                    let v = self.b[at];
                    self.gain(at, v.attack.saturating_mul(k), v.health.saturating_mul(k))
                }
                Transfer if w.counter < 3 => {
                    self.b[i].counter += 1;
                    self.gain(
                        at,
                        w.attack.saturating_mul(k + 1),
                        w.max_health.saturating_mul(k + 1),
                    )
                }
                _ => {}
            }
        }
        // Only a successful summon improves the anklet, after ordinary summon listeners.
        if self.fang_active && u.is(BEAST) {
            self.aura(BEAST, 1, 1);
        }
        if self.n == BOARD {
            for i in 0..self.n {
                let w = self.b[i];
                if w.kind == BoardQuest && w.health > 0 && w.counter == 0 && w.script.0 != Some(0) {
                    self.b[i].counter = 1;
                    self.b[i].script.0 = Some(0);
                    self.buff(w.script.1.unwrap_or(2 * w.mult()), w.mult(), |_| true);
                }
            }
        }
        if self.trace_side != 0 { trace::one(self,"summonResolve",u.id); }
        true
    }
    // Find distinct minion/tribe pairs. Reassign flexible units when a single-tribe unit needs their slot.
    fn representatives(
        &self,
        rng: &mut Rng,
        exclude: Effect,
        limit: usize,
    ) -> ([usize; BOARD], usize) {
        self.ranked_representatives(rng, exclude, limit, 0)
    }
    fn ranked_representatives(&self, rng: &mut Rng, exclude: Effect, limit: usize, preferred: u8) -> ([usize; BOARD], usize) {
        fn assign(board: &[Unit], i: usize, owners: &mut [usize; 11], seen: &mut u32) -> bool {
            let mut mask = if board[i].tribes & ALL != 0 {
                ALL - 1
            } else {
                board[i].tribes & (ALL - 1)
            };
            while mask != 0 {
                let tribe = mask.trailing_zeros() as usize;
                let bit = 1 << tribe;
                mask &= !bit;
                if *seen & bit != 0 {
                    continue;
                }
                *seen |= bit;
                if owners[tribe] == BOARD || assign(board, owners[tribe], owners, seen) {
                    owners[tribe] = i;
                    return true;
                }
            }
            false
        }
        let mut order: [usize; BOARD] = std::array::from_fn(|i| i);
        let mut owners = [BOARD; 11];
        let mut result = [0; BOARD];
        let mut n = 0;
        if preferred != 0 {
            for i in 0..self.n { order.swap(i, i + rng.next(self.n - i)); }
            order[..self.n].sort_by_key(|&j| preferred & (1 << j) == 0);
        }
        for i in 0..self.n {
            if preferred == 0 { order.swap(i, i + rng.next(self.n - i)); }
            let j = order[i];
            let v = self.b[j];
            if v.health <= 0 || (exclude != Plain && v.kind == exclude) {
                continue;
            }
            if assign(self.live(), j, &mut owners, &mut 0) {
                result[n] = j;
                n += 1;
                if n == limit {
                    break;
                }
            }
        }
        (result, n)
    }
    fn menagerie(&mut self, a: i32, h: i32, rng: &mut Rng) {
        let (picks, n) = self.representatives(rng, Plain, BOARD);
        for &j in &picks[..n] {
            self.gain(j, a, h)
        }
    }
    fn damage_reward(&mut self, i: usize, hit: i32, rng: &mut Rng) {
        if self.b[i].kind == TouchQuest && self.b[i].mission(30, hit) {
            self.add_spells(self.b[i].mult(), rng);
        }
        if self.b[i].kind == DamageQuest && self.b[i].mission(40, hit) {
            self.draw(Pool::Seven, self.b[i].mult(), rng);
        }
    }
    fn damage(&mut self, i: usize, amount: i32, source: Unit, direct: bool, rng: &mut Rng) -> bool {
        self.damage_from(i, amount, source, direct, false, rng)
    }
    fn damage_from(
        &mut self,
        i: usize,
        amount: i32,
        source: Unit,
        direct: bool,
        friendly: bool,
        rng: &mut Rng,
    ) -> bool {
        let t = &mut self.b[i];
        if amount <= 0 || t.health <= 0 || has(t.flags, Keyword::Immune) {
            return false;
        }
        if has(t.flags, Keyword::Shield) {
            let broken = t.layers == 0;
            if broken {
                t.flags &= !2;
            } else {
                t.layers -= 1;
            }
            for j in 0..self.n {
                let w = self.b[j];
                if w.health <= 0 {
                    continue;
                }
                if w.kind == ShieldDamage {
                    self.gain(j, amount.saturating_mul(w.mult()), 0);
                }
                if !broken {
                    continue;
                }
                if w.magnetic_text.quests != [0; 5] {
                    let q = &mut self.b[j].magnetic_text.quests;
                    let ready = q[0];
                    q.rotate_left(1);
                    q[4] = 0;
                    if ready > 0 {
                        self.draw(Pool::Magnetic, 2 * ready as i32, rng);
                    }
                }
                for n in 0..self.bonuses(w.magnetic_text).len() {
                    let bonus = self.bonuses(w.magnetic_text)[n];
                    if bonus.kind == ShieldScale {
                        let (a, h) = bonus.values(w.magnetic_text.magnets, 0);
                        self.buff(a, h, |_| true);
                    }
                }
                if w.kind == MagnetQuest && self.b[j].mission(5, 1) {
                    self.draw(Pool::Magnetic, 2 * w.mult(), rng);
                }
                if w.kind == ShieldScale {
                    self.buff(
                        w.script.0.unwrap_or(w.mult()),
                        w.script.1.unwrap_or(w.mult()),
                        |_| true,
                    )
                }
                if w.kind == ShieldGem {
                    self.gems.0 += w.mult()
                }
                self.spells.0 += w.magnetic_text.light as i32;
                if w.kind == ShieldSpell {
                    self.spells.0 += w.mult()
                }
                if j != i && self.b[j].kind == Recharge {
                    self.grant(j, 2)
                }
            }
            return false;
        }
        let hit = t.hit_amount(amount, direct);
        // Keep the original enemy ID through simultaneous damage. A deathrattle or
        // hero effect with no live source must never destroy another entity in its slot.
        if self.traps.reckoning
            && !friendly
            && hit >= 3
            && source.id != 0
            && source.health > 0
            && self.traps.offender == 0
        {
            self.traps.offender = source.id;
        }
        t.health -= hit;
        if t.kind == HurtGem && t.counter < 3 {
            t.counter += 1;
            self.gems.0 += t.mult()
        }
        if has(source.flags, Keyword::Poisonous) || has(source.flags, Keyword::Venomous) {
            t.health = 0
        }
        if t.health <= 0 {
            self.damage_sequence += 1;
            t.lethal_order = self.damage_sequence;
            t.allied_killer = friendly;
            t.killer = source.id
        }
        let kind = t.kind;
        let k = t.mult();
        if kind == HurtQuest && self.b[i].mission(15, hit) {
            self.add_spells(k, rng);
        }
        if kind == HurtHand {
            self.hand_buff(2 * k, k, Some(rng))
        }
        if kind == Chimera {
            for _ in 0..k {
                self.menagerie(2, 1, rng)
            }
        }
        if kind == HurtUndead {
            self.aura(UNDEAD, k, 0)
        }
        true
    }
}
// Bonus keywords form a smaller set than the flags a full copy can inherit.
const BONUS_KEYWORDS: [Keyword; 6] = [
    Keyword::Taunt, Keyword::Shield, Keyword::Windfury,
    Keyword::Reborn, Keyword::Venomous, Keyword::Resilient,
];
fn bonus_flags(mut flags: u32) -> u32 {
    if has(flags, Keyword::MegaWindfury) {
        flags |= Keyword::Windfury as u32;
    }
    flags & BONUS_KEYWORDS.iter().fold(0, |mask, &key| mask | key as u32)
}
impl<'h> Team<'h> {
    fn random_bonus(&mut self, i: usize, rng: &mut Rng) {
        let mut choices = [0; BONUS_KEYWORDS.len()];
        let owned = bonus_flags(self.b[i].flags);
        let mut len = 0;
        for keyword in BONUS_KEYWORDS {
            let flag = keyword as u32;
            if owned & flag == 0 {
                choices[len] = flag;
                len += 1;
            }
        }
        if len > 0 {
            self.grant(i, choices[rng.next(len)]);
        }
    }
    fn bonus_count(&self) -> i32 {
        let flags = self.live().iter().filter(|v| v.health > 0)
            .fold(0, |flags, v| flags | v.flags);
        bonus_flags(flags).count_ones() as i32
    }
    // Discover is not a draw. Listeners also fire for a spell or a direct attachment.
    fn discovered(&mut self, mut card: Option<Unit>) -> Option<Unit> {
        for i in 0..self.n {
            let v = self.b[i];
            if v.health <= 0 {
                continue;
            }
            let k = v.mult();
            let a = v.script.0.filter(|&x| x > 0).unwrap_or(2 * k);
            let h = v.script.1.filter(|&x| x > 0).unwrap_or(a);
            match v.kind {
                PirateDiscover => self.buff(a, h, |u| u.id != v.id && u.is(128)),
                DiscoverBuff => {
                    if let Some(m) = card.as_mut() {
                        // Both stats use channel two; channel one is not an attack bonus.
                        let n = v.script.1.filter(|&x| x > 0).unwrap_or(2 * k);
                        m.buff(n, n);
                        self.b[i].script.1 = Some(n.saturating_add(2 * k));
                    }
                }
                _ => {}
            }
        }
        // Discovery is distinct from a random draw or receiving a passed copy.
        if let Some(v) = card.filter(|v| v.kind == MirrorMonster) {
            for _ in 0..v.mult() { self.pass_minion(v); }
        }
        card
    }
    // A guaranteed minion still occupies its slot if the catalog was incomplete.
    // Advance discovery listeners, but don't invent stats, tribe or a spell.
    fn missing_minions(&mut self, count: i32, discovery: bool, rng: &mut Rng) {
        for _ in 0..count {
            if discovery { self.discovered(Some(Unit::default())); }
            self.add_slots(1, None, -9, rng);
        }
    }
    fn discover_candidate(&mut self, pool: Pool, rng: &mut Rng) -> Option<Unit> {
        let tier = self.tier;
        self.roll(pool, rng, |m| matches!(pool, Pool::Seven) || m.tier <= tier)
    }
    // Discovery listeners can still trigger when the reward itself would burn.
    fn can_use_discovery(&mut self) -> bool {
        self.room_for_reward() || (self.partner_pending && self.pools[Pool::Shop as usize].iter()
            .any(|v| v.kind == MirrorMonster)) || self.live().iter().any(|v| {
            v.health > 0 && matches!(v.kind, PirateDiscover | DiscoverBuff)
        })
    }
    fn discover_shop(&mut self, kind: Effect, k: i32, rng: &mut Rng) {
        if !self.can_use_discovery() {
            return;
        }
        if kind == DiscoverHigher && self.tier >= 7 {
            return;
        }
        if kind == DiscoverHigher && self.tier == 6 {
            let seven = self.candidates(Pool::Seven);
            if !seven.is_empty() {
                for _ in 0..k {
                    let card = self.discovered(Some(seven[rng.next(seven.len())]));
                    self.add_cards(1, card, rng);
                }
            }
            return;
        }
        let controlled = self
            .live()
            .iter()
            .filter(|u| u.health > 0)
            .fold(0, |mask, u| mask | u.tribes);
        let mut eligible = if kind == DiscoverFish { 8 } else { UNDEAD };
        let pool = match kind {
            DiscoverFish => Pool::Murloc,
            SacrificeUndead => Pool::Undead,
            _ => Pool::Shop,
        };
        if kind == DiscoverMissing {
            let lobby = self.available_tribes;
            if controlled & ALL != 0 || (lobby != 0 && lobby & !controlled == 0) {
                return;
            }
            // A dual-type offer can include a banned tribe. Conversely, an All
            // minion is a valid candidate for any active tribe, even on its own.
            let offered = self.candidates(Pool::Shop)
                .iter()
                .filter(|v| v.tier <= self.tier)
                .fold(0, |mask, u| mask | u.tribes);
            let available = if lobby == 0 { offered } else if offered & ALL != 0 { lobby } else { offered & lobby };
            let mut missing = available & !controlled & (ALL - 1);
            if missing == 0 {
                if lobby != 0 { self.missing(Pool::Shop); }
                return;
            }
            for _ in 0..rng.next(missing.count_ones() as usize) {
                missing &= missing - 1;
            }
            eligible = missing & missing.wrapping_neg();
        }
        let tier = self.tier;
        for _ in 0..k {
            let Some(v) = self.roll(pool, rng, |v| {
                if kind == DiscoverHigher { v.tier == tier + 1 } else { v.tier <= tier && v.is(eligible) }
            }) else { break };
            let card = self.discovered(Some(v));
            self.add_cards(1, card, rng);
        }
    }
    // Replace an on-board body without reapplying persistent spell counters.
    fn replace_body(&mut self, i: usize, mut next: Unit) {
        let old = self.b[i];
        next.id = old.id;
        next.attacked = old.attacked;
        let aura = |u: Unit| if u.kind == UndeadRider { u.mult() } else { 0 };
        if aura(next) != aura(old) { self.rider_aura(old.id, aura(next) - aura(old)); }
        let delta = next.spell_aura() - old.spell_aura();
        self.spells.0 = (self.spells.0 + delta).max(0);
        self.spells.1 = (self.spells.1 + delta).max(0);
        self.b[i] = next;
    }
    fn upgrade_body(&mut self, i: usize) {
        let mut next = self.b[i];
        if next.health <= 0 || !next.can_upgrade() {
            return;
        }
        next.upgrade();
        if next.kind == Automaton {
            // The logged stats already contain the regular aura. Add only the difference.
            let others = self.automatons.saturating_sub(1).max(0);
            let (a, h) = self.b[i].growth_stats(others);
            next.buff(a, h);
        }
        self.replace_body(i, next);
    }
    fn bonuses(&self, text: MagneticText) -> &[MagneticBonus] {
        if text.effects == 0 {
            return &[];
        }
        self.magnetic_bonuses
            .get(text.effects as usize - 1)
            .map_or(&[], Vec::as_slice)
    }
    fn magnet_listener(&mut self, kind: Effect, j: usize, a: i32, h: i32) {
        match kind {
            MechReader => self.gain(j, a, h),
            WarpReader => self.buff(a, h, |v| v.is(MECH)),
            ScrapLancer => self.buff(a, h, |_| true),
            _ => {}
        }
    }
    fn magnetize(&mut self, j: usize, part: Unit, relay: bool) {
        // Older snapshots can include BG34_177. Multiple copies use the
        // strongest multiplier; each installation has its own listeners.
        let repeats = self.live().iter()
            .filter(|u| u.health > 0 && u.kind == SiegeEngine)
            .map(|u| 1 + u.mult()).max().unwrap_or(1);
        for _ in 0..repeats {
            self.magnetize_once(j, part, relay);
        }
    }
    fn magnetize_once(&mut self, j: usize, mut part: Unit, relay: bool) {
        if self.b[j].health <= 0 || !self.b[j].is(MECH) {
            return;
        }
        // A discovered Automaton is a printed candidate, not a summon. Relays
        // reuse the adjusted part without applying the same growth twice.
        if part.kind == Automaton { self.sync_growth(&mut part); }
        self.gain(j, part.attack, part.health);
        self.grant(j, part.flags & 0x2ff);
        if part.dr {
            self.copy_rattles(j, part, 1);
        }
        let aura = part.spell_aura();
        self.b[j].attached_aura += aura;
        self.spells.0 += aura;
        self.spells.1 += aura;
        let installed = self.b[j].magnetic_text;
        let absorbed = installed.absorbed.saturating_add(1);
        self.b[j].magnetic_text.absorbed = absorbed;
        if self.b[j].kind == FitnessQuest && self.b[j].mission(3, 1) {
            self.multiply_body(j, self.b[j].mult());
        }
        for n in 0..self.bonuses(installed).len() {
            let bonus = self.bonuses(installed)[n];
            if bonus.kind == FitnessQuest && i32::from(absorbed - bonus.start) == bonus.step {
                self.multiply_body(j, bonus.repeats);
            }
        }
        // Directly targeting a Beatboxer must not bounce the same part between
        // other Beatboxers. A normal target fans out to every listener once.
        let relay = relay && self.b[j].card_key != Unit::printed_key("BG26_149");
        let mut relays = [0; BOARD];
        for i in 0..self.n {
            let w = self.b[i];
            if w.health <= 0 {
                continue;
            }
            let k = w.mult();
            match w.kind {
                ShieldScale => {
                    self.b[i].script = (
                        Some(w.script.0.unwrap_or(k).saturating_add(k)),
                        Some(w.script.1.unwrap_or(k).saturating_add(k)),
                    );
                }
                MechReader | WarpReader | ScrapLancer => {
                    let bonus = MagneticBonus::from_part(w, w.magnetic_text).unwrap();
                    self.magnet_listener(w.kind, j, bonus.attack, bonus.health);
                }
                _ => {}
            }
            if w.magnetic_text.effects != 0 {
                self.b[i].magnetic_text.magnets = w.magnetic_text.magnets.saturating_add(1);
                for n in 0..self.bonuses(w.magnetic_text).len() {
                    let bonus = self.bonuses(w.magnetic_text)[n];
                    self.magnet_listener(bonus.kind, j, bonus.attack, bonus.health);
                }
            }
            if relay && i != j {
                relays[i] = w.magnetic_text.boxer as i32 + k * i32::from(w.kind == Boxer);
            }
        }
        // Existing "whenever" listeners see the merged stats before the part's
        // own "after magnetizing" upgrade or multiplier.
        match part.kind {
            Probius => self.upgrade_body(j),
            MagnetDouble => self.multiply_body(j, part.mult()),
            _ => {}
        }
        // Subscribe after resolving the event that installed the listener.
        let text = self.b[j].magnetic_text;
        if let Some(bonus) = MagneticBonus::from_part(part, text) {
            if self.magnetic_bonuses.len() >= u16::MAX as usize {
                self.exhausted = true;
                return;
            }
            let mut list = self.bonuses(text).to_vec();
            list.push(bonus);
            self.magnetic_bonuses.push(list);
            self.b[j].magnetic_text.effects = self.magnetic_bonuses.len() as u16;
            self.b[j].magnetic_text.has_rally |= part.kind == TribeRally;
        } else {
            self.b[j].magnetic_text.add(part);
        }
        // Resolve the original wave completely before any boxer creates a new event.
        if relay {
            for (i, count) in relays.into_iter().enumerate().take(self.n) {
                for _ in 0..count {
                    self.magnetize(i, part, false);
                }
            }
        }
    }
    fn multiply_body(&mut self, i: usize, extra: i32) {
        let v = self.b[i];
        self.gain(
            i,
            v.attack.saturating_mul(extra),
            v.health.saturating_mul(extra),
        );
    }
    // Passing and selling both leave play without a death wave or kill credit.
    fn leave_play(&mut self, i: usize) -> Unit {
        let sold = self.b[i];
        self.remove_spell_aura(sold);
        if sold.kind == UndeadRider { self.rider_aura(sold.id, -sold.mult()); }
        for gap in self.rattle_gaps[..self.trigger_depth as usize]
            .iter_mut()
            .chain(&mut self.reborn_gaps[..self.pending_reborns])
        {
            *gap -= u8::from(i < *gap as usize);
        }
        self.b.copy_within(i + 1..self.n, i);
        self.n -= 1;
        self.b[self.n] = Unit::default();
        self.reserves.retain(|&(owner, _)| owner != sold.id);
        sold
    }
    // Replay only board effects visible at the instant of copying. Never drain
    // the queue: the actual reserve still needs its own board and hand events.
    fn partner_copy(&mut self, by_tier: bool, rng: &mut Rng) -> Option<Unit> {
        if self.partner.is_empty() {
            if !self.partner_known { self.missing(Pool::PartnerBoard); }
            return None;
        }
        if by_tier && self.partner.iter().any(|v| v.health > 0 && !(1..=7).contains(&v.tier)) {
            self.missing(Pool::PartnerBoard);
            return None;
        }
        let projected;
        let board = if !self.partner_at_entry && self.waiting_events.iter().any(|e| !matches!(e, WaitingEvent::Card(_))) {
            projected = self.project_partner();
            projected.live()
        } else { self.partner };
        let key = |v: &Unit| if by_tier { v.tier } else { v.health };
        let best = board.iter().filter(|v| v.health > 0).map(key).max()?;
        let mut choices = board.iter().filter(|v| v.health > 0 && key(v) == best);
        let mut copy = *choices.nth(rng.next(choices.clone().count()))?;
        // The visible body already includes all shared deaths so far. Without
        // this watermark, summoning a copy would add that same history again.
        if copy.kind == Scribe { copy.growth_applied = self.scribe_deaths; }
        Some(copy)
    }
    fn project_partner(&self) -> Self {
        let mut view = Self::new(self.partner, 1);
        for &event in &self.waiting_events {
            view.apply_waiting_stats(event, true, false, false);
        }
        view
    }
    fn apply_waiting_stats(&mut self, event: WaitingEvent, board: bool, hand: bool, observed: bool) {
        match event {
            WaitingEvent::ScribeDeath if board || hand => self.apply_scribe_death(board, hand),
            WaitingEvent::Feast(i,a,h) if board && i < self.n => self.gain(i,a,h),
            // Sleeping gods and the sigil are already included in entry snapshots.
            WaitingEvent::Deity(n) if board && observed => self.buff(n,n,|u| u.deity),
            WaitingEvent::Deity(n) if board => self.buff_gods(n,n,0),
            _ => {}
        }
    }
    // Only a visible reserve can benefit from a teammate's new sale. Its logged
    // opening stats already include recruitment. Never credit the seller's board.
    fn partner_sale(&mut self, sold: Unit) {
        if !self.partner_pending { return; }
        for (index,u) in self.partner.iter().enumerate().filter(|(_,v)| v.kind == PartnerFeast && v.health > 0) {
            let Some(left) = u.script.0.filter(|n| (0..=u.mult()).contains(n)) else {
                self.missing_pools |= 1u64 << Pool::PartnerState as u8;
                continue;
            };
            if i32::from(self.partner_sales) < left {
                self.waiting_events.push(WaitingEvent::Feast(index,sold.attack.max(0),sold.health.max(0)));
                self.gifts.reserve_attack += i64::from(sold.attack.max(0));
                self.gifts.reserve_health += i64::from(sold.health.max(0));
            }
        }
        self.partner_sales = self.partner_sales.saturating_add(1);
    }
    fn buff_team_gods(&mut self, amount: i32) {
        self.buff_gods(amount, amount, 0);
        if self.partner_pending {
            self.waiting_events.push(WaitingEvent::Deity(amount));
            let total = self.partner.iter().filter(|u| u.deity && u.health > 0).count() as i64 * i64::from(amount);
            self.gifts.reserve_attack += total;
            self.gifts.reserve_health += total;
        }
    }
    fn queue_delivery(&mut self, item: Delivery, count: i32) {
        if !self.partner_pending { return; }
        // At most ten cards can enter a waiting hand. Totals also count excess cards.
        let n=(count.max(0) as usize).min(10-self.deliveries.len());
        let first=self.deliveries.len();
        self.waiting_events.extend((first..first+n).map(WaitingEvent::Card));
        self.deliveries.extend(std::iter::repeat_n(item,n));
    }
    fn pass_coins(&mut self,count:i32) {
        self.gifts.coins+=i64::from(count);
        self.queue_delivery(Delivery::Coin,count);
    }
    fn pass_minion(&mut self,v:Unit) {
        self.gifts.minion(v);
        self.queue_delivery(Delivery::Minion(v),1);
    }
    fn receive_delivery(&mut self, source: &Team<'h>, item: Delivery, imports: &mut RelayImports, rng: &mut Rng) {
        if !self.has_capacity_info() { self.missing(Pool::RelayHand); return; }
        if !self.room_for_reward() { return; }
        match item {
            Delivery::Coin | Delivery::Spell => self.add_spells(1,rng),
            Delivery::Gem => self.receive_gems(1,rng),
            Delivery::Minion(v) => {
                if let Some(mut v) = imports.unit(source, self, v, 0) {
                    v.id=0; v.attacked=false; v.killer=0; v.lethal_order=0; v.allied_killer=false;
                    self.add_cards(1,Some(v),rng);
                } else {
                    self.missing(Pool::RelayHand);
                    self.add_slots(1,None,-9,rng);
                }
            }
            Delivery::Unknown => {
                self.missing(Pool::RelayHand);
                self.add_slots(1,None,-9,rng);
            }
        }
    }
    fn partner_totals(&self) -> Gifts {
        let mut gifts = self.gifts;
        if let Some(free) = self.partner_free_slots {
            let generated = gifts.minions + gifts.coins + gifts.unknown + gifts.other;
            gifts.overflow = (generated - i64::from(free)).max(0);
        }
        gifts
    }
    fn sell(&mut self, i: usize, rng: &mut Rng) -> Unit {
        let mut sold = self.leave_play(i);
        sold.sync_pitcher(self.pitchers);
        self.partner_sale(sold);
        let k = sold.mult();
        let progress = sold.script.0.filter(|&v| v > 0);
        match sold.kind {
            SellOwnBuddy | SellPartnerBuddy => {
                let pool = if sold.kind == SellOwnBuddy {
                    Pool::OwnBuddy
                } else {
                    Pool::PartnerBuddy
                };
                if self.room_for_reward() {
                    if let [buddy] = self.candidates(pool) {
                        self.add_cards(k, Some(*buddy), rng);
                    }
                }
            }
            SellRefresh => {
                // The bounty slots are reserved before the regular shop is rolled.
                // Observed sales: two bounties, one normal spell, four minions.
                // An earlier purchase or devour must not reduce the new row width.
                let bounties = progress.unwrap_or(2 * k).min(6) as usize;
                let capacity = BOARD - 1 - bounties;
                let slots = if self.tier >= 3 { capacity } else { capacity.min(self.tavern.len()) };
                self.refresh_offers(0, slots, rng);
            }
            SellZerg if self.can_use_discovery() => {
                let pool = self.candidates(Pool::Zerg);
                if !pool.is_empty() {
                    for _ in 0..k {
                        // Discover first, then set stats. Discovery listeners still advance
                        // when the hand is full or the 6/6 assignment overwrites their buff.
                        let picked = pool[rng.next(pool.len())];
                        if let Some(mut card) = self.discovered(Some(picked)) {
                            card.attack = 6;
                            card.health = 6;
                            card.max_health = 6;
                            self.add_cards(1, Some(card), rng);
                        }
                    }
                }
            }
            SellBananas => {
                let bananas = sold.script.1.filter(|&n| n > 0).unwrap_or(k);
                // Each banana is a distinct +1/+1, so listeners see every gain.
                if bananas > 4096 { self.exhausted = true; return sold; }
                for _ in 0..bananas {
                    self.buff(1, 1, |_| true);
                }
            }
            SellQuest => {
                // The quest goes into play. Only completing it awards the coin purse.
                self.missing(Pool::QuestProgress);
                self.discovered(None);
            }
            SellPrize => {
                if self.room_for_reward() || !self.has_capacity_info() { self.missing(Pool::HiddenReward); }
                for _ in 0..k {
                    self.discovered(None);
                    self.add_slots(1, None, UNKNOWN_REWARD, rng);
                }
            }
            SellDoll if sold.script.0 != Some(0) => {
                if sold.script.0.is_none() { self.missing(Pool::PartnerState); }
                sold.script.0 = Some(0);
                self.pass_minion(sold);
            }
            SellSatellite => {
                let flags = bonus_flags(sold.flags);
                // Both qualities award two satellites. Gold changes the token,
                // not the number or the inherited stats.
                self.add_cards(
                    2,
                    Some(Unit {
                        card_key: Unit::printed_key("BG31_171t"),
                        gold: sold.gold,
                        attack: sold.attack,
                        health: sold.health,
                        max_health: sold.health,
                        base: (6 * k, 6 * k, 0),
                        flags,
                        tribes: MECH,
                        tier: 1,
                        ..Default::default()
                    }),
                    rng,
                );
            }
            SellSingleton if self.can_use_discovery() => {
                let mut picks = [Unit::default(); BOARD];
                let mut n = 0;
                for &v in self.live() {
                    if v.health > 0
                        && v.card_key != 0
                        && self
                            .live()
                            .iter()
                            .filter(|w| w.health > 0 && w.card_key == v.card_key)
                            .count()
                            == 1
                    {
                        picks[n] = v.plain_copy();
                        n += 1;
                    }
                }
                if n > 0 {
                    for _ in 0..k {
                        let reward = self.discovered(Some(picks[rng.next(n)]));
                        self.add_cards(1, reward, rng);
                    }
                }
            }
            SellSpellPower => {
                self.spells.0 = self.spells.0.saturating_add(k);
                self.spells.1 = self.spells.1.saturating_add(k);
            }
            SellCoins => self.pass_coins(progress.unwrap_or(k)),
            SellWater | SellTentacle => {
                let (n, tribes) = if sold.kind == SellWater {
                    (3, ELEMENTAL)
                } else {
                    (1, ABERRATION)
                };
                self.add_cards(
                    k,
                    Some(Unit {
                        card_key: Unit::printed_key(if sold.kind == SellWater {
                            "BGS_115t"
                        } else {
                            "BGFYM_002t"
                        }),
                        attack: n,
                        health: n,
                        max_health: n,
                        base: (n, n, 0),
                        tier: 1,
                        tribes,
                        ..Default::default()
                    }),
                    rng,
                );
            }
            SellSpells => {
                // A generated tavern spell is not cast by selling or discarding it.
                // Only a later play/pass in recruitment would discard its linked partner.
                if self.room_for_reward() {
                    if !self.pools[Pool::TavernSpell as usize].iter().any(|v| v.tier <= self.tier) {
                        self.missing(Pool::TavernSpell);
                    }
                    self.add_spells(2 * k, rng);
                }
            }
            SellInvocation => self.add_spells(k, rng),
            SellMurloc => self.draw(Pool::Murloc, k, rng),
            SellAberration => {
                let tier = self.tier;
                for _ in 0..2 * k {
                    if !self.room_for_reward() { break; }
                    // Separate rolls with replacement: two copies of BGDUO_108 occur
                    // together in a logged sale. This is acquisition, not discovery.
                    let card = self.roll(Pool::Aberration, rng, |v| v.tier <= tier && !v.deity);
                    // Keep an unidentified reward in place so later discards cannot
                    // skip that slot and consume a known card from farther left.
                    self.add_slots(1, card, -9, rng);
                }
            }
            SellSeven => self.draw(Pool::Seven, progress.unwrap_or(k).min(10), rng),
            SellScout | SellDarkScout if self.can_use_discovery() => {
                let tier = progress
                    .unwrap_or(if sold.kind == SellDarkScout { 2 } else { 1 })
                    .min(7);
                let pool = if tier == 7 { Pool::Seven } else { Pool::Shop };
                for _ in 0..k {
                    // When no matching gift data exists, keep the same-tier fallback
                    // and let scout_reward report the missing gift, not a missing shop.
                    let mask = if sold.kind == SellDarkScout { self.eligible_gifts() } else { 0 };
                    let filter_gifts = mask != 0 && self.pools[pool as usize].iter()
                        .any(|v| v.tier == tier && v.gift_options & mask != 0);
                    let Some(card) = self.roll(pool, rng, |v| v.tier == tier &&
                        (!filter_gifts || v.gift_options & mask != 0)) else {
                            if self.pools[pool as usize].is_empty() { self.missing_minions(1, true, rng); }
                            continue;
                        };
                    if sold.kind == SellDarkScout {
                        self.scout_reward(card, rng);
                    } else {
                        let reward = self.discovered(Some(card));
                        self.add_cards(1, reward, rng);
                    }
                }
            }
            _ => {}
        }
        if sold.hats > 0 {
            if let Some(j) = self.pick(rng, |_| true) {
                self.b[j].hats = self.b[j].hats.saturating_add(sold.hats);
                if sold.hats > 4096 { self.exhausted = true; return sold; }
                for _ in 0..sold.hats { self.gain(j, 1, 1); }
            }
        }
        if matches!(sold.kind, FirePitcher | FrostPitcher) {
            let n = (if sold.kind == FirePitcher {
                sold.script.0
            } else {
                sold.script.1
            })
            .filter(|&v| v > 0)
            .unwrap_or(sold.mult());
            if sold.kind == FirePitcher {
                self.buff(n, 0, |_| true);
            } else {
                self.buff(0, n, |_| true);
            }
            let (channel, step) = sold.pitcher().unwrap();
            self.pitchers[channel] = step.max(1).saturating_add(1);
            for m in &mut self.b[..self.n] {
                m.sync_pitcher(self.pitchers);
            }
            if self.changed_hand.is_empty() && self.hand.iter().any(|v| v.kind == sold.kind) {
                self.changed_hand = self.hand.to_vec();
            }
            for (j, m) in self.changed_hand.iter_mut().enumerate() {
                if self.spent & (1 << j) == 0 {
                    m.sync_pitcher(self.pitchers);
                }
            }
        }
        for id in self.ids().into_iter().take_while(|&id| id != 0) {
            let Some(j) = self.pos(id) else { continue };
            let w = self.b[j];
            let k = w.mult();
            match w.kind {
                SaleHatter => {
                    for _ in 0..2 * k {
                        self.b[j].hats = self.b[j].hats.saturating_add(1);
                        self.gain(j, 1, 1);
                    }
                }
                FodderSale => self.queue_fodder(k, 1),
                SaleFish if sold.tier == 2 => self.draw(Pool::One, k, rng),
                SaleMystic if sold.is(8) && self.b[j].cycle(3) => {
                    let (a, h) = w.mission_reward(2, 1);
                    self.spells.0 = self.spells.0.saturating_add(a);
                    self.spells.1 = self.spells.1.saturating_add(h);
                }
                SaleTrumpeter if sold.is(ELEMENTAL) && self.b[j].cycle(5) => {
                    self.draw(Pool::Element, k, rng);
                }
                _ => {}
            }
        }
        sold
    }
    fn sell_and_share(&mut self, i: usize, k: i32, rng: &mut Rng) {
        let neighbors = [
            self.b[..i].iter().rev().find(|v| v.health > 0),
            self.b[i + 1..self.n].iter().find(|v| v.health > 0),
        ]
        .map(|v| v.map(|v| v.id));
        let n = neighbors.iter().flatten().count() as i32;
        if n == 0 {
            return;
        }
        let sold = self.sell(i, rng);
        // Split each stat independently after applying the golden multiplier.
        let share = |value: i32| (i64::from(value) * i64::from(k) / i64::from(n))
            .clamp(0, i64::from(i32::MAX)) as i32;
        let (a, h) = (share(sold.attack), share(sold.health));
        for id in neighbors.into_iter().flatten() {
            if let Some(j) = self.pos(id) {
                self.gain(j, a, h);
            }
        }
    }
    fn battlecry(&mut self, id: u32, rng: &mut Rng) {
        let repeat = self
            .live()
            .iter()
            .filter(|v| v.kind == Brann && v.health > 0)
            .map(|v| v.mult() + 1)
            .max()
            .unwrap_or(1);
        for _ in 0..repeat {
            let Some(i) = self.pos(id) else { return };
            let src = self.b[i];
            if src.health <= 0 || !src.cry { return; }
            self.battlecry_once(id, src, rng);
            if src.kind == ShopMorph || self.pos(id).is_none_or(|j| self.b[j].kind != src.kind) {
                break;
            }
        }
    }
    fn majority_tribe(&self, rng: &mut Rng) -> Option<u32> {
        let mut best = 0;
        let mut tribe = 0;
        let mut ties = 0;
        for bit in 0..11 {
            let t = 1 << bit;
            if self.available_tribes != 0 && self.available_tribes & t == 0 { continue; }
            let n = self
                .live()
                .iter()
                .filter(|v| v.health > 0 && v.is(t))
                .count();
            if n == 0 || n < best {
                continue;
            }
            if n > best {
                ties = 0;
                best = n;
            }
            ties += 1;
            if rng.next(ties) == 0 {
                tribe = t;
            }
        }
        (tribe != 0).then_some(tribe)
    }
    fn student_spell(&mut self, spell: i32, rng: &mut Rng) {
        self.cast_preferred(spell, None, rng);
    }
    fn cast_preferred(&mut self, spell: i32, preferred: Option<u32>, rng: &mut Rng) {
        let spell = match spell {
            117573 => [117575, 117576][rng.next(2)],
            117584 => [117585, 117586][rng.next(2)],
            _ => spell,
        };
        let (a, h) = self.spells;
        match spell {
            103791
            | 100596
            | 105752
            | 133369
            | 133711
            | 104445
            | 105667
            | 103796
            | 104440
            | 135222..=135225
            | 135260
            | 131218
            | 104472
            | 120940
            | 132903
            | 110407
            | 105664
            | 104601
            | 110642
            | 117585
            | 136070
            | 100899
            | 100911
            | 119471
            | 113901
            | 120900
            | 130311
            | 130312
            | 100601 => {
                let eligible = |u: Unit| match spell {
                    113901 => (1..=6).contains(&u.tier),
                    119471 => !u.gold,
                    135260 => u.is(UNDEAD),
                    130311 => u.is(ELEMENTAL),
                    100601 => u.tier <= 4 && u.can_upgrade(),
                    100911 | 104472 | 105664 | 130312 => u.tribes != 0,
                    132903 | 110407 => u.is(DEMON),
                    _ => true,
                };
                let target = preferred
                    .and_then(|id| self.pos(id))
                    .filter(|&i| eligible(self.b[i]))
                    .or_else(|| self.pick(rng, eligible));
                if let Some(i) = target {
                    self.targeted_spell(spell, self.b[i].id, rng);
                }
                return;
            }
            103785 => {
                // Armor Stash sets the remaining armor. This isn't damage and must
                // never advance pain effects or trigger a rewinder or Ice Block.
                if let Some(armor) = self.armor {
                    self.hero_loss = self.hero_loss.saturating_add(armor - 5);
                    self.armor = Some(5);
                }
            }
            126909 => {
                let [a, h] = self.spell_base(spell, [10, 10]);
                self.refresh_buffs.push((a, h));
            }
            100910 => {
                self.discovered(None);
            }
            // A spell-only refresh leaves no minions for later shop consumers.
            104494 => {
                self.feed_on_refresh(rng);
                self.modified_offers = Some(Vec::new());
                self.eaten = u8::MAX;
            }
            105903 => {
                let [x, y] = self.spell_base(105903, [1, 2]);
                self.buff_offers(x + a, y + h, |_| true);
            }
            105276 => {
                let [x, y] = self.spell_base(105276, [2, 2]);
                self.grow_shop(ShopGroup::All, x + a, y + h);
            }
            104448 => self.upgrade_offer(rng),
            127288 if !self.can_use_discovery() => {}
            127288 => {
                // The locked reward occupies a hand slot, but is not a pullable body yet.
                let tier = self.tier;
                let pool = if tier == 7 { Pool::Seven } else { Pool::Shop };
                if let Some(card) = self.roll(pool, rng, |v| v.tier == tier) {
                    self.discovered(Some(card));
                    self.add_slots(1, None, -3, rng);
                } else if self.pools[pool as usize].is_empty() {
                    self.discovered(Some(Unit::default()));
                    self.add_slots(1, None, -3, rng);
                }
            }
            117670 => {
                for kind in [FirePitcher, FrostPitcher] {
                    if !self.room_for_reward() {
                        break;
                    }
                    let card = self.roll(Pool::Shop, rng, |v| v.kind == kind);
                    self.add_slots(1, card, -9, rng);
                }
            }
            117671 => {
                // Reservoir sample distinct offers, then choose one uniformly for this player.
                let mut options = [Unit::default(); 3];
                let mut n = 0;
                for &card in self.pools[Pool::Shop as usize] {
                    if card.tier > self.tier {
                        continue;
                    }
                    let slot = if n < 3 { n } else { rng.next(n + 1) };
                    if slot < 3 {
                        options[slot] = card;
                    }
                    n += 1;
                }
                if n == 0 {
                    self.missing(Pool::Shop);
                    self.missing_minions(1, true, rng);
                    self.gifts.unknown += 2;
                    self.queue_delivery(Delivery::Unknown, 2);
                } else {
                    let len = n.min(3);
                    options.swap(0, rng.next(len));
                    let chosen = self.discovered(Some(options[0]));
                    self.add_cards(1, chosen, rng);
                    for &other in &options[1..len] {
                        self.pass_minion(other);
                    }
                }
            }
            104502 => {
                if let Some(card) = self.take_offer(rng) {
                    self.add_cards(1, Some(card), rng);
                }
            }
            119470 => {
                if let Some(card) = self.take_offer(rng) {
                    self.pass_minion(card);
                }
            }
            110400 => {
                if self.room_for_reward() {
                    let card = self.roll(Pool::Shop, rng, |v| v.is(8));
                    self.add_slots(2, card, -9, rng);
                }
            }
            133371 => self.add_spells(3, rng),
            135226 => self.add_spells(4, rng),
            130527 => {
                let (x, y) = self.spell_buff(spell, [3, 3]);
                let n = self.representatives(rng, Plain, BOARD).1;
                for _ in 0..=n {
                    self.buff(x, y, |_| true);
                }
            }
            117575 | 117586 | 109230 | 109232 | 127506 => {
                let base = match spell {
                    109230 => [1, 1],
                    127506 => [3, 3],
                    _ => [2, 2],
                };
                let (x, y) = self.spell_buff(spell, base);
                self.buff(x, y, |_| true);
                if spell == 109232 { self.buff(x, y, |_| true); }
                if spell == 127506 { self.buff(x, y, |v| v.gold); }
            }
            // The delayed option affects next turn only, but the cast happened now.
            117576 => {}
            122899 => {
                let (x, y) = self.spell_buff(spell, [4, 2]);
                self.buff(x, y, |v| has(v.flags, Keyword::Shield));
            }
            105271 => {
                let (x, y) = self.spell_buff(spell, [3, 3]);
                self.menagerie(x, y, rng);
            }
            122184 => {
                if let Some(i) = self.live().iter().position(|u| u.health > 0) {
                    let (x, y) = self.spell_buff(spell, [6, 6]);
                    self.gain(i, x, y);
                }
            }
            131152 | 122182 | 122183 => {
                let base = match spell {
                    131152 => [1, 2],
                    122182 => [0, 4],
                    _ => [4, 0],
                };
                let (x, y) = self.spell_buff(spell, base);
                for id in self.sample_ids(4, rng) {
                    if let Some(i) = self.pos(id) {
                        self.gain(i, x, y);
                    }
                }
            }
            136104 => {
                let [x, y] = self.spell_base(136104, [2, 2]);
                self.grow_all_beasts(x + a, y + h);
            }
            110406 => self.add_spells(3, rng),
            130713 => {
                let [x, y] = self.spell_base(130713, [2, 2]);
                self.buff(x + a, y + h, |_| true);
                self.buff(x + a, y + h, |u| u.is(NAGA));
            }
            103793 => self.draw(Pool::One, 1, rng),
            105669 | 122185 | 105265 | 105264 | 126957 | 119718 | 122864 => {
                let pool = match spell {
                    105265 => Pool::Rattle,
                    105264 => Pool::Cry,
                    126957 => Pool::Undead,
                    119718 => Pool::Seven,
                    122864 => Pool::One,
                    _ => Pool::Shop,
                };
                let discovery = spell != 122185;
                if !(if discovery { self.can_use_discovery() } else { self.room_for_reward() }) {
                    return self.spell_cast(rng);
                }
                let card = if matches!(spell, 105669 | 122185) {
                    let Some(tribe) = self.majority_tribe(rng) else { return self.spell_cast(rng) };
                    let tier = self.tier;
                    self.roll(pool, rng, |v| v.is(tribe) && (!discovery || v.tier <= tier))
                } else { self.discover_candidate(pool, rng) };
                if let Some(v) = card {
                    let reward = if discovery { self.discovered(Some(v)) } else { Some(v) };
                    self.add_cards(1, reward, rng);
                } else if self.pools[pool as usize].is_empty() {
                    self.missing_minions(1, discovery, rng);
                }
            }
            // These effects only change recruitment resources or end-of-turn buffs.
            103779 | 104029 | 104436 | 104446 | 104559 | 105267 | 122186 | 132153 | 136015 => {}
            // Casting these after setup can notify listeners, but cannot repeat the
            // start-of-combat window. Already armed copies run via Objective.
            104560 | 119599 | 127503 => {}
            // Keep notifying cast listeners, but mark forecasts where the spell's
            // own effect could not be simulated, including spells rolled by Growth.
            _ => self.missing(Pool::SpellEffect),
        }
        self.spell_cast(rng);
    }
    fn skeleton() -> Unit {
        Unit { card_key: Unit::printed_key("BG_ICC_026t"), attack: 1, health: 1, max_health: 1,
            tier: 1, tribes: UNDEAD, base: (1, 1, 0), ..Default::default() }
    }
    fn part_battlecry(&mut self, i: usize, src: Unit, rng: &mut Rng) {
        let k = src.mult();
        match src.part_cry {
            PartCry::None => return,
            PartCry::Ritual => self.add_spells(k, rng),
            PartCry::Mummy => self.mummy_skeleton(i, src, rng),
            PartCry::Skeletons => {
                for n in 0..2 * k {
                    self.summon(i + 1 + n as usize, Unit { attacked: src.attacked, ..Self::skeleton() }, true, rng);
                }
            }
            PartCry::Neighbors => {
                if i > 0 { self.gain(i - 1, 0, 2 * k); }
                if i + 1 < self.n { self.gain(i + 1, 0, 2 * k); }
            }
            text => {
                let undead = matches!(text, PartCry::BoneHelper | PartCry::Embalm | PartCry::Banshee);
                let Some(j) = self.pick(rng, |v| v.id != src.id && (!undead || v.is(UNDEAD))) else { return };
                match text {
                    PartCry::Veteran => self.gain(j, k, 0),
                    PartCry::ShatteredSun => self.gain(j, k, k),
                    PartCry::BoneHelper => self.gain(j, 2 * k, 0),
                    PartCry::Banshee => self.gain(j, 2 * k, 7 * k),
                    PartCry::Embalm => self.grant(j, 16),
                    PartCry::Swap => {
                        let target = &mut self.b[j];
                        std::mem::swap(&mut target.attack, &mut target.health);
                        target.max_health = target.health;
                    }
                    _ => unreachable!(),
                }
            }
        }
    }
    fn mummy_skeleton(&mut self, i: usize, src: Unit, rng: &mut Rng) {
        let mut skeleton = Self::skeleton();
        skeleton.attacked = src.attacked;
        if src.gold { skeleton.upgrade(); }
        self.summon(i + 1, skeleton, true, rng);
    }
    fn battlecry_once(&mut self, id: u32, src: Unit, rng: &mut Rng) {
        let Some(i) = self.pos(id) else { return };
        let k = src.mult();
        self.gift_event(Gift::Cries);
        if src.part_cry != PartCry::None { self.part_battlecry(i, src, rng); }
        match src.kind {
            MuseumMummy => self.mummy_skeleton(i, src, rng),
            ShopChampion => {
                let (a, h) = src.scaled(12, 12);
                self.grow_shop(ShopGroup::All, a, h);
            }
            FodderCry | FodderCryRally => self.queue_fodder(k, 3),
            ShopMessenger => {
                let (a, h) = src.scaled(3, 2);
                self.grow_shop(ShopGroup::All, a, h);
            }
            ShopDjinni => {
                // A golden battlecry registers two independent random hits, not one doubled hit.
                for _ in 0..k { self.refresh_buffs.push(src.amounts(10, 10)); }
            }
            ShopAscend => self.transform_offers(false, k, rng),
            ShopFish => self.transform_offers(true, k - 1, rng),
            ShopTiers => self.refresh_each_tier(rng),
            ShopDune => {
                let (a, h) = src.amounts(1, 1);
                for _ in 0..k {
                    self.grow_shop(ShopGroup::Elementals, a, h);
                }
            }
            ShopPup => {
                let (a, h) = src.scaled(5, 5);
                self.grow_shop(ShopGroup::LowTier, a, h);
            }
            Nathanos => {
                if let Some(j) = self.pick(rng, |v| v.id != id) {
                    self.sell_and_share(j, k, rng);
                }
            }
            SpellStudent => {
                if let Some(spell) = src.script.0.filter(|&n| n > 0) {
                    for _ in 0..k {
                        self.student_spell(spell, rng);
                    }
                } else {
                    self.missing(Pool::SpellEffect);
                }
            }
            Shudderling => {
                if self.history_unknown { self.missing(Pool::BattlecryHistory); }
                for _ in 0..k {
                    for n in 0..self.history.len() {
                        let mut played = self.history[n];
                        if !played.cry || played.kind == Shudderling {
                            continue;
                        }
                        let Some(host) = self.pos(id) else { return };
                        if self.b[host].kind != Shudderling || self.exhausted {
                            return;
                        }
                        played.id = id;
                        played.attacked = self.b[host].attacked;
                        self.battlecry_once(id, played, rng);
                    }
                }
            }
            PartnerCoin => self.pass_coins(k),
            ShopMorph => {
                if let Some((_, copy)) = self.tavern_pick(rng) {
                    self.replace_body(i, copy);
                    if src.gold {
                        self.upgrade_body(i);
                    }
                }
            }
            OozeCryDr => self.add_oozes(k, rng),
            ChestCry | ChestAll => self.chest(k, rng),
            SixGift => self.draw(Pool::Six, k, rng),
            WhelpKeeper => self.chromatic_whelps(k, rng),
            BlueWhelp => self.add_spells(k, rng),
            BlackWhelp => self.spells.1 += k,
            RedWhelp => self.spells.0 += k,
            GreenWhelp => self.buff(k, 3 * k, |u| u.id != id && u.is(DRAGON)),
            BronzeWhelp => self.buff(3 * k, k, |u| u.id != id && u.is(DRAGON)),
            GemHealthCry => self.gems.1 += k,
            TwoGemCry => self.receive_gems(2 * k, rng),
            ShieldGemCry | SpecialGemCryDr => self.receive_gems(k, rng),
            DiscoverSpell => {
                let costly = src.card_key == Unit::printed_key("BG31_HERO_003_Buddy");
                let pool = if costly { Pool::CostlySpell } else { Pool::TavernSpell };
                let tier = self.tier;
                for _ in 0..k {
                    if !self.room_for_reward() && !self.live().iter().any(|v| v.kind == PirateDiscover && v.health > 0) {
                        break;
                    }
                    // A hidden choice still consumes a slot and triggers discovery. It is
                    // never a minion, nor is it automatically cast during this battle.
                    if !self.pools[pool as usize].iter().any(|v| costly || v.tier <= tier) {
                        self.missing(pool);
                    }
                    self.discovered(None);
                    self.add_spells(1, rng);
                }
            }
            DiscoverMagnet => {
                if let Some(j) = self.pick(rng, |u| u.id != id && u.is(MECH)) {
                    for _ in 0..k {
                        let Some(card) = self.discover_candidate(Pool::Magnetic, rng) else {
                            // The magnetic component never enters hand, even if the pool is unknown.
                            if self.pools[Pool::Magnetic as usize].is_empty() { self.discovered(Some(Unit::default())); }
                            continue;
                        };
                        if let Some(part) = self.discovered(Some(card)) {
                            self.magnetize(j, part, true);
                        }
                    }
                }
            }
            DiscoverFish
                if self
                    .live()
                    .iter()
                    .any(|v| v.id != id && v.health > 0 && v.is(8)) =>
            {
                self.discover_shop(src.kind, k, rng)
            }
            DiscoverHigher | DiscoverMissing => self.discover_shop(src.kind, k, rng),
            CopyUndead | SacrificeUndead => {
                if let Some(j) = self.pick(rng, |u| u.id != id && u.is(UNDEAD)) {
                    let victim = self.b[j];
                    self.b[j].killer = id;
                    self.b[j].allied_killer = true;
                    self.b[j].health = 0;
                    if src.kind == CopyUndead {
                        self.add_cards(k, Some(victim.plain_copy()), rng);
                    } else {
                        self.discover_shop(src.kind, k, rng);
                    }
                }
            }
            BubbleCry => {
                for _ in 0..k {
                    self.random_bonus(i, rng);
                }
            }
            HackerCry => {
                let times = 1 + self.bonus_count();
                for _ in 0..times {
                    let (a, h) = src.scaled(3, 2);
                    self.buff(a, h, |u| u.id != id);
                }
            }
            KeywordBoarCry if src.cry => {
                if let Some(j) = self.pick(rng, |u| u.is(256)) {
                    // The displayed value already includes the opening keywords.
                    // Local snapshots advance in steps of two (four when golden).
                    let n = if let (Some(shown), Some(initial)) =
                        (src.script.0, src.keyword_baseline)
                    {
                        shown
                            .saturating_add((self.bonus_count() - i32::from(initial)) * 2 * k)
                            .clamp(0, 128)
                    } else {
                        (1 + self.bonus_count()) * 2 * k
                    };
                    self.gems_on(j, n, 0);
                }
            }
            PirateHealthCry => {
                if let Some(j) = self.pick(rng, |u| u.id != id && u.is(128)) {
                    let (_, h) = src.amounts(0, 2);
                    for _ in 0..k {
                        self.gain(j, 0, h);
                    }
                }
            }
            OrcCry => {
                if let Some(j) = self.pick(rng, |u| u.id != id) {
                    if !matches!(src.script.0,Some(n) if n>0) { self.missing(Pool::OrcProgress); }
                    let atk = src.script.0.filter(|&x| x > 0).unwrap_or(2 * k);
                    self.gain(j, atk, src.script.1.filter(|&x| x > 0).unwrap_or(atk));
                }
            }
            EchoDragon => {
                if let Some(j) = self.pick(rng, |u| u.id != id && (!src.dragon_only || u.is(DRAGON))) {
                    let target = self.b[j].id;
                    for _ in 0..k {
                        self.echo_roar(target, rng);
                    }
                }
            }
            DiscoverDemon => {
                for _ in 0..k {
                    if let Some(demon) = self.discover_candidate(Pool::Demon, rng) {
                        let card = self.discovered(Some(demon));
                        self.add_cards(1, card, rng);
                        self.hurt_hero(demon.tier);
                    }
                }
            }
            ElementCry => self.draw(Pool::Element, k, rng),
            DrawCry => self.draw(Pool::Cry, k, rng),
            OddCry => {
                for pool in [Pool::One, Pool::Three, Pool::Five] {
                    self.draw(pool, k, rng)
                }
            }
            GemTeamCry => self.play_gems(2 * k, |v| v.id != id),
            SpellCryDr | SpellCryDrRally | OneSpellCry => self.add_spells(k, rng),
            RecruitCry => {
                let (a, h) = self.cast_scaled(src, 6);
                self.hand_buff(a, h, Some(rng));
            }
            TwoSpellCry => self.add_spells(2 * k, rng),
            DragonStart => self.buff(k, k, |v| v.id != id && v.is(DRAGON)),
            DuoDeity => self.buff_team_gods(4 * k),
            DeityCry => self.buff_gods(2 * k, k, 0),
            GemCry => {
                self.gems.0 += k;
                self.gems.1 += k
            }
            GoldDr | GoldLow | GoldFish | GoldBuddy => {
                let n = if src.kind == GoldDr && src.gold {
                    BOARD
                } else {
                    k as usize
                };
                for _ in 0..n {
                    let Some(j) = self.pick(rng, |v| {
                        v.can_upgrade()
                            && v.id != id
                            && match src.kind {
                                GoldDr => v.dr,
                                GoldLow => (1..=6).contains(&v.tier),
                                GoldBuddy => v.buddy,
                                _ => v.is(8),
                            }
                    }) else {
                        break;
                    };
                    self.upgrade_body(j)
                }
            }
            UndeadCry => self.aura(UNDEAD, k, 0),
            Cat => {
                let cat = Unit {
                    card_key: Unit::printed_key("BG_CFM_315t"),
                    attack: k,
                    health: k,
                    max_health: k,
                    base: (k, k, 0),
                    tribes: BEAST,
                    tier: 1,
                    gold: src.gold,
                    attacked: src.attacked,
                    ..Default::default()
                };
                self.summon(i + 1, cat, true, rng);
            }
            _ if src.unknown_cry && src.part_cry == PartCry::None => self.missing(Pool::BattlecryEffect),
            _ if src.cry => {}
            _ => return,
        }
        for j in 0..self.n {
            let w = self.b[j];
            if w.kind == DragonListener && w.health > 0 {
                let n = 3 * w.mult();
                self.buff(n, n, |v| v.is(DRAGON))
            }
        }
    }
    // Keep card bodies free of new auras. Read the effective values for selection,
    // discard and stat transfer, then let summon apply the board aura exactly once.
    fn hand_body(&self, index: usize) -> Unit {
        let mut v = self.held()[index];
        if index < self.hand.len() && v.is(BEAST) {
            v.buff(-self.opening_beast.0, -self.opening_beast.1);
        }
        if index < self.hand.len() && v.is(UNDEAD) {
            v.attack = v.attack.saturating_sub(self.opening_undead);
        }
        v
    }
    fn hand_stats(&self, v: Unit) -> (i32, i32) {
        let (mut a, mut h) = (v.attack, v.health);
        if v.is(UNDEAD) {
            a = a.saturating_add(self.undead);
        }
        if v.is(BEAST) {
            a = a.saturating_add(self.hand_beast.0);
            h = h.saturating_add(self.hand_beast.1);
        }
        (a, h)
    }
    fn held(&self) -> &[Unit] {
        if self.changed_hand.is_empty() {
            self.hand
        } else {
            &self.changed_hand
        }
    }
    // Only the corresponding event advances the watermark. Generic buffs do not.
    fn sync_growth(&self, v: &mut Unit) {
        v.sync_pitcher(self.pitchers);
        let total = match v.kind {
            DiscardDuke => self.discard_count,
            Scribe => self.scribe_deaths,
            EternalKnight => self.knights_lost,
            Automaton => self.automatons,
            PainCollector => self.pain_points,
            _ => return,
        };
        let delta = total.saturating_sub(v.growth_applied).max(0);
        let (a, h) = v.growth_stats(delta);
        v.buff(a, h);
        v.growth_applied = total.max(v.growth_applied);
    }
    fn mark_hand_growth(&mut self, i: usize, total: i32) {
        if self.changed_hand.is_empty() {
            self.changed_hand = self.hand.to_vec();
        }
        self.changed_hand[i].growth_applied = total;
    }
    fn gain_hand(&mut self, index: usize, a: i32, h: i32, seen: u8) {
        if self.changed_hand.is_empty() {
            self.changed_hand = self.hand.to_vec();
        }
        let held = &mut self.changed_hand[index];
        held.buff(a, h);
        if h <= 0 || held.kind == TitanKeeper {
            return;
        }
        for i in 0..self.n {
            let v = self.b[i];
            if v.kind == TitanKeeper && seen & (1 << i) == 0 {
                self.gain_from(i, 0, h.saturating_mul(v.mult()), seen);
            }
        }
    }
    fn hand_buff(&mut self, a: i32, h: i32, random: Option<&mut Rng>) {
        let mut choices = (0..self.held().len()).filter(|&i| self.spent & (1 << i) == 0);
        let randomized = random.is_some();
        let pick = if let Some(r) = random {
            r.next(choices.clone().count())
        } else {
            0
        };
        if let Some(mut i) = choices.nth(pick) {
            if randomized && self.trace_side != 0 && self.pending_scouts == 1 << i &&
                a > 0 && h > 0 && trace::unchanged_scout(self, self.held()[i]) {
                if let Some(other) = (0..self.held().len()).find(|&j| j != i && self.spent & (1 << j) == 0) {
                    i = other;
                }
            }
            self.gain_hand(i, a, h, 0)
        }
    }
    // Gifts are generated for the other seat. Its actual hand and burn events are hidden.
    // Isolate reward RNG so an invisible gift never changes attack targeting in a trial.
    fn partner_draw(&mut self, count: i32, majority: bool) {
        let mut rng = Rng::new(self.gift_seed);
        let pool = if majority { Pool::Shop } else { Pool::Rattle };
        let mut mask = 0u32;
        if majority {
            let mut best = 0;
            for bit in 0..11 {
                let tribe = 1u32 << bit;
                if self.available_tribes != 0 && self.available_tribes & tribe == 0 { continue; }
                let n = self.partner.iter().filter(|u| u.health > 0 && u.is(tribe)).count();
                if n > best {
                    best = n;
                    mask = tribe;
                } else if n == best && n > 0 {
                    mask |= tribe;
                }
            }
        }
        for _ in 0..count {
            let gift = if majority {
                if mask == 0 {
                    if self.partner.is_empty() && !self.partner_known { self.missing(Pool::PartnerBoard); }
                    None
                } else {
                    let tribe = (0..11)
                        .map(|bit| 1u32 << bit)
                        .filter(|t| t & mask != 0)
                        .nth(rng.next(mask.count_ones() as usize))
                        .unwrap();
                    self.roll(pool, &mut rng, |u| u.is(tribe))
                }
            } else {
                self.roll(pool, &mut rng, |_| true)
            };
            if let Some(card) = gift {
                self.pass_minion(card);
            } else {
                self.gifts.unknown += 1;
                self.queue_delivery(Delivery::Unknown,1);
            }
        }
        self.gift_seed = rng.0;
    }
    fn has_capacity_info(&self) -> bool {
        !self.hand_incomplete || self.slots.contains(&-9)
    }
    fn missing(&mut self, pool: Pool) {
        self.missing_pools |= 1u64 << pool as u8;
    }
    // Call only after checking the effect has a legal target. A populated pool
    // can still lack a matching tier, tribe or golden variant.
    fn roll(&mut self, pool: Pool, rng: &mut Rng, accepts: impl Fn(&Unit) -> bool) -> Option<Unit> {
        let choices = self.pools[pool as usize];
        let n = choices.iter().filter(|v| accepts(v)).count();
        if n == 0 {
            self.missing(pool);
            return None;
        }
        choices.iter().filter(|v| accepts(v)).nth(rng.next(n)).copied()
    }
    fn draw_gold(&mut self, pool: Pool, count: i32, rng: &mut Rng) {
        for _ in 0..count {
            if !self.room_for_reward() {
                break;
            }
            let Some(mut v) = self.roll(pool, rng, |v| v.can_upgrade()) else { break };
            v.upgrade();
            self.add_cards(1, Some(v), rng);
        }
    }
    fn candidates(&mut self, pool: Pool) -> &'h [Unit] {
        let choices = self.pools[pool as usize];
        if choices.is_empty() {
            self.missing(pool);
        }
        choices
    }
    fn draw(&mut self, pool: Pool, count: i32, rng: &mut Rng) {
        if count <= 0 || !self.room_for_reward() {
            return;
        }
        let choices = self.candidates(pool);
        if choices.is_empty() {
            self.missing_minions(count.min(10), false, rng);
            return;
        }
        for _ in 0..count {
            if !self.room_for_reward() {
                break;
            }
            let choice = choices[rng.next(choices.len())];
            if matches!(pool, Pool::MinorWarp) && choice.tier == 0 {
                self.add_slots(1, None, WARP_SPELL, rng);
            } else {
                self.add_cards(1, Some(choice), rng);
            }
        }
    }
    fn chromatic_whelps(&mut self, k: i32, rng: &mut Rng) {
        // Local client CARD table BG34_634t .. BG34_638t, not tavern stock.
        let choices = [
            ("BG34_634t", BlueWhelp, 4, 4),
            ("BG34_635t", BlackWhelp, 4, 6),
            ("BG34_636t", GreenWhelp, 3, 5),
            ("BG34_637t", BronzeWhelp, 5, 3),
            ("BG34_638t", RedWhelp, 6, 4),
        ];
        for _ in 0..k {
            let (id, kind, a, h) = choices[rng.next(choices.len())];
            let v = Unit {
                card_key: Unit::printed_key(id),
                kind,
                attack: a,
                health: h,
                max_health: h,
                base: (a, h, 0),
                tier: 3,
                tribes: DRAGON,
                cry: true,
                ..Default::default()
            };
            self.add_cards(1, Some(v), rng);
        }
    }
    fn receive_gems(&mut self, count: i32, rng: &mut Rng) {
        // Copies are not another acquisition source for this same effect.
        let copies: i32 = self
            .live()
            .iter()
            .filter(|u| u.health > 0 && u.kind == GemCopy)
            .map(|u| u.mult())
            .sum();
        self.add_spells(count.saturating_mul(1 + copies), rng);
    }
    fn add_spells(&mut self, count: i32, rng: &mut Rng) {
        self.add_cards(count, None, rng)
    }
    fn seed_hand_growth(&mut self) {
        if self.discard_count > 0 || self.knights_lost > 0 || self.scribe_deaths > 0 || self.automatons > 0 {
            for i in 0..self.hand.len() {
                if self.hand[i].kind == DiscardDuke { self.mark_hand_growth(i, self.discard_count); }
                if self.hand[i].kind == EternalKnight { self.mark_hand_growth(i, self.knights_lost); }
                if self.hand[i].kind == Automaton { self.mark_hand_growth(i, self.automatons); }
                if self.hand[i].kind == Scribe { self.mark_hand_growth(i, self.scribe_deaths); }
            }
        }
        for v in self
            .hand
            .iter()
            .chain(&self.b[..self.n])
            .chain(self.tavern.iter())
        {
            if let Some((i, n)) = v.pitcher() {
                self.pitchers[i] = self.pitchers[i].max(n);
            }
        }
        self.ooze_step = self
            .hand
            .iter()
            .chain(self.live())
            .map(Unit::ooze_step)
            .max()
            .unwrap_or(1)
            .max(self.ooze_step)
            .max(1);
    }
    fn add_oozes(&mut self, count: i32, rng: &mut Rng) {
        let ooze = Unit {
            kind: Ooze,
            card_key: Unit::printed_key("BG36_305"),
            attack: 2,
            health: 1,
            max_health: 1,
            base: (2, 1, 0),
            tier: 1,
            tribes: ABERRATION,
            ..Default::default()
        };
        self.add_cards(count, Some(ooze), rng);
    }
    fn chest_prize(&mut self, rng: &mut Rng) -> Option<i32> {
        let tier = self.tier;
        let eligible = |v: &Unit| v.tribes != 0 && v.tier <= tier && v.can_upgrade();
        let mut prize = self.roll(Pool::Shop, rng, eligible)?;
        if self.trace_side != 0 && std::mem::take(&mut self.replay_chest_scout) {
            if let Some(v) = self.pools[Pool::Shop as usize].iter().find(|v| v.kind == Scout && eligible(v)) {
                prize = *v;
            }
        }
        prize.upgrade();
        let index = self.store_in_hand(prize)?;
        if prize.kind == Scout { self.pending_scouts |= 1 << index; }
        Some(index)
    }
    fn chest(&mut self, advance: i32, rng: &mut Rng) {
        if self.hand_incomplete {
            // Replacing a visible chest does not require an empty hand slot.
            // Do not infer order, capacity or additional boxes from a partial hand.
            if (1..=5).contains(&self.partial_chest) {
                self.partial_chest = (self.partial_chest - advance).max(0);
                if self.partial_chest == 0 {
                    // A hidden draw must not shift attack or hand target rolls.
                    let mut draw = Rng::new(self.gift_seed ^ 0x94d049bb133111eb);
                    if self.chest_prize(&mut draw).is_some() { self.card_added(rng); }
                }
            }
            return;
        }
        // Compact before saving a position: reusing a spent hand index must not
        // shift a generated chest during replacement.
        self.generated_slots.retain(|&slot| slot < 0 || self.spent & (1 << slot) == 0);
        // Keep chest progress in its slot so discard copies carry the remaining turns.
        // -2 is an unknown timer; -3 belongs to a different locked reward.
        let is_chest = |slot: i32| slot == -2 || (-8..=-4).contains(&slot);
        let slots = self.adjusted_slots.as_deref().unwrap_or(self.slots);
        let (opening, position) = if let Some((i, &slot)) = slots
            .iter()
            .enumerate()
            .find(|&(i, &v)| self.consumed & (1 << i) == 0 && is_chest(v))
        {
            if slot == -2 {
                return;
            }
            if slot + advance < -3 {
                self.adjusted_slots
                    .get_or_insert_with(|| self.slots.to_vec())[i] += advance;
                return;
            }
            (true, i)
        } else if let Some(i) = self.generated_slots.iter().position(|&v| is_chest(v)) {
            let slot = self.generated_slots[i];
            if slot == -2 {
                return;
            }
            if slot + advance < -3 {
                self.generated_slots[i] += advance;
                return;
            }
            (false, i)
        } else {
            self.add_slots(1, None, -8 + i32::from(self.chest_discount), rng);
            return;
        };
        // Opening replaces the box in place, even at ten cards. A following
        // rightmost discard must still see the same cards to the right of it.
        let replacement = self.chest_prize(rng).unwrap_or(-1);
        if self.exhausted { return; }
        if opening {
            self.adjusted_slots.get_or_insert_with(|| self.slots.to_vec())[position] = replacement;
        } else {
            self.generated_slots[position] = replacement;
        }
        self.card_added(rng);
    }
    fn add_tempests(&mut self, count: i32, rng: &mut Rng) {
        let tempest = Unit {
            kind: ElementCry,
            card_key: Unit::printed_key("BGS_123"),
            cry: true,
            attack: 2,
            health: 2,
            max_health: 2,
            base: (2, 2, 0),
            tier: 4,
            tribes: ELEMENTAL,
            ..Default::default()
        };
        self.add_cards(count, Some(tempest), rng)
    }
    // Keep the opening slots borrowed. Generated cards are always newer and may be pulled before discard.
    fn add_cards(&mut self, count: i32, minion: Option<Unit>, rng: &mut Rng) {
        self.add_slots(count, minion, -1, rng)
    }
    fn occupied_opening_slots(&mut self) -> usize {
        self.generated_slots
            .retain(|&slot| slot < 0 || self.spent & (1 << slot) == 0);
        let occupied = self.adjusted_slots.as_deref().unwrap_or(self.slots)
            .iter()
            .enumerate()
            .filter(|&(i, &slot)| {
                self.consumed & (1 << i) == 0 && (slot < 0 || self.spent & (1 << slot) == 0)
            })
            .count();
        occupied
    }
    fn room_for_reward(&mut self) -> bool {
        self.has_capacity_info() && self.occupied_opening_slots() + self.generated_slots.len() < 10
    }
    fn add_slots(&mut self, count: i32, minion: Option<Unit>, non_minion: i32, rng: &mut Rng) {
        if !self.has_capacity_info() {
            return;
        }
        let occupied = self.occupied_opening_slots();
        for _ in 0..count.max(0) {
            if occupied + self.generated_slots.len() >= 10 {
                break;
            }
            let slot = if let Some(v) = minion {
                let Some(index) = self.store_in_hand(v) else { return };
                index
            } else {
                non_minion
            };
            self.generated_slots.push(slot);
            self.card_added(rng);
        }
    }
    fn store_in_hand(&mut self, mut v: Unit) -> Option<i32> {
        self.sync_growth(&mut v);
        if self.changed_hand.is_empty() {
            self.changed_hand = self.hand.to_vec();
        }
        if self.changed_hand.len() < 32 {
            self.changed_hand.push(v);
            return Some(self.changed_hand.len() as i32 - 1);
        }
        // An opened box can put a generated card in the original slot order.
        // Never reuse its storage while any such slot still references it.
        let slots = self.adjusted_slots.as_deref().unwrap_or(self.slots);
        let Some(i) = (self.hand.len()..32).find(|&i| {
            self.spent & (1 << i) != 0 && !slots.contains(&(i as i32))
        }) else {
            self.exhausted = true;
            return None;
        };
        self.generated_slots.retain(|&slot| slot != i as i32);
        self.reserves.retain(|&(_, index)| index != i);
        self.spent &= !(1 << i);
        self.pending_scouts &= !(1 << i);
        self.changed_hand[i] = v;
        Some(i as i32)
    }
    fn card_added(&mut self, rng: &mut Rng) {
        for i in 0..self.n {
            let w = self.b[i];
            if w.health <= 0 {
                continue;
            }
            match w.kind {
                HandQuest if self.b[i].mission(15, 1) => {
                    let n = 5 * w.mult();
                    self.spells.0 += n;
                    self.spells.1 += n;
                }
                HandPirate => {
                    let (a, h) = w.amounts(2, 2);
                    for _ in 0..w.mult() {
                        if let Some(j) = self.pick(rng, |u| u.id != w.id && u.is(128)) {
                            self.gain(j, a, h)
                        }
                    }
                }
                HandPirates => {
                    let (a, h) = w.amounts(2, 3);
                    for _ in 0..w.mult() {
                        self.buff(a, h, |u| u.is(128))
                    }
                }
                HandDeity => {
                    let (a, h) = w.scaled(5, 5);
                    self.buff_gods(a, h, 0);
                }
                _ => {}
            }
        }
    }
    #[cfg(test)]
    fn discard_pair(&mut self) -> bool {
        self.discard_pair_with(&mut Rng::new(1))
    }
    fn discard_pair_with(&mut self, rng: &mut Rng) -> bool {
        if !self.has_capacity_info() {
            return false;
        }
        let mut slots = self
            .adjusted_slots
            .as_deref()
            .unwrap_or(self.slots)
            .iter()
            .enumerate()
            .rev()
            .filter(|&(i, &slot)| {
                self.consumed & (1 << i) == 0 && (slot < 0 || self.spent & (1 << slot) == 0)
            });
        self.generated_slots
            .retain(|&slot| slot < 0 || self.spent & (1 << slot) == 0);
        let generated = self.generated_slots.len().min(2);
        let mut pair = [-1; 2];
        for (item, slot) in pair.iter_mut().zip(self.generated_slots.iter().rev()) {
            *item = *slot;
        }
        let mut mask = 0;
        for item in &mut pair[generated..] {
            let Some((i, &slot)) = slots.next() else {
                return false;
            };
            mask |= 1 << i;
            *item = slot;
        }
        // Never skip an unknown rightmost card to discard a visible one farther left.
        if pair.contains(&-9) {
            return false;
        }
        self.consumed |= mask;
        self.generated_slots
            .truncate(self.generated_slots.len() - generated);
        // Both cards leave before any return-to-hand effects resolve.
        for index in pair {
            if index >= 0 {
                self.spent |= 1 << index;
            }
        }
        // A returned copy can reuse the other discarded slot before its trigger runs.
        let cards = pair.map(|i| (i >= 0).then(|| self.hand_body(i as usize)));
        for (index, discarded) in pair.into_iter().zip(cards) {
            self.discard_count += 1;
            self.gift_event(Gift::Discards);
            for j in 0..self.held().len() {
                let v = self.held()[j];
                if v.kind == DiscardDuke && self.spent & (1 << j) == 0 {
                    let (a, h) = v.growth_stats(1);
                    self.mark_hand_growth(j, self.discard_count);
                    self.gain_hand(j, a, h, 0);
                }
            }
            if let Some(v) = discarded.filter(|v| v.kind == Ooze) {
                let step = self.ooze_step.max(v.ooze_step());
                let a = step.saturating_mul(2);
                for (god, _, _) in &mut self.sleeping {
                    god.buff(a, step);
                }
                self.buff(a, step, |_| true);
                self.ooze_step = step.saturating_add(1);
            }
            for i in 0..self.n {
                let w = self.b[i];
                if w.health <= 0 {
                    continue;
                }
                let k = w.mult();
                match w.kind {
                    PartnerDiscard if index != WARP_SPELL && !discarded.is_some_and(|v| v.timewarped)
                        && self.b[i].use_charge(k) => {
                        if let Some(v) = discarded {
                            self.pass_minion(v.plain_copy());
                        } else if index == UNKNOWN_REWARD {
                            self.gifts.unknown += 1;
                            self.queue_delivery(Delivery::Unknown, 1);
                        } else {
                            self.gifts.other += 1;
                            self.queue_delivery(Delivery::Spell,1);
                        }
                    }
                    DiscardDuke => {
                        self.b[i].growth_applied = self.discard_count;
                        let (a, h) = w.growth_stats(1);
                        self.gain(i, a, h)
                    }
                    DiscardCopy if self.b[i].use_charge(3 * k) => {
                        self.add_slots(1, discarded, index.min(-1), rng);
                    }
                    DiscardFriends => self.buff(4 * k, 4 * k, |u| u.id != w.id),
                    DiscardDeity => self.buff_gods(4 * k, 4 * k, w.id),
                    DiscardGrowth => {
                        let a = w.script.0.unwrap_or(k).max(k);
                        let h = w.script.1.unwrap_or(k).max(k);
                        self.buff_gods(a, h, 0);
                        self.b[i].script = (Some(a.saturating_add(k)), Some(h.saturating_add(k)));
                    }
                    DiscardStats => {
                        if let Some(v) = discarded {
                            let (a, h) = self.hand_stats(v);
                            self.gain(i, a.saturating_mul(k), h.saturating_mul(k));
                            self.grant(i, bonus_flags(v.flags))
                        }
                    }
                    Tormentor | DeityScale => {
                        let delta = if w.kind == Tormentor { 3 * k } else { 4 * k };
                        self.b[i].script.0 = Some(w.script.0.unwrap_or(delta).saturating_add(delta))
                    }
                    _ => {}
                }
            }
        }
        true
    }
    // A summoned card leaves hand before summon listeners run. Overflow still
    // resolves on the full board without consuming the card or its reserve link.
    fn summon_from_hand(&mut self, index: usize, at: usize, v: Unit, rng: &mut Rng) -> bool {
        if self.spent & (1 << index) != 0 {
            return false;
        }
        if self.n == BOARD {
            return self.summon(at, v, true, rng);
        }
        self.spent |= 1 << index;
        self.reserves.retain(|&(_, slot)| slot != index);
        self.summon(at, v, true, rng)
    }
    fn pull(&mut self, src: Unit, at: usize, rng: &mut Rng) -> bool {
        if self.n == BOARD {
            return false;
        }
        let mut chosen = None;
        let mut best = i32::MIN;
        let mut ties = 0;
        for (i, v) in self.held().iter().enumerate() {
            if self.spent & (1 << i) != 0 || src.kind == Forager && !v.is(8) {
                continue;
            }
            let (a, h) = self.hand_stats(self.hand_body(i));
            let score = match src.kind {
                Forager => a,
                HandGift => 0,
                _ => h,
            };
            if score > best {
                best = score;
                chosen = Some(i);
                ties = 1
            } else if score == best {
                ties += 1;
                if rng.next(ties) == 0 {
                    chosen = Some(i)
                }
            }
        }
        let Some(i) = chosen else { return false };
        let mut v = self.hand_body(i);
        v.attacked = src.attacked;
        match src.kind {
            HandGift => {
                let n = 7 * src.mult();
                v.buff(n, n)
            }

            _ => {}
        }
        if self.summon_from_hand(i, at, v, rng) {
            if matches!(src.kind, Bass | Shredder) {
                self.grant(at.min(self.n - 1), 2)
            }
            true
        } else {
            false
        }
    }
    fn prepare_god(&mut self, god: Option<Unit>) {
        let Some(mut v) = god else { return };
        let Some(left @ 0..=4) = v.script.0 else {
            return;
        };
        if v.health <= 0
            || !matches!(v.kind, Cthun | Nzoth | OldGod)
            || self.live().iter().any(|u| u.deity)
        {
            return;
        }
        v.deity = true;
        v.script.0 = None;
        self.sleeping.push((v, BOARD, left as u8));
    }
    // Consume before the immediate attack: its own deaths can make space again.
    fn launch_shot(&mut self, enemy: &mut Team, rng: &mut Rng) -> Option<()> {
        if !self.shot_ready || self.n == BOARD { return Some(()); }
        self.shot_ready = false;
        let (mut missile, fresh) = if let [card] = self.pools[Pool::LoadedShot as usize] {
            (*card, false)
        } else {
            self.missing(Pool::LoadedShot);
            let tier = self.tier;
            let Some(mut card) = self.roll(Pool::Shop, rng, |v| v.tier <= tier) else { return Some(()) };
            self.apply_shop_growth(&mut card);
            (card, true)
        };
        // A revealed cannon payload carries its pre-aura stats. Random shop
        // estimates already receive this aura in summon(fresh = true).
        if !fresh && missile.is(UNDEAD) { missile.buff(self.undead, 0); }
        missile.attacked = true;
        if self.summon(self.n, missile, fresh, rng) && self.live().iter().any(|u| u.id == self.serial && u.attack > 0) {
            let id = self.serial;
            if let Some(j) = enemy.pick(rng, |u| !has(u.flags, Keyword::Stealth)) {
                let j = if self.trace_side != 0 { trace::target(self, enemy, id, j) } else { j };
                attack_target(self, enemy, id, enemy.b[j].id, rng)?;
            }
        }
        Some(())
    }
    fn summon_tentacle(&mut self, n: i32, rng: &mut Rng) {
        let token = Unit {
            card_key: Unit::printed_key("BG23_HERO_201pt"),
            attack: n, health: n, max_health: n, flags: 1,
            base: (n, n, 1), tier: 1, tribes: BEAST,
            ..Default::default()
        };
        self.summon(self.n, token, true, rng);
    }
    fn available_space(&mut self, rng: &mut Rng) {
        // Wait until the whole death wave (including deathrattles and rebirths)
        // has settled. Consume the batch before summoning so it cannot loop.
        if self.n < BOARD {
            if let Some(n) = self.pending_tentacle.take() {
                self.summon_tentacle(n, rng);
            }
        }
        if self.n == 0 && !self.fermented.is_empty() {
            for copy in std::mem::take(&mut self.fermented) {
                self.summon(self.n, copy, false, rng);
            }
        }
        if self.n < BOARD {
            if let Some((copy, at)) = self.revival.take() {
                self.summon(at, copy, false, rng);
            }
        }
        if self.n == BOARD {
            for (_, at, left) in &mut self.sleeping {
                if *left == 0 { *at = BOARD; }
            }
        }
        while self.n < BOARD {
            let Some(i) = self.sleeping.iter().position(|(_, _, left)| *left == 0) else {
                break;
            };
            let (v, at, _) = self.sleeping.remove(i);
            if v.kind == Nzoth {
                self.awake_nzoth = Some((self.serial + 1, v.attack, v.health));
            }
            if self.summon(at, v, false, rng) && v.kind == Cthun {
                let id = self.serial;
                let n = self
                    .live()
                    .iter()
                    .filter(|u| u.id != id && u.health > 0)
                    .count() as i32;
                if n > 0 {
                    let god = self.b[self.pos(id).unwrap()];
                    // Allocate each remainder uniformly without replacement, separately
                    // for attack and health. Listeners see two distinct stat gains.
                    let attack = god.attack.saturating_mul(god.mult());
                    let health = god.health.saturating_mul(god.mult());
                    let targets = if self.trace_side != 0 && (attack % n != 0 || health % n != 0) {
                        trace::split_targets(self, id, [attack, health], n)
                    } else { None };
                    let (mut extra_a, mut extra_h) = (attack % n, health % n);
                    let mut remaining = n;
                    for j in 0..self.n {
                        if self.b[j].id == id || self.b[j].health <= 0 { continue; }
                        let mut share = |total: i32, extras: &mut i32| {
                            let bonus = *extras > 0 && (*extras == remaining || rng.next(remaining as usize) < *extras as usize);
                            *extras -= i32::from(bonus);
                            total / n + i32::from(bonus)
                        };
                        // Consume the ordinary rolls even when the replay identifies recipients.
                        let random = (share(attack, &mut extra_a), share(health, &mut extra_h));
                        let (a, h) = targets.map_or(random, |[am, hm]| (
                            attack / n + i32::from(am & (1 << j) != 0),
                            health / n + i32::from(hm & (1 << j) != 0),
                        ));
                        remaining -= 1;
                        if a > 0 { self.gain(j, a, 0); }
                        if h > 0 { self.gain(j, 0, h); }
                    }
                    if self.trace_side != 0 { trace::finish_awaken(self, id); }
                }
            }
        }
        if self.n == BOARD {
            return;
        }
        while self.n < BOARD {
            let Some(i) = self.live().iter().position(|v| {
                v.health > 0
                    && (v.magnetic_text.prototype != [0; 2]
                        || (v.kind == Prototype || v.kind == Forager && !self.held().is_empty())
                            && v.counter == 0)
            }) else {
                break;
            };
            let src = self.b[i];
            if src.magnetic_text.prototype != [0; 2] && (src.kind != Prototype || src.counter != 0)
            {
                let gold = src.magnetic_text.prototype[0] == 0;
                self.b[i].magnetic_text.prototype[gold as usize] -= 1;
                self.machine(
                    i + 1,
                    Unit { gold, ..src },
                    src.flags & !src.base.2 & 0x2ff,
                    rng,
                );
                continue;
            }
            self.b[i].counter = 1;
            if src.kind == Prototype {
                self.machine(i + 1, src, src.flags & !src.base.2 & 0x2ff, rng);
                continue;
            }
            for j in 0..src.mult() {
                if !self.pull(src, i + 1 + j as usize, rng) {
                    break;
                }
            }
        }
    }
    // Lists are immutable once attached: exact copies may share a list, ordinary rebirth drops it.
    fn rattles(&self, handle: u16) -> &[Rattle] {
        let index = handle as usize - 1;
        if index < self.prepared.len() {
            &self.prepared[index]
        } else {
            &self.inherited[index - self.prepared.len()]
        }
    }
    fn carries(&self, v: Unit, kind: Effect) -> bool {
        v.extra != 0 && self.rattles(v.extra).iter().any(|r| r.kind == kind)
    }
    fn attach(&mut self, i: usize, items: &[Rattle]) {
        if items.is_empty() {
            return;
        }
        let v = self.b[i];
        let mut next = if v.extra == 0 {
            Vec::new()
        } else {
            self.rattles(v.extra).to_vec()
        };
        if next.len() + items.len() > 128 || self.inherited.len() >= 512 {
            self.exhausted = true;
            return;
        }
        next.extend_from_slice(items);
        self.inherited.push(next);
        self.b[i].extra = (self.prepared.len() + self.inherited.len()) as u16;
        self.b[i].dr = true;
    }
    fn copy_rattles(&mut self, i: usize, src: Unit, repeats: i32) {
        let mut items = Vec::new();
        if src.dr
            && !matches!(src.kind, Plain | Hurricane | Fish | FishSkin | RattleMimic)
            && src.has_source_rattle()
        {
            items.push(Rattle {
                cunning: false,
                stored: src.stored,
                kind: src.kind,
                gold: src.gold,
                script: src.script,
            })
        }
        if src.extra != 0 {
            items.extend_from_slice(self.rattles(src.extra))
        }
        for _ in 0..repeats {
            self.attach(i, &items)
        }
    }
    fn trigger(&mut self, src: Unit, at: usize, enemy: &mut Team, rng: &mut Rng) -> usize {
        self.trigger_from(src, at, None, enemy, rng)
    }
    fn trigger_from(&mut self, src: Unit, at: usize, old: Option<&[u32; BOARD]>, enemy: &mut Team, rng: &mut Rng) -> usize {
        if self.exhausted || self.trigger_depth as usize >= self.rattle_gaps.len() {
            self.exhausted = true;
            return 0;
        }
        let depth = self.trigger_depth as usize;
        self.rattle_gaps[depth] = at.min(self.n) as u8;
        self.trigger_depth += 1;
        let initial = self.n;
        let repeats = 1 + self
            .live()
            .iter()
            .filter(|u| u.kind == Titus && u.health > 0)
            .map(|u| u.mult())
            .sum::<i32>();
        for _ in 0..repeats {
            if self.exhausted {
                break;
            }
            if src.has_source_rattle() {
                self.trigger_once(src, self.rattle_gaps[depth] as usize, old, enemy, rng);
            }
            if src.extra != 0 {
                for n in 0..self.rattles(src.extra).len() {
                    if self.exhausted {
                        break;
                    }
                    let Rattle {
                        cunning,
                        kind,
                        gold,
                        script,
                        stored,
                    } = self.rattles(src.extra)[n];
                    let copied = Unit {
                        kind,
                        gold,
                        script,
                        extra: 0,
                        stored,
                        ..src
                    };
                    self.trigger_once(copied, self.rattle_gaps[depth] as usize, old, enemy, rng);
                    // Cunning announces the copied effect before resolution (trigger_once)
                    // and its own completed deathrattle afterwards, even when inherited.
                    if cunning { self.gift_event(Gift::Deaths); }
                }
            }
        }
        self.trigger_depth -= 1;
        self.n.saturating_sub(initial)
    }
    fn trigger_once(&mut self, src: Unit, mut at: usize, old: Option<&[u32; BOARD]>, enemy: &mut Team, rng: &mut Rng) {
        if self.trace_side != 0 { trace::both(self,enemy,"rattle",src.id,0); }
        if src.dr { self.gift_event(Gift::Deaths); }
        if src.kind == UnknownRattle { self.missing(Pool::CopiedRattle); return; }
        let k = src.mult();
        {
            let token = match src.kind {
                EarthMemory => Some((1, 1, 1, 0, ELEMENTAL)),
                Ape => {
                    let (a, h) = self.cast_scaled(src, 2);
                    Some((1, a, h, 0, BEAST))
                }
                Cubs => Some((2 * k, 0, 1, 1, BEAST)),
                Plants => Some((2 * k, 1, 1, 0, 0)),
                Rats => Some((2, 3 * k, 2 * k, 0, BEAST)),
                Turtle => Some((1, 2 * k, 3 * k, 1, BEAST)),
                Tentacle => Some((k, 1, 1, 0, ABERRATION)),
                Microbot => Some((1, k, k, 0, MECH)),
                Egg => Some((k, 3, 3, 0, UNDEAD)),
                Skeletons => Some((2 * k, 1, 1, 0, UNDEAD)),
                RitualSkeleton => Some((1, 1, 1, 0, UNDEAD)),
                Hand => Some((k, 2, 1, 16, UNDEAD)),
                StrongTentacles => Some((2 * k, src.attack.saturating_add(1), 1, 0, ABERRATION)),
                Caretaker => Some((5 * k, 1, 1, 0, UNDEAD)),
                _ => None,
            };
            if let Some((n, a, h, flags, tribes)) = token {
                let rat = src.kind == Rats;
                let printed = match src.kind {
                    EarthMemory => "BG22_HERO_001p_t1et",
                    Ape => "BG37_330t",
                    Cubs => "BG26_800t",
                    Plants => "BG_UNG_999t2t1",
                    Rats => "BG19_010",
                    Turtle => "BG19_010t",
                    Tentacle | StrongTentacles => "BGFYM_002t",
                    Microbot => "BG_BOT_312t",
                    Egg => "BG_RLK_833t",
                    Skeletons | RitualSkeleton | Caretaker => "BG_ICC_026t",
                    Hand => "BG25_010t",
                    _ => unreachable!(),
                };
                let u = Unit {
                    card_key: Unit::printed_key(printed),
                    attack: a,
                    health: h,
                    max_health: h,
                    flags,
                    tribes,
                    tier: if rat { 2 } else { 1 },
                    base: match src.kind {
                        StrongTentacles => (1, 1, 0),
                        Ape => (k, k, 0),
                        _ => (a, h, flags),
                    },
                    kind: if rat { Turtle } else { Plain },
                    gold: matches!(src.kind, Rats | Turtle | Microbot | Ape) && src.gold,
                    dr: rat,
                    printed_dr: rat,
                    attacked: src.attacked,
                    ..Default::default()
                };
                for _ in 0..n {
                    if self.summon(at, u, true, rng) {
                        at += 1
                    } else if src.kind == Caretaker {
                        self.aura(UNDEAD, 1, 0)
                    }
                }
            }
            match src.kind {
                Cruiser => {
                    if let Some(n) = src.script.1.filter(|&v| v > 0) {
                        if let Some(j) = self.live().iter().position(|u| u.health > 0) {
                            self.gain(j, n, n);
                        }
                    }
                }
                SpiritRaptor => {
                    let memory = src.script.0.unwrap_or(0);
                    for _ in 0..k {
                        for divisor in [1000, 100, 10, 1] {
                            if let Some(power) = Objective::invocation((memory / divisor) % 10) {
                                power.apply(self, enemy, rng);
                            }
                        }
                    }
                }
                FrostGlobe => {
                    // BG26_537: a tier-five 2/1 with +2/+1 per Elemental played.
                    let h = self.elementals_played.saturating_add(1);
                    let a = h.saturating_mul(2);
                    let frost = Unit {
                        card_key: Unit::printed_key("BG26_537"),
                        attack: a,
                        health: h,
                        max_health: h,
                        base: (2, 1, 0),
                        tier: 5,
                        tribes: ELEMENTAL,
                        attacked: src.attacked,
                        ..Default::default()
                    };
                    self.summon(at, frost, true, rng);
                }
                GiftAttack | GiftHealth => {
                    if let Some(j) = self.pick(rng, |v| v.id != src.id) {
                        let (a, h) = if src.kind == GiftAttack { (src.attack, 0) } else { (0, src.max_health) };
                        let target = if self.trace_side != 0 {
                            trace::gift_target(self, src.id, a, h).unwrap_or(j)
                        } else { j };
                        self.gain(target, a, h);
                    }
                }
                GiftSpell => self.add_spells(1, rng),
                GiftGolem => {
                    let golem = Unit { attack: src.attack, health: src.max_health, max_health: src.max_health,
                        base: (src.attack, src.max_health, 0), tier: 1, attacked: src.attacked, ..Default::default() };
                    self.summon(at, golem, true, rng);
                }
                PiggyGems => self.receive_gems(2, rng),
                PhylacteryGift => self.buff(src.attack, src.max_health, |u| u.id != src.id),
                PartnerRattle => self.partner_draw(k, false),
                Putricide => {
                    for _ in 0..k {
                        let Some(roll) = random_construct(self.tier, rng) else { break };
                        let card = if self.trace_side != 0 && self.n < BOARD {
                            trace::construct_pick(self, at.min(self.n)).unwrap_or(roll)
                        } else { roll };
                        if self.summon(at, Unit { attacked: src.attacked, ..card }, true, rng) {
                            at += 1;
                        }
                        self.add_cards(1, Some(card), rng);
                    }
                }
                Exploder => {
                    for i in 0..self.n {
                        self.damage_from(i, 5 * k, src, false, true, rng);
                    }
                }
                BoneBaron => self.add_cards(2 * k, Some(Self::skeleton()), rng),
                BoneDrake => self.draw(Pool::Dragon, k, rng),
                KnightCaller => {
                    let knight = Unit { kind: EternalKnight, card_key: Unit::printed_key("BG25_008"),
                        attack: 4 * k, health: 2 * k, max_health: 2 * k, base: (4 * k, 2 * k, 0),
                        tier: 2, gold: src.gold, tribes: UNDEAD, attacked: src.attacked, ..Default::default() };
                    self.summon(at, knight, true, rng);
                }
                ConstructSpell => self.add_spells(k, rng),
                LostSpirit => self.buff(k, 0, |_| true),
                Steadfast => self.buff(k, k, |_| true),
                Moroes => self.buff(4 * k, 6 * k, |u| u.is(UNDEAD)),
                Banshee => {
                    if let Some(j) = self.pick(rng, |u| u.is(UNDEAD)) {
                        self.gain(j, 2 * k, k);
                    }
                }
                Nightmare => {
                    if let Some(i) = self.pick(rng, |v| v.id != src.id && v.is(UNDEAD)) {
                        self.attach(
                            i,
                            &[Rattle {
                                cunning: false,
                                stored: 0,
                                kind: SpawnNightmare,
                                gold: src.gold,
                                script: (None, None),
                            }],
                        )
                    }
                }
                SpawnNightmare => {
                    let v = Unit {
                        card_key: Unit::printed_key("BG37_Giant_822"),
                        kind: Nightmare,
                        gold: src.gold,
                        attack: 8 * k,
                        health: 5 * k,
                        max_health: 5 * k,
                        base: (8 * k, 5 * k, 0),
                        tier: 5,
                        tribes: UNDEAD,
                        dr: true,
                        printed_dr: true,
                        attacked: src.attacked,
                        ..Default::default()
                    };
                    self.summon(at, v, true, rng);
                }
                BoarGems | WarpBoarGems => self.play_gems(3 * k, |v| v.is(256)),
                GemCry => {
                    self.gems.0 += k;
                    self.gems.1 += k
                }
                GemPower => self.gems.0 += k,
                GemHealth => self.gems.1 += 2 * k,
                GoldRight => {
                    // Target the rightmost living positions, even when a selected
                    // body is already golden. Never revive a pending casualty.
                    let mut left = k;
                    for j in (0..self.n).rev() {
                        if self.b[j].health <= 0 { continue; }
                        self.upgrade_body(j);
                        left -= 1;
                        if left == 0 { break; }
                    }
                }
                Menagerie => self.menagerie(
                    src.script.0.unwrap_or(2 * k),
                    src.script.1.unwrap_or(2 * k),
                    rng,
                ),
                Replicator if self.discard_pair_with(rng) => {
                    let v = Unit {
                        card_key: Unit::printed_key("BG37_515"),
                        attack: 12 * k,
                        health: 4 * k,
                        max_health: 4 * k,
                        base: (12 * k, 4 * k, 0),
                        kind: Replicator,
                        dr: true,
                        printed_dr: true,
                        gold: src.gold,
                        tier: 5,
                        tribes: ABERRATION,
                        attacked: src.attacked,
                        ..Default::default()
                    };
                    self.summon(at, v, true, rng);
                }
                Assembler => {
                    self.machine(at, src, 0, rng);
                }
                Earth => {
                    for _ in 0..k {
                        self.buff(src.script.0.unwrap_or(2), src.script.1.unwrap_or(2), |v| {
                            v.is(ELEMENTAL)
                        })
                    }
                }
                DeityScale => {
                    let n = src.script.0.unwrap_or(4 * k);
                    self.buff_gods(n, n, 0)
                }
                LifeGift => self.buff(0, src.script.0.unwrap_or(3 * k), |v| v.id != src.id),
                Tentacle => self.buff(k, 0, |_| true),
                WhelpKeeper => self.chromatic_whelps(k, rng),
                FodderDeath => self.queue_fodder(k, 3),
                UsefulDr => {
                    if self.room_for_reward() || !self.has_capacity_info() { self.missing(Pool::HiddenReward); }
                    self.add_slots(k, None, UNKNOWN_REWARD, rng);
                }
                BananaDr => self.add_spells(2 * k, rng),
                DuoGemDr => {
                    self.gifts.other += i64::from(k);
                    self.queue_delivery(Delivery::Gem,k);
                    self.receive_gems(k, rng);
                }
                TauntGemDr | SpecialGemCryDr => self.receive_gems(k, rng),
                SpellDr | SpellCryDr | SpellCryDrRally => self.add_spells(k, rng),
                TempestAvengeDr => self.add_tempests(k, rng),
                DuoDeity => self.buff_team_gods(4 * k),
                DeityGift => self.buff_gods(2 * k, k, 0),
                Inheritance => self.buff_gods(
                    src.attack.saturating_mul(k),
                    src.max_health.saturating_mul(k),
                    0,
                ),
                Walker => self.aura(UNDEAD, 2 * k, 0),
                Goldrinn => self.grow_all_beasts(6 * k, 6 * k),
                UndeadGift => {
                    if let Some(i) = self.pick(rng, |u| u.is(UNDEAD)) {
                        self.gain(i, k, 2 * k)
                    }
                }
                Air | GiveReborn => {
                    let mut prev = 0;
                    for _ in 0..k {
                        if let Some(i) = self.pick(rng, |u| {
                            u.id != prev
                                && (src.kind == Air
                                    || (u.id != src.id
                                        && u.is(UNDEAD)
                                        && !has(u.flags, Keyword::Reborn)))
                        }) {
                            prev = self.b[i].id;
                            self.grant(i, if src.kind == Air { 7 } else { 16 })
                        }
                    }
                }
                Roar => self.add_spells(k, rng),
                OozeCryDr => self.add_oozes(k, rng),
                ChestDr | ChestAll => self.chest(k, rng),
                ShopChampion => {
                    let (a, h) = src.scaled(12, 12);
                    self.grow_shop(ShopGroup::All, a, h);
                }
                MagneticDr => self.draw(Pool::Magnetic, k, rng),
                DemonDr => self.draw(Pool::Demon, k, rng),
                ElementDr => self.draw(Pool::Element, k, rng),
                SixGift => self.draw(Pool::Six, k, rng),
                UndeadReserve => {
                    for (owner, index) in self.reserves.clone() {
                        if owner != src.id || self.spent & (1 << index) != 0 {
                            continue;
                        }
                        if !self.reserves.contains(&(owner, index)) {
                            continue;
                        }
                        let mut v = self.hand_body(index);
                        v.attacked = src.attacked;
                        if !self.summon_from_hand(index, at, v, rng) {
                            break;
                        }
                        at += 1;
                    }
                }
                RandomDr | RandomUndead | RandomCry | PirateFleet => {
                    let (index, n) = match src.kind {
                        RandomDr => (
                            Pool::Serpent,
                            src.script
                                .0
                                .filter(|&n| (1..=32).contains(&n))
                                .unwrap_or(2 * k),
                        ),
                        RandomUndead => (Pool::Undead, 2 * k),
                        PirateFleet => (
                            Pool::Pirate,
                            src.script
                                .0
                                .filter(|&n| (1..=32).contains(&n))
                                .unwrap_or(4 * k),
                        ),
                        _ => (Pool::Cry, k),
                    };
                    let keep = matches!(src.kind, RandomCry | PirateFleet);
                    for _ in 0..n {
                        if self.n == BOARD && !(keep && self.room_for_reward()) {
                            // Failed summons still fire overflow effects. Only an undead
                            // listener needs a roll when the summoned tribe is unknown.
                            if src.kind == RandomUndead || !self.live().iter().any(|v| v.kind == UndeadGrow) {
                                let mut blocked = Unit::default();
                                if src.kind == RandomUndead { blocked.tribes = UNDEAD; }
                                self.summon(at, blocked, true, rng);
                                continue;
                            }
                        }
                        let pool = self.candidates(index);
                        if !pool.is_empty() {
                            let mut v = pool[rng.next(pool.len())];
                            let copy = v;
                            v.attacked = src.attacked;
                            if self.summon(at, v, true, rng) {
                                at += 1
                            }
                            if keep {
                                self.add_cards(1, Some(copy), rng)
                            }
                        } else if keep {
                            self.missing_minions(1, false, rng);
                        }
                    }
                }
                Shredder | Bass | HandGift => {
                    let n = if src.kind == HandGift { 1 } else { k };
                    for _ in 0..n {
                        if self.pull(src, at, rng) {
                            at += 1
                        } else {
                            break;
                        }
                    }
                }
                Blessing => {
                    for _ in 0..2 * k {
                        self.student_spell(136104, rng)
                    }
                }
                Wyvern => {
                    // Earlier summons in the wave must not replace a dead body's neighbors.
                    let neighbors = if let Some((ids, j)) = old.and_then(|ids| {
                        ids.iter().position(|&id| id == src.id).map(|j| (ids, j))
                    }) {
                        [ids[..j].iter().rev().find_map(|&id| self.pos(id)),
                         ids[j + 1..].iter().find_map(|&id| self.pos(id))]
                    } else {
                        let (left, right) = self.pos(src.id).map_or((at, at), |j| (j, j + 1));
                        [(0..left).rev().find(|&j| self.b[j].health > 0),
                         (right..self.n).find(|&j| self.b[j].health > 0)]
                    };
                    let ids = neighbors.map(|v| v.filter(|&j| self.b[j].cry).map(|j| self.b[j].id));
                    for _ in 0..k {
                        for id in ids.into_iter().flatten() {
                            self.battlecry(id, rng)
                        }
                    }
                }
                NellieShip => {
                    let mut handle = src.stored;
                    while handle != 0 {
                        let [mut pirate, next] = self.stored[handle as usize - 1];
                        handle = next.stored;
                        // The PLAY entity precedes the separate HAND entity. Newly
                        // summoned pirates already see this card-added event.
                        let reward = pirate;
                        pirate.attacked = src.attacked;
                        if self.summon(at, pirate, true, rng) {
                            at += 1;
                        }
                        self.add_cards(1, Some(reward), rng);
                    }
                }
                GraveRobber if src.stored > 0 => {
                    let mut copy = self.stored[src.stored as usize - 1][0];
                    copy.attacked = src.attacked;
                    for _ in 0..k {
                        if self.summon(at, copy, false, rng) {
                            at += 1;
                        }
                    }
                }
                Stitch if src.stored > 0 => {
                    let saved = self.stored[src.stored as usize - 1];
                    for mut copy in saved.into_iter().filter(|v| v.id != 0) {
                        copy.attacked = src.attacked;
                        if self.summon(at, copy, false, rng) {
                            at += 1
                        }
                    }
                }
                Leeroy if src.allied_killer => {
                    if let Some(i) = self.pos(src.killer) {
                        self.b[i].health = 0;
                        self.b[i].killer = src.id;
                        self.b[i].allied_killer = true
                    }
                }
                Leeroy => {
                    if let Some(i) = enemy.pos(src.killer) {
                        enemy.b[i].health = 0;
                        enemy.b[i].killer = src.id
                    }
                }
                Bomb | MechBomb => {
                    let (n, dmg) = if src.kind == Bomb {
                        (k as usize, src.attack)
                    } else {
                        (self.mechs, 4 * k)
                    };
                    for _ in 0..n {
                        if let Some(i) = enemy.pick(rng, |_| true) {
                            enemy.damage(i, dmg, src, false, rng);
                        } else {
                            break;
                        }
                    }
                }
                Apprentice | OldGod => {
                    let mech = src.kind == Apprentice;
                    let n = if mech { self.mechs } else { self.aberrations };
                    let count = if mech { 2 * k } else {
                        src.script.1.filter(|v| (1..=4).contains(v)).unwrap_or(2 * k)
                    };
                    for j in 0..n.min(count as usize) {
                        let mut copy = if mech {
                            self.first_mechs[j].plain_copy()
                        } else {
                            // Y'Shaarj restores the printed body at its last maximum stats,
                            // not a second copy of the old enchantments or death state.
                            let dead = self.first_aberrations[j];
                            let mut v = dead.plain_copy();
                            v.attack = dead.attack;
                            v.health = dead.max_health;
                            v.max_health = dead.max_health;
                            v
                        };
                        copy.attacked = src.attacked;
                        if self.summon(at, copy, mech, rng) {
                            at += 1
                        }
                    }
                }
                Adjacent => {
                    let left = self.pos(src.id).unwrap_or(at);
                    let mut ids = [0; 2];
                    let mut n = 0;
                    for j in [left.checked_sub(1), Some(at)].into_iter().flatten() {
                        if j < self.n && self.b[j].dr && self.b[j].kind != Adjacent {
                            ids[n] = self.b[j].id;
                            n += 1
                        }
                    }
                    if n == 2 && !src.gold {
                        ids.swap(0, rng.next(2));
                        n = 1
                    }
                    for id in &ids[..n] {
                        if let Some(j) = self.pos(*id) {
                            self.trigger(self.b[j], j + 1, enemy, rng);
                        }
                    }
                }
                _ => {}
            }
            for j in 0..self.n {
                let w = self.b[j];
                let m = w.mult();
                match w.kind {
                    Lizard => self.gain(j, 4 * m, 3 * m),
                    Party => self.buff(3 * m, 2 * m, |_| true),
                    _ => {}
                }
            }
        }
    }
    fn reward_kills(&mut self, enemy: &Team, rng: &mut Rng) {
        // Preserve the order of distinct lethal hits without changing positional
        // deathrattle resolution. Tied or unsequenced deaths keep board order.
        let mut victims = [0usize; BOARD];
        let mut n = 0;
        for (i, u) in enemy.live().iter().enumerate() {
            if u.health <= 0 && !u.allied_killer && u.killer != 0 {
                victims[n] = i;
                n += 1;
            }
        }
        if n > 1 {
            victims[..n].sort_by_key(|&i| enemy.b[i].lethal_order);
        }
        for &idx in &victims[..n] {
            let dead = &enemy.b[idx];
            for i in 0..self.n {
                let w = self.b[i];
                if w.health <= 0 {
                    continue;
                }
                match w.kind {
                    SecondKill if w.counter < 2 => {
                        self.b[i].counter += 1;
                        if w.counter == 1 {
                            self.add_cards(w.mult(), Some(dead.plain_copy()), rng);
                        }
                    }
                    KillAttack => self.gain(i, 3 * w.mult(), 0),
                    KillHealth => self.gain(i, 0, 3 * w.mult()),
                    _ => {}
                }
            }
            if let Some(killer) = self
                .live()
                .iter()
                .find(|v| v.id == dead.killer && v.kind == KillHand)
            {
                let n = 4 * killer.mult();
                self.hand_buff(n, n, None)
            }
        }
    }
    fn rider_aura(&mut self, source: u32, delta: i32) {
        for v in &mut self.b[..self.n] {
            if v.id != source && v.health > 0 && v.is(UNDEAD) {
                v.attack = v.attack.saturating_add(delta).max(0);
            }
        }
    }
    fn remove_spell_aura(&mut self, u: Unit) {
        self.spells.0 = (self.spells.0 - u.spell_aura()).max(0);
        self.spells.1 = (self.spells.1 - u.spell_aura()).max(0);
    }
    fn extract(&mut self) -> ([Unit; BOARD], usize) {
        let mut dead = [Unit::default(); BOARD];
        let mut n = 0;
        for i in 0..self.n {
            let u = self.b[i];
            if u.health > 0 {
                self.b[i - n] = u;
                continue;
            }
            self.remove_spell_aura(u);
            dead[n] = u;
            n += 1;
            if u.is(MECH) {
                if self.mechs < 4 {
                    self.first_mechs[self.mechs] = u
                }
                self.mechs += 1
            }
            if u.is(ABERRATION) && !u.deity {
                if self.aberrations < 4 {
                    self.first_aberrations[self.aberrations] = u
                }
                self.aberrations += 1
            }
        }
        self.n -= n;
        for u in &dead[..n] {
            if u.kind == UndeadRider { self.rider_aura(u.id, -u.mult()); }
        }
        (dead, n)
    }
    fn resolve(&mut self, dead: &[Unit], old: [u32; BOARD], enemy: &mut Team, rng: &mut Rng) {
        let mut reborns = [Unit::default(); BOARD];
        let mut keep_reborn_stats = [false; BOARD];
        let mut n = 0;
        // The whole death wave precedes its deathrattles. A newly sleeping god
        // cannot count allies who died in the same wave, regardless of position.
        if !self.sleeping.is_empty() {
            for u in dead.iter().filter(|u| u.is(ABERRATION) && !u.deity) {
                let slot = old.iter().position(|&id| id == u.id).unwrap_or(BOARD);
                for (god, at, left) in &mut self.sleeping {
                    if *left == 0 { continue; }
                    *left -= 1;
                    if *left == 0 && matches!(god.kind, Nzoth | Cthun) { *at = slot; }
                }
            }
        }
        // Only fish already present at the start of this death wave can learn it.
        // Defer copying until all sources have resolved, including effects that
        // make a fish golden. Exclude that source only for the fish it upgraded.
        let mut fish = [(0u32, false, 0u32); BOARD];
        let mut fish_count = 0;
        if dead.iter().any(|u| u.dr && !matches!(u.kind, Fish | FishSkin)) {
            for v in self.live().iter().filter(|v| matches!(v.kind, Fish | FishSkin)) {
                fish[fish_count] = (v.id, v.gold, 0);
                fish_count += 1;
            }
        }
        for &u in dead {
            if u.kind == EternalKnight {
                self.knights_lost = self.knights_lost.saturating_add(1);
                for i in 0..self.n {
                    if self.b[i].kind == EternalKnight {
                        let (a, h) = self.b[i].growth_stats(1);
                        self.b[i].growth_applied = self.knights_lost;
                        self.gain(i, a, h);
                    }
                }
                for j in 0..self.held().len() {
                    let v = self.held()[j];
                    if v.kind == EternalKnight && self.spent & (1 << j) == 0 {
                        let (a, h) = v.growth_stats(1);
                        self.mark_hand_growth(j, self.knights_lost);
                        self.gain_hand(j, a, h, 0);
                    }
                }
            }
            if u.kind == Scribe {
                self.scribe_died();
            }
            let right = old
                .iter()
                .skip_while(|&&id| id != u.id)
                .skip(1)
                .find_map(|&id| self.pos(id))
                .unwrap_or(self.n);
            // A replacement of the most recent attacker can swing next. Older
            // spent slots stay spent even if the last attacker has already died.
            let mut u = u;
            if u.id == self.last_regular_attacker {
                u.attacked = false;
            }
            // Freeze eligible listeners at the death wave. Earlier summons cannot observe
            // deaths that predate them; use ids since summons can also shift positions.
            let mut pending = [0u32; BOARD];
            let mut count = 0;
            for &listener in old.iter().take_while(|&&id| id != 0) {
                let Some(i) = self.pos(listener) else {
                    continue;
                };
                let w = self.b[i];
                let k = w.mult();
                match w.kind {
                    WarpBoar if u.kind == WarpBoar => {
                        let remaining = w.script.0.filter(|&v| (1..=3).contains(&v)).unwrap_or(3);
                        self.b[i].script.0 = Some(if remaining == 1 { 3 } else { remaining - 1 });
                        if remaining == 1 {
                            self.draw_gold(Pool::Beast, k, rng);
                        }
                    }
                    CryptQuest if self.b[i].advance(15, 1) => {
                        self.aura(UNDEAD, w.script.1.unwrap_or(10 * k), 0)
                    }
                    Fiend if u.dr => self.aura(UNDEAD, 2 * k, 0),
                    Hyena if u.is(BEAST) => self.gain(i, 2 * k, 3 * k),
                    DeathSpell if u.dr => self.spells.0 += k,
                    Abomination => self.gain(i, k, 2 * k),
                    InheritAttack => self.gain(i, u.attack.saturating_mul(k), 0),
                    InheritStats if w.counter < k as u8 => {
                        self.b[i].counter += 1;
                        self.gain(i, u.attack, u.max_health)
                    }
                    PartnerAvenge | Grow | Mothership | Traveler | MechAvenge | UndeadReserve
                    | TempestAvengeDr | AvengeGem | AvengeSpell | Sentry | Butcher | DeityAvenge
                    | Snipe | Carrier => {
                        pending[count] = listener;
                        count += 1;
                    }
                    _ => {}
                }
            }
            // Only a real death can put this entity to sleep, never a Macaw replay.
            if u.kind == Nzoth && u.dr && self.awake_nzoth.is_some_and(|(id, _, _)| id == u.id) {
                let (_, attack, health) = self.awake_nzoth.take().unwrap();
                let mut sleeping = u.original();
                sleeping.attack = attack;
                sleeping.health = health;
                sleeping.max_health = health;
                sleeping.flags = Keyword::Taunt as u32;
                sleeping.attacked = false;
                let required = u.script.1.filter(|v| (1..=255).contains(v)).unwrap_or(3);
                self.sleeping.push((sleeping, BOARD, required as u8));
            }
            let mut gap = right;
            if u.dr {
                self.trigger_from(u, right, Some(&old), enemy, rng);
                gap = self.rattle_gaps[0] as usize;
                for (id, gold, source) in &mut fish[..fish_count] {
                    if !*gold && self.pos(*id).is_some_and(|j| self.b[j].gold) {
                        *gold = true;
                        *source = u.id;
                    }
                }
            }
            // A newly constructed BG25_014 triggers after the deathrattles
            // that summoned it. Original listeners already ran above.
            for i in 0..self.n {
                let w = self.b[i];
                if w.kind == Abomination && w.health > 0 && !old.contains(&w.id) {
                    let k = w.mult();
                    self.gain(i, k, 2 * k);
                }
            }
            if self.traps.death_len > 0 {
                self.death_secrets(u, rng);
            }
            // Resolve one death at a time: all its rattles and secrets, then
            // the original avenge listeners in board order, then the next death.
            // Summons can move a listener but cannot join this wave.
            for &listener in &pending[..count] {
                let Some(i) = self.pos(listener) else { continue };
                let w = self.b[i];
                let k = w.mult();
                match w.kind {
                    PartnerAvenge if w.health > 0 => {
                        // The logged trigger counter is authoritative.  Golden
                        // copies double the reward, while the trigger threshold
                        // itself remains the printed three deaths unless the
                        // snapshot contains an explicit progress value.
                        if self.b[i].avenge(3) {
                            self.partner_draw(k, true);
                        }
                    }
                    Grow => self.gain(i, k, k),
                    Mothership | Traveler => {
                        if self.b[i].avenge(if w.kind == Traveler { 3 } else { 4 }) {
                            self.draw(
                                if w.kind == Mothership {
                                    Pool::Protoss
                                } else {
                                    Pool::MinorWarp
                                },
                                k,
                                rng,
                            );
                        }
                    }
                    MechAvenge | UndeadReserve => {
                        if self.b[i].avenge(if w.kind == MechAvenge { 3 } else { 4 }) {
                            if w.kind == MechAvenge {
                                self.draw(Pool::Mech, k, rng)
                            } else {
                                self.generated_slots
                                    .retain(|&slot| slot < 0 || self.spent & (1 << slot) == 0);
                                let first = self.generated_slots.len();
                                self.draw(Pool::Undead, k, rng);
                                for &index in &self.generated_slots[first..] {
                                    self.reserves.push((w.id, index as usize));
                                }
                            }
                        }
                    }
                    TempestAvengeDr => {
                        if self.b[i].avenge(3) {
                            self.add_tempests(k, rng)
                        }
                    }
                    AvengeGem | AvengeSpell => {
                        self.b[i].counter += 1;
                        if self.b[i].counter == if w.kind == AvengeGem { 5 } else { 4 } {
                            self.b[i].counter = 0;
                            if w.kind == AvengeGem {
                                self.receive_gems(k, rng);
                                self.gems.0 += k;
                                self.gems.1 += k
                            } else {
                                self.spells.0 += k;
                                self.spells.1 += 2 * k
                            }
                        }
                    }
                    Sentry if self.b[i].avenge(4) => self.grant(i, 17),
                    Butcher if self.b[i].avenge(4) => self.add_spells(k, rng),
                    DeityAvenge | Snipe => {
                        self.b[i].counter += 1;
                        if self.b[i].counter == if w.kind == Snipe { 4 } else { 3 } {
                            self.b[i].counter = 0;
                            if w.kind == Snipe {
                                for _ in 0..k {
                                    if let Some(j) = enemy.highest(rng) {
                                        enemy.damage(j, w.attack, w, false, rng);
                                    }
                                }
                            } else {
                                self.buff_gods(7 * k, 7 * k, 0)
                            }
                        }
                    }
                    Carrier => {
                        self.b[i].counter += 1;
                        if self.b[i].counter < 4 {
                            continue;
                        }
                        self.b[i].counter = 0;
                        // Script 2 is the current value for both stats, not just health.
                        let value = w.script.1.filter(|&n| n > 0).unwrap_or(7 * k);
                        self.b[i].script.1 = Some(value.saturating_add(7 * k));
                        let token = Unit {
                            card_key: Unit::printed_key("BG31_HERO_802pt1t"),
                            gold: w.gold,
                            attack: value,
                            health: value,
                            max_health: value,
                            base: (5 * k, 5 * k, 0),
                            tier: 1,
                            tribes: MECH,
                            attacked: w.attacked,
                            ..Default::default()
                        };
                        if self.summon(i + 1, token, true, rng) && i < gap {
                            gap += 1
                        }
                    }
                    _ => {}
                }
            }
            if has(u.flags, Keyword::Reborn) {
                let mut v = if u.full_reborn { u } else { u.original() };
                v.health = if u.full_reborn { u.max_health } else { 1 };
                if u.has_gift(Gift::Reborn) && !u.full_reborn {
                    // Keep the final stats and keywords, not unrelated attached text.
                    v.attack = u.attack;
                    v.health = u.max_health;
                    v.max_health = u.max_health;
                    v.flags = u.flags;
                    v.growth_applied = u.growth_applied;
                    keep_reborn_stats[n] = true;
                }
                v.killer = 0;
                v.allied_killer = false;
                v.flags &= !16;
                reborns[n] = v;
                self.reborn_gaps[n] = gap as u8;
                n += 1;
                self.pending_reborns = n;
            }
        }
        for &(id, _, upgraded_by) in &fish[..fish_count] {
            let Some(i) = self.live().iter().position(|v| v.id == id && matches!(v.kind, Fish | FishSkin)) else { continue };
            for &source in dead {
                if source.dr && source.id != upgraded_by && !matches!(source.kind, Fish | FishSkin) {
                    self.copy_rattles(i, source, self.b[i].mult());
                }
            }
        }
        self.pending_reborns = 0;
        for (offset, &v) in reborns[..n].iter().enumerate() {
            let i = self.reborn_gaps[offset] as usize;
            if self.summon(i + offset, v, !v.full_reborn && !keep_reborn_stats[offset], rng) {
                if self.trace_side != 0 { trace::one(self,"reborn",self.serial); }
                let Some(j) = self.pos(self.serial) else {
                    continue;
                };
                for source in 0..self.n {
                    let w = self.b[source];
                    if w.kind == Jelly && w.health > 0 {
                        self.gain(source, 2 * w.mult(), 3 * w.mult());
                    }
                    if w.kind == RebornAttack && w.health > 0 {
                        self.gain(j, w.attack.saturating_mul(w.mult()), 0)
                    }
                }
            }
        }
    }
    fn start(&mut self, id: u32, enemy: &mut Team, rng: &mut Rng) {
        let Some(i) = self.pos(id) else { return };
        if self.b[i].active_gifts != 0 { self.gift_start(id, enemy, rng); }
        let Some(i) = self.pos(id) else { return };
        let u = self.b[i];
        let k = u.mult();
        match u.kind {
            Cruiser => {
                let Some(ship) = self.ship_upgrades(u) else { return };
                for &damage in &ship.cannons {
                    for _ in 0..if u.double_cannon { 2 } else { 1 } {
                        let Some(j) = enemy.highest(rng) else { return };
                        enemy.damage(j, damage, u, false, rng);
                    }
                }
            }
            SandMirage => {
                let target = if u.stored > 0 {
                    Some(self.stored[u.stored as usize - 1][0])
                } else {
                    self.partner_copy(false, rng)
                };
                if let Some(mut copy) = target {
                    if u.gold {
                        copy.upgrade();
                    }
                    self.replace_body(i, copy);
                }
            }
            Mantid => {
                let n = self.representatives(rng, Plain, BOARD).1;
                for _ in 0..n * k as usize {
                    let (a, h) = u.amounts(5, 5);
                    self.gain(i, a, h);
                    self.random_bonus(i, rng);
                }
            }
            Hurricane => {
                let mut remaining = 2;
                for j in 0..self.n {
                    let other = self.b[j];
                    if other.health > 0 && other.dr && other.kind != Hurricane {
                        self.copy_rattles(i, other, k);
                        remaining -= 1;
                        if remaining == 0 {
                            break;
                        }
                    }
                }
            }
            Elder => {
                if self.representatives(rng, Plain, 4).1 >= 4 {
                    let a = self.live().iter().map(|v| v.attack).max().unwrap_or(0);
                    let h = self.live().iter().map(|v| v.health).max().unwrap_or(0);
                    self.gain(i, a.saturating_mul(k), h.saturating_mul(k))
                }
            }
            Mythrax => {
                let (picks, n) = self.representatives(rng, Mythrax, 3);
                for &j in &picks[..n] {
                    let v = self.b[j];
                    self.gain(i, v.attack.saturating_mul(k), v.health.saturating_mul(k))
                }
            }
            Chameleon if i > 0 => {
                let Some(&left) = self.b[..i].iter().rev().find(|u| u.health > 0) else { return };
                self.replace_body(i, left);
                if u.gold {
                    self.upgrade_body(i);
                }
            }
            DragonScale => {
                let (a, h) = self.cast_scaled(u, 2);
                self.buff(a, h, |v| v.is(DRAGON));
            }
            OpeningShot => {
                if let Some(j) = enemy.highest(rng) {
                    enemy.damage(j, u.attack.saturating_mul(k), u, false, rng);
                }
            }
            Ring => {
                for _ in 0..2 * k {
                    self.student_spell(109230, rng);
                }
            }
            Choral | ChoralNeighbors | HandAttack => {
                let mut a: i32 = 0;
                let mut h: i32 = 0;
                for j in 0..self.held().len() {
                    if self.spent & (1 << j) != 0 {
                        continue;
                    }
                    let (attack, health) = self.hand_stats(self.hand_body(j));
                    if u.kind == HandAttack {
                        a = a.max(attack)
                    } else {
                        a = a.saturating_add(attack);
                        h = h.saturating_add(health)
                    }
                }
                let (a, h) = (a.saturating_mul(k), h.saturating_mul(k));
                if u.kind == ChoralNeighbors {
                    for j in 0..self.n {
                        if i.abs_diff(j) == 1 && self.b[j].is(8) {
                            self.gain(j, a, h)
                        }
                    }
                } else {
                    self.gain(i, a, h)
                }
            }
            Stitch => {
                let mut saved = [Unit::default(); 2];
                for (slot, j) in [i.checked_sub(1), Some(i + 1)]
                    .into_iter()
                    .take(k as usize)
                    .enumerate()
                {
                    if let Some(j) = j.filter(|&j| j < self.n && self.b[j].kind != Stitch) {
                        saved[slot] = self.b[j];
                        self.b[j].health = 0;
                        self.b[j].killer = id;
                        self.b[j].allied_killer = true;
                    }
                }
                self.stored.push(saved);
                self.b[i].stored = self.stored.len() as u16;
            }
            Barrier | FullReborn => {
                let count = self.n;
                for j in [i.checked_sub(1), Some(i + 1)]
                    .into_iter()
                    .flatten()
                    .filter(|&j| j < count)
                {
                    let v = &mut self.b[j];
                    if u.kind == Barrier {
                        if has(v.flags, Keyword::Shield) {
                            v.layers += 1 + k as u8
                        }
                        self.grant(j, 2)
                    } else if (j > i || u.gold) && v.is(UNDEAD) {
                        v.full_reborn = true;
                        self.grant(j, 16)
                    }
                }
            }
            CopyDeity => {
                for j in 0..self.n {
                    let v = self.b[j];
                    if v.deity && j != i {
                        self.gain(i, v.attack.saturating_mul(k), v.health.saturating_mul(k))
                    }
                }
            }
            Blast => {
                for _ in 0..k {
                    for j in 0..self.n {
                        if i != j
                            && self.damage_from(j, 3, u, false, true, rng)
                            && self.b[j].health <= 0
                        {
                            self.b[j].allied_killer = true
                        }
                    }
                    for j in 0..enemy.n {
                        enemy.damage(j, 3, u, false, rng);
                    }
                }
            }
            Roadrunner => {
                let ids = self.ids();
                for _ in 0..k {
                    for &other in &ids {
                        if let Some(j) = self.pos(other) {
                            if self.b[j].dr {
                                self.trigger(self.b[j], j + 1, enemy, rng);
                            }
                        }
                    }
                }
            }
            BeastStart => self.aura(BEAST, k, 0),
            DragonStart => self.buff(k, k, |v| v.id != id && v.is(DRAGON)),
            DragonShield => {
                let mut prior = 0;
                for _ in 0..k {
                    if let Some(j) = self.pick(rng, |v| v.id != id && v.id != prior && v.is(DRAGON))
                    {
                        let j=if k==1 && self.trace_side!=0 {trace::opening_pick(self,None,Some(id)).unwrap_or(j)} else {j};
                        prior = self.b[j].id;
                        self.gain(j, 2, 2);
                        self.grant(j, 2)
                    }
                }
            }
            Edges => {
                for _ in 0..k {
                    let a = self.b[0].attack;
                    let h = self.b[self.n - 1].health;
                    self.gain(i, a, h)
                }
            }
            Neighbors | WarpNeighbors | Guard => {
                let count = self.n;
                for j in [i.checked_sub(1), Some(i + 1)]
                    .into_iter()
                    .flatten()
                    .filter(|&j| j < count)
                {
                    let v = self.b[j];
                    if matches!(u.kind, Neighbors | WarpNeighbors) {
                        self.gain(i, v.attack.saturating_mul(k), v.health.saturating_mul(k))
                    } else if j < i || u.gold {
                        self.gain(j, 0, v.attack)
                    }
                }
            }
            CloneSelf => {
                for _ in 0..k {
                    self.summon(i + 1, u, false, rng);
                }
            }
            BigCleave => self.gain(i, u.attack.saturating_mul(k), u.health.saturating_mul(k)),
            _ => {}
        }
    }
}
fn settle(a: &mut Team, b: &mut Team, rng: &mut Rng) -> Option<()> {
    for _ in 0..64 {
        if a.exhausted || b.exhausted {
            return None;
        }
        if a.traps.offender != 0 {
            a.resolve_reckoning(b);
        }
        if b.traps.offender != 0 {
            b.resolve_reckoning(a);
        }
        if !a.live().iter().chain(b.live()).any(|u| u.health <= 0) {
            a.available_space(rng);
            b.available_space(rng);
            if a.shot_ready { a.launch_shot(b, rng)?; }
            if b.shot_ready { b.launch_shot(a, rng)?; }
            return Some(());
        }
        let ai = a.ids();
        let bi = b.ids();
        a.reward_kills(b, rng);
        b.reward_kills(a, rng);
        let (ad, an) = a.extract();
        let (bd, bn) = b.extract();
        if a.trace_side != 0 {
            for u in &ad[..an] { trace::both(a,b,"death",u.id,0); }
            for u in &bd[..bn] { trace::both(b,a,"death",u.id,0); }
        }
        let grow = |team: &mut Team| {
            for i in 0..team.n {
                if team.b[i].kind == Carrion {
                    team.gain(i, (an + bn) as i32 * team.b[i].mult(), 0);
                }
            }
        };
        grow(a);
        grow(b);
        a.resolve(&ad[..an], ai, b, rng);
        b.resolve(&bd[..bn], bi, a, rng)
    }
    None
}
fn splash(b: &mut Team, j: usize, src: Unit, dmg: i32, rng: &mut Rng) {
    let mut targets = [j.saturating_sub(1), j + 1];
    if j == 0 {
        targets.swap(0, 1)
    }
    let n = (j > 0) as usize + (j + 1 < b.n) as usize;
    if n == 2 && !src.gold {
        targets.swap(0, rng.next(2))
    }
    for &i in &targets[..n.min(src.mult() as usize)] {
        b.damage(i, dmg, src, false, rng);
    }
}
#[derive(Clone, Copy, PartialEq)]
enum Trap {
    Matrix,
    DoubleMatrix,
    Cobra,
    RebornCobra,
    Snakes,
    Pack,
    Copy,
}
#[derive(Clone, Copy, PartialEq)]
enum DeathTrap {
    Effigy,
    Avenge,
    Redemption,
    BetterRedemption,
    Salvation,
}
#[derive(Default, Clone, Copy)]
pub(super) struct Traps {
    reckoning: bool,
    offender: u32,
    ice_health: i32,
    immune: bool,
    death_order: [Option<DeathTrap>; 5],
    death_len: usize,
    deaths: u8,
    order: [Option<Trap>; 8],
    len: usize,
}
impl Traps {
    pub(super) fn for_side(side: &Side) -> Self {
        let mut traps = Self::compile(&side.effects);
        if side.effects.iter().any(|id| id == "TB_Bacon_Secrets_12") {
            traps.ice_health = side.health;
        }
        traps
    }
    pub(super) fn final_hit(&self, prior: i32, amount: i32) -> i32 {
        if self.ice_health > 0 && prior.saturating_add(amount) >= self.ice_health {
            0
        } else {
            amount
        }
    }
    pub(super) fn compile(effects: &[String]) -> Self {
        let mut result = Self::default();
        for id in effects {
            if id == "TB_Bacon_Secrets_14" {
                result.reckoning = true;
                continue;
            }
            let death = match id.as_str() {
                "TB_Bacon_Secrets_05" => Some(DeathTrap::Effigy),
                "TB_Bacon_Secrets_08" => Some(DeathTrap::Avenge),
                "TB_Bacon_Secrets_10" => Some(DeathTrap::Redemption),
                "TB_Bacon_Secrets_10b" => Some(DeathTrap::BetterRedemption),
                "TB_Bacon_Secrets_11" => Some(DeathTrap::Salvation),
                _ => None,
            };
            if let Some(kind) = death {
                if result.death_len < result.death_order.len() {
                    result.death_order[result.death_len] = Some(kind);
                    result.death_len += 1;
                }
                continue;
            }
            let trap = match id.as_str() {
                "TB_Bacon_Secrets_07" => Trap::Matrix,
                "TB_Bacon_Secrets_07b" => Trap::DoubleMatrix,
                "TB_Bacon_Secrets_01" => Trap::Cobra,
                "TB_Bacon_Secrets_01b" => Trap::RebornCobra,
                "TB_Bacon_Secrets_02" => Trap::Snakes,
                "TB_Bacon_Secrets_15" => Trap::Pack,
                "TB_Bacon_Secrets_04" | "TB_Bacon_Secrets_15b" => Trap::Copy,
                _ => continue,
            };
            if result.len < result.order.len() {
                result.order[result.len] = Some(trap);
                result.len += 1;
            }
        }
        result
    }
}
impl Team<'_> {
    fn resolve_reckoning(&mut self, enemy: &mut Team) {
        let id = std::mem::take(&mut self.traps.offender);
        if let Some(i) = enemy.pos(id) {
            self.traps.reckoning = false;
            enemy.b[i].health = 0;
            enemy.b[i].killer = 0;
            enemy.b[i].allied_killer = false;
        }
    }
    fn death_secrets(&mut self, dead: Unit, rng: &mut Rng) {
        self.traps.deaths = self.traps.deaths.saturating_add(1);
        let mut pending = 0;
        for slot in 0..self.traps.death_len {
            let Some(kind) = self.traps.death_order[slot] else {
                continue;
            };
            if kind == DeathTrap::Effigy {
                if self.n < BOARD {
                    // A missing cost is not zero. Never move a failed roll to a later death.
                    if let Some(cost) = dead.mana_cost {
                        let pool = self.candidates(Pool::EffigyCost);
                        let lo = pool.partition_point(|v| v.mana_cost < Some(cost));
                        let hi = pool.partition_point(|v| v.mana_cost <= Some(cost));
                        if hi > lo {
                            self.summon(self.n, pool[lo + rng.next(hi - lo)], true, rng);
                        } else {
                            self.missing(Pool::EffigyCost);
                        }
                    }
                    continue;
                }
            } else if kind == DeathTrap::Avenge {
                if let Some(i) = self.pick(rng, |_| true) {
                    self.gain(i, 3, 2);
                    continue;
                }
            } else if kind == DeathTrap::Salvation && self.traps.deaths > 2 {
                continue;
            } else if self.n < BOARD && (kind != DeathTrap::Salvation || self.traps.deaths == 2) {
                let exact = kind == DeathTrap::BetterRedemption;
                let mut v = if exact { dead } else { dead.original() };
                v.killer = 0;
                v.allied_killer = false;
                v.health = if kind == DeathTrap::Redemption {
                    1
                } else {
                    v.max_health
                };
                self.summon(self.n, v, !exact, rng);
                continue;
            }
            self.traps.death_order[pending] = Some(kind);
            pending += 1;
        }
        self.traps.death_len = pending;
    }
    fn defend_secrets(&mut self, j: usize, rng: &mut Rng) {
        let mut pending = 0;
        for slot in 0..self.traps.len {
            let Some(trap) = self.traps.order[slot] else {
                continue;
            };
            let target = self.b[j];
            let shield = matches!(trap, Trap::Matrix | Trap::DoubleMatrix);
            if (shield && has(target.flags, Keyword::Shield)) || (!shield && self.n == BOARD) {
                self.traps.order[pending] = Some(trap);
                pending += 1;
                continue;
            }
            match trap {
                Trap::Matrix | Trap::DoubleMatrix => {
                    self.grant(j, Keyword::Shield as u32);
                    if trap == Trap::DoubleMatrix {
                        self.b[j].layers = 1;
                    }
                }
                Trap::Pack | Trap::Copy => {
                    let mut copy = target;
                    if trap == Trap::Pack {
                        copy.attack = 3;
                        copy.health = 3;
                        copy.max_health = 3;
                        copy.gem_stats = (0, 0);
                    }
                    self.summon(self.n, copy, false, rng);
                }
                Trap::Snakes | Trap::Cobra | Trap::RebornCobra => {
                    let (n, attack, health, flags) = match trap {
                        Trap::Snakes => (3, 1, 1, 0),
                        Trap::RebornCobra => (1, 2, 3, 64 | 16),
                        _ => (1, 2, 3, 64),
                    };
                    let snake = Unit {
                        card_key: Unit::printed_key(if n == 3 { "BG_EX1_554t" } else { "BG_EX1_170" }),
                        attack,
                        health,
                        max_health: health,
                        flags,
                        base: (attack, health, flags),
                        tier: 1,
                        tribes: BEAST,
                        ..Default::default()
                    };
                    for _ in 0..n {
                        self.summon(self.n, snake, true, rng);
                    }
                }
            }
        }
        self.traps.len = pending;
    }
}
fn swing(a: &mut Team, b: &mut Team, id: u32, rng: &mut Rng) -> Option<bool> {
    if a.pos(id).is_none() {
        return Some(false);
    }
    let forced = b
        .live()
        .iter()
        .any(|v| has(v.flags, Keyword::Taunt) && !has(v.flags, Keyword::Stealth));
    let Some(j) = b.pick(rng, |v| {
        !has(v.flags, Keyword::Stealth) && (!forced || has(v.flags, Keyword::Taunt))
    }) else {
        return Some(false);
    };
    let j=if a.trace_side!=0 {trace::target(a,b,id,j)} else {j};
    attack_target(a, b, id, b.b[j].id, rng)
}
// An immediate attack keeps its original target even if a deathrattle inserts a replacement.
fn attack_target(
    a: &mut Team,
    b: &mut Team,
    id: u32,
    target_id: u32,
    rng: &mut Rng,
) -> Option<bool> {
    let (Some(i), Some(j)) = (a.pos(id), b.pos(target_id)) else {
        return Some(false);
    };
    if a.trace_side != 0 { trace::both(a,b,"attack",id,target_id); }
    if b.traps.len != 0 {
        b.defend_secrets(j, rng);
    }
    let target = b.b[j];
    a.b[i].flags &= !128;
    let u = a.b[i];
    let k = u.mult();
    for s in 0..a.n {
        let w = a.b[s];
        if w.kind == BlessAttack && w.id != id && u.is(BEAST) {
            for _ in 0..w.mult() {
                a.student_spell(136104, rng)
            }
        }
        if w.kind == GemRally && (u.rally || u.magnetic_text.has_rally || u.gift_rally()) {
            a.play_gems(3 * w.mult(), |_| true)
        }
        if w.kind == AttackBuff {
            a.buff(5 * w.mult(), 0, |v| v.id == id || v.id == w.id)
        }
    }
    if has(target.flags, Keyword::Taunt) {
        for s in 0..b.n {
            let w = b.b[s];
            if w.kind == TauntGuard {
                b.buff(w.mult(), w.mult(), |_| true)
            }
        }
    }
    if target.kind == ImpQuest && b.b[j].mission(5, 1) {
        b.draw_gold(Pool::Demon, target.mult(), rng);
    }
    if target.kind == SpellDefend {
        b.add_spells(target.mult(), rng)
    }
    let defense = target.magnetic_text;
    let printed = if target.kind == ShieldFriend {
        target.mult()
    } else {
        0
    };
    for count in std::iter::once(printed)
        .chain(std::iter::repeat(1).take(defense.protect as usize))
        .chain(std::iter::repeat(2).take(defense.protect_gold as usize))
    {
        let mut prior = 0;
        for _ in 0..count {
            if let Some(x) = b.pick(rng, |v| v.id != target.id && v.id != prior) {
                prior = b.b[x].id;
                b.grant(x, 2)
            }
        }
    }
    if u.has_gift(Gift::Feed) { a.queue_fodder(1, 3); }
    if u.has_gift(Gift::Gems) { a.receive_gems(2, rng); }
    if u.has_gift(Gift::Majority) && a.room_for_reward() {
        if let Some(tribe) = a.majority_tribe(rng) {
            if let Some(card) = a.roll(Pool::Shop, rng, |v| v.is(tribe)) { a.add_cards(1, Some(card), rng); }
        }
    }
    if u.magnetic_text.has_rally {
        for n in 0..a.bonuses(u.magnetic_text).len() {
            let bonus = a.bonuses(u.magnetic_text)[n];
            if bonus.kind == TribeRally {
                for repeat in 0..bonus.repeats {
                    let (atk, hp) = bonus.values(u.magnetic_text.rallies, repeat);
                    a.menagerie(atk, hp, rng);
                }
            }
        }
        a.b[i].magnetic_text.rallies = u.magnetic_text.rallies.saturating_add(1);
    }
    match u.kind {
        Cruiser => {
            if let Some(ship) = a.ship_upgrades(u) {
                for &value in &ship.volleys {
                    a.buff(value, 0, |v| v.id != id);
                }
            }
        }
        GolemRally => {
            // BG30_MagicItem_442t: tier one, no tribe, immediately to the owner’s right.
            let owner = a.b[i];
            let attack = owner.attack.saturating_mul(k);
            let health = owner.health.saturating_mul(k);
            let token = Unit {
                card_key: Unit::printed_key("BG30_MagicItem_442t"),
                attack,
                health,
                max_health: health,
                base: (1, 1, 0),
                tier: 1,
                attacked: true,
                ..Default::default()
            };
            if a.summon(i + 1, token, true, rng) {
                let token_id = a.serial;
                attack_target(a, b, token_id, target.id, rng)?;
                if b.pos(target.id).is_none() {
                    return Some(a.pos(id).is_some());
                }
            }
        }
        TribeRally => {
            for _ in 0..k {
                let (x, y) = a.b[i].script;
                let step = a.b[i].growth_step;
                let atk = x.unwrap_or(step);
                let hp = y.unwrap_or(atk);
                let preferred = if a.trace_side != 0 && k == 1 { trace::rally_targets(a, atk, hp) } else { 0 };
                let (picks, n) = a.ranked_representatives(rng, Plain, BOARD, preferred);
                for &j in &picks[..n] { a.gain(j, atk, hp); }
                a.b[i].script = (
                    Some(atk.saturating_add(step)),
                    Some(hp.saturating_add(step)),
                );
            }
        }
        DuoDeity => a.buff_team_gods(4 * k),
        Roar => a.add_spells(k, rng),
        OozeRally => a.add_oozes(k, rng),
        ChestAll => a.chest(k, rng),
        SixGift => a.draw(Pool::Six, k, rng),
        CampShade => {
            for _ in 0..k {
                if let Some(j) = b.pick(rng, |_| true) {
                    a.add_cards(1, Some(b.b[j].plain_copy()), rng);
                }
            }
        }
        BeastRally => a.draw(Pool::Beast, k, rng),
        DragonRally => a.draw(Pool::Dragon, k, rng),
        GemHandRally => a.receive_gems(k, rng),
        FodderCryRally => a.queue_fodder(k, 3),
        SpellRally | SpellCryDrRally => a.add_spells(k, rng),
        Colossus => {
            let amount = u.script.0.unwrap_or(2 * k);
            for x in [j.checked_sub(1), Some(j + 1)].into_iter().flatten() {
                if x < b.n {
                    b.damage(x, amount, u, false, rng);
                }
            }
            settle(a, b, rng)?
        }
        StealAttack => a.gain(i, b.b[j].attack.saturating_mul(k), 0),
        Multiply if u.counter < 2 => {
            a.b[i].counter += 1;
            let v = a.b[i];
            a.gain(i, v.attack.saturating_mul(k), v.health.saturating_mul(k))
        }
        Strip => {
            b.b[j].flags &= b.b[j].base.2;
            b.b[j].layers = 0;
        }
        Splash => {
            let src = a.b[i];
            b.damage(j, src.attack, src, false, rng);
            splash(b, j, src, src.attack, rng);
            settle(a, b, rng)?
        }
        GemFriends | WarpGemFriends => {
            a.play_gems(k * if u.kind == GemFriends { 1 } else { 2 }, |v| v.id != id)
        }
        FourGems | OneGem => {
            a.play_gems(k * if u.kind == FourGems { 4 } else { 1 }, |v| v.id == id)
        }
        GemGrowth => {
            a.gems.0 += k;
            a.gems.1 += k
        }
        HealthSpell => a.spells.1 += k,
        RallySpell => {
            a.spells.0 += k;
            a.spells.1 += k
        }
        TierAttack => a.gain(i, a.tier * k, 0),
        GoldenCleave if a.live().iter().any(|v| v.gold && v.id != id) => a.grant(i, 2),
        Rightmost => {
            for _ in 0..k {
                // Lock both targets for this pair, then rescan after it resolves.
                let last_dr = a.live().iter().rev().find(|v| v.health > 0 && v.dr).map(|v| v.id);
                let last_cry = a.live().iter().rev().find(|v| v.health > 0 && v.cry).map(|v| v.id);
                if let Some(cid) = last_cry {
                    a.battlecry(cid, rng);
                    settle(a, b, rng)?;
                }
                if let Some(j) = last_dr.and_then(|cid| a.pos(cid)) {
                    a.trigger(a.b[j], j + 1, b, rng);
                    settle(a, b, rng)?
                }
            }
        }
        Macaw => {
            if let Some(v) = a.live().iter().copied().find(|v| v.id != id && v.dr) {
                for _ in 0..k {
                    if let Some(p) = a.pos(v.id) {
                        a.trigger(a.b[p], p + 1, b, rng);
                        settle(a, b, rng)?
                    }
                }
            }
        }
        _ => {}
    }
    let (Some(i), Some(j)) = (a.pos(id), b.pos(target.id)) else {
        return Some(false);
    };
    let src = a.b[i];
    let defender = b.b[j];
    if b.damage(j, src.attack, src, true, rng) {
        a.damage_reward(i, defender.hit_amount(src.attack, true), rng);
        a.b[i].flags &= !(Keyword::Venomous as u32)
    }
    if matches!(src.kind, Cleave | BigCleave | GoldenCleave) {
        for x in [j.checked_sub(1), Some(j + 1)].into_iter().flatten() {
            if x < b.n && b.damage(x, src.attack, a.b[i], false, rng) {
                a.b[i].flags &= !32
            }
        }
    }
    if src.kind == Overkill && b.b[j].health < 0 {
        let excess = -b.b[j].health;
        splash(b, j, src, excess, rng)
    }
    let mut safe = src.kind == SafeAttack || src.has_gift(Gift::Immune);
    for w in &mut a.b[..a.n] {
        if w.kind == SafeFirst && w.counter < w.mult() as u8 {
            safe = true;
            w.counter += 1
        }
    }
    if !safe && a.damage(i, defender.attack, defender, false, rng) {
        b.damage_reward(j, defender.attack, rng);
        b.b[j].flags &= !32
    }
    if src.kind == Frail { a.b[i].health = 0; }
    for j in 0..a.n {
        if a.b[j].kind == RottenGiant { a.gain(j, a.b[j].mult(), 0); }
    }
    if src.kind == TripleKill && src.counter == 0 && b.b[j].health <= 0 && b.b[j].killer == id {
        a.b[i].counter = 1;
        a.add_spells(src.mult(), rng);
    }
    if a.trace_side != 0 { trace::both(a,b,"damage",id,target_id); }
    settle(a, b, rng)?;
    Some(a.pos(id).is_some())
}
#[cfg(test)]
fn fight(left: &[Unit], right: &[Unit], pt: i32, et: i32, rng: &mut Rng) -> Option<i32> {
    fight_opening(
        &Opening {
            observed_reserve: false,
            prepared: vec![],
            ships: vec![],
            stored: vec![],
            sleeping_god: None,
            history: vec![],
            history_unknown: false,
            spell_stats: SpellStats::default(),
            random_spells: vec![],
            objectives: vec![],
            traps: Default::default(),
            tavern: vec![],
            partner: vec![], partner_known: true,
            hand_slots: vec![],
            chest_discount: 0,
            hand_incomplete: false,
            continuing: false,
            counters: Default::default(),
            board: left.to_vec(),
            hand: vec![],
            pools: Default::default(),
            tier: pt,
        },
        &Opening {
            observed_reserve: false,
            prepared: vec![],
            ships: vec![],
            stored: vec![],
            sleeping_god: None,
            history: vec![],
            history_unknown: false,
            spell_stats: SpellStats::default(),
            random_spells: vec![],
            objectives: vec![],
            traps: Default::default(),
            tavern: vec![],
            partner: vec![], partner_known: true,
            hand_slots: vec![],
            chest_discount: 0,
            hand_incomplete: false,
            continuing: false,
            counters: Default::default(),
            board: right.to_vec(),
            hand: vec![],
            pools: Default::default(),
            tier: et,
        },
        rng,
    )
    .map(|outcome| outcome.strike)
}
pub(super) struct Outcome {
    pub(super) friendly_first: bool,
    pub(super) missing_pools: u64,
    pub(super) gifts: Gifts,
    pub(super) strike: i32,
    pub(super) our_loss: i32,
    pub(super) their_loss: i32,
    pub(super) our_traps: Traps,
    pub(super) their_traps: Traps,
    pub(super) our_immune: bool,
    pub(super) their_immune: bool,
}
#[derive(Clone, Copy)]
pub(super) enum Objective {
    FrostJar,
    Fermenter,
    Fang(i32, i32),
    Incense,
    Clock,
    MurlocTag,
    Vanguard,
    PiggyBank,
    Hammer,
    Anvil,
    RallyShield,
    PirateRing,
    Portrait,
    Orb,
    Certificate,
    Twin,
    StolenGold,
    Flanks,
    Rage,
    Revive(u32),
    Gloop(u32),
    Wax(i32),
    Tentacle(i32),
    Earth,
    Water,
    Lightning,
    Wind,
    Burn,
    Phylactery,
    DoubleLeft,
    FireInvocation,
    ReduceHealth,
    Share,
}
impl Objective {
    pub(super) fn compile(side: &Side, pools: &mut [Vec<Unit>; POOL_COUNT]) -> Vec<Self> {
        // Secrets can remain armed for the second exchange. Compile their candidates once.
        if side.effects.iter().any(|id| id == "TB_Bacon_Secrets_05") {
            let mut costs: Vec<_> = pools[Pool::Shop as usize]
                .iter()
                .copied()
                .filter(|v| v.mana_cost.is_some())
                .collect();
            costs.sort_unstable_by_key(|v| v.mana_cost);
            pools[Pool::EffigyCost as usize] = costs;
        }
        if side.continuing {
            return Vec::new();
        }
        side.effects
            .iter()
            .filter_map(|id| {
                if id == "BG35_MagicItem_701" {
                    return Some(Self::Fang(
                        side.counters.fang_attack.filter(|&n| n > 0)?,
                        side.counters.fang_health.filter(|&n| n > 0)?,
                    ));
                }
                if id == "BG23_HERO_201p" {
                    return side.counters.tentacle.filter(|&n| n > 0).map(Self::Tentacle);
                }
                if id == "TB_BaconShop_HP_037a" {
                    return side.counters.wax_bonus.filter(|&n| n > 0).map(Self::Wax);
                }
                if matches!(id.as_str(), "BG25_HERO_103p" | "BGDUO_HERO_101p") {
                    let gloop = id == "BGDUO_HERO_101p";
                    let marker = if gloop {
                        "BGDUO_HERO_101pe2"
                    } else {
                        "BG25_HERO_103pe"
                    };
                    // Bind to the original entity, never a replacement in its old slot.
                    let mut marked = side.minions.iter().enumerate().filter(|(_, m)| {
                        !m.silenced && m.modifiers.iter().flatten().any(|x| x.card == marker)
                    });
                    let (i, _) = marked.next()?;
                    if marked.next().is_some() {
                        return None;
                    }
                    let target = i as u32 + 1;
                    return Some(if gloop {
                        Self::Gloop(target)
                    } else {
                        Self::Revive(target)
                    });
                }
                let power = Self::parse(id)?;
                if matches!(power, Self::Rage) {
                    let pool = if side.tier == 7 {
                        Pool::Seven
                    } else {
                        Pool::Shop
                    };
                    pools[Pool::RageTier as usize] = pools[pool as usize]
                        .iter()
                        .copied()
                        .filter(|v| v.tier == side.tier)
                        .collect();
                }
                Some(power)
            })
            .collect()
    }
    fn resolve(self, own: &mut Team, enemy: &mut Team, rng: &mut Rng) -> Option<()> {
        match self {
            Self::Vanguard => {
                let initial = own.ids();
                for id in initial.into_iter().take_while(|&id| id != 0) {
                    if let Some(j) = own.pos(id) {
                        if own.b[j].dr {
                            own.trigger(own.b[j], j + 1, enemy, rng);
                        }
                    }
                }
                settle(own, enemy, rng)?;
            }
            Self::Fermenter => {
                let count = own.n.min(3);
                for v in &mut own.b[..count] {
                    own.fermented.push(*v);
                    v.health = 0;
                    v.killer = 0;
                    v.allied_killer = false;
                }
                if count > 0 {
                    settle(own, enemy, rng)?;
                }
            }
            Self::Fang(a, h) => {
                own.aura(BEAST, a, h);
                own.fang_active = true;
            }
            Self::Tentacle(n) => {
                if own.n == BOARD {
                    own.pending_tentacle = Some(n);
                } else {
                    own.summon_tentacle(n, rng);
                }
            }
            Self::Wax(n) => own.menagerie(n, n, rng),
            Self::Gloop(id) => {
                let Some(i) = own.pos(id) else {
                    return Some(());
                };
                if let Some(copy) = own.partner_copy(true, rng) {
                    own.replace_body(i, copy);
                }
            }
            Self::Flanks => {
                if own.n == 0 {
                    return Some(());
                }
                let ends = [own.b[0].id, if own.n > 1 { own.b[own.n - 1].id } else { 0 }];
                // Both buffs precede either attack. Deathrattles may move or remove the second attacker.
                for id in ends {
                    if let Some(i) = own.pos(id) {
                        own.gain(i, 2, 1);
                    }
                }
                for id in ends {
                    if let Some(i) = own.pos(id) {
                        if own.b[i].attack > 0 && !has(own.b[i].flags, Keyword::CantAttack) {
                            if enemy.live().iter().any(|v| v.health > 0 && !has(v.flags, Keyword::Stealth)) {
                                own.flank_attacked = true;
                                swing(own, enemy, id, rng)?;
                            }
                        }
                    }
                }
            }
            Self::Revive(id) => {
                if let Some(i) = own.pos(id) {
                    own.revival = Some((own.b[i], i));
                    own.b[i].health = 0;
                    settle(own, enemy, rng)?;
                }
            }
            Self::Rage => {
                let choices = own.candidates(Pool::RageTier);
                if !choices.is_empty() {
                    let roll=rng.next(choices.len());
                    let card=choices[if own.trace_side!=0 {trace::opening_pick(own,Some(choices),None).unwrap_or(roll)} else {roll}];
                    own.summon(own.n, card, true, rng);
                    own.add_cards(1, Some(card), rng);
                }
            }
            _ => {
                self.apply(own, enemy, rng);
                // Only a real invocation at the opening teaches the living buddies.
                // Replayed deathrattles call apply() directly and do not teach again.
                let element = match self {
                    Self::Earth => Some(1), Self::FireInvocation => Some(2),
                    Self::Water => Some(3), Self::Lightning => Some(4), _ => None,
                };
                if let Some(n) = element {
                    for v in &mut own.b[..own.n] {
                        if v.kind == SpiritRaptor && v.health > 0 { v.remember_element(n); }
                    }
                }
                if matches!(self, Self::Lightning) {
                    settle(own, enemy, rng)?;
                }
            }
        }
        Some(())
    }

    fn invocation(n: i32) -> Option<Self> {
        match n {
            1 => Some(Self::Earth),
            2 => Some(Self::DoubleLeft),
            3 => Some(Self::Water),
            4 => Some(Self::Lightning),
            _ => None,
        }
    }
    fn attach(own: &mut Team, i: usize, kind: Effect) {
        own.attach(
            i,
            &[Rattle {
                cunning: false,
                kind,
                gold: false,
                stored: 0,
                script: (None, None),
            }],
        );
    }

    pub(super) fn parse(id: &str) -> Option<Self> {
        match id {
            "BG30_MagicItem_952" => Some(Self::FrostJar),
            "BG35_MagicItem_732" => Some(Self::Fermenter),
            "BG32_MagicItem_360" => Some(Self::Incense),
            "BG30_MagicItem_995" => Some(Self::Clock),
            "BG35_MagicItem_754" => Some(Self::MurlocTag),
            "BG32_MagicItem_306" => Some(Self::Vanguard),
            "BG30_MagicItem_411" => Some(Self::PiggyBank),
            "BG30_MagicItem_902" => Some(Self::Hammer),
            "BG30_MagicItem_403" => Some(Self::Anvil),
            "BG36_MagicItem_213" => Some(Self::RallyShield),
            "BG35_MagicItem_711" => Some(Self::PirateRing),
            "BG30_MagicItem_310" => Some(Self::Portrait),
            "BGDUO_MagicItem_003" => Some(Self::Orb),
            "BG30_MagicItem_962" => Some(Self::Certificate),
            "BG24_Reward_111" => Some(Self::Twin),
            "BG24_Reward_109" => Some(Self::StolenGold),
            "TB_BaconShop_HP_069" => Some(Self::Flanks),
            "TB_BaconShop_HP_103" => Some(Self::Rage),
            "BG22_HERO_001p_t1" => Some(Self::Earth),
            "BG34_889" => Some(Self::DoubleLeft),
            "BG22_HERO_001p_t2" => Some(Self::FireInvocation),
            "BG22_HERO_001p_t3" => Some(Self::Water),
            "BG22_HERO_001p_t4" => Some(Self::Lightning),
            "TB_BaconShop_HP_086" => Some(Self::Wind),
            "TB_BaconShop_HP_061" => Some(Self::Burn),
            "BG20_HERO_282p" => Some(Self::Phylactery),
            "BG28_573" => Some(Self::ReduceHealth),
            "BG31_889" => Some(Self::Share),
            _ => None,
        }
    }
    fn apply(self, own: &mut Team, enemy: &mut Team, rng: &mut Rng) {
        match self {
            Self::Incense | Self::Hammer | Self::StolenGold => {
                let eligible =
                    |v: &Unit| v.health > 0 && (!matches!(self, Self::Incense) || v.is(UNDEAD));
                let first = own.live().iter().position(eligible);
                let last = own.live().iter().rposition(eligible);
                for i in [first, last.filter(|x| Some(*x) != first)]
                    .into_iter()
                    .flatten()
                {
                    match self {
                        Self::Incense => own.grant(i, 16),
                        Self::Hammer => own.grant(i, 2),
                        _ => own.upgrade_body(i),
                    }
                }
            }
            Self::Clock | Self::Anvil | Self::RallyShield | Self::Portrait | Self::PiggyBank => {
                for i in 0..own.n {
                    let v = own.b[i];
                    match self {
                        Self::Clock => own.gain(i, 0, v.attack / 2 + v.attack % 2),
                        Self::Anvil if v.tribes == 0 => {
                            own.gain(i, v.attack.saturating_mul(2), v.health.saturating_mul(2))
                        }
                        Self::RallyShield if v.rally || v.gift_rally() => own.grant(i, 2),
                        Self::Portrait if v.kind == Titus => own.gain(i, 0, v.health),
                        Self::PiggyBank if v.is(256) && !own.carries(v, PiggyGems) => {
                            Self::attach(own, i, PiggyGems)
                        }
                        _ => {}
                    }
                }
            }
            Self::MurlocTag if !own.hand_incomplete => {
                if let Some(atk) = own
                    .held()
                    .iter()
                    .enumerate()
                    .filter(|(i, _)| own.spent & (1 << i) == 0)
                    .map(|(i, _)| own.hand_stats(own.hand_body(i)).0)
                    .max()
                {
                    own.buff(atk, 0, |v| v.is(8));
                }
            }
            Self::PirateRing | Self::FrostJar => {
                let (tribe, limit) = if matches!(self, Self::FrostJar) {
                    (ELEMENTAL, 3)
                } else {
                    (128, 4)
                };
                let mut slots = [0; BOARD];
                let mut n = 0;
                let mut limit: usize = limit;
                for (i, v) in own.live().iter().enumerate() {
                    if matches!(self, Self::FrostJar) && own.carries(*v, FrostGlobe) {
                        limit = limit.saturating_sub(1);
                        continue;
                    }
                    if v.health > 0 && v.is(tribe) {
                        slots[n] = i;
                        n += 1;
                    }
                }
                for j in 0..limit.min(n) {
                    slots.swap(j, j + rng.next(n - j));
                    let i = slots[j];
                    if matches!(self, Self::FrostJar) {
                        Self::attach(own, i, FrostGlobe);
                    } else {
                        own.grant(i, 2);
                    }
                }
            }
            Self::Certificate => {
                // Select both before gain listeners can change the second candidate.
                let mut ids = [0; 2];
                for slot in 0..2 {
                    let eligible = |v: Unit| !ids.contains(&v.id);
                    let Some(min) = own
                        .live()
                        .iter()
                        .copied()
                        .filter(|&v| eligible(v))
                        .map(|v| v.attack)
                        .min()
                    else {
                        break;
                    };
                    if let Some(i) = own.pick(rng, |v| eligible(v) && v.attack == min) {
                        ids[slot] = own.b[i].id;
                    }
                }
                for id in ids {
                    if let Some(i) = own.pos(id) {
                        own.gain(i, own.b[i].attack, own.b[i].health);
                    }
                }
            }
            Self::Orb => {
                if let Some(v) = own.partner_copy(false, rng) {
                    own.summon(own.n, v, false, rng);
                }
            }
            Self::Twin => {
                if let Some(h) = own.live().iter().map(|v| v.health).max() {
                    let mut choices = own.live().iter().filter(|v| v.health == h);
                    let n = choices.clone().count();
                    if let Some(v) = choices.nth(rng.next(n)).copied() {
                        own.summon(own.n, v, false, rng);
                    }
                }
            }
            Self::Earth => {
                for id in own.sample_ids(4, rng).into_iter().take_while(|&id| id != 0) {
                    if let Some(i) = own.pos(id) {
                        Self::attach(own, i, EarthMemory);
                    }
                }
            }
            Self::DoubleLeft | Self::FireInvocation | Self::Wind => {
                if let Some(i) = own.live().iter().position(|u| u.health > 0) {
                    if matches!(self, Self::Wind) {
                        own.grant(i, 7);
                    } else {
                        own.gain(i, own.b[i].attack, 0);
                    }
                }
            }
            Self::Water => {
                if let Some(i) = own.live().iter().rposition(|u| u.health > 0) {
                    own.grant(i, 3);
                }
            }
            Self::Lightning => {
                // Invocation damage never borrows a deathrattle host's poison or kill credit.
                for id in enemy
                    .sample_ids(5, rng)
                    .into_iter()
                    .take_while(|&id| id != 0)
                {
                    if let Some(i) = enemy.pos(id) {
                        enemy.damage(i, 1, Unit::default(), false, rng);
                    }
                }
            }
            Self::Burn => {
                own.buff(2, 0, |_| true);
                enemy.buff(2, 0, |_| true);
            }
            Self::Phylactery => {
                if own.live().iter().any(|&v| own.carries(v, PhylacteryGift)) {
                    return;
                }
                if let Some(low) = own
                    .live()
                    .iter()
                    .filter(|u| u.health > 0)
                    .map(|u| u.attack)
                    .min()
                {
                    if let Some(i) = own.pick(rng, |u| u.attack == low) {
                        Self::attach(own, i, PhylacteryGift);
                    }
                }
            }
            Self::ReduceHealth => {
                if let Some(i) = enemy.pick(rng, |_| true) {
                    let i=if enemy.trace_side!=0 {trace::opening_pick(enemy,None,None).unwrap_or(i)} else {i};
                    let v = &mut enemy.b[i];
                    v.health = 1;
                    v.max_health = 1;
                    v.gem_stats.1 = 0;
                }
            }
            Self::Share if own.n > 0 && enemy.n > 0 => {
                // Approximate centered rows: adjacent columns are two half-slots apart.
                let delta = enemy.n.saturating_sub(own.n);
                let col = delta / 2 + if delta % 2 == 1 { rng.next(2) } else { 0 };
                let other = enemy.b[col];
                own.gain(0, other.attack, other.health);
            }
            _ => {}
        }
    }
}
// Only the final strike is reinforced. These bodies fill free slots in seat
// order for scoring; they do not summon, attack, or trigger minion effects.
fn final_score(live: &[Unit], winner: &Opening, loser: &Opening) -> i32 {
    let mut damage = score(live, winner.tier);
    if loser.counters.reserve_used && winner.counters.partner_pending && !winner.counters.reserve_used {
        damage += winner.partner.iter().take(BOARD.saturating_sub(live.len()))
            .map(|m| m.tier).sum::<i32>();
    }
    damage
}

#[path = "trace.rs"]
mod trace;
pub(super) use trace::{record,guided_constructs,Choice};
#[cfg(test)]
use trace::guided;
fn prepare<'a>(left: &'a Opening, friendly: bool, rng: &Rng, tracing: bool) -> Team<'a> {
    let mut p = Team::new(&left.board, left.tier);
    p.traps = left.traps;
    p.gift_seed = rng.0 ^ if friendly { 0xd6e8feb86659fd93 } else { 0x9e3779b97f4a7c15 };
    p.gem_seed = rng.0 ^ if friendly { 0xa0761d6478bd642f } else { 0xe7037ed1a0b428db };
    p.counters(left.counters);
    if left.continuing {
        p.resume_anklet(left.counters);
    }
    p.stored = left.stored.clone();
    p.prepared = &left.prepared;
    p.ships = &left.ships;
    p.tavern = &left.tavern;
    p.prepare_god(left.sleeping_god);
    p.history = &left.history;
    p.history_unknown = left.history_unknown;
    p.spell_stats = Some(&left.spell_stats);
    p.random_spells = &left.random_spells;
    p.partner = &left.partner;
    p.partner_known=left.partner_known;
    p.hand = &left.hand;
    p.seed_hand_growth();
    p.slots = &left.hand_slots;
    p.chest_discount = left.chest_discount;
    p.partial_chest = left.counters.chest_remaining;
    p.replay_chest_scout = tracing && left.counters.replay_chest_scout;
    p.hand_incomplete = left.hand_incomplete;
    p.pools = left.pools.each_ref().map(Vec::as_slice);
    if tracing { p.trace_side = if friendly { 1 } else { 2 }; }
    p
}
#[cfg(test)]
pub(super) fn fight_opening(left: &Opening, right: &Opening, rng: &mut Rng) -> Option<Outcome> {
    relay(left, right, [None,None], rng, false)
}
// Handles belong to one seat. Copy only reachable immutable records, once per
// relay. A pending entry rejects cycles instead of following a foreign index.
#[derive(Default)]
struct RelayImports {
    stored: std::collections::HashMap<u16, Option<u16>>,
    rattles: std::collections::HashMap<u16, Option<u16>>,
    ships: std::collections::HashMap<u16, u16>,
    magnets: std::collections::HashMap<u16, u16>,
}
impl RelayImports {
    fn stored<'h>(&mut self, src: &Team<'h>, dst: &mut Team<'h>, h: u16, depth: usize) -> Option<u16> {
        if h == 0 { return Some(0); }
        if let Some(&mapped) = self.stored.get(&h) { return mapped; }
        if depth >= 32 { return None; }
        let mut pair = *src.stored.get(h as usize - 1)?;
        self.stored.insert(h, None);
        for child in &mut pair { *child = self.unit(src, dst, *child, depth + 1)?; }
        let id = u16::try_from(dst.stored.len() + 1).ok()?;
        dst.stored.push(pair);
        self.stored.insert(h, Some(id));
        Some(id)
    }
    fn unit<'h>(&mut self, src: &Team<'h>, dst: &mut Team<'h>, mut v: Unit, depth: usize) -> Option<Unit> {
        v.stored = self.stored(src, dst, v.stored, depth)?;
        let h = v.extra;
        if h != 0 {
            v.extra = if let Some(&mapped) = self.rattles.get(&h) { mapped? } else {
                let i = h as usize - 1;
                let mut list = src.prepared.get(i).or_else(|| src.inherited.get(i.checked_sub(src.prepared.len())?))?.clone();
                self.rattles.insert(h, None);
                for r in &mut list { r.stored = self.stored(src, dst, r.stored, depth)?; }
                if dst.inherited.len() >= 512 { return None; }
                let id = u16::try_from(dst.prepared.len() + dst.inherited.len() + 1).ok()?;
                dst.inherited.push(list);
                self.rattles.insert(h, Some(id));
                id
            };
        }
        if v.ship != 0 {
            let h = v.ship;
            v.ship = if let Some(&id) = self.ships.get(&h) { id } else {
                let id = u16::try_from(dst.ships.len() + dst.relay_ships.len() + 1).ok()?;
                dst.relay_ships.push(src.ship_upgrades(v)?);
                self.ships.insert(h, id);
                id
            };
        }
        let h = v.magnetic_text.effects;
        if h != 0 {
            v.magnetic_text.effects = if let Some(&id) = self.magnets.get(&h) { id } else {
                let id = u16::try_from(dst.magnetic_bonuses.len() + 1).ok()?;
                dst.magnetic_bonuses.push(src.magnetic_bonuses.get(h as usize - 1)?.clone());
                self.magnets.insert(h, id);
                id
            };
        }
        Some(v)
    }
}
fn rotate<'a>(team: &mut Team<'a>, next: &'a Opening, friendly: bool, rng: &mut Rng, tracing: bool) {
    let mut fresh = prepare(next, friendly, rng, tracing);
    // First-seen entry stats may already contain the waiting period. Treat the
    // board and hand independently because either snapshot may be unavailable.
    let board=!next.observed_reserve || next.counters.before_relay_board;
    let hand=!next.observed_reserve || next.counters.before_relay_hand;
    fresh.hero_loss = fresh.hero_loss.saturating_add(team.hero_loss);
    fresh.missing_pools |= team.missing_pools;
    let deaths=team.waiting_events.iter().filter(|e|matches!(e,WaitingEvent::ScribeDeath)).count() as i32;
    if (deaths>0 || team.scribe_history_known) && (board || hand) {
        // An entry counter may already include the first seat's deaths. The first
        // seat's baseline plus simulated deaths is the shared team counter.
        if team.scribe_history_known || !fresh.scribe_history_known {
            fresh.scribe_deaths=team.scribe_deaths.saturating_sub(deaths);
        } else if next.observed_reserve {
            fresh.scribe_deaths=fresh.scribe_deaths.saturating_sub(deaths).max(0);
        }
        for u in &mut fresh.b[..fresh.n] {
            if u.kind==Scribe && board {u.growth_applied=fresh.scribe_deaths;}
        }
        if hand {
            for i in 0..fresh.hand.len() {
                if fresh.hand[i].kind==Scribe {fresh.mark_hand_growth(i,fresh.scribe_deaths);}
            }
        }
    }
    let mut imports = RelayImports::default();
    for &event in &team.waiting_events {
        match event {
            WaitingEvent::Card(i) if hand => fresh.receive_delivery(team, team.deliveries[i], &mut imports, rng),
            WaitingEvent::Card(i) => fresh.missing(match team.deliveries[i] {
                Delivery::Coin=>Pool::RelayCoin, Delivery::Minion(_)=>Pool::RelayMinion,
                Delivery::Gem=>Pool::RelayGem, Delivery::Spell=>Pool::RelaySpell,
                Delivery::Unknown=>Pool::RelayHand,
            }),
            _ => fresh.apply_waiting_stats(event, board, hand, next.observed_reserve),
        }
    }
    *team = fresh;
}
pub(super) fn relay<'a>(mut left: &'a Opening, mut right: &'a Opening, mut reserves: [Option<&'a Opening>;2], rng: &mut Rng, tracing: bool) -> Option<Outcome> {
    let mut p = prepare(left, true, rng, tracing);
    let mut e = prepare(right, false, rng, tracing);
    let mut old = (left.continuing, right.continuing);
    let mut gifts = Gifts::default();
    let mut friendly_first = false;
    'exchange: for exchange in 0..3 {
    if tracing {
        if exchange == 0 { trace::both(&p,&e,"opening",0,0); }
        else { trace::relay_event(&p,&e,!old.0,!old.1); }
    }
    let tied_at_open = p.n == e.n;
    let mut turn = if tied_at_open {
        let random=rng.next(2)==0;
        if tracing {trace::initiative(&p,&e,random)} else {random}
    } else {
        p.n > e.n
    };
    let (first, second) = if turn {
        (&mut p, &mut e)
    } else {
        (&mut e, &mut p)
    };
    if exchange == 0 { friendly_first = turn; }
    let (first_old, second_old) = if turn { old } else { (old.1,old.0) };
    // Powers and previously cast objectives do not advance spell counters.
    let (first_effects, second_effects) = if turn {
        (&left.objectives, &right.objectives)
    } else {
        (&right.objectives, &left.objectives)
    };
    if !first_old {
        for effect in first_effects {
            effect.resolve(first, second, rng)?;
        }
    }
    if !second_old {
        for effect in second_effects {
            effect.resolve(second, first, rng)?;
        }
    }
    if first.shot_ready { first.launch_shot(second, rng)?; }
    if second.shot_ready { second.launch_shot(first, rng)?; }
    let ids = if first_old { [0; BOARD] } else { first.ids() };
    let other = if second_old { [0; BOARD] } else { second.ids() };
    for (team, continuing) in [(&mut *first, first_old), (&mut *second, second_old)] {
        let pending = std::mem::take(&mut team.pending_scouts);
        if continuing && pending == 0 { continue; }
        for index in 0..team.held().len() {
            if continuing && pending & (1 << index) == 0 { continue; }
            let mut v=team.held()[index];
            if v.kind!=Scout || team.spent & (1<<index)!=0 {continue;}
            if v.gold {
                v.buff(v.attack, v.health)
            }
            team.summon(team.n, v, true, rng);
        }
        team.available_space(rng)
    }
    for i in 0..BOARD {
        if ids[i] != 0 {
            first.start(ids[i], second, rng);
            settle(first, second, rng)?
        }
        if other[i] != 0 {
            second.start(other[i], first, rng);
            settle(second, first, rng)?
        }
    }
    // Start effects may change the rows before the first regular attack. Recheck
    // only the historical trace, never the ordering of already resolved effects.
    // A resolved flank attack hands the first regular swing to the opponent.
    // Consume this per exchange: a surviving side must not replay its power.
    let p_flank = std::mem::take(&mut p.flank_attacked);
    let e_flank = std::mem::take(&mut e.flank_attacked);
    if p_flank != e_flank {
        turn = e_flank;
    } else if tracing && (tied_at_open || p.n == e.n) {
        turn = trace::initiative(&p, &e, turn);
    }
    for _ in 0..768 {
        if p.n == 0 || e.n == 0 || (!has_attacker(p.live()) && !has_attacker(e.live())) {
            let stalled = p.n != 0 && e.n != 0;
            let swap_p = (p.n == 0 || stalled) && reserves[0].is_some();
            let swap_e = (e.n == 0 || stalled) && reserves[1].is_some();
            if swap_p || swap_e {
                if swap_p {
                    gifts.merge(p.partner_totals());
                    left = reserves[0].take()?;
                    rotate(&mut p, left, true, rng, tracing);
                }
                if swap_e {
                    right = reserves[1].take()?;
                    rotate(&mut e, right, false, rng, tracing);
                }
                old = (!swap_p,!swap_e);
                continue 'exchange;
            }
            if tracing { trace::both(&p,&e,"end",0,0); }
            gifts.merge(p.partner_totals());
            let strike = if p.n > 0 && e.n == 0 {
                final_score(p.live(), left, right)
            } else if e.n > 0 && p.n == 0 {
                -final_score(e.live(), right, left)
            } else {
                0
            };
            return Some(Outcome {
                friendly_first,
                missing_pools: p.missing_pools | e.missing_pools,
                gifts,
                strike,
                our_loss: p.hero_loss,
                their_loss: e.hero_loss,
                our_traps: p.traps,
                their_traps: e.traps,
                our_immune: p.traps.immune,
                their_immune: e.traps.immune,
            });
        }
        for team in [&mut p, &mut e] {
            if team.live().iter().all(|v| has(v.flags, Keyword::Stealth))
                && !has_attacker(team.live())
            {
                for v in &mut team.b[..team.n] {
                    v.flags &= !128
                }
            }
        }
        let (a, b) = if turn {
            (&mut p, &mut e)
        } else {
            (&mut e, &mut p)
        };
        turn = !turn;
        if b.live().iter().all(|u| has(u.flags, Keyword::Stealth)) {
            if a.live().iter().all(|u| has(u.flags, Keyword::Stealth)) {
                for v in &mut b.b[..b.n] {
                    v.flags &= !128
                }
            } else {
                continue;
            }
        }
        let Some(i) = next_attacker(&mut a.b[..a.n]) else {
            continue;
        };
        a.b[i].attacked = true;
        a.last_regular_attacker = a.b[i].id;
        let src = a.b[i];
        let hits = if has(src.flags, Keyword::MegaWindfury) {
            4
        } else if has(src.flags, Keyword::Windfury) {
            2
        } else {
            1
        };
        for _ in 0..hits {
            if !swing(a, b, src.id, rng)? {
                break;
            }
        }
    }
    return None;
    }
    None
}
#[cfg(test)]
#[path = "combat_tests.rs"]
mod tests;
