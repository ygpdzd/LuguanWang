use serde::Deserialize;
use std::slice;
use std::time::Instant;

const BOARD: usize = 7;

#[repr(u32)]
#[derive(Clone, Copy, Default)]
enum Keyword {
    #[default]
    None = 0,
    Taunt = 1,
    Shield = 2,
    Windfury = 4,
    MegaWindfury = 8,
    Reborn = 16,
    Venomous = 32,
    Poisonous = 64,
    Stealth = 128,
    Immune = 256,
    Resilient = 512,
    CantAttack = 1024,
}
fn has(flags: u32, value: Keyword) -> bool {
    flags & value as u32 != 0
}

#[derive(Clone, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Modifier {
    card: String,
    value: i32,
    health_value: Option<i32>,
}
#[derive(Clone, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Minion {
    dark_gifts: Option<Vec<String>>,
    mana_cost: Option<i32>,
    modifiers: Option<Vec<Modifier>>,
    card: String,
    stored_minion: Option<Box<Minion>>,
    crew: Option<Vec<Minion>>,
    attack: i32,
    health: i32,
    tier: i32,
    keywords: u32,
    golden: bool,
    silenced: bool,
    tribes: u32,
    deity: bool,
    #[serde(default)]
    deathrattle: bool,
    #[serde(default)]
    rally: bool,
    #[serde(default)]
    battlecry: bool,
    #[serde(default)]
    dragon_only: bool,
    #[serde(default)]
    timewarped: bool,
    #[serde(default)]
    magnetic: bool,
    reward_pool: Option<String>,
    #[serde(rename = "Script1")]
    script1: Option<i32>,
    #[serde(rename = "Script2")]
    script2: Option<i32>,
    #[serde(rename = "GrowthStep")]
    growth_step: Option<i32>,
    reward_attack: Option<i32>,
    reward_health: Option<i32>,
    golden_attack: Option<i32>,
    golden_health: Option<i32>,
    base_attack: Option<i32>,
    base_health: Option<i32>,
    base_keywords: Option<u32>,
}
#[derive(Clone, Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Side {
    loaded_shot: Option<Minion>,
    sleeping_god: Option<Minion>,
    battlecry_history: Option<Vec<Minion>>,
    spell_stats: Option<SpellStats>,
    random_spells: Option<Vec<i32>>,
    #[serde(default)]
    effects: Vec<String>,
    tavern: Option<Vec<Minion>>,
    #[serde(default)]
    counters: Counters,
    health: i32,
    tier: i32,
    minions: Vec<Minion>,
    partner: Option<Vec<Minion>>,
    #[serde(default)]
    hand: Vec<Minion>,
    #[serde(default)]
    hand_slots: Vec<i32>,
    #[serde(default)]
    hand_incomplete: bool,
    #[serde(default)]
    continuing: bool,
    random_shop: Option<Vec<Minion>>,
}
#[derive(Deserialize)]
#[serde(rename_all = "PascalCase")]
struct Request {
    ours: Side,
    theirs: Side,
    cap: Option<i32>,
    iterations: i32,
    seed: i32,
}

#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct ResultData {
    pub wins: i32,
    pub ties: i32,
    pub losses: i32,
    pub our_deaths: i32,
    pub their_deaths: i32,
    pub unresolved: i32,
    pub milliseconds: i64,
    pub dealt: DamageStats,
    pub taken: DamageStats,
    pub gifts: Gifts,
    pub missing_pools: u64,
    pub incomplete_samples: i64,
    pub incomplete_wins: i64,
    pub first_samples: i32,
    pub first_wins: i32,
}

