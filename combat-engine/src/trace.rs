use super::*;
use std::cell::RefCell;
use serde::Serialize;

// Allocate only on explicit replay requests. Position in the row is independent
// of identity; each relay starts a new identity namespace for the incoming side.
#[derive(Clone, Serialize)]
struct Body(u32, u32, i32, i32, u32, bool, #[serde(skip_serializing_if = "Option::is_none")] Option<&'static str>);
// Generated constructs need not be in either the shop pool or the observed match.
fn generated_id(key: u32) -> Option<&'static str> {
    static IDS: std::sync::OnceLock<std::collections::HashMap<u32, &'static str>> = std::sync::OnceLock::new();
    IDS.get_or_init(|| BODIES.iter().map(|b| b.0)
        .chain([LEGACY_MUMMY.0, "BG_ICC_026t", "BG_RLK_833t", "BG_BOT_312t"])
        .map(|id| (Unit::printed_key(id), id)).collect()).get(&key).copied()
}
#[derive(Serialize)]
struct Event {
    #[serde(skip_serializing_if = "Option::is_none")]
    swaps: Option<[bool;2]>,
    kind: &'static str,
    side: u8,
    source: u32,
    target: u32,
    rows: [Vec<Body>; 2],
}
#[derive(Default)]
struct Tape { constructs: Vec<(usize,u8,usize,i32)>, guide: Vec<Choice>, cursor: usize, exchange: usize, stopped: bool,  rows: [Vec<Body>; 2], events: Vec<Event>, truncated: bool }
thread_local! { static TAPE: RefCell<Tape> = RefCell::new(Tape::default()); }
// Exchange, side, attacking slot, defending slot, ordered visible boards.
#[derive(serde::Deserialize)]
pub(crate) struct Choice(pub usize,pub u8,pub usize,pub usize,pub [Vec<(String,bool,i32,i32)>;2],#[serde(default)] pub Option<[Vec<u32>;2]>);

// A unique, unchanged doubled scout at the next relay rules out a positive
// random hand buff on that card. Never overwrite stats from the recording.
pub(super) fn unchanged_scout(team: &Team, v: Unit) -> bool {
    TAPE.with_borrow(|t| {
        if t.stopped || team.trace_side == 0 { return false; }
        let Some(c) = t.guide[t.cursor..].iter().find(|c| c.0 > t.exchange) else { return false };
        if c.0 != t.exchange + 1 { return false; }
        let mut scouts = c.4[team.trace_side as usize - 1].iter()
            .filter(|(card, gold, _, _)| *gold && replay_key(card) == v.card_key);
        let Some((_, _, a, h)) = scouts.next() else { return false };
        scouts.next().is_none() && v.attack.checked_mul(2) == Some(*a) && v.health.checked_mul(2) == Some(*h)
    })
}

// A single transfer must explain the entire friendly row, including health.
pub(super) fn gift_target(team: &Team, source: u32, attack: i32, health: i32) -> Option<usize> {
    TAPE.with_borrow(|t| {
        let c = t.guide.get(t.cursor)?;
        if t.stopped || c.0 != t.exchange || attack < 0 || health < 0 { return None; }
        let row = &c.4[team.trace_side as usize - 1];
        if row.len() != team.n { return None; }
        let mut found = None;
        for (i, (v, (card, gold, a, h))) in team.live().iter().zip(row).enumerate() {
            if v.health <= 0 || card.is_empty() || replay_key(card) != v.card_key || *gold != v.gold { return None; }
            if (*a, *h) == (v.attack, v.health) { continue; }
            if v.id == source || found.is_some() || v.attack.checked_add(attack)? != *a ||
                v.health.checked_add(health)? != *h { return None; }
            found = Some(i);
        }
        found
    })
}

// Recover only the recipients of indivisible points, never the stats themselves.
// A different board or a gain outside the legal split invalidates the evidence.
pub(super) fn split_targets(team: &Team, god: u32, totals: [i32; 2], n: i32) -> Option<[u8; 2]> {
    TAPE.with_borrow(|t| {
        let c = t.guide.get(t.cursor)?;
        if t.stopped || c.0 != t.exchange || n <= 0 { return None; }
        let row = &c.4[team.trace_side as usize - 1];
        if row.len() != team.n { return None; }
        let mut masks = [0u8; 2];
        for (i, (v, (card, gold, a, h))) in team.live().iter().zip(row).enumerate() {
            if v.health <= 0 || card.is_empty() || replay_key(card) != v.card_key || *gold != v.gold { return None; }
            if v.id == god {
                if (*a, *h) != (v.attack, v.health) { return None; }
                continue;
            }
            for (k, delta) in [a.checked_sub(v.attack)?, h.checked_sub(v.health)?].into_iter().enumerate() {
                match delta.checked_sub(totals[k] / n)? {
                    0 => (),
                    1 => masks[k] |= 1 << i,
                    _ => return None,
                }
            }
        }
        (0..2).all(|k| masks[k].count_ones() as i32 == totals[k] % n).then_some(masks)
    })
}

// Only rank legal candidates. A death, transformation or change of exchange
// makes positional evidence ambiguous, so use the original random order.
pub(super) fn rally_targets(team: &Team, atk: i32, hp: i32) -> u8 {
    TAPE.with_borrow(|t| {
        if t.stopped || atk <= 0 || hp <= 0 { return 0; }
        let Some(next) = t.guide.get(t.cursor) else { return 0 };
        let row = &next.4[team.trace_side as usize - 1];
        if next.0 != t.exchange || row.len() != team.n { return 0; }
        let mut mask = 0;
        for (j, (v, (card, gold, a, h))) in team.live().iter().zip(row).enumerate() {
            if card.is_empty() || v.card_key != replay_key(card) || v.gold != *gold { return 0; }
            if v.attack.checked_add(atk) == Some(*a) &&
                (v.health.checked_add(hp) == Some(*h) || v.kind == TribeRally) {
                mask |= 1 << j;
            }
        }
        mask
    })
}

// Infer choices only before the first attack of this exchange. Never copy
// attributes from the recording: the normal rule must produce the result.
pub(super) fn opening_pick(team:&Team, pool:Option<&[Unit]>, dragon:Option<u32>)->Option<usize> {
    if team.trace_side==0 {return None;}
    TAPE.with_borrow(|t| {
        let c=t.guide.get(t.cursor)?;
        if t.stopped || c.0!=t.exchange || t.events.iter().rev().take_while(|e| !matches!(e.kind,"opening"|"relay")).any(|e| e.kind=="attack") {return None;}
        let side=team.trace_side as usize-1;
        let row=&c.4[side];
        let same=|u:&Unit,i:usize| !row[i].0.is_empty() && u.card_key==replay_key(&row[i].0) && u.gold==row[i].1;
        if row.len()!=team.n+usize::from(pool.is_some()) || !team.live().iter().enumerate().all(|(i,u)|same(u,i)) {return None;}
        let mut found=None;
        for (i,u) in pool.unwrap_or(team.live()).iter().enumerate() {
            let slot=if pool.is_some(){team.n}else{i};
            let (_,_,atk,hp)=&row[slot];
            let eligible=if pool.is_some() {
                same(u,slot) && (u.attack,u.health)==(*atk,*hp)
            } else if let Some(source)=dragon {
                u.id!=source && u.is(DRAGON) && (u.attack.checked_add(2),u.health.checked_add(2))==(Some(*atk),Some(*hp)) &&
                    has(*c.5.as_ref()?[side].get(i)?,Keyword::Shield)
            } else {u.health>1 && *hp==1 && u.attack==*atk};
            if eligible { if found.is_some(){return None;} found=Some(i); }
        }
        found
    })
}
fn replay_key(card:&str)->u32 {
    Unit::printed_key(match card {
        "BG23_HERO_201pt2" | "BG23_HERO_201pt3" => "BG23_HERO_201pt",
        _ => printed_id(card),
    })
}
fn matches(c:&Choice,a:&Team,b:&Team)->bool {
    [a,b].iter().all(|team| {
        let row=&c.4[team.trace_side as usize-1];
        row.len()==team.n && team.live().iter().zip(row).all(|(v,(card,gold,atk,hp))|
            !card.is_empty() && v.card_key==replay_key(card) &&
            (v.gold,v.attack,v.health)==(*gold,*atk,*hp))
    })
}
pub(super) fn initiative(a:&Team,b:&Team,random:bool)->bool {
    TAPE.with_borrow(|t| {
        let Some(c)=t.guide.get(t.cursor) else{return random};
        if t.stopped || t.events.iter().rev().take_while(|e| !matches!(e.kind,"opening"|"relay")).any(|e| e.kind=="attack") || c.0!=t.exchange || !matches(c,a,b) || !(1..=2).contains(&c.1) {return random;}
        let (src,dst)=if c.1==1 {(a,b)} else {(b,a)};
        let mut board=src.b;
        if next_attacker(&mut board[..src.n])==Some(c.2) && legal(dst,c.3) {c.1==1} else {random}
    })
}
fn legal(b:&Team,j:usize)->bool {
    let forced=b.live().iter().any(|v|has(v.flags,Keyword::Taunt)&&!has(v.flags,Keyword::Stealth));
    b.live().get(j).is_some_and(|v|!has(v.flags,Keyword::Stealth)&&(!forced||has(v.flags,Keyword::Taunt)))
}
pub(super) fn target(a:&Team,b:&Team,id:u32,random:usize)->usize {
    TAPE.with_borrow(|t| {
        let Some(c)=t.guide.get(t.cursor) else{return random};
        if !t.stopped && c.0==t.exchange && c.1==a.trace_side && a.pos(id)==Some(c.2) &&
            legal(b,c.3) && matches(c,a,b) {c.3} else {random}
    })
}
fn row(t: &Team) -> Vec<Body> {
    t.live().iter().map(|u| Body(u.id,u.card_key,u.attack,u.health,u.flags,u.gold,generated_id(u.card_key))).collect()
}
pub(super) fn one(a: &Team, kind: &'static str, source: u32) { push(a,None,kind,source,0); }
pub(super) fn finish_awaken(a: &Team, id: u32) {
    TAPE.with_borrow_mut(|t| {
        let side = (a.trace_side - 1) as usize;
        t.rows[side] = row(a);
        if let Some(last) = t.events.last_mut() {
            if last.kind == "summonResolve" && last.source == id && last.side == a.trace_side {
                last.rows[side] = t.rows[side].clone();
            }
        }
    });
}
pub(super) fn relay_event(a:&Team,b:&Team,left:bool,right:bool) {
    both(a,b,"relay",0,0);
    TAPE.with_borrow_mut(|t| {
        if !t.truncated { if let Some(event)=t.events.last_mut() { event.swaps=Some([left,right]); } }
    });
}
pub(super) fn both(a: &Team,b: &Team,kind: &'static str,source:u32,target:u32) { push(a,Some(b),kind,source,target); }
fn push(a: &Team,b: Option<&Team>,kind: &'static str,source:u32,target:u32) {
    TAPE.with_borrow_mut(|t| {
        if t.events.len() >= 2048 { t.truncated=true; return; }
        if matches!(kind,"opening"|"relay") { t.exchange+=1; }
        if kind=="attack" && !t.stopped {
            if let (Some(c),Some(enemy))=(t.guide.get(t.cursor),b) {
                if c.0==t.exchange && c.1==a.trace_side && a.pos(source)==Some(c.2) && enemy.pos(target)==Some(c.3) && matches(c,a,enemy) {
                    t.cursor+=1;
                } else { t.stopped=true; }
            }
        }
        let i = (a.trace_side-1) as usize;
        t.rows[i]=row(a);
        if let Some(other)=b { t.rows[1-i]=row(other); }
        t.events.push(Event { swaps:None, kind, side:a.trace_side, source,target,rows:t.rows.clone() });
    });
}
pub(in crate) fn record(left:&Opening,right:&Opening,reserves:[Option<&Opening>;2],seed:i32)->Option<Vec<u8>> {
    guided(left,right,reserves,seed,vec![])
}
pub(crate) fn guided(left:&Opening,right:&Opening,reserves:[Option<&Opening>;2],seed:i32,guide:Vec<Choice>)->Option<Vec<u8>> {
    guided_constructs(left,right,reserves,seed,guide,vec![])
}
pub(crate) fn guided_constructs(left:&Opening,right:&Opening,reserves:[Option<&Opening>;2],seed:i32,guide:Vec<Choice>,constructs:Vec<(usize,u8,usize,i32)>)->Option<Vec<u8>> {
    TAPE.with_borrow_mut(|t| *t=Tape{guide,constructs,..Default::default()});
    let outcome=relay(left,right,reserves,&mut Rng::new(seed as u64),true)?;
    let tape=TAPE.take();
    if tape.truncated {return None;}
    if tape.guide.is_empty() {serde_json::to_vec(&(outcome.strike,tape.events)).ok()}
    else {serde_json::to_vec(&(outcome.strike,tape.events,tape.cursor)).ok()}
}

pub(super) fn construct_pick(team: &Team, slot: usize) -> Option<Unit> {
    if !matches!(team.trace_side, 1 | 2) { return None; }
    TAPE.with_borrow_mut(|t| {
        let c = t.guide.get(t.cursor)?;
        if t.stopped || c.0 != t.exchange { return None; }
        let (id, gold, _, _) = c.4[team.trace_side as usize - 1].get(slot)?;
        if *gold { return None; }
        let index = t.constructs.iter().position(|&(step, side, pos, _)|
            step == t.cursor && side == team.trace_side && pos == slot)?;
        let part = t.constructs.swap_remove(index).3;
        observed_construct(id, part).filter(|u| u.tier <= team.tier)
    })
}

#[cfg(test)]
mod construct_tests {
    use super::*;

    fn prepare(parts: Vec<(usize,u8,usize,i32)>) -> Team<'static> {
        let row = vec![("BG_GIL_681".into(), false, 999, 999)];
        TAPE.with_borrow_mut(|t| *t = Tape {
            exchange: 1,
            guide: vec![Choice(1,1,0,0,[row.clone(),row],None)],
            constructs: parts,
            ..Default::default()
        });
        let mut team = Team::new(&[], 3);
        team.trace_side = 1;
        team
    }

    #[test]
    fn construct_evidence_is_scoped_and_used_once() {
        let mut team = prepare(vec![(0,1,0,99160)]);
        team.trace_side = 2;
        assert!(construct_pick(&team, 0).is_none());
        team.trace_side = 1;
        assert!(construct_pick(&team, 1).is_none());
        let u = construct_pick(&team, 0).unwrap();
        assert_eq!((u.attack,u.health), (5,6));
        assert!(construct_pick(&team, 0).is_none());
        TAPE.take();
    }

    #[test]
    fn constructed_abomination_counts_its_summoners_death_once() {
        let mut source = Unit { kind: Putricide, dr: true, health: 1, ..Default::default() };
        source.attack = 1;
        let mut team = Team::new(&[source], 5);
        team.trace_side = 1;
        team.b[0].health = 0;
        prepare(vec![(0,1,0,99161)]);
        TAPE.with_borrow_mut(|t| t.guide[0].4[0][0].0 = "BG25_014".into());
        settle(&mut team, &mut Team::new(&[], 5), &mut Rng::new(42)).unwrap();
        assert_eq!((team.n, team.b[0].attack, team.b[0].health), (1,10,11));
        TAPE.take();
    }

    #[test]
    fn absent_or_illegal_construct_evidence_falls_back() {
        for parts in [vec![], vec![(0,1,0,98867)], vec![(0,1,0,-1)], vec![(1,1,0,99160)]] {
            assert!(construct_pick(&prepare(parts), 0).is_none());
        }
        TAPE.take();
    }
}