#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct DamageStats {
    pub total: i64,
    pub min: i32,
    pub max: i32,
}
#[repr(C)]
#[derive(Clone, Copy, Default)]
pub struct Gifts {
    pub minions: i64,
    pub coins: i64,
    pub other: i64,
    pub unknown: i64,
    pub attack: i64,
    pub health: i64,
    pub reserve_attack: i64,
    pub reserve_health: i64,
    pub overflow: i64,
}
impl Gifts {
    fn minion(&mut self, v: Unit) {
        self.minions += 1;
        let (a, h) = v.gift_stats();
        self.attack += i64::from(a);
        self.health += i64::from(h);
    }
    fn merge(&mut self, g: Self) {
        self.minions += g.minions;
        self.coins += g.coins;
        self.other += g.other;
        self.unknown += g.unknown;
        self.attack += g.attack;
        self.health += g.health;
        self.reserve_attack += g.reserve_attack;
        self.reserve_health += g.reserve_health;
        self.overflow += g.overflow;
    }
}
impl DamageStats {
    // Zero is a real sample when Ice Block prevents a lethal hit. The corresponding
    // win/loss counter, not the damage value, tells us whether this range is empty.
    fn merge(&mut self, other: Self, first: bool) {
        self.total += other.total;
        if first || other.min < self.min {
            self.min = other.min;
        }
        self.max = self.max.max(other.max);
    }
    fn record(&mut self, hit: i32, first: bool) {
        self.merge(
            Self {
                total: hit as i64,
                min: hit,
                max: hit,
            },
            first,
        );
    }
}
impl ResultData {
    fn merge(&mut self, r: Self) {
        if r.wins > 0 {
            self.dealt.merge(r.dealt, self.wins == 0);
        }
        if r.losses > 0 {
            self.taken.merge(r.taken, self.losses == 0);
        }
        self.wins += r.wins;
        self.ties += r.ties;
        self.losses += r.losses;
        self.our_deaths += r.our_deaths;
        self.their_deaths += r.their_deaths;
        self.unresolved += r.unresolved;
        self.gifts.merge(r.gifts);
        self.missing_pools |= r.missing_pools;
        self.incomplete_samples += r.incomplete_samples;
        self.incomplete_wins += r.incomplete_wins;
        self.first_samples += r.first_samples;
        self.first_wins += r.first_wins;
    }
}
mod rules;
use rules::*;
#[derive(Clone, Copy)]
struct Rng(u64);
impl Rng {
    fn new(seed: u64) -> Self {
        Self(seed | 1)
    }
    fn next(&mut self, n: usize) -> usize {
        self.0 ^= self.0 << 13;
        self.0 ^= self.0 >> 7;
        self.0 ^= self.0 << 17;
        (self.0 as usize) % n.max(1)
    }
}

fn score(b: &[Unit], tier: i32) -> i32 {
    b.iter().map(|m| m.tier).sum::<i32>() + tier
}
fn has_attacker(b: &[Unit]) -> bool {
    b.iter()
        .any(|m| m.attack > 0 && !has(m.flags, Keyword::CantAttack))
}
fn next_attacker(b: &mut [Unit]) -> Option<usize> {
    if let Some(i) = b
        .iter()
        .position(|m| !m.attacked && m.attack > 0 && !has(m.flags, Keyword::CantAttack))
    {
        return Some(i);
    }
    for m in b.iter_mut() {
        m.attacked = false
    }
    b.iter()
        .position(|m| m.attack > 0 && !has(m.flags, Keyword::CantAttack))
}
// DBF ID -> printed attack/health, shared by all iterations of an opening.
type SpellStats = std::collections::BTreeMap<i32, [i32; 2]>;
#[derive(Clone, Copy, Default, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
struct Counters {
    available_tribes: u32,
    #[serde(skip)]
    tavern_hidden: bool,
    beast_buff: Option<[i32; 2]>,
    shot_ready: bool,
    partner_pending: bool,
    #[serde(skip)]
    partner_at_entry: bool,
    partner_free_slots: Option<u8>,
    before_relay_hand: bool,
    before_relay_board: bool,
    gift_history: Option<[Option<i32>; 4]>,
    #[serde(skip)]
    devour_claws: u8,
    #[serde(skip)]
    fodder_shields: u8,
    fodder: Option<[i32; 3]>,
    shop_buff: Option<[i32; 2]>,
    elemental_shop_buff: Option<[i32; 2]>,
    elementals_played: Option<i32>,
    ooze_step: Option<i32>,
    wax_bonus: Option<i32>,
    tentacle: Option<i32>,
    discard_count: Option<i32>,
    chest_remaining: i32,
    replay_chest_scout: bool,
    #[serde(default)]
    reserve_used: bool,
    #[serde(default)]
    attacked_prefix: usize,
    fang_attack: Option<i32>,
    fang_health: Option<i32>,
    gem_attack: Option<i32>,
    gem_health: Option<i32>,
    spell_attack: Option<i32>,
    spell_health: Option<i32>,
    undead_attack: i32,
    automatons: Option<i32>,
    knights_lost: Option<i32>,
    scribes_lost: Option<i32>,
    armor: Option<i32>,
}
struct Opening {
    observed_reserve: bool,
    prepared: Vec<Vec<Rattle>>,
    ships: Vec<rules::ShipUpgrades>,
    sleeping_god: Option<Unit>,
    history: Vec<Unit>,
    history_unknown: bool,
    spell_stats: SpellStats,
    random_spells: Vec<i32>,
    objectives: Vec<rules::Objective>,
    traps: rules::Traps,
    tavern: Vec<Unit>,
    stored: Vec<[Unit; 2]>,
    counters: Counters,
    board: Vec<Unit>,
    partner: Vec<Unit>,
    partner_known: bool,
    hand: Vec<Unit>,
    hand_slots: Vec<i32>,
    hand_incomplete: bool,
    chest_discount: u8,
    continuing: bool,
    pools: [Vec<Unit>; POOL_COUNT],
    tier: i32,
}
impl Opening {
    fn from_side(s: &Side) -> Self {
        let mut stored = Vec::new();
        let mut prepared = Vec::new();
        let mut ships = Vec::new();
        let mut compile = |m: &Minion| Unit::compile_snapshot(m, &mut stored, &mut prepared, &mut ships, 0);
        let mut board: Vec<_> = s.minions.iter().map(&mut compile).collect();
        if s.continuing && s.counters.attacked_prefix < board.len() {
            for unit in board.iter_mut().take(s.counters.attacked_prefix) {
                unit.attacked = true;
            }
        }
        let mut pools = compile_pools(s.random_shop.as_deref().unwrap_or_default());
        if let Some(card) = s.loaded_shot.as_ref().filter(|m| m.health > 0 && !m.card.is_empty()) {
            rules::load_shot(&mut pools, compile(card));
        }
        let objectives = rules::Objective::compile(s, &mut pools);
        Self {
            observed_reserve: false,
            sleeping_god: s.sleeping_god.as_ref().map(Unit::from_card),
            objectives,
            traps: rules::Traps::for_side(s),
            spell_stats: s.spell_stats.clone().unwrap_or_default(),
            random_spells: s
                .random_spells
                .iter()
                .flatten()
                .copied()
                .filter(|&id| id > 0 && id != 136070)
                .collect(),
            history_unknown: s.battlecry_history.is_none(),
            history: s
                .battlecry_history
                .iter()
                .flatten()
                .map(&mut compile)
                .collect(),
            tavern: s
                .tavern
                .iter()
                .flatten()
                .filter(|v| v.health > 0 && !v.card.is_empty())
                .take(BOARD)
                .map(&mut compile)
                .collect(),
            continuing: s.continuing,
            counters: Counters {
                devour_claws: s.effects.iter().filter(|id| *id == "BG36_MagicItem_801").count().min(4) as u8,
                fodder_shields: s.effects.iter().filter(|id| *id == "BG36_MagicItem_830").count().min(4) as u8,
                tavern_hidden: s.tavern.is_none(),
                ..s.counters
            },
            board,
            partner_known: s.partner.is_some(),
            partner: s
                .partner
                .iter()
                .flatten()
                .filter(|m| m.health > 0)
                .map(&mut compile)
                .collect(),
            pools,
            hand_slots: s.hand_slots.clone(),
            hand_incomplete: s.hand_incomplete,
            chest_discount: s.effects.iter().filter(|id| *id == "BG36_MagicItem_363").count().min(4) as u8,
            hand: s.hand.iter().map(&mut compile).collect(),
            prepared,
            ships,
            stored,
            tier: s.tier,
        }
    }
}
fn simulate_block(req: &Request, left: &Opening, right: &Opening, reserves: [Option<&Opening>;2], block: usize) -> ResultData {
    let mut out = ResultData::default();
    let batch: usize = 64;
    let iterations = req.iterations.max(0) as usize;
    let mut rng = Rng::new((req.seed as u64).wrapping_add((block as u64).wrapping_mul(1_000_003)));
    for _ in 0..batch.min(iterations - block * batch) {
        let Some(outcome) = relay(left, right, reserves, &mut rng, false) else {
            out.unresolved += 1;
            continue;
        };
        out.gifts.merge(outcome.gifts);
        out.missing_pools |= outcome.missing_pools;
        out.incomplete_samples += i64::from(outcome.missing_pools != 0);
        let dmg = outcome.strike;
        if outcome.friendly_first {
            out.first_samples += 1;
            out.first_wins += i32::from(dmg > 0);
        }
        out.incomplete_wins += i64::from(dmg>0 && outcome.missing_pools!=0);
        if dmg > 0 {
            out.wins += 1
        } else if dmg < 0 {
            out.losses += 1
        } else {
            out.ties += 1
        }
        let mut hit = dmg;
        if let Some(cap) = req.cap.filter(|c| *c > 0) {
            hit = hit.clamp(-cap, cap)
        }
        if hit > 0 {
            hit = if outcome.their_immune {
                0
            } else {
                outcome.their_traps.final_hit(outcome.their_loss, hit)
            };
            out.dealt.record(hit, out.wins == 1)
        } else if hit < 0 {
            hit = if outcome.our_immune {
                0
            } else {
                -outcome.our_traps.final_hit(outcome.our_loss, -hit)
            };
            out.taken.record(-hit, out.losses == 1)
        }
        if req.ours.health > 0 && outcome.our_loss.saturating_add((-hit).max(0)) >= req.ours.health
        {
            out.our_deaths += 1
        }
        if req.theirs.health > 0
            && outcome.their_loss.saturating_add(hit.max(0)) >= req.theirs.health
        {
            out.their_deaths += 1
        }
    }
    out
}
// -10 is an internal generated reward; -3 is a locked discovery. Neither is a log slot.
const WARP_SPELL: i32 = -11;
fn valid_slot(i: i32, hand: usize) -> bool {
    i == WARP_SPELL || (i >= -9 && i != -3 && i < hand as i32)
}
fn run(req: Request) -> ResultData { run_with(req, [None,None]) }
fn run_with(req: Request, benches: [Option<Opening>;2]) -> ResultData {
    let reserves = benches.each_ref().map(Option::as_ref);
    let started = Instant::now();
    let left = Opening::from_side(&req.ours);
    let right = Opening::from_side(&req.theirs);
    if left.board.len() > BOARD
        || right.board.len() > BOARD
        || [&left, &right].iter().any(|s| {
            s.partner.len() > BOARD
                || s.hand_slots.len() > 32
                || s.hand_slots
                    .iter()
                    .any(|&i| !valid_slot(i, s.hand.len()))
        })
        || left.hand.len() > 32
        || right.hand.len() > 32
    {
        return ResultData {
            unresolved: req.iterations.max(0),
            ..Default::default()
        };
    }
    let iterations = req.iterations.max(0) as usize;
    let batch = 64;
    let blocks = (iterations + batch - 1) / batch;
    let workers = std::thread::available_parallelism()
        .map(|n| n.get())
        .unwrap_or(1)
        .clamp(1, 8)
        .min(blocks.max(1));
    let partial = std::thread::scope(|scope| {
        let mut handles = Vec::with_capacity(workers);
        for worker in 0..workers {
            let req = &req;
            let left = &left;
            let right = &right;
            handles.push(scope.spawn(move || {
                let mut total = ResultData::default();
                for block in (worker..blocks).step_by(workers) {
                    let r = simulate_block(req, left, right, reserves, block);
                    total.merge(r);
                }
                total
            }));
        }
        handles
            .into_iter()
            .map(|h| h.join().expect("combat worker failed"))
            .collect::<Vec<_>>()
    });
    let mut out = ResultData::default();
    for r in partial {
        out.merge(r);
    }
    out.milliseconds = started.elapsed().as_millis() as i64;
    out
}

/// Keep native request semantics in lockstep with CombatNative.cs.
#[no_mangle]
pub extern "C" fn lw_schema_version() -> u32 {
    63
}

/// Resolve the composite before the log reader validates a hand or loaded shot.
/// Safety: body must point to a terminated UTF-8 card ID or be null.
#[no_mangle]
pub unsafe extern "C" fn lw_construct_tier(body: *const std::ffi::c_char, part: i32) -> i32 {
    if body.is_null() || part <= 0 { return 0; }
    let Ok(id) = unsafe { std::ffi::CStr::from_ptr(body) }.to_str() else { return 0; };
    rules::construct_tier(id.strip_suffix("_G").unwrap_or(id), part)
}

/// JSON is parsed once per forecast call; the hot simulation loop uses fixed-size, copyable state.
#[no_mangle]
pub unsafe extern "C" fn lw_card_supported(card: *const std::ffi::c_char) -> u32 {
    if card.is_null() {
        return 0;
    }
    let Ok(id) = unsafe { std::ffi::CStr::from_ptr(card) }.to_str() else {
        return 0;
    };
    rule_status(rules::printed_id(id))
}

#[no_mangle]
pub unsafe extern "C" fn lw_estimate(data: *const u8, len: usize, out: *mut ResultData) -> i32 {
    if data.is_null() || out.is_null() {
        return 1;
    }
    let bytes = unsafe { slice::from_raw_parts(data, len) };
    let req = match serde_json::from_slice::<Request>(bytes) {
        Ok(v) => v,
        Err(_) => return 2,
    };
    let result = std::panic::catch_unwind(|| run(req));
    match result {
        Ok(value) => {
            unsafe { out.write(value) };
            0
        }
        Err(_) => 3,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn parses_request() {
        let s=br#"{"Ours":{"Health":10,"Tier":1,"Minions":[]},"Theirs":{"Health":10,"Tier":1,"Minions":[]},"Cap":null,"Iterations":1,"Seed":4}"#;
        assert!(serde_json::from_slice::<Request>(s).is_ok());
    }
}

#[derive(Deserialize)]
#[serde(rename_all="PascalCase")]
struct Benches { constructs: Option<Vec<(usize,u8,usize,i32)>>, guide: Option<Vec<rules::Choice>>, our_reserve: Option<Side>, their_reserve: Option<Side> }
fn valid_side(s:&Side)->bool {
    s.minions.len() <= BOARD && s.partner.as_ref().is_none_or(|p|p.len()<=BOARD) && s.hand.len()<=32 && s.hand_slots.len()<=32 &&
        s.hand_slots.iter().all(|&i| valid_slot(i, s.hand.len()))
}
fn pair(active:&mut Side,mut next:Side)->Opening {
    let observed = next.counters.reserve_used;
    active.partner=Some(next.minions.clone());
    active.counters.partner_pending=true;
    active.counters.partner_at_entry = observed && !next.counters.before_relay_board;
    // A later entry counter can contain deaths that have not happened yet.
    if !observed && active.counters.scribes_lost.is_none() {
        active.counters.scribes_lost = next.counters.scribes_lost;
    }
    active.counters.reserve_used=false;
    next.partner=Some(active.minions.clone());
    next.counters.partner_pending=false;
    next.counters.reserve_used=true;
    next.continuing=false;
    // Pool loading is lazy. A delivered minion can be the reserve's first
    // random effect. Only ordinary shop candidates are common to both seats;
    // buddy rewards, in particular, are relative to their owner.
    if next.random_shop.is_none() {
        if let Some(cards) = active.random_shop.as_ref() {
            next.random_shop = Some(cards.iter().filter(|m| m.reward_pool.is_none()).cloned().collect());
        }
    }
    if next.random_spells.is_none() { next.random_spells.clone_from(&active.random_spells); }
    let mut opening=Opening::from_side(&next);
    opening.observed_reserve=observed;
    opening
}
// The ordinary odds ABI remains allocation-free at the output boundary. This
// second entry point is for four-seat odds and bounded, single-trial traces.
#[no_mangle]
pub unsafe extern "C" fn lw_lab(data:*const u8,len:usize,out:*mut ResultData,buffer:*mut u8,capacity:usize)->i32 {
    if data.is_null() || out.is_null() || len>64*1024*1024 {return -1;}
    let bytes=unsafe{slice::from_raw_parts(data,len)};
    std::panic::catch_unwind(|| {
        let Ok(mut req)=serde_json::from_slice::<Request>(bytes) else{return -2};
        let Ok(b)=serde_json::from_slice::<Benches>(bytes) else{return -2};
        if !(1..=100000).contains(&req.iterations) || !valid_side(&req.ours) || !valid_side(&req.theirs) ||
            b.our_reserve.iter().chain(b.their_reserve.iter()).any(|s| !valid_side(s)) {return -3;}
        let benches=[b.our_reserve.map(|s|pair(&mut req.ours,s)), b.their_reserve.map(|s|pair(&mut req.theirs,s))];
        if buffer.is_null() {unsafe{out.write(run_with(req,benches))};return 0;}
        let left=Opening::from_side(&req.ours);
        let right=Opening::from_side(&req.theirs);
        let Some(payload)=std::thread::scope(|scope| {
            std::thread::Builder::new().stack_size(8*1024*1024).spawn_scoped(scope, ||
                match b.guide {
                    Some(g) if g.len()<=2048=>rules::guided_constructs(&left,&right,benches.each_ref().map(Option::as_ref),req.seed,g,b.constructs.unwrap_or_default()),
                    Some(_)=>None,
                    None=>rules::record(&left,&right,benches.each_ref().map(Option::as_ref),req.seed)
                }
            ).ok()?.join().ok()?
        }) else{return -4};
        if payload.len()>capacity {return -5;}
        unsafe{std::ptr::copy_nonoverlapping(payload.as_ptr(),buffer,payload.len())};
        payload.len() as i32
    }).unwrap_or(-6)
}
