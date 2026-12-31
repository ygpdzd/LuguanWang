use super::*;
fn minion(id: &str, a: i32, h: i32) -> Minion {
    Minion {
        mana_cost: None,
        dark_gifts: None,
        card: id.into(),
        stored_minion: None,
        crew: None,
        attack: a,
        health: h,
        tier: 2,
        keywords: 0,
        golden: false,
        silenced: false,
        tribes: 0,
        deity: false,
        deathrattle: false,
        rally: false,
        battlecry: false,
        dragon_only: false,
        timewarped: false,
        magnetic: false,
        reward_pool: None,
        script1: None,
        script2: None,
        growth_step: None,
        reward_attack: None,
        reward_health: None,
        golden_attack: None,
        golden_health: None,
        base_attack: None,
        base_health: None,
        modifiers: None,
        base_keywords: None,
    }
}
fn unit(id: &str, a: i32, h: i32) -> Unit {
    Unit::from_card(&minion(id, a, h))
}
fn team<'h>(units: &[Unit]) -> Team<'h> {
    Team::new(units, 4)
}
#[test]
fn venom_only_spent_after_damage() {
    let mut rng = Rng::new(5);
    let mut u = unit("", 1, 10);
    u.flags = 32;
    let mut v = unit("", 1, 20);
    v.flags = 2;
    let mut a = team(&[u]);
    let mut b = team(&[v]);
    swing(&mut a, &mut b, 1, &mut rng).unwrap();
    assert_eq!(a.b[0].flags, 32);
    swing(&mut a, &mut b, 1, &mut rng).unwrap();
    assert_eq!(a.b[0].flags, 0);
    assert_eq!(b.n, 0);
}
#[test]
fn rats_stop_after_turtle() {
    for k in [1, 2] {
        let mut r = Rng::new(4);
        let mut u = unit("BG35_604", 1, 0);
        u.gold = k == 2;
        let mut a = team(&[u]);
        let mut e = Team::default();
        settle(&mut a, &mut e, &mut r).unwrap();
        assert_eq!(a.n, 2);
        assert_eq!(a.b[0].attack, 3 * k);
        a.b[0].health = 0;
        settle(&mut a, &mut e, &mut r).unwrap();
        assert_eq!(a.b[0].health, 3 * k);
        a.b[0].health = 0;
        settle(&mut a, &mut e, &mut r).unwrap();
        assert_eq!(a.n, 1)
    }
}
#[test]
fn overflow_applies_to_later_undead() {
    let mut r = Rng::new(5);
    let mut a = team(&[unit("", 1, 1); 6]);
    a.trigger(
        unit("BG34_Giant_618", 1, 1),
        6,
        &mut Team::default(),
        &mut r,
    );
    assert_eq!(a.b[6].attack, 5);
    a.n = 5;
    a.trigger(unit("BG28_300", 1, 1), 5, &mut Team::default(), &mut r);
    assert_eq!(a.b[5].attack, 5)
}
#[test]
fn simultaneous_death_does_not_kill_replacement() {
    let mut r = Rng::new(7);
    assert_eq!(
        fight(
            &[unit("BG23_318", 5, 1)],
            &[unit("BG19_010", 3, 2)],
            3,
            3,
            &mut r
        ),
        Some(-4)
    );
    assert_eq!(
        fight(&[unit("BG23_318", 1, 1)], &[unit("", 30, 30)], 3, 3, &mut r),
        Some(0)
    )
}
#[test]
fn reborn_reset() {
    let mut u = unit("", 22, 0);
    u.base = (2, 3, 3);
    u.flags = 16 | 4;
    let mut t = team(&[u]);
    settle(&mut t, &mut Team::default(), &mut Rng::new(1)).unwrap();
    let v = t.b[0];
    assert_eq!((v.attack, v.health, v.max_health, v.flags), (2, 1, 3, 3))
}
#[test]
fn cleave_hits_neighbors_without_retaliation() {
    let mut r = Rng::new(2);
    let mut a = team(&[unit("BG26_817", 3, 7)]);
    let mut b = team(&[unit("", 4, 3); 3]);
    b.b[1].flags = 1;
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!((a.b[0].health, b.n), (3, 0))
}
#[test]
fn titus_mech_shield_and_start() {
    let mut t = team(&[
        unit("BG34_Giant_370", 1, 1),
        unit("BG29_611", 1, 1),
        unit("BG25_354_G", 1, 1),
        unit("BGS_071", 3, 1),
    ]);
    t.start(1, &mut Team::default(), &mut Rng::new(1));
    assert_eq!(t.n, 7);
    assert_eq!((t.b[6].attack, t.b[6].flags), (9, 2))
}
#[test]
fn wave_order_snipe_uses_buffs_from_current_but_not_future_deathrattles() {
    for (first, expected) in [(true, 0), (false, 1)] {
        let buff = unit("BG28_306", 1, 0);
        let plain = unit("", 1, 0);
        let pair = if first { [buff, plain] } else { [plain, buff] };
        let mut a = team(&[pair[0], pair[1], unit("BG37_510", 3, 5)]);
        a.b[2].counter = 3;
        let mut b = team(&[unit("", 1, 4)]);
        settle(&mut a, &mut b, &mut Rng::new(11)).unwrap();
        assert_eq!(b.n, expected);
        assert_eq!((a.b[0].attack, a.b[0].counter), (4, 1));
    }
}

#[test]
fn wave_order_all_titus_repeats_use_pre_avenge_gems() {
    let mut a = team(&[unit("BG26_867", 1, 0), unit("BG34_Giant_305", 2, 3),
        unit("BG25_354", 1, 7)]);
    a.b[1].tribes = 256;
    a.b[1].counter = 4;
    settle(&mut a, &mut team(&[]), &mut Rng::new(7)).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health), (8, 9));
    assert_eq!(a.gems, (1, 1));
    assert_eq!(a.b[0].counter, 0);
}

#[test]
fn avenge_counts_multiple_deaths() {
    let mut units = [unit("", 1, 0); 5];
    units[0] = unit("BG37_054", 3, 4);
    units[1] = unit("", 3, 4);
    let mut t = team(&units);
    t.b[1].deity = true;
    settle(&mut t, &mut Team::default(), &mut Rng::new(1)).unwrap();
    assert_eq!(t.b[1].attack, 10)
}
#[test]
fn cap_prevents_lethal() {
    let side = |n| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
        health: 5,
        tier: 4,
        minions: vec![minion("", n, n)],
    };
    for cap in [Some(4), None] {
        let out = run(Request {
            ours: side(9),
            theirs: side(1),
            cap,
            iterations: 129,
            seed: 7,
        });
        assert_eq!(out.wins, 129);
        assert_eq!(out.their_deaths, if cap.is_some() { 0 } else { 129 })
    }
}
#[test]
fn benchmark_mixed_boards() {
    let side = |ids: [&str; 7]| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
        health: 15,
        tier: 5,
        minions: ids
            .into_iter()
            .enumerate()
            .map(|(i, id)| minion(id, 5 + i as i32, 7 + i as i32))
            .collect(),
    };
    let mut times = vec![];
    for seed in 1..=5 {
        let out = run(Request {
            ours: side([
                "BG35_604",
                "BG25_354",
                "BG29_611",
                "BGS_071",
                "BG34_Giant_618",
                "BG37_510",
                "BG31_HERO_811t5",
            ]),
            theirs: side([
                "BG26_817",
                "BG19_010",
                "BG23_318",
                "BG25_010",
                "BG28_300",
                "BG37_182",
                "BG34_Giant_202",
            ]),
            iterations: 10000,
            cap: Some(15),
            seed,
        });
        assert_eq!(out.wins + out.losses + out.ties, 10000);
        times.push(out.milliseconds)
    }
    println!("10k mixed 7v7 ms: {:?}", times)
}
#[test]
fn stitch_preserves_buffs_on_both_neighbors() {
    let mut a = team(&[unit("", 15, 22), unit("BG31_999_G", 2, 3), unit("", 4, 8)]);
    let mut e = Team::default();
    let mut r = Rng::new(1);
    a.start(2, &mut e, &mut r);
    settle(&mut a, &mut e, &mut r).unwrap();
    assert_eq!(a.n, 1);
    a.b[0].health = 0;
    settle(&mut a, &mut e, &mut r).unwrap();
    assert_eq!(a.n, 2);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[1].health), (15, 22, 8))
}
#[test]
fn layered_shield_blocks_three_hits() {
    let mut v = unit("", 1, 5);
    v.flags = 2;
    let mut a = team(&[v, unit("BG37_Giant_172", 2, 3)]);
    a.start(2, &mut Team::default(), &mut Rng::new(1));
    for _ in 0..3 {
        assert!(!a.damage(0, 10, v, true, &mut Rng::new(4)))
    }
    assert!(a.damage(0, 1, v, true, &mut Rng::new(4)));
    assert_eq!(a.b[0].health, 4)
}
#[test]
fn enhanced_reborn_retains_enchantments() {
    let mut u = unit("", 18, 13);
    u.base = (1, 1, 0);
    u.tribes = UNDEAD;
    u.flags = 1;
    let mut a = team(&[unit("BG34_Giant_342", 1, 1), u]);
    let mut r = Rng::new(1);
    let mut e = Team::default();
    a.start(1, &mut e, &mut r);
    a.b[1].health = 0;
    settle(&mut a, &mut e, &mut r).unwrap();
    assert_eq!((a.b[1].attack, a.b[1].health, a.b[1].flags), (18, 13, 1))
}
#[test]
fn safe_first_expires() {
    let mut a = team(&[unit("", 1, 3), unit("TB_BaconShop_HERO_08_Buddy", 2, 2)]);
    let mut b = team(&[unit("", 2, 10)]);
    let mut r = Rng::new(1);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.b[0].health, 3);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.b[0].health, 1)
}
#[test]
fn blast_clears_both_boards_before_summons() {
    let mut a = team(&[unit("BG36_620", 2, 3), unit("BG19_010", 1, 3)]);
    let mut b = team(&[unit("BG19_010", 1, 3)]);
    let mut r = Rng::new(1);
    a.start(1, &mut b, &mut r);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, b.n, a.b[1].health, b.b[0].health), (2, 1, 3, 3))
}
#[test]
fn golden_bass_pulls_two_distinct_minions() {
    let hand = [unit("", 2, 7), unit("", 5, 11), unit("", 3, 9)];
    let mut a = team(&[]);
    a.hand = &hand;
    let mut r = Rng::new(4);
    a.trigger(
        unit("BG34_Giant_071_G", 1, 1),
        0,
        &mut Team::default(),
        &mut r,
    );
    assert_eq!((a.n, a.b[0].health, a.b[1].health, a.spent), (2, 11, 9, 6));
    assert!(a.live().iter().all(|u| has(u.flags, Keyword::Shield)))
}
#[test]
fn full_board_preserves_hand_until_slot_opens() {
    let mut fish = unit("", 4, 7);
    fish.tribes = 8;
    let hand = [unit("", 99, 99), fish];
    let mut t = team(&[unit("", 1, 1); 7]);
    t.b[2].kind = Forager;
    t.hand = &hand;
    let mut r = Rng::new(9);
    t.available_space(&mut r);
    assert_eq!(t.spent, 0);
    t.b[0].health = 0;
    settle(&mut t, &mut Team::default(), &mut r).unwrap();
    assert_eq!((t.spent, t.n, t.b[2].attack), (2, 7, 4))
}
#[test]
fn hand_buff_uses_unspent_cards_only() {
    let hand = [unit("", 7, 8), unit("", 20, 30)];
    let mut t = team(&[unit("BG26_354_G", 2, 3)]);
    t.hand = &hand;
    t.spent = 2;
    t.start(1, &mut Team::default(), &mut Rng::new(4));
    assert_eq!((t.b[0].attack, t.b[0].health), (16, 19))
}
#[test]
fn adjacent_battlecries_keep_targets_after_insert() {
    let mut t = team(&[
        unit("BG_CFM_315", 1, 1),
        unit("BG37_Giant_300", 1, 0),
        unit("BG25_011", 1, 1),
        unit("BG_LOE_077", 1, 1),
        unit("BGS_041", 1, 1),
    ]);
    t.b[4].tribes = DRAGON;
    settle(&mut t, &mut Team::default(), &mut Rng::new(5)).unwrap();
    assert_eq!((t.n, t.undead, t.b[5].attack), (6, 2, 13))
}
#[test]
fn scout_copy_does_not_remove_the_hand_card() {
    let a = Opening {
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
        chest_discount: 0,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        pools: Default::default(),
        hand: vec![unit("BG32_330_G", 4, 4)],
        board: vec![unit("BG26_354", 1, 1)],
        tier: 3,
    };
    let b = Opening {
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
        chest_discount: 0,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        pools: Default::default(),
        hand: vec![],
        board: vec![unit("", 6, 8)],
        tier: 3,
    };
    assert!(fight_opening(&a, &b, &mut Rng::new(7)).unwrap().strike > 0)
}
#[test]
fn blessing_buffs_future_beasts() {
    let mut a = team(&[unit("BG34_Giant_362_G", 1, 0), unit("BG19_010", 1, 0)]);
    settle(&mut a, &mut Team::default(), &mut Rng::new(5)).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health), (10, 11))
}
#[test]
fn random_summons_use_correct_pool_and_resolve_nested_deaths() {
    let dr = [unit("BG19_010", 3, 2)];
    let undead = [unit("", 9, 9)];
    let cry = [unit("BG_CFM_315", 1, 1)];
    let mut t = team(&[]);
    t.pools[Pool::Serpent as usize] = &dr;
    t.pools[Pool::Undead as usize] = &undead;
    t.pools[Pool::Cry as usize] = &cry;
    let mut e = Team::default();
    let mut r = Rng::new(1);
    t.trigger(unit("BGS_008", 1, 1), 0, &mut e, &mut r);
    t.trigger(unit("TB_BaconShop_HERO_702_Buddy", 1, 1), 2, &mut e, &mut r);
    t.trigger(unit("TB_BaconShop_HERO_43_Buddy", 1, 1), 4, &mut e, &mut r);
    assert_eq!((t.n, t.b[2].attack, t.b[4].kind), (5, 9, Cat));
    assert_eq!(t.held()[0].kind, Cat);
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (2, 3))
}
#[test]
fn fish_copies_golden_bomb_with_host_attack_and_titus_once() {
    let mut t = team(&[
        unit("BG31_HERO_811t5_G", 1, 0),
        unit("TB_BaconShop_HP_105t", 7, 5),
        unit("BG25_354", 1, 1),
    ]);
    let mut e = team(&[unit("", 1, 100)]);
    let mut r = Rng::new(1);
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(e.b[0].health, 96);
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(e.b[0].health, 68)
}
#[test]
fn hurricane_copies_only_first_two_and_drops_them_on_rebirth() {
    let mut t = team(&[
        unit("BG21_HERO_030_Buddy_G", 1, 3),
        unit("BG26_160", 1, 1),
        unit("BG34_Giant_306", 1, 1),
        unit("BG19_010", 1, 1),
    ]);
    let mut e = Team::default();
    let mut r = Rng::new(7);
    t.start(1, &mut e, &mut r);
    t.b[0].flags |= 16;
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(t.gems, (2, 4));
    assert_eq!(t.n, 4);
    assert!(!t.b[0].dr)
}
#[test]
fn nightmare_adds_to_existing_rattle() {
    let mut t = team(&[unit("BG37_Giant_822_G", 16, 0), unit("BG28_300", 1, 2)]);
    t.b[1].tribes = UNDEAD;
    let mut e = Team::default();
    let mut r = Rng::new(1);
    settle(&mut t, &mut e, &mut r).unwrap();
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(t.n, 3);
    assert_eq!(
        (t.b[2].kind, t.b[2].attack, t.b[2].health),
        (Nightmare, 16, 10)
    )
}
#[test]
fn gem_growth_precedes_boar_rattle() {
    let mut t = team(&[
        unit("BG23_017_G", 1, 0),
        unit("BG26_867", 1, 0),
        unit("", 1, 1),
        unit("", 1, 1),
    ]);
    t.b[2].tribes = ALL;
    t.counters(Counters {
        gem_attack: Some(3),
        gem_health: Some(2),
        ..Default::default()
    });
    settle(&mut t, &mut Team::default(), &mut Rng::new(3)).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (19, 16));
    assert_eq!(t.b[1].attack, 1)
}
#[test]
fn shield_loss_is_not_damage_and_hurt_is_capped() {
    let mut t = team(&[unit("BG34_Giant_069", 1, 9), unit("BG34_Giant_644_G", 1, 1)]);
    t.b[0].flags = 2;
    let source = unit("", 1, 1);
    t.damage(0, 1, source, true, &mut Rng::new(4));
    assert_eq!(t.gems, (2, 0));
    for _ in 0..5 {
        t.damage(0, 1, source, true, &mut Rng::new(4));
    }
    assert_eq!(t.gems, (5, 0))
}
#[test]
fn rally_listener_and_self_gems_stack() {
    let mut t = team(&[unit("BG33_886", 1, 1), unit("BG33_884", 1, 1)]);
    t.b[0].rally = true;
    t.gems = (1, 2);
    let mut e = team(&[unit("", 1, 99)]);
    swing(&mut t, &mut e, 1, &mut Rng::new(2)).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (9, 12));
    assert_eq!((t.b[1].attack, t.b[1].health), (7, 10))
}
#[test]
fn opening_undead_bonus_only_applies_to_fresh_summons() {
    let mut t = team(&[unit("BG28_300", 1, 0), unit("", 9, 9)]);
    t.b[1].tribes = UNDEAD;
    t.counters(Counters {
        undead_attack: 8,
        ..Default::default()
    });
    settle(&mut t, &mut Team::default(), &mut Rng::new(4)).unwrap();
    assert!(t.live().iter().all(|v| v.attack == 9))
}
#[test]
fn ring_uses_spell_counters() {
    let mut t = team(&[unit("BG36_245_G", 1, 1)]);
    t.spells = (2, 1);
    t.start(1, &mut Team::default(), &mut Rng::new(5));
    assert_eq!((t.b[0].attack, t.b[0].health), (13, 9))
}
#[test]
fn automaton_history_is_not_reapplied_to_opening_units() {
    let mut a = team(&[unit("BG_TTN_401", 15, 10), unit("BG32_172_G", 1, 0)]);
    a.counters(Counters {
        automatons: Some(4),
        ..Default::default()
    });
    settle(&mut a, &mut Team::default(), &mut Rng::new(2)).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health), (19, 12));
    assert_eq!((a.b[1].attack, a.b[1].health, a.automatons), (38, 24, 5));
}
#[test]
fn prototype_waits_for_room_and_only_fires_once() {
    let mut a = team(&[unit("", 1, 1); 7]);
    a.b[0] = unit("BG37_018", 1, 1);
    a.b[0].flags = 2 | 4;
    a.b[0].base.2 = 4;
    let mut r = Rng::new(3);
    a.available_space(&mut r);
    assert_eq!(a.automatons, 0);
    a.n = 5;
    a.available_space(&mut r);
    a.available_space(&mut r);
    assert_eq!((a.n, a.b[1].flags, a.automatons), (6, 2, 1))
}
#[test]
fn keyword_event_is_per_new_flag() {
    let mut a = team(&[
        unit("", 1, 1),
        unit("BG37_887", 1, 1),
        unit("BG37_888", 1, 1),
        unit("BG37_034", 1, 1),
    ]);
    a.b[0].tribes = ELEMENTAL;
    a.grant(0, 1 | 2);
    a.grant(0, 2);
    assert_eq!((a.b[0].attack, a.b[0].health), (17, 17));
    assert_eq!((a.b[1].attack, a.b[1].health), (23, 25));
    a.grant(2, 4);
    assert_eq!(a.b[0].attack, 25);
    assert_eq!(a.b[3].attack, 19); // The priest never plays its own gems on itself.
}
#[test]
fn elemental_rattle_uses_actual_script_values() {
    let mut a = team(&[unit("BG37_014_G", 1, 0), unit("", 1, 1), unit("", 1, 1)]);
    a.b[0].script = (Some(12), Some(8));
    a.b[1].tribes = ELEMENTAL;
    settle(&mut a, &mut Team::default(), &mut Rng::new(1)).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[1].attack), (25, 17, 1))
}
#[test]
fn chameleon_copies_buff_without_doubling_it() {
    let mut a = team(&[unit("BG19_010", 10, 9), unit("BG34_Giant_042_G", 1, 1)]);
    a.b[0].base = (3, 2, 0);
    a.start(2, &mut Team::default(), &mut Rng::new(2));
    assert_eq!(
        (a.b[1].attack, a.b[1].health, a.b[1].id, a.b[1].kind),
        (13, 11, 2, Turtle)
    );
    assert!(a.b[1].gold)
}
#[test]
fn spell_listener_counts_each_cast() {
    let mut a = team(&[unit("BG36_245", 1, 1), unit("BG36_111", 1, 1)]);
    a.start(1, &mut Team::default(), &mut Rng::new(2));
    assert_eq!(a.b[0].attack, 9)
}
#[test]
fn shield_break_and_undead_damage_are_distinct() {
    let mut a = team(&[unit("BG34_Giant_081", 2, 3), unit("BG37_019", 1, 1)]);
    a.b[0].flags = 2;
    a.b[0].tribes = UNDEAD;
    a.b[1].script = (Some(3), Some(4));
    a.damage(0, 1, unit("", 1, 1), true, &mut Rng::new(4));
    assert_eq!((a.b[0].attack, a.b[0].health, a.undead), (5, 7, 0));
    a.damage(0, 1, unit("", 1, 1), true, &mut Rng::new(4));
    assert_eq!((a.b[0].attack, a.b[0].health, a.undead), (6, 6, 1))
}
#[test]
fn inherited_earth_uses_origin_script_not_host() {
    let mut a = team(&[
        unit("BG37_014", 1, 0),
        unit("TB_BaconShop_HP_105t", 2, 2),
        unit("", 1, 1),
    ]);
    a.b[0].script = (Some(12), Some(8));
    a.b[2].tribes = ELEMENTAL;
    let mut e = Team::default();
    let mut r = Rng::new(1);
    settle(&mut a, &mut e, &mut r).unwrap();
    a.b[0].health = 0;
    settle(&mut a, &mut e, &mut r).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health), (25, 17))
}
#[test]
fn gain_listener_forwards_only_actual_buff() {
    let mut a = team(&[
        unit("BG37_Giant_521_G", 40, 30),
        unit("", 1, 1),
        unit("BG34_Giant_064", 2, 2),
    ]);
    a.b[1].deity = true;
    a.gain(0, 2, 1);
    assert_eq!((a.b[0].attack, a.b[0].health), (42, 34));
    assert_eq!((a.b[1].attack, a.b[1].health), (5, 12));
    a.gain(0, 0, 1);
    assert_eq!(a.b[1].health, 14)
}
#[test]
fn discard_respects_spell_slots_and_repeats() {
    let mut s = team(&[
        unit("BG37_515", 1, 0),
        unit("BG36_097", 1, 1),
        unit("BG37_Giant_525", 1, 1),
        unit("BG25_354", 1, 1),
    ]);
    let mut v = unit("", 3, 4);
    v.flags = 2;
    let hand = [unit("", 99, 99), v];
    s.hand = &hand;
    s.slots = &[0, -1, 1];
    settle(&mut s, &mut Team::default(), &mut Rng::new(3)).unwrap();
    assert_eq!((s.n, s.spent, s.consumed), (4, 2, 6));
    assert_eq!((s.b[2].attack, s.b[2].health, s.b[2].flags), (12, 13, 2));
    assert_eq!(s.b[0].kind, Replicator)
}
#[test]
fn unknown_order_never_discards_visible_cards() {
    let mut t = team(&[]);
    let hand = [unit("", 1, 2); 2];
    t.hand = &hand;
    assert!(!t.discard_pair());
    assert_eq!(t.spent, 0);
    t.slots = &[0, 1];
    t.spent = 1;
    assert!(!t.discard_pair());
    assert_eq!(t.spent, 1)
}
#[test]
fn hand_growth_is_local_and_affects_later_summon() {
    let hand = [unit("", 2, 5)];
    let mut t = team(&[unit("BG29_300_G", 1, 3)]);
    t.hand = &hand;
    let mut r = Rng::new(1);
    t.damage(0, 2, unit("", 2, 2), true, &mut r);
    t.pull(unit("BG34_Giant_071", 1, 1), 1, &mut r);
    assert_eq!((t.b[1].attack, t.b[1].health), (6, 7));
    assert_eq!((hand[0].attack, hand[0].health), (2, 5))
}
#[test]
fn mixed_types_reassign_dual_tribe_and_use_all_only_once() {
    let mut t = team(&[unit("", 1, 1); 5]);
    t.b[0].tribes = ALL;
    t.b[1].tribes = BEAST | MECH;
    t.b[2].tribes = BEAST;
    t.b[3].tribes = BEAST;
    for seed in 1..100 {
        let mut r = Rng::new(seed);
        let (ids, n) = t.representatives(&mut r, Plain, BOARD);
        assert_eq!(n, 3);
        assert!(ids[..n].contains(&0) && ids[..n].contains(&1));
    }
    t.menagerie(2, 1, &mut Rng::new(3));
    assert_eq!(t.live().iter().map(|v| v.attack).sum::<i32>(), 11)
}
#[test]
fn elder_takes_independent_maxima() {
    let mut t = team(&[
        unit("TB_BaconShop_HERO_14_Buddy_G", 3, 2),
        unit("", 8, 1),
        unit("", 1, 9),
        unit("", 1, 1),
        unit("", 2, 2),
    ]);
    for j in 1..5 {
        t.b[j].tribes = 1 << j
    }
    t.start(1, &mut Team::default(), &mut Rng::new(1));
    assert_eq!((t.b[0].attack, t.b[0].health), (19, 20))
}
#[test]
fn carrier_only_summons_once_per_four_deaths() {
    let mut t = team(&[unit("", 1, 0); 6]);
    t.b[3] = unit("BG31_HERO_802pt1", 3, 4);
    t.b[3].id = 4;
    t.b[3].script = (Some(17), Some(18));
    settle(&mut t, &mut Team::default(), &mut Rng::new(1)).unwrap();
    assert_eq!(
        (t.n, t.b[0].counter, t.b[1].attack, t.b[1].health),
        (2, 1, 18, 18)
    )
}
#[test]
fn upgrade_uses_printed_golden_stats_and_preserves_buffs() {
    let mut t = team(&[
        unit("TB_BaconShop_HERO_41_Buddy", 1, 0),
        unit("BG19_010", 10, 9),
    ]);
    t.b[1].base = (3, 2, 0);
    t.b[1].premium = (8, 5);
    let mut r = Rng::new(1);
    let mut e = Team::default();
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (15, 12));
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (4, 6))
}
#[test]
fn golden_cry_selects_only_matching_targets() {
    let mut t = team(&[
        unit("TB_BaconShop_HERO_93_Buddy_G", 2, 2),
        unit("BG19_010", 3, 2),
        unit("BG28_300", 1, 1),
        unit("", 1, 1),
    ]);
    t.battlecry(1, &mut Rng::new(1));
    assert!(t.b[1].gold && t.b[2].gold && !t.b[3].gold)
}
#[test]
fn colossus_hits_both_neighbors_and_keeps_target() {
    let mut t = team(&[unit("BG31_HERO_802pt", 1, 10)]);
    t.b[0].script.0 = Some(6);
    let mut enemy = team(&[unit("", 1, 6); 3]);
    enemy.b[1].flags = 1;
    swing(&mut t, &mut enemy, 1, &mut Rng::new(1)).unwrap();
    assert_eq!((enemy.n, enemy.b[0].id, enemy.b[0].health), (1, 2, 5))
}
#[test]
fn shield_absorption_counts_layers_but_break_only_once() {
    let mut t = team(&[unit("BG37_176_G", 1, 2), unit("BG34_Giant_644", 1, 1)]);
    t.b[0].flags = 2;
    t.b[0].layers = 1;
    let mut r = Rng::new(7);
    for (damage, attack, gem) in [(5, 11, 0), (3, 17, 1)] {
        assert!(!t.damage(0, damage, Unit::default(), true, &mut r));
        assert_eq!((t.b[0].attack, t.gems.0), (attack, gem));
    }
}
#[test]
fn simultaneous_kills_ignore_allied_damage_and_dead_listeners() {
    let mut a = team(&[
        unit("BG20_HERO_100_Buddy_G", 1, 1),
        unit("BG31_HERO_811t6", 2, 2),
        unit("BG20_HERO_100_Buddy", 1, 0),
    ]);
    let mut b = team(&[unit("", 1, 0); 3]);
    for v in &mut b.b[..3] {
        v.killer = 3;
    }
    b.b[2].allied_killer = true;
    settle(&mut a, &mut b, &mut Rng::new(1)).unwrap();
    assert_eq!((a.n, a.b[0].health, a.b[1].attack), (2, 13, 8));
}
#[test]
fn reborn_attack_only_applies_to_returning_entity() {
    let mut a = team(&[unit("TB_BaconShop_HERO_22_Buddy_G", 4, 1), unit("", 2, 0)]);
    a.b[1].flags = 16;
    let mut r = Rng::new(1);
    settle(&mut a, &mut Team::default(), &mut r).unwrap();
    a.summon(2, unit("", 2, 1), true, &mut r);
    assert_eq!((a.b[1].attack, a.b[2].attack), (10, 2));
}
#[test]
fn generated_spells_respect_capacity_then_discard_newest_first() {
    let hand = [unit("", 8, 8)];
    let mut a = team(&[
        unit("BG32_336_G", 1, 1),
        unit("BG25_032_G", 1, 1),
        unit("BG34_Giant_327", 1, 1),
        unit("BG36_109", 1, 1),
        unit("", 1, 1),
    ]);
    a.b[4].tribes = 128;
    a.b[4].deity = true;
    a.slots = &[-1, -1, -1, -1, -1, -1, -1, -1, 0];
    a.hand = &hand;
    let mut r = Rng::new(1);
    a.battlecry(1, &mut r);
    assert_eq!(
        (a.generated_slots.len(), a.b[4].attack, a.b[4].health),
        (1, 12, 13)
    );
    assert!(a.discard_pair());
    assert_eq!((a.spent, a.generated_slots.len()), (1, 0));
    a.trigger(a.b[0], 1, &mut Team::default(), &mut r);
    assert_eq!(a.generated_slots.len(), 2);
    assert!(a.discard_pair());
    assert_eq!(a.consumed, 1 << 8);
}
#[test]
fn unknown_hand_does_not_invent_room_or_discard() {
    let mut a = team(&[unit("BG36_109", 1, 1)]);
    a.b[0].deity = true;
    a.hand_incomplete = true;
    a.slots = &[-1, -1];
    a.add_spells(2, &mut Rng::new(1));
    assert!(!a.discard_pair());
    assert_eq!(a.b[0].attack, 1);
}
#[test]
fn rally_generates_without_casting_and_cast_buffs_future_undead() {
    let mut a = team(&[unit("BG20_101_G", 1, 5), unit("BG34_692", 1, 1)]);
    a.b[0].tribes = UNDEAD;
    let mut r = Rng::new(1);
    swing(&mut a, &mut team(&[unit("", 1, 5)]), 1, &mut r).unwrap();
    assert_eq!((a.generated_slots.len(), a.b[0].attack), (2, 1));
    a.spell_cast(&mut Rng::new(1));
    let mut u = unit("", 1, 1);
    u.tribes = UNDEAD;
    a.summon(2, u, true, &mut r);
    assert_eq!((a.b[0].attack, a.b[2].attack), (4, 4));
}
#[test]
fn avenge_and_deathrattle_generate_separate_cards() {
    let mut a = team(&[
        unit("BG34_PreMadeChamp_031", 1, 1),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("BG25_354", 1, 2),
    ]);
    let mut r = Rng::new(1);
    settle(&mut a, &mut Team::default(), &mut r).unwrap();
    assert_eq!(a.generated_slots.len(), 1);
    a.b[0].health = 0;
    settle(&mut a, &mut Team::default(), &mut r).unwrap();
    assert_eq!(a.generated_slots.len(), 3);
    assert_eq!(a.held().len(), 3);
    a.hand_buff(4, 4, None);
    assert!(a.pull(unit("BG34_Giant_071", 1, 1), 1, &mut r));
    assert_eq!(
        (a.b[1].attack, a.b[1].health, a.b[1].tribes),
        (6, 6, ELEMENTAL)
    );
    assert!(a.discard_pair());
    assert_eq!(a.spent, 7);
}
#[test]
fn shop_pool_filters_by_tier_tribe_and_printed_keyword() {
    let mut m = minion("", 1, 3);
    m.tribes = MECH | BEAST;
    m.magnetic = true;
    m.tier = 6;
    let mut other = m.clone();
    other.magnetic = false;
    other.tier = 3;
    other.battlecry = true;
    let mut high = m.clone();
    high.tier = 7;
    let mut gold = m.clone();
    gold.golden = true;
    let pools = compile_pools(&[m, other, high, gold]);
    assert_eq!(pools[Pool::Magnetic as usize].len(), 1);
    assert_eq!(pools[Pool::Cry as usize][0].tier, 3);
    assert_eq!(pools[Pool::Beast as usize].len(), 2);
    let mut t = team(&[unit("BG34_319", 1, 3)]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    let mut r = Rng::new(2);
    let mut enemy = team(&[unit("", 1, 9)]);
    t.battlecry(1, &mut r);
    swing(&mut t, &mut enemy, 1, &mut r).unwrap();
    t.b[0].health = 0;
    settle(&mut t, &mut enemy, &mut r).unwrap();
    assert_eq!(
        t.held().iter().map(|u| u.tier).collect::<Vec<_>>(),
        [6, 6, 6]
    );
}
#[test]
fn reserves_only_return_unspent_undead_from_their_own_source() {
    let mut t = team(&[
        unit("BG31_835", 1, 2),
        unit("BG31_835_G", 2, 2),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
    ]);
    let pool = [unit("", 4, 5)];
    t.pools[Pool::Undead as usize] = &pool;
    let mut r = Rng::new(1);
    let mut e = Team::default();
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(t.held().len(), 3);
    t.add_spells(1, &mut r);
    assert!(t.discard_pair());
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.n, t.spent), (2, 5));
    t.b[1].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.n, t.spent), (2, 7));
}
#[test]
fn fleet_hand_and_board_limits_are_independent() {
    let pool = [unit("", 7, 8), unit("", 3, 5)];
    let mut a = team(&[unit("", 1, 1); 6]);
    a.pools[Pool::Pirate as usize] = &pool;
    a.trigger(
        unit("BG34_Giant_328", 1, 1),
        6,
        &mut Team::default(),
        &mut Rng::new(1),
    );
    assert_eq!((a.n, a.held().len()), (7, 4));
    assert_eq!(a.b[6].attack, a.held()[0].attack);
    let mut b = team(&[]);
    b.slots = &[-1; 10];
    b.pools[Pool::Pirate as usize] = &pool;
    b.trigger(
        unit("BG34_Giant_328_G", 1, 1),
        0,
        &mut Team::default(),
        &mut Rng::new(1),
    );
    assert_eq!((b.n, b.held().len()), (7, 0));
}
#[test]
fn rightmost_unknown_battlecry_does_not_redirect_to_cat() {
    let mut m = minion("unknown", 1, 2);
    m.battlecry = true;
    let mut a = team(&[
        unit("BG34_Giant_041", 2, 4),
        unit("BG_CFM_315", 1, 1),
        Unit::from_card(&m),
    ]);
    let mut b = team(&[unit("", 1, 6)]);
    let mut r = Rng::new(5);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.n, 3);
    a.b[2].cry = false;
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.n, 4);
}
#[test]
fn gem_cry_uses_brann_and_excludes_caster() {
    let mut a = team(&[unit("BG37_Giant_812_G", 1, 1), unit("BG_LOE_077", 1, 1)]);
    a.gems = (2, 1);
    a.battlecry(1, &mut Rng::new(1));
    assert_eq!((a.b[0].attack, a.b[1].attack, a.b[1].health), (1, 25, 17));
}
#[test]
fn defender_receives_spells_even_when_shield_prevents_damage() {
    let mut b = team(&[unit("BG37_006_G", 1, 1)]);
    b.b[0].flags = 2;
    swing(&mut team(&[unit("", 8, 1)]), &mut b, 1, &mut Rng::new(1)).unwrap();
    assert_eq!((b.generated_slots.len(), b.b[0].health), (2, 1));
}
#[test]
fn golem_attacks_original_target_before_owner_and_cannot_hit_reborn() {
    let mut a = team(&[unit("BG36_333", 4, 7)]);
    let mut b = team(&[unit("", 2, 4), unit("", 3, 8)]);
    b.b[0].flags = 17;
    swing(&mut a, &mut b, 1, &mut Rng::new(7)).unwrap();
    assert_eq!((a.n, a.b[0].health, a.b[1].health), (2, 7, 5));
    assert!(a.b[1].attacked);
    assert_eq!((b.n, b.b[0].health, b.b[1].health), (2, 1, 8));
}
#[test]
fn golden_golem_breaks_shield_then_owner_hits_and_full_board_skips_token() {
    let mut a = team(&[unit("BG36_333_G", 3, 5)]);
    let mut b = team(&[unit("", 2, 8)]);
    b.b[0].flags = 2;
    let mut r = Rng::new(1);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(
        (a.b[1].attack, a.b[1].health, a.b[0].health, b.b[0].health),
        (6, 8, 3, 5)
    );
    let mut full = team(&[unit("BG36_333", 3, 5); 7]);
    swing(&mut full, &mut b, 1, &mut r).unwrap();
    assert_eq!((full.n, full.b[0].health, b.b[0].health), (7, 3, 2));
}
#[test]
fn generated_oozes_scale_on_discard_and_do_not_share_mutations() {
    let mut a = team(&[unit("BG37_514_G", 1, 1)]);
    let mut r = Rng::new(1);
    a.battlecry(1, &mut r);
    assert!(a.discard_pair());
    assert_eq!((a.b[0].attack, a.b[0].health), (7, 4));
    a.trigger(a.b[0], 1, &mut Team::default(), &mut r);
    assert!(a.discard_pair());
    assert_eq!((a.b[0].attack, a.b[0].health), (21, 11));
}
#[test]
fn chest_only_enters_hand_once_until_discarded() {
    let mut a = team(&[unit("BG37_Giant_230_G", 1, 3), unit("BG34_Giant_327", 1, 2)]);
    a.b[0].tribes = 128;
    a.slots = &[-1, -2];
    let mut r = Rng::new(2);
    a.battlecry(1, &mut r);
    assert_eq!(a.b[0].attack, 1);
    assert!(a.discard_pair());
    a.battlecry(1, &mut r);
    a.trigger(a.b[0], 1, &mut Team::default(), &mut r);
    assert_eq!(a.generated_slots, [-6]);
    assert_eq!((a.b[0].attack, a.b[0].health), (3, 6));
}
#[test]
fn fish_in_hand_and_amalgam_buddy_listen_to_real_gains() {
    let hand = [unit("BG34_Giant_801_G", 1, 1)];
    let mut a = team(&[
        unit("TB_BaconShop_HP_033t", 2, 2),
        unit("TB_BaconShop_HERO_33_Buddy_G", 1, 1),
    ]);
    a.b[0].tribes = ALL;
    a.hand = &hand;
    a.gain(0, 0, 0);
    a.gain(0, 2, 4);
    assert_eq!((a.b[1].attack, a.b[1].health), (5, 9));
    assert_eq!((a.held()[0].attack, a.held()[0].health), (7, 5));
    a.spent = 1;
    a.gain(0, 2, 4);
    assert_eq!(a.held()[0].attack, 7);
    assert_eq!(hand[0].attack, 1);
}
#[test]
fn quest_rewards_do_not_repeat_after_losing_shield_or_board_space() {
    let mut a = team(&[
        unit("BG35_814", 4, 1),
        unit("BG37_400", 1, 1),
        unit("", 1, 1),
        unit("", 1, 1),
        unit("", 1, 1),
        unit("", 1, 1),
    ]);
    let mut r = Rng::new(1);
    a.summon(6, unit("", 1, 1), true, &mut r);
    assert_eq!((a.b[0].attack, a.b[0].flags, a.b[6].health), (6, 2, 2));
    a.damage(0, 2, Unit::default(), true, &mut r);
    a.b[6].health = 0;
    settle(&mut a, &mut Team::default(), &mut r).unwrap();
    a.summon(6, unit("", 1, 1), true, &mut r);
    a.gain(0, 1, 0);
    assert_eq!((a.b[0].attack, a.b[0].flags, a.b[6].health), (7, 0, 1));
}
#[test]
fn mantid_counts_unique_tribes_and_golden_rally_repeats() {
    let mut a = team(&[
        unit("BG22_402", 1, 1),
        unit("BG34_320_G", 1, 1),
        unit("", 1, 1),
        unit("", 1, 1),
    ]);
    a.b[1].tribes = ALL;
    a.b[2].tribes = BEAST;
    a.b[3].tribes = BEAST;
    let mut b = team(&[unit("", 1, 99)]);
    let mut r = Rng::new(2);
    a.start(1, &mut b, &mut r);
    assert_eq!((a.b[0].attack, a.b[0].flags.count_ones()), (11, 2));
    a.b[1].script = (Some(20), Some(20));
    a.b[1].growth_step = 10;
    swing(&mut a, &mut b, 2, &mut r).unwrap();
    assert_eq!(a.b[1].attack, 51);
    assert_eq!(a.b[2].attack + a.b[3].attack, 52);
}
#[test]
fn triple_reward_requires_attacking_kill_and_is_once_per_combat() {
    let mut a = team(&[unit("BG34_Giant_208_G", 4, 8)]);
    let mut b = team(&[unit("", 1, 2); 3]);
    let mut r = Rng::new(1);
    swing(&mut b, &mut a, 1, &mut r).unwrap();
    assert!(a.generated_slots.is_empty());
    for _ in 0..2 {
        swing(&mut a, &mut b, 1, &mut r).unwrap();
    }
    assert_eq!(a.generated_slots.len(), 2);
}
#[test]
fn damage_stats_separate_capped_wins_losses_and_ties_across_workers() {
    let side = |tiers: &[i32]| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
        health: 20,
        tier: 5,
        minions: tiers
            .iter()
            .map(|&tier| {
                let mut m = minion("", 1, 1);
                m.tier = tier;
                m
            })
            .collect(),
    };
    let run_case = |left: &[i32], right: &[i32], cap| {
        run(Request {
            ours: side(left),
            theirs: side(right),
            iterations: 513,
            seed: 42,
            cap,
        })
    };
    let win = run_case(&[6, 5, 3], &[], Some(15));
    assert_eq!(
        (
            win.dealt.total,
            win.dealt.min,
            win.dealt.max,
            win.taken.total
        ),
        (15 * 513, 15, 15, 0)
    );
    let loss = run_case(&[], &[6, 5, 3], Some(0));
    assert_eq!(
        (
            loss.taken.total,
            loss.taken.min,
            loss.taken.max,
            loss.dealt.total
        ),
        (19 * 513, 19, 19, 0)
    );
    let tie = run_case(&[2], &[2], None);
    assert_eq!((tie.ties, tie.taken.total, tie.dealt.total), (513, 0, 0));
    let mut acc = ResultData::default();
    acc.merge(win);
    acc.merge(tie);
    acc.merge(loss);
    assert_eq!(
        (acc.dealt.min, acc.taken.min, acc.wins, acc.losses),
        (15, 19, 513, 513)
    );
}
#[test]
fn surviving_side_does_not_fire_its_opening_shot_again() {
    let side = |id: &str, continuing| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
        health: 20,
        tier: 5,
        minions: vec![minion(id, 4, 4)],
    };
    let play = |a, b| {
        run(Request {
            ours: side("BG34_Giant_580", a),
            theirs: side("", b),
            iterations: 128,
            seed: 7,
            cap: None,
        })
    };
    assert_eq!(play(true, false).ties, 128);
    assert_eq!(play(false, true).wins, 128);
}
#[test]
fn crypt_progress_uses_remaining_reward_once_and_applies_to_later_summons() {
    let mut r = Rng::new(12);
    let mut a = team(&[
        unit("BG37_042_G", 1, 3),
        unit("", 2, 3),
        unit("", 1, 0),
        unit("", 1, 0),
    ]);
    let mut b = team(&[unit("", 1, 3)]);
    a.b[0].script = (Some(1), Some(17));
    a.b[1].tribes = UNDEAD;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.undead, a.b[1].attack), (17, 19));
    let mut u = unit("", 3, 3);
    u.tribes = UNDEAD;
    a.summon(2, u, true, &mut r);
    assert_eq!(a.b[2].attack, 20);
    a.b[2].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.undead, 17);
}
#[test]
fn magnet_quest_counts_last_layer_only_and_skips_completed() {
    let mut r = Rng::new(1);
    let mut a = team(&[unit("BG37_180_G", 1, 9), unit("BG37_180", 1, 9)]);
    let cards = [unit("", 2, 2)];
    a.pools[Pool::Magnetic as usize] = &cards;
    a.b[0].script.0 = Some(1);
    a.b[1].script.0 = Some(0);
    a.b[0].flags = 2;
    a.b[0].layers = 1;
    a.damage(0, 3, Unit::default(), true, &mut r);
    assert!(a.held().is_empty());
    a.damage(0, 3, Unit::default(), true, &mut r);
    assert_eq!(a.held().len(), 4);
}
#[test]
fn imp_counts_blocked_attacks_and_returns_golden_demons() {
    let mut r = Rng::new(1);
    let mut a = team(&[unit("", 1, 20)]);
    let mut b = team(&[unit("BG37_008_G", 1, 20)]);
    let pool = [unit("", 3, 4)];
    b.pools[Pool::Demon as usize] = &pool;
    b.b[0].flags = 2;
    b.b[0].script.0 = Some(1);
    for _ in 0..2 {
        swing(&mut a, &mut b, 1, &mut r).unwrap();
    }
    assert_eq!(b.held().len(), 2);
    assert!(b
        .held()
        .iter()
        .all(|v| v.gold && v.attack == 6 && v.health == 8));
}
#[test]
fn damage_quest_counts_resilience_and_retaliation_but_not_shield() {
    let mut r = Rng::new(1);
    let mut a = team(&[unit("BG37_324", 5, 20)]);
    let mut b = team(&[unit("", 1, 20)]);
    let mut high = minion("", 1, 1);
    high.tier = 7;
    high.tribes = BEAST;
    let pools = compile_pools(&[high]);
    assert!(pools[Pool::Beast as usize].is_empty());
    a.pools = pools.each_ref().map(Vec::as_slice);
    a.b[0].script.0 = Some(8);
    b.b[0].flags = 2 | Keyword::Resilient as u32;
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.b[0].script.0, Some(8));
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.b[0].script.0, Some(5));
    swing(&mut b, &mut a, 1, &mut r).unwrap();
    assert_eq!(a.held()[0].tier, 7);
}
#[test]
fn hand_rewards_and_recruit_use_live_stats() {
    let mut r = Rng::new(1);
    let hand = [unit("", 2, 3)];
    let mut a = team(&[
        unit("BG37_326_G", 1, 0),
        unit("BGDUO_111", 1, 0),
        unit("BG37_864", 1, 4),
    ]);
    a.hand = &hand;
    a.b[2].script = (Some(9), Some(8));
    let mut b = team(&[unit("", 1, 10)]);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.generated_slots.len(), 5);
    a.battlecry(3, &mut r);
    assert_eq!((a.held()[0].attack, a.held()[0].health), (11, 11));
}
#[test]
fn golden_rally_uses_live_growth_step() {
    let mut r = Rng::new(1);
    let mut m = minion("BG34_320_G", 1, 9);
    m.tribes = BEAST;
    m.growth_step = Some(8);
    m.script1 = Some(24);
    m.script2 = Some(24);
    let mut a = team(&[Unit::from_card(&m)]);
    let mut b = team(&[unit("", 1, 100)]);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(a.b[0].attack, 57);
}
#[test]
fn blood_gems_relay_per_gem_and_stop_cycles() {
    let mut t = team(&[
        unit("BG28_583_G", 1, 1),
        unit("BG28_583", 1, 1),
        unit("", 1, 0),
    ]);
    t.gems = (1, 2);
    t.play_gems(2, |v| v.id == 1);
    assert_eq!((t.b[0].attack, t.b[1].attack, t.b[2].attack), (13, 9, 1));
    let mut single = team(&[unit("BG28_583", 1, 1)]);
    single.play_gems(1, |_| true);
    assert_eq!(single.b[0].attack, 2);
}
#[test]
fn beast_growth_counts_only_successful_beasts_and_separates_listeners() {
    let mut t = team(&[
        unit("BG35_602", 2, 3),
        unit("BG34_PreMadeChamp_004_G", 2, 2),
    ]);
    let mut r = Rng::new(5);
    t.b[0].script = (Some(1), Some(3));
    t.b[1].script = (Some(10), Some(8));
    let mut v = unit("", 1, 1);
    t.summon(2, v, true, &mut r);
    assert_eq!(t.b[2].attack, 1);
    v.tribes = BEAST;
    t.summon(3, v, true, &mut r);
    t.summon(4, v, true, &mut r);
    assert_eq!((t.b[3].attack, t.b[3].health, t.b[4].attack), (14, 9, 15));
    t.summon(5, v, true, &mut r);
    t.summon(6, v, true, &mut r);
    assert!(!t.summon(7, v, true, &mut r));
    assert_eq!(t.b[0].script, (Some(1), Some(7)));
}
#[test]
fn titan_keeper_hears_hand_and_board_but_not_self_or_spent() {
    let held = [unit("BG34_Giant_801", 1, 1)];
    let mut t = team(&[unit("TB_BaconShop_HERO_39_Buddy_G", 1, 2), unit("", 1, 1)]);
    t.hand = &held;
    t.b[1].tribes = 8;
    t.gain(1, 1, 4);
    assert_eq!(t.b[0].health, 14);
    t.hand_buff(3, 5, None);
    assert_eq!(t.b[0].health, 24);
    t.spent = 1;
    t.gain(1, 1, 0);
    t.gain(0, 0, 2);
    assert_eq!(t.b[0].health, 26);
    assert_eq!(held[0].health, 1);
}
#[test]
fn scribe_rebirth_and_hand_pull_get_death_bonus_once() {
    let held = [unit("BGDUO31_208", 1, 2)];
    let mut t = team(&[unit("BGDUO31_208", 2, 3), unit("BGDUO31_208_G", 10, 10)]);
    t.hand = &held;
    let mut enemy = team(&[unit("", 1, 1)]);
    let mut r = Rng::new(1);
    t.b[0].flags = 16;
    t.b[0].health = 0;
    settle(&mut t, &mut enemy, &mut r).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[1].attack), (6, 5, 18));
    assert_eq!(t.held()[0].attack, 5);
    assert!(t.pull(Unit::default(), 2, &mut r));
    assert_eq!((t.b[2].attack, t.b[2].health), (5, 6));
    t.b[0].health = 0;
    settle(&mut t, &mut enemy, &mut r).unwrap();
    assert_eq!(
        (t.b[0].attack, t.b[1].attack, t.held()[0].attack),
        (26, 9, 5)
    );
}
#[test]
fn mission_counts_taken_damage_after_shields_and_resilience_only() {
    let mut t = team(&[unit("BG37_863_G", 1, 30)]);
    let mut r = Rng::new(1);
    t.b[0].flags = 2 | Keyword::Resilient as u32;
    t.b[0].script.0 = Some(6);
    for _ in 0..2 {
        t.damage(0, 9, Unit::default(), true, &mut r);
    }
    assert_eq!(t.b[0].script.0, Some(1));
    assert!(t.generated_slots.is_empty());
    for _ in 0..2 {
        t.damage(0, 1, Unit::default(), false, &mut r);
    }
    assert_eq!(t.generated_slots.len(), 2);
}
#[test]
fn second_kill_ignores_self_kills_and_copies_original_only_once() {
    let mut t = team(&[
        unit("BG34_Giant_593", 1, 1),
        unit("TB_BaconShop_HERO_45_Buddy_G", 1, 1),
    ]);
    let mut r = Rng::new(1);
    let mut e = team(&[
        unit("", 2, 1),
        unit("", 3, 1),
        unit("", 4, 5),
        unit("", 6, 2),
    ]);
    for u in &mut e.b[..4] {
        u.killer = 1;
        u.health = 0;
        u.attack = 50;
        u.flags = 2;
        u.attacked = true;
    }
    e.b[1].allied_killer = true;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!(t.held().len(), 3);
    assert!(t
        .held()
        .iter()
        .all(|u| (u.attack, u.health, u.flags, u.attacked) == (4, 5, 0, false)));
}
#[test]
fn duo_deity_triggers_on_battlecry_rally_and_death() {
    let mut t = team(&[unit("BGDUO_701_G", 2, 2), unit("", 1, 1), unit("", 1, 1)]);
    t.b[1].deity = true;
    let mut e = team(&[unit("", 5, 20)]);
    let mut r = Rng::new(5);
    assert!(t.b[0].cry && t.b[0].rally && t.b[0].dr);
    t.battlecry(1, &mut r);
    assert_eq!(t.b[1].attack, 9);
    swing(&mut t, &mut e, 1, &mut r).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[1].attack), (25, 25, 1));
}
#[test]
fn golden_judge_fires_twice_and_rewind_does_not_erase_events() {
    let mut a = team(&[
        unit("BG32_892_G", 1, 1),
        unit("BG26_174_G", 1, 1),
        unit("BG26_523", 1, 1),
        unit("BG34_Giant_300", 1, 1),
        unit("BG37_007", 1, 1),
        unit("", 1, 1),
    ]);
    a.b[2].script = (Some(5), Some(6));
    a.b[5].tribes = DEMON;
    a.spell_cast(&mut Rng::new(1));
    assert_eq!((a.hero_loss, a.pain_points), (0, 2));
    assert_eq!(a.b[1].health, 9);
    assert_eq!((a.b[4].attack, a.b[4].health), (3, 5));
    assert_eq!((a.b[5].attack, a.b[5].health), (13, 17));
    assert_eq!(a.b[0].health, 1);
}
#[test]
fn rewind_is_single_and_dead_listeners_do_not_protect() {
    for id in [
        "BG32_873",
        "BG34_Giant_596",
        "BG26_174",
        "BG34_Giant_300",
        "TB_BaconShop_HERO_25_Buddy",
    ] {
        let mut t = team(&[unit(id, 1, 3), unit(id, 1, 3)]);
        t.hero_loss = 2;
        t.hurt_hero(5);
        assert_eq!(t.hero_loss, 2);
        t.b[0].health = 0;
        t.b[1].health = 0;
        t.hurt_hero(3);
        assert_eq!(t.hero_loss, 5);
    }
}
#[test]
fn discover_demon_damage_uses_tier_even_with_hidden_hand() {
    let mut demon = unit("", 3, 4);
    demon.tier = 6;
    let pool = [demon];
    let mut t = team(&[
        unit("BG26_525_G", 2, 2),
        unit("TB_BaconShop_HERO_25_Buddy_G", 1, 1),
    ]);
    t.tier = 6;
    t.pools[Pool::Demon as usize] = &pool;
    t.battlecry(1, &mut Rng::new(5));
    assert_eq!(
        (t.held().len(), t.b[1].attack, t.b[1].health, t.hero_loss),
        (2, 25, 25, 0)
    );
    t.hand_incomplete = true;
    t.b[1].health = 0;
    t.battlecry(1, &mut Rng::new(5));
    assert_eq!((t.held().len(), t.hero_loss), (2, 12));
}
#[test]
fn pain_collector_gains_per_point_without_double_counting_hand_pull() {
    let hand = [unit("BG37_007_G", 5, 10)];
    let mut t = team(&[unit("BG37_007", 2, 2)]);
    t.hand = &hand;
    let mut r = Rng::new(2);
    t.hurt_hero(3);
    assert_eq!((t.b[0].attack, t.b[0].health), (5, 8));
    assert_eq!((t.held()[0].attack, t.held()[0].health), (11, 22));
    assert!(t.pull(Unit::default(), 1, &mut r));
    assert_eq!(t.b[1].health, 22);
    t.hurt_hero(1);
    assert_eq!(t.b[1].health, 26);
    assert_eq!(t.held()[0].health, 22);
    t.add_cards(1, Some(unit("BG37_007", 2, 2)), &mut r);
    assert_eq!(t.held()[1].health, 10);
}
#[test]
fn final_strike_is_capped_separately_from_hero_loss_for_both_sides() {
    let side = |minions| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        minions,
        health: 7,
        tier: 6,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
    };
    for reverse in [false, true] {
        for rewind in [false, true] {
            let mut weak = side(vec![minion("BG36_245", 1, 1), minion("BG32_892", 1, 1)]);
            if rewind {
                weak.minions.push(minion("BG26_174", 1, 1));
            }
            let strong = side(vec![minion("", 100, 1000)]);
            let (ours, theirs) = if reverse {
                (strong, weak)
            } else {
                (weak, strong)
            };
            let out = run(Request {
                ours,
                theirs,
                cap: Some(5),
                iterations: 129,
                seed: 7,
            });
            let (count, dead, damage) = if reverse {
                (out.wins, out.their_deaths, out.dealt)
            } else {
                (out.losses, out.our_deaths, out.taken)
            };
            assert_eq!(
                (count, dead, damage.total),
                (129, if rewind { 0 } else { 129 }, 645)
            );
        }
    }
}
#[test]
fn avenge_special_pools_are_isolated_and_distinguish_spells() {
    let mut protoss = minion("BG31_HERO_802pt", 6, 12);
    protoss.reward_pool = Some("protoss".into());
    protoss.tier = 5;
    protoss.tribes = MECH;
    let mut warp = minion("", 7, 6);
    warp.reward_pool = Some("minor_minion".into());
    warp.tier = 3;
    warp.tribes = MECH;
    let mut spell = minion("", 0, 0);
    spell.reward_pool = Some("minor_spell".into());
    spell.tier = 3;
    let mut major = warp.clone();
    major.tier = 5;
    let pools = compile_pools(&[protoss, warp.clone(), major, spell.clone()]);
    assert_eq!(pools[Pool::Protoss as usize].len(), 1);
    assert_eq!(pools[Pool::MinorWarp as usize].len(), 2);
    assert!(pools[Pool::Mech as usize].is_empty());
    assert!(pools[Pool::Three as usize].is_empty());
    assert!(pools[Pool::Five as usize].is_empty());
    let mut a = team(&[
        unit("BG34_Giant_598_G", 1, 1),
        unit("BG34_Giant_605", 1, 1),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 1),
    ]);
    let mut b = team(&[]);
    let mut r = Rng::new(1);
    a.pools = pools.each_ref().map(Vec::as_slice);
    a.pools[Pool::MinorWarp as usize] = &pools[Pool::MinorWarp as usize][1..];
    a.b[1].script.0 = Some(4);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.generated_slots.is_empty());
    a.b[2].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.generated_slots, [0, 1, WARP_SPELL]);
    assert!(a.held().iter().all(|v| v.kind == Colossus));
    assert_eq!(a.b[0].counter, 0);
    a.pools[Pool::MinorWarp as usize] = &pools[Pool::MinorWarp as usize][..1];
    a.draw(Pool::MinorWarp, 1, &mut r);
    assert_eq!(a.held()[2].attack, 7);
}
#[test]
fn spell_rewards_respect_limits_and_do_not_cast_their_copies() {
    let mut a = team(&[
        unit("BG28_HERO_800_Buddy_G", 1, 1),
        unit("BG34_PreMadeChamp_200", 1, 1),
        unit("BG31_HERO_801_Buddy", 1, 1),
        unit("BG32_892", 1, 1),
    ]);
    let mut r = Rng::new(5);
    a.b[2].script.0 = Some(1);
    for expected in [4, 5, 7, 7, 8] {
        a.spell_cast(&mut r);
        assert_eq!(a.generated_slots.len(), expected);
    }
    assert_eq!(a.hero_loss, 5);
    assert!(a.held().is_empty());
}
#[test]
fn targeted_roar_repeats_on_dual_tribe_and_skips_spent_hand() {
    let mut a = team(&[
        unit("BG31_300_G", 1, 1),
        unit("BG35_883_G", 1, 1),
        unit("BG35_883", 1, 1),
        unit("BG36_704", 1, 1),
        unit("", 1, 1),
    ]);
    let mut r = Rng::new(2);
    a.b[0].tribes = DRAGON;
    a.b[0].dragon_only = true; // Previous printing.
    a.b[3].tribes = 8;
    a.b[4].tribes = DRAGON | 8;
    let mut fish = unit("", 1, 1);
    fish.tribes = 8;
    let hand = [fish, fish];
    a.hand = &hand;
    a.spent = 2;
    a.battlecry(1, &mut r);
    assert_eq!((a.b[3].attack, a.b[4].health), (19, 25));
    assert_eq!((a.held()[0].attack, a.held()[1].attack), (19, 1));
    a.b[4].tribes = 8;
    a.battlecry(1, &mut r);
    assert_eq!(a.b[3].attack, 19);
}
#[test]
fn tea_is_untargeted_and_does_not_recurse_through_spell_repeater() {
    let mut a = team(&[
        unit("BG31_300", 1, 1),
        unit("BG36_640_G", 1, 1),
        unit("BG35_883", 1, 1),
        unit("BG32_892", 1, 1),
    ]);
    a.b[0].dragon_only = true;
    a.b[1].tribes = ALL;
    a.spells = (1, 2);
    a.battlecry(1, &mut Rng::new(7));
    assert_eq!(a.hero_loss, 6);
    assert_eq!((a.b[1].attack, a.b[1].health), (23, 27));
}
#[test]
fn useful_card_deathrattle_only_adds_available_slots() {
    let mut a = team(&[unit("BG32_HERO_002_Buddy_G", 1, 0), unit("BG32_892", 1, 1)]);
    a.slots = &[-1; 9];
    settle(&mut a, &mut team(&[]), &mut Rng::new(3)).unwrap();
    assert_eq!(a.generated_slots, [UNKNOWN_REWARD]);
    assert_eq!(a.hero_loss, 0);
}
#[test]
fn keyword_battlecries_deduplicate_flags_and_apply_each_gem() {
    let mut r = Rng::new(7);
    let mut a = team(&[
        unit("BG31_148_G", 1, 1),
        unit("BG37_035", 1, 1),
        unit("BG26_159_G", 1, 1),
    ]);
    a.b[0].flags = 1 | 2;
    a.b[1].cry = true; // Legacy client printed this as a battlecry.
    a.b[1].flags = 1 | 4;
    a.b[2].flags = 8 | 256 | 1024;
    a.b[2].tribes = 256;
    a.battlecry(1, &mut r);
    assert_eq!((a.b[0].attack, a.b[1].attack, a.b[2].health), (1, 25, 17));
    a.battlecry(3, &mut r);
    a.battlecry(2, &mut r);
    assert_eq!((a.b[2].attack, a.b[2].health), (33, 41));
}
#[test]
fn bubble_grants_distinct_keywords_and_stops_when_full() {
    let mut a = team(&[unit("BG31_149_G", 1, 2)]);
    let mut r = Rng::new(10);
    a.b[0].flags = 8;
    a.battlecry(1, &mut r);
    assert_eq!(a.b[0].flags.count_ones(), 3);
    for _ in 0..5 {
        a.battlecry(1, &mut r);
    }
    assert_eq!(a.b[0].flags, 1 | 2 | 8 | 16 | 32 | 512);
}
#[test]
fn targeted_battlecries_use_snapshot_and_only_upgrade_buddies() {
    let mut a = team(&[unit("BG26_814_G", 1, 1), unit("BGDUO_119", 1, 1)]);
    a.b[0].tribes = 128;
    a.b[1].tribes = 128;
    a.b[0].script = (Some(99), Some(18));
    a.b[1].script = (Some(6), Some(8));
    let mut r = Rng::new(4);
    a.battlecry(1, &mut r);
    assert_eq!(a.b[1].attack, 1);
    a.battlecry(2, &mut r);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[1].health), (7, 9, 37));
    let mut b = team(&[
        unit("BG25_HERO_105_Buddy_G", 1, 1),
        unit("TB_BaconShop_HERO_39_Buddy", 3, 4),
        unit("BG31_HERO_003_Buddy", 1, 4),
        unit("", 1, 2),
    ]);
    b.battlecry(1, &mut r);
    assert_eq!((b.b[1].attack, b.b[2].health, b.b[3].gold), (6, 8, false));
}
#[test]
fn discovery_respects_tribes_tier_and_required_other_murloc() {
    let mut fish = minion("", 2, 2);
    fish.tribes = 8;
    let mut beast = minion("", 3, 4);
    beast.tribes = BEAST;
    let mut high = fish.clone();
    high.tier = 5;
    let mut seven = fish.clone();
    seven.tier = 7;
    let pools = compile_pools(&[fish, beast, high, seven]);
    let mut r = Rng::new(3);
    let mut a = team(&[
        unit("BGS_020_G", 1, 2),
        unit("BG23_016", 1, 1),
        unit("TB_BaconShop_HERO_28_Buddy", 1, 1),
    ]);
    a.pools = pools.each_ref().map(Vec::as_slice);
    a.b[0].tribes = 8;
    a.battlecry(1, &mut r);
    assert!(a.held().is_empty());
    a.battlecry(2, &mut r);
    assert!(a.held()[0].is(BEAST));
    a.b[1].tribes = 8;
    a.battlecry(1, &mut r);
    a.battlecry(3, &mut r);
    a.tier = 6;
    a.battlecry(3, &mut r);
    assert_eq!(
        a.held().iter().map(|u| u.tier).collect::<Vec<_>>(),
        [2, 2, 2, 5, 7]
    );
    assert!(a.held()[1..3].iter().all(|u| u.is(8)));
}
#[test]
fn undead_sacrifice_keeps_rattle_and_excludes_friendly_kill_reward() {
    let mut r = Rng::new(2);
    let mut a = team(&[unit("BG28_303_G", 1, 1), unit("BG28_300", 2, 3)]);
    let mut b = team(&[unit("BG31_HERO_811t6", 1, 4)]);
    a.b[1].tribes = UNDEAD;
    a.b[1].buff(40, 55);
    a.b[1].flags = 2;
    a.battlecry(1, &mut r);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, b.b[0].attack, a.held().len()), (3, 1, 2));
    assert!(a
        .held()
        .iter()
        .all(|u| (u.attack, u.health, u.flags, u.dr) == (2, 3, 0, true)));
    let mut u = minion("", 4, 5);
    u.tribes = UNDEAD;
    let pools = compile_pools(&[u]);
    let mut t = team(&[unit("BG32_340_G", 1, 1), unit("", 1, 1)]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.b[0].tribes = UNDEAD;
    t.battlecry(1, &mut r);
    assert!(t.held().is_empty());
    t.b[1].tribes = UNDEAD;
    t.battlecry(1, &mut r);
    assert_eq!((t.b[1].health, t.held().len()), (0, 2));
}
#[test]
fn spell_discoveries_add_cards_without_casting() {
    let mut a = team(&[
        unit("BG28_550", 1, 1),
        unit("BG31_HERO_003_Buddy_G", 1, 1),
        unit("BG32_892", 1, 1),
    ]);
    let mut r = Rng::new(1);
    a.battlecry(1, &mut r);
    a.battlecry(2, &mut r);
    assert_eq!(a.generated_slots, [-1, -1, -1]);
    assert_eq!(a.hero_loss, 0);
}
#[test]
fn sand_mirage_uses_partner_max_health_and_preserves_entity() {
    let mut r = Rng::new(7);
    let mut a = team(&[unit("BGDUO_125_G", 1, 2), unit("BGDUO_125", 1, 2)]);
    let mut b = team(&[unit("", 900, 900)]);
    a.start(1, &mut b, &mut r);
    assert_eq!(a.b[0].kind, SandMirage);
    let mut ally = unit("BG28_300", 4, 7);
    ally.buff(2, 3);
    ally.flags = 2;
    let board = [unit("", 100, 9), ally];
    a.partner = &board;
    a.start(1, &mut b, &mut r);
    a.start(2, &mut b, &mut r);
    assert_eq!(
        (a.b[0].attack, a.b[0].health, a.b[0].flags, a.b[0].id),
        (10, 17, 2, 1)
    );
    assert_eq!((a.b[1].attack, a.b[1].health, a.b[1].id), (6, 10, 2));
    assert!(a.b[0].dr && a.b[0].gold && !a.b[1].gold);
}
#[test]
fn nzoth_ignores_same_wave_and_gods_and_can_sleep_again() {
    let mut r = Rng::new(2);
    let mut god = unit("BGFYM_009", 4, 14);
    god.flags = 1;
    god.tribes = ABERRATION;
    god.deity = true;
    god.health = 0;
    let mut v = unit("", 2, 1);
    v.tribes = ABERRATION;
    let mut same = v;
    same.health = 0;
    let mut deity = v;
    deity.deity = true;
    let mut a = team(&[god, same, deity, v, v, v]);
    let mut b = team(&[]);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.sleeping[0].2, 3);
    for i in 0..3 {
        a.b[i].health = 0;
    }
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, a.sleeping[0].2), (1, 1));
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.sleeping.is_empty());
    assert_eq!((a.n, a.b[0].health, a.b[0].flags), (1, 14, 1));
    a.trigger(a.b[0], 1, &mut b, &mut r);
    assert!(a.sleeping.is_empty());
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.sleeping[0].2, 3);
}
#[test]
fn sleeping_god_waits_for_space_and_reborn_does_not_keep_reborn_flag() {
    let mut board = [unit("", 1, 1); 7];
    let mut b = team(&[]);
    let mut r = Rng::new(3);
    let mut v = unit("BGFYM_009", 3, 5);
    v.flags = 16;
    v.health = 0;
    board[0] = v;
    let mut a = team(&board);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 7);
    a.sleeping[0].2 = 0;
    a.available_space(&mut r);
    assert_eq!(a.sleeping.len(), 1);
    a.b[6].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 7);
    assert!(a.sleeping.is_empty());
    assert!(a.live().iter().all(|u| u.flags & 16 == 0));
}
#[test]
fn gem_copies_respect_source_hand_limit_and_do_not_recurse() {
    let mut a = team(&[
        unit("BG20_HERO_103_Buddy_G", 2, 5),
        unit("BG20_100", 1, 2),
        unit("BG37_326", 1, 0),
        unit("BG20_101", 1, 4),
    ]);
    let mut b = team(&[unit("", 1, 12)]);
    let mut r = Rng::new(1);
    a.battlecry(2, &mut r);
    assert_eq!(a.generated_slots.len(), 6);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.generated_slots.len(), 8);
    swing(&mut a, &mut b, 4, &mut r).unwrap();
    assert_eq!(a.generated_slots.len(), 10);
    for id in ["BG35_432", "BG37_Giant_816", "BGDUO_111"] {
        let mut t = team(&[unit("BG20_HERO_103_Buddy", 1, 1), unit(id, 1, 0)]);
        settle(&mut t, &mut b, &mut r).unwrap();
        assert_eq!(t.generated_slots.len(), 2);
    }
}
#[test]
fn warp_boar_uses_remaining_count_and_only_friendly_namesakes() {
    let mut beast = unit("", 3, 4);
    beast.tribes = BEAST;
    let pool = [beast];
    let mut a = team(&[
        unit("BG34_Giant_201_G", 1, 2),
        unit("BG34_Giant_201", 1, 0),
        unit("", 1, 0),
        unit("BG34_Giant_201", 1, 2),
    ]);
    a.pools[Pool::Beast as usize] = &pool;
    a.b[0].script.0 = Some(2);
    let mut b = team(&[unit("BG34_Giant_201", 1, 0)]);
    let mut r = Rng::new(1);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.held().is_empty());
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.b[0].script.0, Some(3));
    assert_eq!(a.held().len(), 2);
    assert!(a.held().iter().all(|v| v.gold && v.attack == 6));
}
#[test]
fn saved_minion_survives_json_and_rattle_copy() {
    let side: Side=serde_json::from_str(r#"{"Health":30,"Tier":5,"Minions":[{"Card":"BG37_Giant_825_G","Health":5,"Attack":3,"Tier":4,"Keywords":0,"Golden":true,"Silenced":false,"Tribes":0,"Deity":false,"StoredMinion":{"Card":"BG34_633","Health":21,"Attack":17,"Tier":3,"Keywords":2,"Golden":false,"Silenced":false,"Tribes":8,"Deity":false}}]}"#).unwrap();
    let opening = Opening::from_side(&side);
    let mut a = team(&[unit("", 1, 1)]);
    a.stored = opening.stored;
    a.copy_rattles(0, opening.board[0], 1);
    let mut rng = Rng::new(2);
    assert_eq!(a.trigger(a.b[0], 1, &mut team(&[]), &mut rng), 2);
    for u in &a.b[1..3] {
        assert_eq!((u.attack, u.health, u.flags, u.dr), (17, 21, 2, true));
    }
    assert_ne!(a.b[1].id, a.b[2].id);
    assert_eq!(
        a.trigger(unit("BG37_Giant_825", 1, 1), 0, &mut team(&[]), &mut rng),
        0
    );
}
#[test]
fn quests_count_only_real_additions() {
    let mut a = team(&[
        unit("BG37_886", 1, 1),
        unit("BG37_516", 1, 1),
        unit("BG37_Giant_811", 1, 1),
    ]);
    a.b[0].script.0 = Some(2);
    a.b[1].script.0 = Some(1);
    a.b[2].script.0 = Some(1);
    a.grant(1, 2);
    a.grant(1, 2);
    assert!(a.held().is_empty());
    a.gems_on(1, 1, 0);
    a.gems_on(0, 1, 0);
    assert_eq!(a.b[1].flags, 514);
    assert_eq!(a.b[0].flags, 0);
    assert_eq!(a.held().len(), 1);
    assert_eq!(a.held()[0].tier, 6);
    assert_eq!(a.spells, (5, 5));
    let mut b = team(&[unit("BG37_516", 1, 1)]);
    b.slots = &[-1; 10];
    b.b[0].script.0 = Some(1);
    b.add_spells(2, &mut Rng::new(1));
    assert_eq!(b.b[0].script.0, Some(1));
}
#[test]
fn damage_threshold_uses_remaining_then_base() {
    let mut a = team(&[unit("BG36_763", 1, 1), unit("BG36_763_G", 1, 1)]);
    let mut rng = Rng::new(1);
    a.b[1].script = (Some(1), Some(30));
    a.damage_reward(0, 29, &mut rng);
    assert!(a.generated_slots.is_empty());
    a.damage_reward(0, 1, &mut rng);
    a.damage_reward(1, 1, &mut rng);
    a.damage_reward(1, 30, &mut rng);
    assert_eq!(a.generated_slots.len(), 3);
}
#[test]
fn discarded_copies_are_limited_and_do_not_reapply_growth() {
    let mut a = team(&[unit("BG37_Giant_529", 2, 2)]);
    let mut rng = Rng::new(1);
    a.add_cards(1, Some(unit("BG37_Giant_523", 1, 1)), &mut rng);
    a.add_spells(1, &mut rng);
    assert!(a.discard_pair());
    assert_eq!(a.held()[1].attack, 9);
    let duke = a.held()[1];
    a.summon(1, duke, true, &mut rng);
    assert_eq!(a.b[1].attack, 9);
    assert!(a.discard_pair());
    assert_eq!(a.generated_slots.len(), 1);
    assert!(!a.discard_pair());
    assert_eq!(a.b[1].attack, 17);
}
#[test]
fn golden_junker_filters_non_magnetic_and_keeps_one_target() {
    let mut part = minion("BG26_146", 2, 3);
    part.tribes = MECH;
    part.magnetic = true;
    let mut other = minion("BG_TTN_401", 99, 99);
    other.tribes = MECH;
    let pools = compile_pools(&[other, part]);
    let mech = Unit { tribes: MECH, ..unit("", 1, 1) };
    for seed in 1..32 {
        let mut t = team(&[unit("BG29_503_G", 6, 8), mech, mech]);
        t.pools = pools.each_ref().map(Vec::as_slice);
        t.battlecry(1, &mut Rng::new(seed));
        let mut stats = [(t.b[1].attack, t.b[1].health), (t.b[2].attack, t.b[2].health)];
        stats.sort();
        assert_eq!(stats, [(1, 1), (5, 7)]);
        assert_eq!(t.missing_pools, 0);
    }
}

#[test]
fn magnetic_repeat_uses_strongest_live_source_and_not_silenced_copies() {
    let mech = Unit { tribes: MECH, ..unit("", 1, 1) };
    let mut muted = minion("BG34_177_G", 2, 2);
    muted.silenced = true;
    let mut t = team(&[mech, unit("BG34_177", 1, 1), unit("BG34_177_G", 2, 2), Unit::from_card(&muted)]);
    t.magnetize(0, mech, true);
    assert_eq!(t.b[0].magnetic_text.absorbed, 3);
    t.b[2].health = 0;
    t.magnetize(0, mech, true);
    assert_eq!(t.b[0].magnetic_text.absorbed, 5);
    t.b[1].health = 0;
    t.magnetize(0, mech, true);
    assert_eq!((t.b[0].attack, t.b[0].health), (7, 7));
}

#[test]
fn historical_mummy_body_keeps_component_and_does_not_reapply_logged_stats() {
    let mut m = modified("BG30_850", &[("BG25_HERO_100pt", 99578)]);
    m.tier = 0;
    let u = Unit::from_card(&m);
    assert_eq!((u.attack, u.health, u.tier, u.base), (2, 9, 2, (7, 2, 0)));
    assert_eq!(construct_tier("BG30_850", 99527), 6);
    assert_eq!(construct_tier("BG30_850", 113913), 0);
    let mut t = team(&[u, unit("", 3, 3)]);
    t.battlecry(1, &mut Rng::new(1));
    assert_eq!(t.n, 3);
    assert_eq!((t.b[1].attack, t.b[1].health), (1, 1));
    assert_eq!((t.b[2].attack, t.b[2].health), (4, 4));
}

#[test]
fn cunning_tracks_both_layers_after_inheritance_without_repeating_summons() {
    let mut prepared = vec![];
    let m = modified("BG37_321", &[("BG28_300", 0)]);
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut watcher = unit("", 1, 1);
    watcher.install_gift(Gift::Deaths, false);
    let mut t = team(&[watcher, unit("", 2, 2)]);
    t.prepared = &prepared;
    t.copy_rattles(1, u, 1);
    t.trigger(t.b[1], 2, &mut team(&[]), &mut Rng::new(1));
    assert_eq!(t.gift_events[1], 2);
    assert_eq!((t.b[0].attack, t.b[0].health, t.n), (5, 5, 4));
}

#[test]
fn golden_mummy_component_summons_one_golden_skeleton() {
    let mut mummy = creation("BG28_300", 113913);
    mummy.upgrade();
    let mut t = team(&[mummy]);
    t.battlecry(1, &mut Rng::new(1));
    assert_eq!(t.n, 2);
    assert!(t.b[1].gold);
    assert_eq!((t.b[1].attack, t.b[1].health), (2, 2));
}

#[test]
fn golden_mirage_upgrades_known_normal_target_preserving_bonus() {
    let mut side = power_side("");
    let mut sandy = minion("BGDUO_125_G", 2, 4);
    let mut body = minion("BG28_300", 8, 11);
    body.base_attack = Some(1);
    body.base_health = Some(1);
    sandy.stored_minion = Some(Box::new(body));
    side.minions = vec![sandy];
    let opening = Opening::from_side(&side);
    let mut rng = Rng::new(4);
    let mut t = prepare(&opening, true, &rng, false);
    t.start(1, &mut team(&[]), &mut rng);
    assert!(t.b[0].gold);
    assert_eq!((t.b[0].attack, t.b[0].health), (9, 12));
    assert_eq!(t.missing_pools, 0);
}

#[test]
fn magnetic_discovery_relays_once_and_respects_tier() {
    let mut a = team(&[
        unit("BG29_503", 1, 1),
        unit("BG37_170", 1, 1),
        unit("BG26_149", 2, 2),
        unit("BG26_149", 3, 3),
    ]);
    a.b[1].tribes = MECH;
    a.b[1].script.0 = Some(1);
    let mut part = unit("BG35_341", 1, 1);
    part.flags = 2;
    part.tribes = MECH;
    let mut high = part;
    high.tier = 6;
    high.attack = 99;
    let pool = [part, high];
    a.pools[Pool::Magnetic as usize] = &pool;
    a.battlecry(1, &mut Rng::new(2));
    assert_eq!(a.b[1].attack, 4);
    a.b[2].tribes = MECH;
    a.b[3].tribes = MECH;
    a.magnetize(1, part, true);
    assert_eq!((a.b[1].attack, a.b[2].attack, a.b[3].attack), (5, 3, 4));
    assert_eq!(a.spells, (4, 4));
}
#[test]
fn spell_aura_does_not_stack_with_logged_counter() {
    let mut a = team(&[unit("BG35_341", 1, 1), unit("BG34_Giant_066", 1, 1)]);
    a.counters(Counters {
        spell_attack: Some(7),
        ..Default::default()
    });
    assert_eq!(a.spells, (7, 3));
    a.b[0].health = 0;
    settle(&mut a, &mut team(&[unit("", 1, 1)]), &mut Rng::new(2)).unwrap();
    assert_eq!(a.spells, (6, 2));
}
#[test]
fn reflected_spell_resolves_only_one_neighbor_after_insertion() {
    let mut a = team(&[
        unit("BG37_037", 1, 1),
        unit("BG37_110", 1, 1),
        unit("BG37_Giant_896_G", 1, 1),
    ]);
    a.b[0].script.0 = Some(1);
    a.echo_roar(3, &mut Rng::new(3));
    assert_eq!(a.n, 5);
    assert_eq!(a.gems, (0, 0));
    assert_eq!(a.b[4].id, 3);
}
#[test]
fn chromatic_battlecries_and_whelp_listener() {
    let mut a = team(&[
        unit("BG34_634t", 4, 4),
        unit("BG34_635t", 4, 6),
        unit("BG34_636t", 3, 5),
        unit("BG34_637t", 5, 3),
        unit("BG34_638t", 6, 4),
        unit("BG22_HERO_305_Buddy", 1, 1),
    ]);
    a.b[0].tribes = DRAGON;
    let mut rng = Rng::new(1);
    for id in 1..=5 {
        a.battlecry(id, &mut rng);
    }
    assert_eq!(a.spells, (1, 1));
    assert_eq!(a.generated_slots.len(), 1);
    assert_eq!((a.b[0].attack, a.b[0].health), (8, 8));
    a.summon(6, unit("BG28_590", 1, 1), true, &mut rng);
    assert_eq!(a.b[5].attack, 3);
}
#[test]
fn reviewed_scope_never_accepts_unknown_ids() {
    assert_eq!(rule_status("BG_UNKNOWN"), 0);
    assert_eq!(rule_status("BG20_HERO_283_Buddy"), 12);
    assert_eq!(rule_status("BG21_015"), 17);
}
fn creation(body: &str, part: i32) -> Unit {
    construct(BODIES.iter().position(|v| v.0 == body).unwrap(),
        PARTS.iter().position(|v| v.0 == part).unwrap())
}
#[test]
fn construct_keeps_keyword_tier_and_avenge() {
    let mut a = team(&[creation("BG25_014", 95253), unit("", 1, 1)]);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[0].tier), (6, 12, 5));
    a.b[1].health = 0;
    settle(&mut a, &mut team(&[]), &mut Rng::new(7)).unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health), (7, 14));
    let v = creation("BG25_010", 98867);
    assert_eq!((v.tier, v.flags, v.dr), (6, 18, true));
}
#[test]
fn construct_hand_and_board_limits_are_independent() {
    let mut a = team(&[unit("", 1, 1); 6]);
    let mut r = Rng::new(8);
    a.trigger(unit("BG34_Giant_590_G", 1, 1), 6, &mut team(&[]), &mut r);
    assert_eq!((a.n, a.held().len()), (7, 2));
    assert_eq!(a.held()[0].base, a.b[6].base);
    let mut b = team(&[]);
    b.slots = &[-1; 10];
    b.trigger(unit("BG25_HERO_100_Buddy", 1, 1), 0, &mut team(&[]), &mut r);
    assert_eq!(b.n, 1);
    assert!(b.held().is_empty());
}
#[test]
fn devouring_consumes_a_single_offer_per_cast_and_observers_use_original_stats() {
    let row = [unit("", 3, 7)];
    let mut target = unit("", 1, 1);
    target.tribes = DEMON;
    let mut a = team(&[
        unit("BG31_871_G", 1, 1),
        target,
        unit("BG34_Giant_311", 2, 3),
        unit("BG34_Giant_311_G", 1, 2),
    ]);
    let mut rng = Rng::new(2);
    a.tavern = &row;
    a.spell_cast(&mut rng);
    a.spell_cast(&mut rng);
    assert_eq!((a.b[1].attack, a.b[1].health), (7, 15));
    assert_eq!((a.b[2].attack, a.b[2].health), (5, 10));
    assert_eq!((a.b[3].attack, a.b[3].health), (7, 16));
    assert_eq!(a.n, 4);
    let mut second = team(&[unit("BG31_871", 1, 1), target]);
    second.tavern = &row;
    second.spell_cast(&mut rng);
    assert_eq!(second.b[1].attack, 4);
}
#[test]
fn tavern_morph_is_not_a_summon_and_leaves_the_offer_available() {
    let mut offer = unit("BG25_010", 2, 1);
    offer.buff(3, 2);
    offer.flags = 2;
    let row = [offer];
    let mut a = team(&[unit("BG31_HERO_005_Buddy_G", 7, 7), unit("BG31_871", 1, 1)]);
    a.tavern = &row;
    a.b[0].attacked = true;
    let mut rng = Rng::new(3);
    a.spell_cast(&mut rng);
    assert_eq!(a.eaten, 0);
    a.battlecry(1, &mut rng);
    let v = a.b[0];
    assert!(v.dr && v.gold && v.attacked);
    assert_eq!((v.attack, v.health, v.flags, v.id), (7, 4, 2, 1));
    assert_eq!(a.serial, 2);
    assert_eq!(a.eaten, 0);
    a.trigger(v, 1, &mut team(&[]), &mut rng);
    assert_eq!(a.n, 4);
}
#[test]
fn random_shop_never_substitutes_for_missing_visible_offers() {
    let pool = [unit("", 99, 99)];
    let mut a = team(&[unit("BG31_HERO_005_Buddy", 3, 4), unit("BG31_871", 1, 1)]);
    a.b[0].tribes = DEMON;
    a.pools[Pool::Shop as usize] = &pool;
    let mut r = Rng::new(3);
    a.battlecry(1, &mut r);
    a.spell_cast(&mut r);
    assert_eq!((a.b[0].attack, a.b[0].health), (3, 4));
    assert_eq!(a.eaten, 0);
}
#[test]
fn partner_coin_and_rattle_repeat_without_using_own_hand_or_attack_rng() {
    let mut a = team(&[
        unit("BGDUO_104_G", 1, 1),
        unit("BG_LOE_077", 2, 4),
        unit("BG25_354", 1, 7),
    ]);
    let pool = [unit("BG25_010", 2, 1)];
    a.pools[Pool::Rattle as usize] = &pool;
    let mut rng = Rng::new(7);
    a.hand_incomplete = true;
    a.battlecry(1, &mut rng);
    assert_eq!(a.gifts.coins, 4);
    a.trigger(unit("BGDUO31_203_G", 2, 2), 0, &mut team(&[]), &mut rng);
    assert_eq!((a.gifts.minions, a.gifts.attack, a.gifts.health), (4, 8, 4));
    assert!(a.generated_slots.is_empty());
    assert_eq!(rng.0, 7);
    assert_eq!(a.n, 3);
}
#[test]
fn partner_avenge_counts_waves_and_uses_partner_majority_only() {
    let mut dragon = unit("", 5, 7);
    dragon.tribes = DRAGON;
    let mut mech = unit("", 8, 4);
    mech.tribes = MECH;
    let partner = [dragon, mech, dragon];
    let pool = [mech, dragon];
    let mut a = team(&[
        unit("BGDUO_112_G", 2, 4),
        mech,
        mech,
        mech,
        mech,
        mech,
        mech,
    ]);
    a.partner = &partner;
    a.pools[Pool::Shop as usize] = &pool;
    let mut r = Rng::new(7);
    let mut b = team(&[]);
    for n in [2, 1, 3] {
        for v in &mut a.b[1..=n] {
            v.health = 0;
        }
        settle(&mut a, &mut b, &mut r).unwrap();
        assert_eq!(
            a.gifts.minions,
            match n {
                2 => 0,
                1 => 2,
                _ => 4,
            }
        );
    }
    assert_eq!((a.gifts.attack, a.gifts.health), (20, 28));
    assert!(a.held().is_empty());
    a.partner = &[];
    a.partner_draw(2, true);
    assert_eq!(a.gifts.unknown, 2);
    assert_eq!(a.gifts.minions, 4);
}
#[test]
fn partner_discard_uses_original_stats_and_remaining_limit() {
    let mut a = team(&[unit("BGDUO_700_G", 1, 2)]);
    let mut r = Rng::new(15);
    let mut v = unit("", 3, 5);
    v.buff(99, 99);
    a.add_spells(2, &mut r);
    a.add_cards(2, Some(v), &mut r);
    a.b[0].script.0 = Some(1);
    assert!(a.discard_pair());
    assert!(a.discard_pair());
    assert_eq!(
        (
            a.gifts.minions,
            a.gifts.attack,
            a.gifts.health,
            a.gifts.other
        ),
        (1, 3, 5, 0)
    );
    let mut b = team(&[unit("BGDUO_700_G", 1, 1)]);
    b.slots = &[-1, -2];
    assert!(b.discard_pair());
    assert_eq!(b.gifts.other, 2);
}
#[test]
fn partner_totals_merge_only_our_completed_trials() {
    let side = |id: &str, atk, hp| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        random_shop: Some(vec![minion("BG25_010", 2, 1)]),
        hand: vec![],
        health: 30,
        tier: 3,
        minions: vec![minion(id, atk, hp)],
    };
    let result = run(Request {
        ours: side("BGDUO31_203_G", 1, 1),
        theirs: side("BGDUO31_203", 2, 1),
        iterations: 513,
        seed: 1,
        cap: None,
    });
    assert_eq!(result.ties, 513);
    assert_eq!(
        (
            result.gifts.minions,
            result.gifts.attack,
            result.gifts.health
        ),
        (1026, 2052, 1026)
    );
}
#[test]
fn shudderling_replays_golden_history_without_recursion_or_nested_brann() {
    let h = [
        unit("BG26_159_G", 2, 2),
        unit("TB_BaconShop_HP_022t_G", 2, 2),
        unit("BGDUO_104", 1, 1),
        unit("BG26_159", 1, 1),
    ];
    let mut a = team(&[
        unit("TB_BaconShop_HP_022t_G", 2, 2),
        unit("BG_LOE_077", 2, 4),
    ]);
    a.history = &h;
    a.battlecry(1, &mut Rng::new(1));
    assert_eq!(a.gems, (0, 12));
    assert_eq!(a.gifts.coins, 4);
    assert_eq!(a.b[0].kind, Shudderling);
}
#[test]
fn shudderling_replays_summons_before_buffs_and_keeps_its_position() {
    let h = [unit("BG_CFM_315", 1, 1), unit("BG37_Giant_812", 1, 1)];
    let mut a = team(&[unit("TB_BaconShop_HP_022t", 3, 3)]);
    a.history = &h;
    a.battlecry(1, &mut Rng::new(7));
    assert_eq!(a.n, 2);
    assert_eq!((a.b[1].attack, a.b[1].health), (3, 3));
    assert_eq!((a.b[0].id, a.b[0].attack), (1, 3));
}
#[test]
fn shudderling_shop_growth_precedes_devour_only_in_play_order() {
    let row = [unit("", 2, 3)];
    let messenger = unit("BGDUO_121", 9, 6);
    let pastry = Unit { script: (Some(110407), None), ..unit("BG33_890t", 1, 1) };
    for (history, expected) in [([messenger, pastry], (6, 6)), ([pastry, messenger], (3, 4))] {
        let mut t = team(&[unit("TB_BaconShop_HP_022t", 1, 1), unit("", 1, 1)]);
        t.b[1].tribes = DEMON;
        t.tavern = &row;
        t.history = &history;
        t.battlecry(1, &mut Rng::new(12));
        assert_eq!((t.b[1].attack, t.b[1].health), expected);
        assert_eq!((t.eaten, t.casts_since_snapshot, t.missing_pools), (1, 1, 0));
    }
    assert_eq!((row[0].attack, row[0].health), (2, 3));
}

#[test]
fn messenger_and_djinni_keep_separate_growth_across_refreshes() {
    let row = [unit("", 1, 2); 2];
    let mut t = team(&[unit("BGDUO_121_G", 1, 1), unit("BG34_865_G", 1, 1)]);
    t.b[0].script = (Some(8), Some(6));
    t.b[1].script = (Some(4), Some(7));
    t.tavern = &row;
    t.pools[Pool::Shop as usize] = &row;
    t.eaten = 1;
    let mut rng = Rng::new(91);
    t.battlecry(1, &mut rng);
    t.battlecry(2, &mut rng);
    let old = t.take_offer(&mut rng).unwrap();
    assert_eq!((old.attack, old.health, t.casts_since_snapshot), (9, 8, 0));
    let stats = SpellStats::from([(126909, [3, 5])]);
    t.spell_stats = Some(&stats);
    t.student_spell(126909, &mut rng);
    let mut split = false;
    for _ in 0..16 {
        t.refresh_shop(0, &mut rng);
        let a = t.take_offer(&mut rng).unwrap();
        let b = t.take_offer(&mut rng).unwrap();
        assert_eq!((a.attack + b.attack, a.health + b.health), (29, 35));
        split |= [a.attack, b.attack].contains(&13);
    }
    assert!(split, "the two golden hits must be able to hit different offers");
    assert_eq!(t.casts_since_snapshot, 1);
}

#[test]
fn arcane_absorption_rewards_fill_only_free_slots_and_do_not_autocast() {
    for (occupied, expected) in [(0, 4), (7, 3), (9, 1), (10, 0)] {
        let mut t = team(&[unit("BG35_881_G", 1, 1), unit("BG34_Giant_327", 1, 1)]);
        t.b[1].tribes = 128;
        t.slots = &[-1; 10][..occupied];
        let mut rng = Rng::new(9);
        t.battlecry(1, &mut rng);
        t.b[0].health = 0;
        settle(&mut t, &mut team(&[]), &mut rng).unwrap();
        assert_eq!(t.generated_slots, vec![-1; expected]);
        assert_eq!(t.b[0].attack, 1 + 2 * expected as i32);
        assert_eq!(t.casts_since_snapshot, 0);
    }
}

#[test]
fn battlecry_gaps_only_count_executed_replays_and_distinguish_empty_history() {
    let mut ours = power_side("");
    ours.minions = vec![minion("TB_BaconShop_HP_022t", 1, 1)];
    let simulate = |side: &Side| run(Request { ours: side.clone(), theirs: power_side(""), cap: None, iterations: 257, seed: 7 });
    assert_eq!(simulate(&ours).incomplete_samples, 0);
    ours.minions.insert(0, minion("BG37_Giant_300", 1, 1));
    let absent = simulate(&ours);
    assert_eq!((absent.incomplete_samples, absent.missing_pools), (257, 1 << Pool::BattlecryHistory as u8));
    ours.battlecry_history = Some(vec![]);
    assert_eq!(simulate(&ours).incomplete_samples, 0);
    let mut unknown = minion("unrecognized", 1, 1);
    unknown.battlecry = true;
    let mut economy = minion("BG31_330", 1, 1);
    economy.battlecry = true;
    ours.battlecry_history = Some(vec![economy]);
    assert_eq!(simulate(&ours).incomplete_samples, 0);
    ours.battlecry_history = Some(vec![unknown.clone(), unknown, minion("BG33_890t", 1, 1)]);
    let missing = simulate(&ours);
    assert_eq!(missing.incomplete_samples, 257);
    assert_eq!(missing.missing_pools, (1 << Pool::BattlecryEffect as u8) | (1 << Pool::SpellEffect as u8));
}

#[test]
fn rightmost_replay_uses_only_the_active_seat_history() {
    let h = [unit("BG26_159", 1, 1)];
    let mut r = Rng::new(6);
    for history in [&h[..], &[][..]] {
        let mut a = team(&[
            unit("BG34_Giant_041", 1, 8),
            unit("TB_BaconShop_HP_022t", 3, 3),
        ]);
        a.history = history;
        swing(&mut a, &mut team(&[unit("", 1, 20)]), 1, &mut r).unwrap();
        assert_eq!(a.gems.1, history.len() as i32);
    }
}
#[test]
fn sleeping_cthun_receives_deathrattles_before_splitting_stats() {
    let mut gift = unit("BG36_113", 2, 1);
    gift.tribes = ABERRATION;
    let mut a = team(&[
        unit("", 1, 1),
        unit("", 2, 2),
        unit("", 3, 3),
        gift,
        gift,
        gift,
        gift,
    ]);
    let mut god = unit("BGFYM_000", 158, 152);
    god.script.0 = Some(4);
    a.prepare_god(Some(god));
    let mut rng = Rng::new(9);
    let mut b = team(&[]);
    for _ in 0..4 {
        a.b[3].health = 0;
        settle(&mut a, &mut b, &mut rng).unwrap();
    }
    assert_eq!(a.n, 4);
    assert_eq!((a.b[3].attack, a.b[3].health), (166, 156));
    let gains = [0, 1, 2].map(|i| a.b[i].attack - (i as i32 + 1));
    assert_eq!(gains.iter().sum::<i32>(), 166);
    assert!(gains.iter().all(|n| (55..=56).contains(n)));
    for i in 0..3 { assert_eq!(a.b[i].health, 53 + i as i32); }
    a.prepare_god(Some(god));
    a.available_space(&mut rng);
    assert!(a.sleeping.is_empty());
    assert_eq!(a.b[0].attack, 1 + gains[0]);
}
#[test]
fn golden_cthun_needs_a_real_progress_record_and_room() {
    let mut god = unit("BGFYM_000_G", 10, 12);
    let mut a = team(&[unit("", 1, 1); 7]);
    let mut r = Rng::new(4);
    a.prepare_god(Some(god));
    assert!(a.sleeping.is_empty());
    god.script.0 = Some(1);
    a.prepare_god(Some(god));
    a.sleeping[0].2 = 0;
    a.available_space(&mut r);
    assert_eq!(a.sleeping.len(), 1);
    a.b[6].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!(a.n, 7);
    assert_eq!(a.live()[..6].iter().map(|u| u.attack - 1).sum::<i32>(), 20);
    assert!(a.live()[..6].iter().all(|u| (4..=5).contains(&u.attack) && u.health == 5));
    assert_eq!(a.b[6].kind, Cthun);
}
fn modified(id: &str, mods: &[(&str, i32)]) -> Minion {
    let mut m = minion(id, 2, 9);
    m.modifiers = Some(
        mods.iter()
            .map(|&(name, value)| Modifier {
                card: name.into(),
                value,
                health_value: None,
            })
            .collect(),
    );
    m
}
#[test]
fn raptor_remembers_distinct_elements_and_earth_spawns() {
    let m = modified(
        "BG22_HERO_001_Buddy",
        &[
            ("BG22_HERO_001_Buddy_e1", 0),
            ("BG22_HERO_001_Buddy_e2", 0),
            ("BG22_HERO_001_Buddy_e2", 0),
            ("BG22_HERO_001_Buddy_e3", 0),
            ("BG22_HERO_001_Buddy_e4", 0),
        ],
    );
    let u = Unit::from_card(&m);
    let mut rng = Rng::new(27);
    let mut a = team(&[unit("", 3, 5); 5]);
    let mut b = team(&[unit("", 1, 8); 7]);
    a.trigger(u, 0, &mut b, &mut rng);
    assert_eq!(a.b[0].attack, 6);
    assert_eq!(a.b[4].flags, 3);
    assert_eq!(a.live().iter().filter(|v| v.dr).count(), 4);
    assert_eq!(b.live().iter().filter(|v| v.health == 7).count(), 5);
    let host = *a.live().iter().find(|v| v.dr).unwrap();
    a.trigger(host, 0, &mut b, &mut rng);
    assert_eq!(a.n, 6);
    assert!(a.b[0].is(ELEMENTAL));
    assert_eq!(u.original().script.0, None);
}
#[test]
fn cruiser_retargets_cannon_and_only_buffs_allies() {
    let m = modified(
        "BG31_HERO_801pt",
        &[
            ("BG31_HERO_801ptce", 4),
            ("BG31_HERO_801ptie", 0),
            ("BG31_HERO_801ptde", 3),
            ("BG31_HERO_801ptee", 5),
        ],
    );
    let (mut prepared, mut ships) = (vec![], vec![]);
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut ships, 0);
    let mut rng = Rng::new(1);
    let mut a = team(&[u, unit("", 1, 2)]);
    let mut b = team(&[unit("", 1, 10), unit("", 1, 9)]);
    a.ships = &ships;
    a.prepared = &prepared;
    a.start(1, &mut b, &mut rng);
    assert_eq!((b.b[0].health, b.b[1].health), (6, 5));
    swing(&mut a, &mut b, 1, &mut rng).unwrap();
    assert_eq!((a.b[0].attack, a.b[1].attack), (2, 4));
    let mut c = team(&[unit("", 1, 1)]);
    c.prepared = &prepared;
    c.trigger(u, 0, &mut b, &mut rng);
    assert_eq!((c.b[0].attack, c.b[0].health), (6, 6));
    assert!(!u.original().dr);
}
#[test]
fn mimic_only_passes_on_known_rattles() {
    let mut m = modified("BG37_321", &[("BG35_604", 0)]);
    m.deathrattle = true;
    let mut copies = vec![];
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut copies, &mut vec![], 0);
    let mut a = team(&[u, unit("", 2, 2)]);
    a.prepared = &copies;
    a.copy_rattles(1, a.b[0], 1);
    assert_eq!(a.inherited.last().unwrap().len(), 1);
    a.trigger(a.b[0], 0, &mut Team::default(), &mut Rng::new(3));
    assert_eq!(a.n, 4);
    m.silenced = true;
    copies.clear();
    Unit::compile_snapshot(&m, &mut vec![], &mut copies, &mut vec![], 0);
    assert!(copies.is_empty());
}
#[test]
fn student_targets_repeat_but_board_spells_do_not_reflect() {
    let mut m = minion("BG33_890t", 1, 1);
    m.script1 = Some(104445);
    let mut a = team(&[Unit::from_card(&m)]);
    let mut rng = Rng::new(4);
    a.battlecry(1, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[0].flags), (8, 8, 1));
    m.script1 = Some(109230);
    let mut b = team(&[
        Unit::from_card(&m),
        unit("BG35_883", 1, 1),
        unit("BG37_Giant_896", 1, 1),
    ]);
    b.battlecry(1, &mut rng);
    assert!(b.live().iter().all(|v| v.attack == 2));
    b.targeted_spell(105752, 3, &mut rng);
    assert_eq!((b.b[0].attack, b.b[1].attack, b.b[2].attack), (2, 6, 6));
}
#[test]
fn student_majority_uses_live_friendly_board_and_missing_spell_skips() {
    let mut m = minion("BG33_890t", 1, 1);
    m.tribes = 8;
    m.script1 = Some(105669);
    let mut choices = [unit("", 1, 1), unit("", 2, 2)];
    choices[0].tribes = BEAST;
    choices[1].tribes = 8;
    let mut a = team(&[Unit::from_card(&m)]);
    a.pools[Pool::Shop as usize] = &choices;
    let mut rng = Rng::new(3);
    a.battlecry(1, &mut rng);
    assert_eq!(a.held()[0].tribes, 8);
    a.b[0].script.0 = None;
    a.battlecry(1, &mut rng);
    assert_eq!(a.held().len(), 1);
}
#[test]
fn nested_saved_minions_keep_prepared_and_combat_rattles_separate() {
    let mut inner = minion("BG37_Giant_825", 2, 5);
    inner.stored_minion = Some(Box::new(modified(
        "BG37_321",
        &[("BG37_900e", 0), ("BG35_604", 0)],
    )));
    let mut outer = minion("BG37_Giant_825", 3, 6);
    outer.stored_minion = Some(Box::new(inner));
    let mut prepared = vec![];
    let mut stored = vec![];
    let source = Unit::compile_snapshot(&outer, &mut stored, &mut prepared, &mut vec![], 0);
    let mut rng = Rng::new(4);
    let mut b = team(&[]);
    for _ in 0..2 {
        let mut a = team(&[unit("TB_BaconShop_HP_105t", 1, 1)]);
        a.stored = stored.clone();
        a.prepared = &prepared;
        a.copy_rattles(0, source, 1);
        assert_eq!(a.trigger(a.b[0], 1, &mut b, &mut rng), 1);
        assert_eq!(a.trigger(a.b[1], 2, &mut b, &mut rng), 1);
        assert_eq!(a.trigger(a.b[2], 3, &mut b, &mut rng), 3);
        assert!(a.b[3].is(UNDEAD));
        assert!(a.b[5].is(BEAST));
    }
}
#[test]
fn ordinary_reborn_drops_spell_rattles_but_full_reborn_keeps_both() {
    for full in [false, true] {
        let mut m = modified("", &[("BG37_900e", 0), ("BG37_900e", 0)]);
        m.deathrattle = true;
        m.keywords = 16;
        m.base_keywords = Some(0);
        let mut prepared = vec![];
        let mut v = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
        v.full_reborn = full;
        v.health = 0;
        let mut a = team(&[v]);
        a.prepared = &prepared;
        let mut rng = Rng::new(5);
        let mut b = team(&[]);
        settle(&mut a, &mut b, &mut rng).unwrap();
        assert_eq!(a.n, 3);
        let returned = a.b[2];
        assert_eq!(returned.dr, full);
        assert_eq!(returned.flags & 16, 0);
        assert_eq!(returned.health, if full { 9 } else { 1 });
        assert_eq!(a.rattles(v.extra).len(), 2);
    }
}
#[test]
fn gold_upgrade_does_not_double_spell_rattle_and_original_has_only_printed_text() {
    let m = modified("BG28_300", &[("BG37_900e", 0)]);
    let mut prepared = vec![];
    let mut src = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    src.upgrade();
    for (v, count) in [(src, 5), (src.plain_copy(), 4)] {
        let mut a = team(&[]);
        a.prepared = &prepared;
        assert_eq!(a.trigger(v, 0, &mut team(&[]), &mut Rng::new(2)), count);
    }
}
#[test]
fn fish_summoned_mid_wave_does_not_learn_an_earlier_death() {
    let mut m = minion("BG37_Giant_825", 1, 1);
    m.stored_minion = Some(Box::new(minion("TB_BaconShop_HP_105t", 1, 1)));
    let mut stored = vec![];
    let mut v = Unit::compile_snapshot(&m, &mut stored, &mut vec![], &mut vec![], 0);
    v.health = 0;
    let mut a = team(&[v, unit("BG28_300", 1, 0)]);
    a.stored = stored;
    settle(&mut a, &mut team(&[]), &mut Rng::new(2)).unwrap();
    assert_eq!(a.n, 3);
    assert_eq!(a.b[0].kind, Fish);
    assert_eq!(a.b[0].extra, 0);
}
#[test]
fn fish_copies_stitch_storage_without_repeating_start() {
    let mut a = team(&[
        unit("", 13, 19),
        unit("BG31_999", 3, 6),
        unit("TB_BaconShop_HP_105t", 1, 1),
    ]);
    let mut b = team(&[]);
    let mut rng = Rng::new(1);
    a.start(2, &mut b, &mut rng);
    settle(&mut a, &mut b, &mut rng).unwrap();
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut rng).unwrap();
    assert_eq!(a.n, 2);
    let fish = a.b[1];
    assert_eq!(a.trigger(fish, 2, &mut b, &mut rng), 1);
    assert_eq!((a.b[2].attack, a.b[2].health), (13, 19));
    assert_ne!(a.b[0].id, a.b[2].id);
}
#[test]
fn merged_assembler_replays_two_normal_summons_without_scaling_buffed_or_golden_parts() {
    for (card, stats, layers, expected) in [("BG32_172e", 4, 1, 2), ("BG32_172e", 4, 2, 2),
        ("BG32_172_Ge", 4, 1, 1), ("BG32_172e", 62, 1, 1), ("BG32_172e", 2, 1, 1)] {
        let mut m = modified("BG_BOT_911", &vec![(card, stats); layers]);
        for part in m.modifiers.iter_mut().flatten() { part.health_value = Some(stats); }
        let mut prepared = vec![];
        let host = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
        let mut t = team(&[host]);
        t.prepared = &prepared;
        t.counters(Counters { automatons: Some(1), ..Default::default() });
        t.b[0].health = 0;
        settle(&mut t, &mut team(&[]), &mut Rng::new(1)).unwrap();
        assert_eq!(t.n, expected);
        assert_eq!(t.b[0].gold, card == "BG32_172_Ge");
        if expected == 2 {
            for v in t.live() { assert_eq!((v.attack, v.health, v.gold), (11, 8, false)); }
        }
    }
}
#[test]
fn logged_magnetic_components_keep_their_own_quality_and_do_not_add_stats_twice() {
    let m = modified(
        "BG35_341",
        &[
            ("BG35_341e", 0),
            ("BG35_341_Ge", 0),
            ("BG32_172e", 0),
            ("BG32_172_Ge", 0),
        ],
    );
    let mut prepared = vec![];
    let host = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut a = team(&[host]);
    a.prepared = &prepared;
    a.counters(Counters::default());
    assert_eq!(a.spells, (4, 4));
    assert_eq!((a.b[0].attack, a.b[0].health), (2, 9));
    a.upgrade_body(0);
    assert_eq!(a.spells, (5, 5));
    let bare = a.b[0].plain_copy();
    assert_eq!(bare.spell_aura(), 2);
    assert!(!bare.dr);
    a.b[0].health = 0;
    settle(&mut a, &mut team(&[]), &mut Rng::new(7)).unwrap();
    assert_eq!(a.spells, (0, 0));
    assert_eq!(a.n, 2);
    assert_eq!(a.b[0].kind, Automaton);
    assert!(!a.b[0].gold);
    assert!(a.b[1].gold);
}
#[test]
fn chameleon_copies_aura_once_and_removing_one_host_keeps_the_other() {
    let mut a = team(&[unit("BG35_341", 2, 3), unit("BG34_Giant_042_G", 3, 5)]);
    a.b[0].attached_aura = 1;
    a.counters(Counters {
        spell_attack: Some(8),
        spell_health: Some(9),
        ..Default::default()
    });
    let mut rng = Rng::new(9);
    a.start(2, &mut team(&[]), &mut rng);
    assert_eq!(a.spells, (11, 12));
    assert_eq!(a.b[1].id, 2);
    a.b[1].health = 0;
    settle(&mut a, &mut team(&[]), &mut rng).unwrap();
    assert_eq!(a.spells, (8, 9));
}
#[test]
fn magnetic_relay_advances_shield_buff_once_per_attachment() {
    let mut a = team(&[
        unit("BG37_019", 1, 1),
        unit("BG26_149", 2, 3),
        unit("", 3, 4),
    ]);
    a.b[1].tribes = MECH;
    a.b[2].tribes = MECH;
    a.b[0].script = (Some(4), Some(5));
    let mut part = unit("", 1, 2);
    part.flags = 2;
    a.magnetize(2, part, true);
    assert_eq!(a.b[0].script, (Some(6), Some(7)));
    a.damage(2, 3, unit("", 1, 1), false, &mut Rng::new(1));
    assert_eq!((a.b[0].attack, a.b[0].health), (7, 8));
}
#[test]
fn student_devour_and_steal_share_offers_and_only_inherit_bonus_keywords() {
    let mut meal = unit("", 2, 3);
    meal.flags = 1 | 2 | 1024;
    let shop = [meal; 3];
    let mut a = team(&[unit("", 1, 1), unit("BG34_Giant_311", 1, 1)]);
    a.tavern = &shop;
    a.b[0].tribes = DEMON;
    let mut rng = Rng::new(4);
    a.student_spell(132903, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[0].flags), (5, 7, 3));
    assert_eq!((a.b[1].attack, a.b[1].health), (5, 7));
    a.student_spell(104502, &mut rng);
    a.student_spell(119470, &mut rng);
    assert_eq!(a.held().len(), 1);
    assert_eq!(a.gifts.minions, 0);
    assert_eq!(a.eaten, 7);
    let mut b = team(&[a.b[0]]);
    b.b[0].flags = 0;
    b.tavern = &shop;
    b.student_spell(110407, &mut rng);
    assert_eq!((b.b[0].attack, b.b[0].health, b.b[0].flags), (11, 16, 0));
}
#[test]
fn student_clone_same_tribe_and_generated_spells_respect_capacity() {
    let mut a = team(&[unit("", 1, 1)]);
    a.b[0].tribes = 8;
    let mut pool = [unit("", 2, 2), unit("", 8, 8)];
    pool[0].tribes = BEAST;
    pool[1].tribes = 8;
    a.pools[Pool::Shop as usize] = &pool;
    let mut rng = Rng::new(3);
    for spell in [105664, 110400, 133371, 135226, 133371] {
        a.student_spell(spell, &mut rng);
    }
    assert_eq!(a.held().len(), 3);
    assert!(a.held().iter().all(|v| v.tribes == 8));
    assert_eq!(a.generated_slots.len(), 10);
}
#[test]
fn student_counts_unique_keywords_and_distinct_representatives() {
    let mut a = team(&[unit("", 1, 1); 3]);
    a.b[0].flags = 1;
    a.b[1].flags = 1 | 2;
    a.b[0].tribes = BEAST;
    a.b[1].tribes = BEAST;
    a.b[2].tribes = MECH;
    let mut rng = Rng::new(4);
    a.targeted_spell(120940, 1, &mut rng);
    assert_eq!(a.b[0].attack, 4);
    a.student_spell(130527, &mut rng);
    assert_eq!((a.b[0].attack, a.b[1].attack), (13, 10));
}
#[test]
fn serpent_exclusion_is_local_to_its_own_summons() {
    let mut serpent = minion("BGS_008", 5, 7);
    serpent.tier = 6;
    let bone = minion("BG28_300", 1, 1);
    let pools = compile_pools(&[serpent, bone]);
    assert_eq!(pools[Pool::Rattle as usize].len(), 2);
    let mut a = team(&[]);
    a.pools = pools.each_ref().map(Vec::as_slice);
    a.trigger(unit("BGS_008_G", 1, 1), 0, &mut team(&[]), &mut Rng::new(3));
    assert_eq!(a.n, 4);
    assert!(a.live().iter().all(|v| v.kind == Skeletons));
}
#[test]
fn discover_filters_tiers_without_limiting_fixed_rewards_or_faking_cards() {
    let mut high = minion("BG28_300", 3, 3);
    high.tribes = DEMON;
    high.tier = 6;
    let mut seven = high.clone();
    seven.tier = 7;
    let pools = compile_pools(&[high, seven]);
    let mut a = team(&[unit("BG26_525_G", 1, 3)]);
    a.pools = pools.each_ref().map(Vec::as_slice);
    let mut rng = Rng::new(8);
    a.battlecry(1, &mut rng);
    a.student_spell(105265, &mut rng);
    assert_eq!(a.hero_loss, 0);
    assert!(a.generated_slots.is_empty());
    a.student_spell(119718, &mut rng);
    a.draw(Pool::Six, 1, &mut rng);
    a.tier = 6;
    a.student_spell(105265, &mut rng);
    assert_eq!(
        a.held().iter().map(|v| v.tier).collect::<Vec<_>>(),
        [7, 6, 6]
    );
}
#[test]
fn upgrading_automaton_scales_only_other_summons_and_preserves_external_buffs() {
    let mut m = minion("BG_TTN_401", 17, 15);
    m.base_attack = Some(3);
    m.base_health = Some(4);
    let mut a = team(&[Unit::from_card(&m)]);
    a.counters(Counters {
        automatons: Some(4),
        ..Default::default()
    });
    let mut copied = team(&[a.b[0], unit("BG34_Giant_042_G", 1, 1)]);
    copied.automatons = a.automatons;
    copied.start(2, &mut team(&[]), &mut Rng::new(2));
    assert_eq!(
        (copied.b[1].attack, copied.b[1].health, copied.automatons),
        (32, 25, 4)
    );
    a.upgrade_body(0);
    a.upgrade_body(0);
    assert_eq!((a.b[0].attack, a.b[0].health, a.automatons), (32, 25, 4));
    let base = a.b[0].plain_copy();
    assert_eq!((base.attack, base.health), (6, 8));
}
#[test]
fn golden_quest_preserves_progress_and_scales_reward() {
    let mut a = team(&[unit("BG37_042", 3, 4), unit("", 1, 0)]);
    a.b[0].script = (Some(1), Some(10));
    a.upgrade_body(0);
    settle(&mut a, &mut team(&[]), &mut Rng::new(4)).unwrap();
    assert_eq!(a.undead, 20);
    assert_eq!(a.b[0].script.0, Some(0));
}
#[test]
fn golden_fish_targets_exclude_student_and_ooze_does_not_gain_fake_gold() {
    let mut a = team(&[
        unit("BG37_Giant_801_G", 1, 2),
        unit("BG33_890t", 2, 2),
        unit("BG36_305", 2, 1),
        unit("", 3, 3),
    ]);
    for u in &mut a.b[..4] {
        u.tribes = 8;
    }
    a.battlecry(1, &mut Rng::new(42));
    assert!(!a.b[1].gold && !a.b[2].gold && a.b[3].gold);
}
#[test]
fn summoned_rat_keeps_printed_turtle_on_reborn() {
    let mut a = team(&[]);
    let mut b = team(&[]);
    let mut rng = Rng::new(1);
    a.trigger(unit("BG35_604_G", 3, 3), 0, &mut b, &mut rng);
    a.b[0].flags |= 16;
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut rng).unwrap();
    let revived = a
        .live()
        .iter()
        .find(|u| u.health == 1 && u.kind == Turtle)
        .unwrap();
    assert!(revived.dr && revived.gold);
}
#[test]
fn nathanos_sells_without_death_reborn_or_avenge_and_removes_aura() {
    let mut victim = unit("BG28_300", 8, 12);
    victim.tribes = MECH;
    victim.flags = 16;
    victim.attached_aura = 2;
    let mut a = team(&[victim, unit("BG23_HERO_306_Buddy", 3, 5)]);
    a.counters(Counters::default());
    let mut rng = Rng::new(7);
    a.battlecry(2, &mut rng);
    settle(&mut a, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((a.n, a.mechs, a.spells), (1, 0, (0, 0)));
    assert_eq!((a.b[0].id, a.b[0].attack, a.b[0].health), (2, 11, 17));
    a.battlecry(2, &mut rng);
    assert_eq!(a.n, 1);
}
#[test]
fn golden_sale_doubles_before_split_and_preserves_neighbors() {
    let mut a = team(&[
        unit("", 2, 2),
        unit("", 7, 9),
        unit("", 4, 6),
        unit("", 1, 2),
    ]);
    a.sell_and_share(1, 2, &mut Rng::new(2));
    assert_eq!((a.b[0].attack, a.b[0].health), (9, 11));
    assert_eq!((a.b[1].id, a.b[1].attack, a.b[1].health), (3, 11, 15));
    assert_eq!(a.b[2].attack, 1);
}
#[test]
fn repeated_wyvern_sale_does_not_underflow_or_retarget_removed_body() {
    let mut a = team(&[
        unit("BG23_HERO_306_Buddy", 1, 3),
        unit("BG37_Giant_300_G", 1, 0),
        unit("BG28_300", 5, 7),
    ]);
    settle(&mut a, &mut team(&[]), &mut Rng::new(3)).unwrap();
    assert_eq!(a.n, 1);
    assert_eq!((a.b[0].attack, a.b[0].health), (6, 10));
}
#[test]
fn sale_listeners_use_tier_tribes_and_persist_progress() {
    let mut sold = unit("", 1, 1);
    sold.tribes = ELEMENTAL | 8;
    let mut a = team(&[
        sold,
        unit("BG34_Giant_072", 1, 1),
        unit("BG34_Giant_320_G", 1, 1),
        unit("BG34_Giant_676", 1, 1),
    ]);
    a.b[2].script.0 = Some(1);
    a.b[3].script.0 = Some(1);
    let pool = [unit("", 4, 5)];
    a.pools[Pool::One as usize] = &pool;
    a.pools[Pool::Element as usize] = &pool;
    a.sell(0, &mut Rng::new(3));
    assert_eq!(a.held().len(), 2);
    assert_eq!(a.spells, (4, 2));
    assert_eq!((a.b[1].script.0, a.b[2].script.0), (Some(3), Some(5)));
}
#[test]
fn sale_pitchers_use_distinct_script_channels_and_release_room() {
    let mut board = [unit("", 1, 1); 7];
    board[0] = unit("BG31_818", 1, 2);
    board[0].script = (Some(99), Some(4));
    board[1] = unit("BG31_816", 2, 1);
    board[1].script = (Some(3), Some(99));
    board[2] = unit("BG37_018", 1, 1);
    let mut a = team(&board);
    let mut rng = Rng::new(4);
    a.sell(0, &mut rng);
    a.sell(0, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health), (4, 5));
    settle(&mut a, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((a.n, a.automatons), (6, 1));
}
#[test]
fn student_sale_transfers_stats_without_triggering_sold_deathrattle() {
    let mut a = team(&[unit("BG28_300", 3, 4), unit("BG28_300", 5, 8)]);
    a.student_spell(100899, &mut Rng::new(7));
    assert_eq!((a.n, a.b[0].attack, a.b[0].health), (1, 8, 12));
}

#[test]
fn wyvern_sale_keeps_attached_summon_and_reborn_in_original_gap() {
    let mut seen = [false; 2];
    for seed in [1, 129] {
        let mut a = team(&[
            unit("", 1, 1),
            unit("BG23_HERO_306_Buddy", 3, 5),
            unit("BG37_Giant_300", 7, 7),
            unit("", 2, 2),
        ]);
        a.attach(
            2,
            &[Rattle {
                cunning: false,
                kind: EarthMemory,
                gold: false,
                stored: 0,
                script: (None, None),
            }],
        );
        a.b[2].flags |= 16;
        a.b[2].health = 0;
        settle(&mut a, &mut team(&[]), &mut Rng::new(seed)).unwrap();
        let left = usize::from(a.pos(1).is_some());
        seen[left] = true;
        assert_eq!(a.n, 4);
        assert_eq!(a.pos(2), Some(left));
        assert!(a.b[left + 1].is(ELEMENTAL));
        assert!(a.b[left + 2].kind == Wyvern);
        assert_eq!(a.b[left + 2].health, 1);
        if left == 0 {
            assert_eq!(a.pos(4), Some(3));
        }
    }
    assert!(seen.into_iter().all(|v| v));
}

#[test]
fn later_sale_shifts_an_earlier_pending_reborn() {
    let mut a = team(&[
        unit("", 1, 1),
        unit("", 9, 9),
        unit("BG23_HERO_306_Buddy", 3, 5),
        unit("BG37_Giant_300", 7, 7),
    ]);
    a.b[1].flags |= 16;
    a.b[1].health = 0;
    a.b[3].health = 0;
    settle(&mut a, &mut team(&[]), &mut Rng::new(7)).unwrap();
    assert_eq!(a.n, 2);
    assert_eq!(a.pos(3), Some(1));
    assert_eq!((a.b[0].attack, a.b[0].health), (9, 1));
}

#[test]
fn simultaneous_reborns_share_gap_after_titus_summons_and_respect_board_limit() {
    for count in [5, 7] {
        let mut board = [unit("", 2, 2); BOARD];
        board[0] = unit("", 9, 9);
        board[1] = unit("", 8, 8);
        board[2] = unit("BG25_354", 1, 7);
        let mut a = team(&board[..count]);
        a.attach(
            1,
            &[Rattle {
                cunning: false,
                kind: EarthMemory,
                gold: false,
                stored: 0,
                script: (None, None),
            }],
        );
        for v in &mut a.b[..2] {
            v.flags |= 16;
            v.health = 0;
        }
        settle(&mut a, &mut team(&[]), &mut Rng::new(8)).unwrap();
        assert_eq!(a.n, BOARD);
        let first = usize::from(count == 5);
        assert!(a.b[first].is(ELEMENTAL) && a.b[first + 1].is(ELEMENTAL));
        if count == 5 {
            assert_eq!((a.b[0].attack, a.b[3].attack), (9, 8));
        }
        assert_eq!(a.pos(3), Some(2 + 2 * first));
    }
}

#[test]
fn student_shop_buffs_feed_devour_without_mutating_next_trial() {
    let shop = [unit("", 2, 3)];
    let mut rng = Rng::new(12);
    for boosted in [true, false] {
        let mut a = team(&[unit("", 1, 1)]);
        a.b[0].tribes = DEMON;
        a.tavern = &shop;
        a.spells = (1, 2);
        if boosted {
            a.student_spell(105903, &mut rng);
            a.student_spell(105276, &mut rng);
        }
        a.student_spell(110407, &mut rng);
        assert_eq!(
            (a.b[0].attack, a.b[0].health),
            if boosted { (8, 12) } else { (3, 4) }
        );
        assert!(a.take_offer(&mut rng).is_none());
    }
}
#[test]
fn student_shop_tribe_matches_all_and_gold_skips_taken_slots() {
    let mut shop = [unit("", 2, 3); 4];
    shop[0].tribes = BEAST;
    shop[1].tribes = ALL;
    shop[2].tribes = DEMON;
    shop[3].tribes = BEAST;
    let mut a = team(&[unit("", 1, 1)]);
    a.b[0].tribes = BEAST;
    a.tavern = &shop;
    a.eaten = 8;
    let mut rng = Rng::new(111);
    a.student_spell(130312, &mut rng);
    for _ in 0..4 {
        a.student_spell(104448, &mut rng);
    }
    let row = a.modified_offers.as_ref().unwrap();
    assert_eq!(
        row.iter().map(|m| m.attack).collect::<Vec<_>>(),
        [7, 7, 4, 2]
    );
    assert!(!row[3].gold);
    a.student_spell(119470, &mut rng);
    assert!(matches!(a.gifts.attack, 4 | 7));
}
#[test]
fn perfect_vision_sets_stats_without_spell_bonus_or_loss_of_keywords() {
    let mut a = team(&[unit("BG33_890t", 45, 50)]);
    a.b[0].script.0 = Some(104601);
    a.b[0].flags = 2;
    a.b[0].health = 3;
    a.spells = (10, 20);
    a.battlecry(1, &mut Rng::new(3));
    let v = a.b[0];
    assert_eq!((v.attack, v.health, v.max_health, v.flags), (20, 20, 20, 2));
}
#[test]
fn student_duo_discovery_partitions_distinct_eligible_offers() {
    let mut pool = [
        unit("", 1, 1),
        unit("", 2, 2),
        unit("", 4, 4),
        unit("", 8, 8),
    ];
    pool[3].tier = 5;
    for seed in [1, 129, 347] {
        let mut a = team(&[unit("", 1, 1)]);
        a.pools[Pool::Shop as usize] = &pool;
        a.student_spell(117671, &mut Rng::new(seed));
        assert_eq!((a.held().len(), a.gifts.minions), (1, 2));
        assert_eq!(i64::from(a.held()[0].attack) + a.gifts.attack, 7);
    }
}
#[test]
fn student_pitchers_enter_in_printed_order_with_one_slot_left() {
    let pool = [unit("BG31_818", 3, 4), unit("BG31_816", 4, 3)];
    let mut a = team(&[unit("", 1, 1)]);
    a.pools[Pool::Shop as usize] = &pool;
    let mut rng = Rng::new(11);
    a.add_spells(9, &mut rng);
    a.student_spell(117670, &mut rng);
    assert_eq!(a.held().len(), 1);
    assert!(a.held()[0].kind == FirePitcher);
}

#[test]
fn selling_tokens_and_spells_obeys_quality_and_shared_capacity() {
    let mut t = team(&[
        unit("BGS_115_G", 1, 1),
        unit("BG36_098", 1, 1),
        unit("BG36_100_G", 1, 1),
        unit("BG37_013_G", 1, 1),
        unit("BG36_100", 1, 1),
    ]);
    let mut rng = Rng::new(21);
    for slots in [2, 3, 7, 9, 10] {
        t.sell(0, &mut rng);
        assert_eq!(t.generated_slots.len(), slots);
    }
    let cards = t.held();
    assert_eq!(cards.len(), 3);
    assert!(cards[0..2]
        .iter()
        .all(|v| v.is(ELEMENTAL) && v.attack == 3 && v.health == 3 && !v.gold));
    assert!(cards[2].is(ABERRATION) && cards[2].attack == 1 && cards[2].health == 1);
}
#[test]
fn sale_rewards_select_correct_pools_and_use_visible_progress() {
    let mut shop = [
        minion("a", 1, 1),
        minion("b", 2, 2),
        minion("c", 3, 3),
        minion("d", 7, 7),
    ];
    shop[0].tribes = 8;
    shop[1].tribes = ABERRATION;
    shop[2].tier = 5;
    shop[3].tier = 7;
    let pools = compile_pools(&shop);
    let mut t = team(&[
        unit("BG22_202", 1, 1),
        unit("BG36_308", 1, 1),
        unit("BG24_715_G", 1, 1),
        unit("BG34_Giant_333", 1, 1),
        unit("BGDUO31_201", 1, 1),
    ]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.b[2].script.0 = Some(5);
    t.b[3].script.0 = Some(3);
    t.b[4].script.0 = Some(4);
    for _ in 0..5 {
        t.sell(0, &mut Rng::new(9));
    }
    assert_eq!(
        t.held().iter().map(|v| v.attack).collect::<Vec<_>>(),
        [1, 2, 2, 3, 3, 7, 7, 7]
    );
    assert_eq!(t.gifts.coins, 4);
}
#[test]
fn sale_spellpower_affects_only_later_casts_and_transfer_does_not_sell() {
    let mut t = team(&[
        unit("BG32_860_G", 1, 2),
        unit("BG32_860", 4, 6),
        unit("", 3, 3),
    ]);
    let mut rng = Rng::new(22);
    t.b[1].flags = 16;
    t.targeted_spell(119471, 1, &mut rng);
    assert_eq!(t.n, 3);
    t.targeted_spell(119471, 2, &mut rng);
    assert_eq!((t.gifts.minions, t.gifts.attack, t.gifts.health), (1, 4, 6));
    assert_eq!(t.spells, (0, 0));
    t.sell(0, &mut rng);
    t.student_spell(109230, &mut rng);
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((t.n, t.b[0].attack, t.b[0].health), (1, 6, 6));
}
#[test]
fn shop_battlecries_rattle_and_spell_refresh_share_one_row() {
    let mut row = [unit("", 1, 1); 3];
    row[0].tribes = ELEMENTAL;
    row[1].tier = 4;
    row[2].tribes = ALL;
    let mut a = team(&[
        unit("BG27_016", 1, 1),
        unit("BG31_815_G", 1, 1),
        unit("BG35_152", 1, 1),
    ]);
    a.tavern = &row;
    let mut r = Rng::new(4);
    for id in 1..=3 {
        a.battlecry(id, &mut r);
    }
    a.eaten = 4;
    a.b[0].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!(
        a.modified_offers
            .as_ref()
            .unwrap()
            .iter()
            .map(|v| v.attack)
            .collect::<Vec<_>>(),
        [32, 25, 20]
    );
    a.student_spell(104494, &mut r);
    assert!(a.take_offer(&mut r).is_none());
}
#[test]
fn targeted_devour_reads_cast_growth_once_per_valid_spell_including_nested_casts() {
    let row = [Unit { tribes: ELEMENTAL, ..unit("", 2, 3) }];
    for (spell, casts) in [(110407, 1), (132903, 1), (136070, 3)] {
        let mut t = team(&[unit("BG28_707", 1, 1), unit("", 1, 1)]);
        t.b[1].tribes = DEMON;
        t.tavern = &row;
        t.random_spells = &[110407];
        let mut rng = Rng::new(1);
        t.targeted_spell(110407, 1, &mut rng);
        assert_eq!((t.casts_since_snapshot, t.eaten), (0, 0));
        t.targeted_spell(spell, 2, &mut rng);
        // The parent and the first child grow the meal before it is consumed.
        let growth = if spell == 136070 { 6 } else { 3 };
        assert_eq!((t.b[1].attack, t.b[1].health), (3 + growth, 4 + growth));
        assert_eq!((t.casts_since_snapshot, t.eaten), (casts, 1));
    }
}
#[test]
fn cast_shop_growth_precedes_devour_in_either_board_order() {
    let mut row = [unit("", 2, 3)];
    row[0].tribes = ELEMENTAL;
    for swap in [false, true] {
        let mut a = team(&[
            unit("BG31_871", 2, 2),
            unit("BG28_707_G", 1, 1),
            unit("BG36_762", 1, 1),
        ]);
        if swap {
            a.b.swap(0, 1);
        }
        a.b[2].tribes = DEMON;
        a.tavern = &row;
        a.targeted_spell(103796, 3, &mut Rng::new(1));
        assert_eq!((a.b[2].attack, a.b[2].health), (10, 12));
    }
}
#[test]
fn shop_rewind_scales_by_event_not_damage_and_discount_does_not_buff() {
    let row = [unit("", 1, 1)];
    let mut a = team(&[unit("BG32_873_G", 2, 2), unit("BG34_Giant_596", 1, 1)]);
    a.tavern = &row;
    a.hurt_hero(8);
    a.hurt_hero(1);
    let card = a.take_offer(&mut Rng::new(1)).unwrap();
    assert_eq!((a.hero_loss, card.attack, card.health), (0, 5, 5));
}
#[test]
fn spell_team_buffs_sleeping_and_awake_gods_once_each() {
    let mut a = team(&[unit("BG36_111", 2, 2), unit("", 4, 4)]);
    a.b[1].deity = true;
    a.sleeping.push((unit("", 3, 3), 0, 1));
    a.spell_cast(&mut Rng::new(7));
    assert_eq!(
        (a.b[0].attack, a.b[1].attack, a.sleeping[0].0.attack),
        (5, 7, 6)
    );
}

#[test]
fn copied_ape_rattle_counts_casts_before_and_after_copy_once() {
    let mut ape = unit("BG37_330", 3, 3);
    ape.script = (Some(10), Some(10));
    let mut t = team(&[unit("TB_BaconShop_HP_105t", 1, 1)]);
    let mut r = Rng::new(123);
    t.student_spell(109230, &mut r);
    t.copy_rattles(0, ape, 1);
    t.student_spell(109230, &mut r);
    t.trigger(t.b[0], 1, &mut team(&[]), &mut r);
    assert_eq!((t.b[1].attack, t.b[1].health), (14, 14));
    assert!(t.b[1].is(BEAST));
}
#[test]
fn ape_reborn_keeps_opening_baseline_across_two_deaths() {
    let mut ape = unit("BG37_330_G", 5, 6);
    ape.flags = 16;
    ape.script = (Some(20), Some(20));
    let mut a = team(&[ape]);
    let mut r = Rng::new(7);
    a.student_spell(104436, &mut r);
    a.b[0].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!(a.b[0].attack, 24);
    a.student_spell(104436, &mut r);
    a.b[1].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!((a.b[0].attack, a.b[1].attack), (24, 28));
}
#[test]
fn recruit_upgrade_and_repeated_cry_scale_only_with_actual_casts() {
    let mut a = team(&[unit("BG37_864", 2, 2), unit("BG_LOE_077", 1, 1)]);
    let held = [unit("", 1, 1)];
    a.hand = &held;
    a.b[0].script = (Some(18), Some(18));
    let mut r = Rng::new(5);
    a.student_spell(104436, &mut r);
    a.upgrade_body(0);
    a.battlecry(1, &mut r);
    assert_eq!((a.held()[0].attack, a.held()[0].health), (97, 97));
}
#[test]
fn ring_before_dragon_start_scales_but_later_casts_are_not_retroactive() {
    let mut a = team(&[
        unit("BG36_245", 2, 2),
        unit("BG32_822", 3, 3),
        unit("", 1, 1),
    ]);
    a.b[2].tribes = DRAGON;
    let mut r = Rng::new(5);
    a.start(1, &mut team(&[]), &mut r);
    a.start(2, &mut team(&[]), &mut r);
    a.student_spell(104436, &mut r);
    assert_eq!((a.b[2].attack, a.b[2].health), (9, 9));
}
#[test]
fn automatic_blessings_use_spell_bonus_and_scale_future_ape() {
    let mut t = team(&[unit("BG34_Giant_362", 1, 0), unit("BG37_330", 1, 0)]);
    t.spells = (2, 3);
    settle(&mut t, &mut team(&[]), &mut Rng::new(8)).unwrap();
    assert_eq!((t.b[0].attack, t.b[0].health), (14, 16));
}
#[test]
fn evolution_replaces_aura_and_keywords_but_keeps_stats_and_attack_turn() {
    let mut original = unit("BG35_341", 34, 22);
    original.flags = 16;
    original.attacked = true;
    let mut a = team(&[original]);
    a.counters(Counters::default());
    let mut shop = [unit("", 1, 1), unit("BG19_010", 2, 3)];
    shop[1].tier = 3;
    shop[1].flags = 1;
    a.pools[Pool::Shop as usize] = &shop;
    a.student_spell(113901, &mut Rng::new(22));
    let v = a.b[0];
    assert_eq!(
        (v.attack, v.health, v.tier, v.flags, v.id),
        (34, 22, 3, 1, 1)
    );
    assert!(v.attacked && v.dr && v.kind == Turtle);
    assert_eq!(a.spells, (0, 0));
}
#[test]
fn evolution_uses_seven_pool_once_and_rejects_tier_seven() {
    let mut a = team(&[unit("", 9, 10)]);
    a.b[0].tier = 6;
    let mut pool = [unit("BG27_016", 12, 12)];
    pool[0].tier = 7;
    a.pools[Pool::Seven as usize] = &pool;
    let mut rng = Rng::new(1);
    a.student_spell(113901, &mut rng);
    a.student_spell(113901, &mut rng);
    assert_eq!(
        (a.b[0].tier, a.b[0].attack, a.casts_since_snapshot),
        (7, 9, 1)
    );
}

#[test]
fn confiscation_moves_only_logged_bonuses_without_reapplying_them() {
    let mut m = minion("BG19_010", 37, 30);
    m.modifiers = Some(vec![Modifier {
        card: "BG20_GEMe2".into(),
        value: 12,
        health_value: Some(9),
    }]);
    let donor = Unit::compile_snapshot(&m, &mut vec![], &mut vec![], &mut vec![], 0);
    assert_eq!((donor.attack, donor.health), (37, 30));
    let mut a = team(&[donor, unit("", 2, 3), unit("", 8, 9), donor]);
    a.gems = (2, 4);
    a.gems_on(2, 1, 0);
    a.targeted_spell(110642, 2, &mut Rng::new(3));
    assert_eq!(a.b[1].gem_stats, (24, 29));
    assert_eq!((a.b[1].attack, a.b[1].health), (26, 32));
    assert_eq!((a.b[0].attack, a.b[0].health), (25, 21));
    assert_eq!((a.b[2].attack, a.b[2].health), (8, 9));
    assert_eq!(a.b[3].gem_stats, (12, 9));
    a.targeted_spell(110642, 2, &mut Rng::new(4));
    assert_eq!(a.b[1].gem_stats, (33, 44));
    assert_eq!(a.casts_since_snapshot, 2);
}
#[test]
fn gem_transfer_does_not_replay_gems_or_transfer_listener_bonuses() {
    let mut a = team(&[unit("", 5, 8), unit("BG28_583", 3, 2)]);
    a.gems_on(0, 2, 0);
    a.gain(0, 5, 7);
    a.b[0].health = 4;
    a.steal_gems(1);
    assert_eq!(
        (a.b[0].attack, a.b[0].health, a.b[0].max_health),
        (10, 4, 15)
    );
    assert_eq!(a.b[0].gem_stats, (0, 0));
    assert_eq!(a.b[1].gem_stats, (2, 2));
    assert_eq!((a.b[1].attack, a.b[1].health), (5, 4));
}
#[test]
fn gem_metadata_follows_only_full_reborn_and_is_reset_by_stat_replacement() {
    for full in [false, true] {
        let mut a = team(&[unit("", 2, 3)]);
        a.b[0].flags = 16;
        a.b[0].full_reborn = full;
        a.gems_on(0, 2, 0);
        a.b[0].health = 0;
        settle(&mut a, &mut team(&[]), &mut Rng::new(5)).unwrap();
        assert_eq!(a.b[0].gem_stats, if full { (2, 2) } else { (0, 0) });
        a.student_spell(104601, &mut Rng::new(6));
        assert_eq!(a.b[0].gem_stats, (0, 0));
    }
}

#[test]
fn growth_preserves_preferred_target_and_counts_all_three_casts() {
    let mut a = team(&[unit("", 1, 1), unit("", 2, 2), unit("", 3, 3)]);
    a.random_spells = &[105752];
    a.targeted_spell(136070, 2, &mut Rng::new(5));
    assert_eq!((a.b[0].attack, a.b[1].attack, a.b[2].attack), (1, 6, 3));
    assert_eq!(a.casts_since_snapshot, 3);
}
#[test]
fn growth_falls_back_to_eligible_target_and_handles_departure() {
    let mut a = team(&[unit("", 1, 1), unit("", 2, 2)]);
    a.b[1].tribes = UNDEAD;
    a.random_spells = &[135260];
    a.targeted_spell(136070, 1, &mut Rng::new(2));
    assert!(!a.b[0].dr);
    assert_eq!(a.rattles(a.b[1].extra).len(), 2);
    a.random_spells = &[119471];
    a.targeted_spell(136070, 2, &mut Rng::new(3));
    assert_eq!((a.n, a.gifts.minions, a.gifts.attack), (0, 2, 3));
}
#[test]
fn growth_counts_casts_but_marks_an_unmodeled_roll() {
    let mut side = team(&[unit("", 3, 4)]);
    let mut rng = Rng::new(5);
    side.random_spells = &[104436]; // Tavern Coin has no combat stat effect.
    side.targeted_spell(136070, 1, &mut rng);
    assert_eq!((side.casts_since_snapshot, side.missing_pools), (3, 0));
    side.random_spells = &[999_999];
    side.targeted_spell(136070, 1, &mut rng);
    assert_eq!(side.casts_since_snapshot, 6);
    assert_eq!(side.missing_pools, 1u64 << Pool::SpellEffect as u8);
    assert_eq!((side.b[0].attack, side.b[0].health), (3, 4));
}
#[test]
fn replayed_student_without_saved_spell_marks_effect_but_does_not_cast() {
    let mut side = team(&[unit("BG33_890t", 3, 4)]);
    side.battlecry(1, &mut Rng::new(5));
    assert_eq!(side.casts_since_snapshot, 0);
    assert_eq!(side.missing_pools, 1u64 << Pool::SpellEffect as u8);
}
#[test]
fn growth_no_pool_and_self_reference_never_recurse() {
    for options in [&[][..], &[136070][..]] {
        let mut a = team(&[unit("", 3, 4)]);
        a.random_spells = options;
        a.student_spell(136070, &mut Rng::new(88));
        assert_eq!((a.b[0].attack, a.casts_since_snapshot), (3, 1));
        assert!(!a.exhausted);
    }
}
#[test]
fn preferred_sale_transfers_only_selected_body_and_rewards_once() {
    let mut a = team(&[unit("BGS_115", 4, 8), unit("BG35_883", 1, 1)]);
    a.cast_preferred(100899, Some(1), &mut Rng::new(3));
    assert_eq!((a.n, a.b[0].id, a.b[0].attack, a.b[0].health), (1, 2, 5, 9));
    assert_eq!((a.held().len(), a.casts_since_snapshot), (1, 1));
}
#[test]
fn choose_branches_apply_bonus_per_gain_without_extra_casts() {
    let mut a = team(&[unit("", 1, 1), unit("", 2, 2)]);
    let mut r = Rng::new(1);
    a.spells = (1, 2);
    a.cast_preferred(117585, Some(1), &mut r);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[1].attack), (15, 17, 2));
    a.student_spell(117576, &mut r);
    assert_eq!(a.b[0].attack, 15);
    for id in [117575, 117586] {
        a.student_spell(id, &mut r);
    }
    assert_eq!(
        (a.b[0].attack, a.b[1].health, a.casts_since_snapshot),
        (21, 10, 4)
    );
}
#[test]
fn locked_discovery_obeys_tier_and_hand_capacity() {
    let mut a = team(&[unit("", 1, 1)]);
    let mut r = Rng::new(4);
    let pool = [unit("", 2, 2)];
    a.pools[Pool::Shop as usize] = &pool;
    a.student_spell(127288, &mut r);
    assert!(a.generated_slots.is_empty());
    let mut matching = pool;
    matching[0].tier = 4;
    a.pools[Pool::Shop as usize] = &matching;
    a.add_spells(9, &mut r);
    a.student_spell(127288, &mut r);
    a.add_cards(1, Some(pool[0]), &mut r);
    assert_eq!(a.generated_slots.last(), Some(&-3));
    assert!(a.held().is_empty());
}

#[test]
fn partner_avenge_uses_logged_threshold_and_golden_reward_count() {
    let mut buddy = unit("BGDUO_112_G", 2, 4);
    buddy.script.0 = Some(2);
    let mut a = team(&[buddy, unit("", 1, 1), unit("", 1, 1)]);
    let mut dragon = unit("", 5, 7);
    dragon.tribes = DRAGON;
    let partner = [dragon, dragon];
    let pool = [dragon];
    a.partner = &partner;
    a.pools[Pool::Shop as usize] = &pool;
    let mut b = team(&[]);
    let mut r = Rng::new(9);
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.gifts.minions, 0);
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.gifts.minions, 2);
}

#[test]
fn opening_objective_applies_once_only_to_fresh_seat() {
    let side = |id: &str, continuing: bool, attack: i32, health: i32| Side {
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        effects: vec![id.into()],
        tavern: None,
        partner: None,
        hand_slots: vec![],
        hand_incomplete: false,
        continuing,
        counters: Default::default(),
        random_shop: None,
        hand: vec![],
        health: 20,
        tier: 4,
        minions: vec![minion("", attack, health)],
    };
    for id in [
        "BG34_889",
        "BG28_573",
        "BG31_889",
        "BG22_HERO_001p_t2",
        "BG22_HERO_001p_t3",
        "TB_BaconShop_HP_086",
    ] {
        for continuing in [true, false] {
            let z = run(Request {
                ours: side(id, continuing, 2, 3),
                theirs: side("unknown", false, 2, 4),
                iterations: 128,
                seed: 3,
                cap: None,
            });
            assert_eq!(z.wins, if continuing { 0 } else { 128 }, "{id}");
            assert_eq!(z.ties, if continuing { 128 } else { 0 }, "{id}");
        }
    }
}
#[test]
fn opening_health_set_is_not_damage_and_preserves_shield() {
    let mut a = team(&[]);
    let mut b = team(&[unit("", 5, 30)]);
    b.b[0].flags = 2;
    b.b[0].gem_stats = (3, 9);
    let mut r = Rng::new(5);
    Objective::ReduceHealth.apply(&mut a, &mut b, &mut r);
    let v = b.b[0];
    assert_eq!(
        (v.attack, v.health, v.max_health, v.flags, v.gem_stats),
        (5, 1, 1, 2, (3, 0))
    );
    Objective::DoubleLeft.apply(&mut b, &mut a, &mut r);
    assert_eq!((b.b[0].attack, b.casts_since_snapshot), (10, 0));
}
#[test]
fn share_uses_centered_rows_ignores_empty_enemy_and_resolves_tied_columns() {
    let mut a = team(&[unit("", 1, 2)]);
    let mut r = Rng::new(7);
    Objective::Share.apply(&mut a, &mut team(&[]), &mut r);
    let mut b = team(&[unit("", 9, 9), unit("", 2, 4), unit("", 8, 8)]);
    Objective::Share.apply(&mut a, &mut b, &mut r);
    assert_eq!((a.b[0].attack, a.b[0].health), (3, 6));
    let mut b = team(&[unit("", 2, 2), unit("", 5, 5)]);
    let mut hits = [false; 2];
    for seed in [1, 129] {
        let mut t = team(&[unit("", 1, 1)]);
        Objective::Share.apply(&mut t, &mut b, &mut Rng::new(seed));
        hits[match t.b[0].attack {
            3 => 0,
            6 => 1,
            _ => panic!(),
        }] = true;
    }
    assert!(hits[0] && hits[1]);
}

#[test]
fn powers_target_edges_and_stack_with_cast_objectives() {
    let mut a = team(&[unit("", 3, 3), unit("", 4, 4)]);
    let mut b = team(&[unit("", 1, 1)]);
    let mut r = Rng::new(13);
    for id in [
        "BG22_HERO_001p_t2",
        "BG34_889",
        "BG22_HERO_001p_t3",
        "TB_BaconShop_HP_086",
        "TB_BaconShop_HP_061",
    ] {
        Objective::parse(id).unwrap().apply(&mut a, &mut b, &mut r);
    }
    assert_eq!((a.b[0].attack, a.b[1].attack, b.b[0].attack), (14, 6, 3));
    assert_eq!(
        (a.b[0].flags, a.b[1].flags, a.casts_since_snapshot),
        (7, 3, 0)
    );
    assert!(Objective::parse("BG22_HERO_001p").is_none());
}
#[test]
fn earth_and_lightning_sample_distinct_targets() {
    let mut r = Rng::new(19);
    let mut a = team(&[unit("", 2, 2); 7]);
    let mut b = team(&[unit("", 1, 2); 7]);
    Objective::Earth.apply(&mut a, &mut b, &mut r);
    assert_eq!(a.live().iter().filter(|v| v.dr).count(), 4);
    for u in &mut a.b {
        u.health = 0;
    }
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 4);
    assert!(a
        .live()
        .iter()
        .all(|u| u.is(ELEMENTAL) && u.attack == 1 && u.health == 1));
    Objective::Lightning.apply(&mut a, &mut b, &mut r);
    assert_eq!(b.live().iter().filter(|v| v.health == 1).count(), 5);
    assert_eq!(b.live().iter().filter(|v| v.health == 2).count(), 2);
}
#[test]
fn replayed_lightning_does_not_inherit_poison_and_respects_shield() {
    let mut a = team(&[]);
    let mut b = team(&[unit("", 1, 2); 2]);
    b.b[1].flags = 2;
    let mut src = unit("BG22_HERO_001_Buddy", 1, 1);
    src.flags = Keyword::Poisonous as u32;
    src.script.0 = Some(4);
    a.trigger_once(src, 0, None, &mut b, &mut Rng::new(2));
    assert_eq!((b.b[0].health, b.b[1].health, b.b[1].flags), (1, 2, 0));
}
#[test]
fn phylactery_uses_stats_at_death_and_excludes_live_carrier() {
    let mut a = team(&[unit("", 4, 5), unit("", 1, 6)]);
    let mut b = team(&[]);
    let mut r = Rng::new(4);
    Objective::parse("BG20_HERO_282p")
        .unwrap()
        .apply(&mut a, &mut b, &mut r);
    assert!(!a.b[0].dr && a.b[1].dr);
    a.gain(1, 2, 1);
    a.trigger(a.b[1], 1, &mut b, &mut r);
    assert_eq!((a.b[0].attack, a.b[0].health, a.b[1].attack), (7, 12, 3));
    a.b[1].health = -10;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, a.b[0].attack, a.b[0].health), (1, 10, 19));
}

fn power_side(id: &str) -> Side {
    Side {
        effects: vec![id.into()],
        minions: vec![minion("", 2, 4)],
        tier: 4,
        health: 30,
        hand: vec![],
        hand_slots: vec![],
        hand_incomplete: false,
        continuing: false,
        counters: Default::default(),
        loaded_shot: None,
        sleeping_god: None,
        battlecry_history: None,
        spell_stats: None,
        random_spells: None,
        tavern: None,
        partner: None,
        random_shop: None,
    }
}
#[test]
fn duos_relay_keeps_the_next_attacker_but_fresh_boards_start_left() {
    let mut side = power_side("");
    side.minions = vec![minion("", 6, 2), minion("BG26_800", 4, 1)];
    side.counters.attacked_prefix = 1;
    for (continuing, expected) in [(true, 1), (false, 0)] {
        side.continuing = continuing;
        let mut opening = Opening::from_side(&side);
        assert_eq!(next_attacker(&mut opening.board), Some(expected));
    }
    side.continuing = true;
    side.counters.attacked_prefix = 2;
    assert_eq!(next_attacker(&mut Opening::from_side(&side).board), Some(0));
}

#[test]
fn duos_reserve_scores_only_free_slots_in_order_before_cap() {
    let mut winner = power_side("");
    winner.minions = vec![minion("", 9, 9); 6];
    winner.counters.partner_pending = true;
    let mut high = minion("", 1, 1);
    high.tier = 6;
    winner.partner = Some(vec![minion("", 1, 1), high]);
    let mut loser = power_side("");
    loser.counters.reserve_used = true;
    let mut a = Opening::from_side(&winner);
    let mut b = Opening::from_side(&loser);
    assert_eq!(final_score(&a.board, &a, &b), 18);
    assert_eq!(final_score(&a.board[..5], &a, &b), 22);
    b.counters.reserve_used = false;
    assert_eq!(final_score(&a.board, &a, &b), 16);
    b.counters.reserve_used = true;
    a.counters.reserve_used = true;
    assert_eq!(final_score(&a.board, &a, &b), 16);
    let result = run(Request { ours: loser, theirs: winner, iterations: 64, seed: 42, cap: Some(17) });
    assert_eq!((result.taken.min, result.taken.max), (17, 17));
}

#[test]
fn tentacle_breaks_a_duos_tie_only_on_its_first_exchange() {
    for (continuing, size, active) in [(false, Some(2), true), (true, Some(2), false), (false, None, false)] {
        let mut ours = power_side("BG23_HERO_201p");
        ours.minions = vec![minion("", 3, 2)];
        ours.counters.tentacle = size;
        ours.continuing = continuing;
        let mut theirs = power_side("");
        theirs.minions = vec![minion("", 2, 3)];
        let result = run(Request { ours, theirs, iterations: 100, seed: 42, cap: None });
        // The attacker is selected before the opening summon. If the opponent
        // attacks first the taunt absorbs the hit and the two original units trade.
        if active {
            assert!(result.wins > 0 && result.ties > 0);
        } else {
            assert_eq!(result.ties, 100);
        }
        assert_eq!(result.wins + result.ties, 100);
    }
}
#[test]
fn flanks_buff_before_attacks_and_track_moving_right_edge() {
    let mut a = team(&[unit("", 1, 1), unit("", 3, 6), unit("", 2, 4)]);
    let mut b = team(&[unit("", 2, 12)]);
    Objective::parse("TB_BaconShop_HP_069")
        .unwrap()
        .resolve(&mut a, &mut b, &mut Rng::new(1))
        .unwrap();
    assert_eq!(
        (
            a.n,
            a.b[0].attack,
            a.b[1].attack,
            a.b[1].health,
            b.b[0].health
        ),
        (2, 3, 4, 3, 5)
    );
    assert!(!a.b[1].attacked);
}
#[test]
fn flanks_single_attacker_is_not_duplicated() {
    let mut a = team(&[unit("", 1, 3)]);
    let mut b = team(&[unit("", 1, 10)]);
    Objective::Flanks
        .resolve(&mut a, &mut b, &mut Rng::new(2))
        .unwrap();
    assert_eq!((a.b[0].attack, a.b[0].health, b.b[0].health), (3, 3, 7));
}
#[test]
fn rage_exact_tier_respects_full_board_and_hand_independently() {
    for tier in [4, 7] {
        let mut side = power_side("TB_BaconShop_HP_103");
        side.tier = tier;
        let mut good = minion("", 8, 8);
        good.tier = tier;
        let mut reward = good.clone();
        reward.reward_pool = Some("protoss".into());
        reward.attack = 88;
        side.random_shop = Some(vec![minion("", 3, 3), good, reward]);
        let o = Opening::from_side(&side);
        for (count, full) in [(7, false), (1, true), (1, false)] {
            let mut a = team(&vec![unit("", 1, 1); count]);
            a.pools = o.pools.each_ref().map(Vec::as_slice);
            if full {
                a.slots = &[-1; 10];
            }
            o.objectives[0]
                .resolve(&mut a, &mut team(&[]), &mut Rng::new(3))
                .unwrap();
            assert_eq!(a.n, (count + 1).min(7));
            if count < 7 {
                assert_eq!((a.b[count].attack, a.b[count].tier), (8, tier));
            }
            assert_eq!(a.held().len(), usize::from(!full));
            if !full {
                assert_eq!(a.held()[0].attack, 8);
            }
        }
    }
}
#[test]
fn revival_uses_only_unique_mark_and_never_targets_replacement() {
    let mut side = power_side("BG25_HERO_103p");
    assert!(Opening::from_side(&side).objectives.is_empty());
    side.minions[0].modifiers = Some(vec![Modifier {
        card: "BG25_HERO_103pe".into(),
        value: 42,
        health_value: None,
    }]);
    let o = Opening::from_side(&side);
    let mut a = team(&o.board);
    let mut b = team(&[]);
    let mut r = Rng::new(1);
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    a.summon(0, unit("", 7, 7), true, &mut r);
    let id = a.b[0].id;
    o.objectives[0].resolve(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.b[0].id, id);
    side.minions.push(side.minions[0].clone());
    assert!(Opening::from_side(&side).objectives.is_empty());
}
#[test]
fn revival_waits_for_deathrattle_space_and_retains_enchantments() {
    let mut a = team(&[unit("", 2, 5); 7]);
    let mut b = team(&[]);
    let mut r = Rng::new(1);
    Objective::attach(&mut a, 2, EarthMemory);
    a.b[2].flags = 3;
    Objective::Revive(3)
        .resolve(&mut a, &mut b, &mut r)
        .unwrap();
    assert_eq!(a.n, 7);
    assert!(a.revival.is_some());
    assert!(a.b[2].is(ELEMENTAL));
    a.b[2].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.revival.is_none());
    assert_eq!(
        (a.n, a.b[2].flags, a.b[2].health, a.b[2].dr),
        (7, 3, 5, true)
    );
    a.b[2].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.b[2].is(ELEMENTAL));
    assert!(a.revival.is_none());
}

#[test]
fn wax_uses_live_bonus_once_per_distinct_tribe() {
    let mut side = power_side("TB_BaconShop_HP_037a");
    for bonus in [None, Some(0), Some(-1)] {
        side.counters.wax_bonus = bonus;
        assert!(Opening::from_side(&side).objectives.is_empty());
    }
    side.counters.wax_bonus = Some(6);
    let o = Opening::from_side(&side);
    for seed in 1..48 {
        let mut a = team(&[unit("", 1, 2); 5]);
        for (u, mask) in a.b.iter_mut().zip([MECH, MECH | BEAST, MECH, ALL, 0]) {
            u.tribes = mask;
        }
        o.objectives[0]
            .resolve(&mut a, &mut team(&[]), &mut Rng::new(seed))
            .unwrap();
        assert_eq!(
            a.live()
                .iter()
                .filter(|v| v.attack == 7 && v.health == 8)
                .count(),
            3
        );
        assert_eq!((a.b[1].attack, a.b[3].attack, a.b[4].attack), (7, 7, 1));
    }
    side.continuing = true;
    assert!(Opening::from_side(&side).objectives.is_empty());
}
#[test]
fn gloop_uses_marked_slot_highest_tier_and_keeps_copied_rattle() {
    let mut side = power_side("BGDUO_HERO_101p");
    let mut target = minion("", 8, 8);
    target.modifiers = Some(vec![Modifier {
        card: "BGDUO_HERO_101pe2".into(),
        value: 0,
        health_value: None,
    }]);
    side.minions.push(target);
    let mut best = minion("", 3, 4);
    best.tier = 6;
    best.keywords = 2;
    best.modifiers = Some(vec![Modifier {
        card: "BG22_HERO_001p_t1e".into(),
        value: 0,
        health_value: None,
    }]);
    side.partner = Some(vec![minion("", 100, 100), best]);
    let o = Opening::from_side(&side);
    let mut a = team(&o.board);
    a.prepared = &o.prepared;
    a.partner = &o.partner;
    let mut b = team(&[]);
    let mut r = Rng::new(5);
    o.objectives[0].resolve(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(
        (
            a.b[0].attack,
            a.b[1].attack,
            a.b[1].flags,
            a.b[1].id,
            a.serial
        ),
        (2, 3, 2, 2, 2)
    );
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(a.b[1].is(ELEMENTAL));
    side.minions[1].silenced = true;
    assert!(Opening::from_side(&side).objectives.is_empty());
}
#[test]
fn gloop_ties_vary_and_unknown_tiers_do_not_guess() {
    let mut allies = [unit("", 4, 2), unit("", 9, 2), unit("", 77, 77)];
    allies[0].tier = 5;
    allies[1].tier = 5;
    let mut hits = [false; 2];
    let mut r = Rng::new(7);
    for _ in 0..64 {
        let mut a = team(&[unit("", 1, 1)]);
        a.partner = &allies;
        Objective::Gloop(1)
            .resolve(&mut a, &mut team(&[]), &mut r)
            .unwrap();
        hits[match a.b[0].attack {
            4 => 0,
            9 => 1,
            _ => panic!(),
        }] = true;
    }
    assert_eq!(hits, [true, true]);
    allies[2].tier = 0;
    for partner in [&allies[..], &[][..]] {
        let mut a = team(&[unit("", 1, 1)]);
        a.partner = partner;
        Objective::Gloop(1)
            .resolve(&mut a, &mut team(&[]), &mut r)
            .unwrap();
        assert_eq!(a.b[0].attack, 1);
    }
}

#[test]
fn matrix_triggers_on_attack_not_spell_and_does_not_repeat() {
    let mut a = team(&[unit("", 3, 30)]);
    let mut b = team(&[unit("", 1, 10)]);
    let mut r = Rng::new(8);
    b.traps = Traps::compile(&["TB_Bacon_Secrets_07b".into()]);
    b.damage(0, 1, Unit::default(), false, &mut r);
    for expected in [9, 9, 6] {
        swing(&mut a, &mut b, 1, &mut r).unwrap();
        assert_eq!(b.b[0].health, expected);
    }
    assert_eq!(b.traps.len, 0);
}
#[test]
fn full_board_delays_cobra_and_shielded_target_delays_matrix() {
    let mut b = team(&[unit("", 1, 8); 7]);
    let mut r = Rng::new(2);
    b.traps = Traps::compile(&["TB_Bacon_Secrets_01b".into(), "TB_Bacon_Secrets_07".into()]);
    b.b[0].flags = 2;
    b.defend_secrets(0, &mut r);
    assert_eq!(b.traps.len, 2);
    b.defend_secrets(1, &mut r);
    assert_eq!((b.traps.len, b.b[1].flags), (1, 2));
    b.b[6].health = 0;
    settle(&mut b, &mut team(&[]), &mut r).unwrap();
    b.defend_secrets(1, &mut r);
    let snake = b.b[6];
    assert_eq!(
        (
            b.traps.len,
            snake.attack,
            snake.health,
            snake.flags,
            snake.tier
        ),
        (0, 2, 3, 80, 1)
    );
    b.b[6].health = 0;
    settle(&mut b, &mut team(&[]), &mut r).unwrap();
    assert_eq!((b.b[6].health, b.b[6].flags), (1, 64));
}
#[test]
fn pack_copies_before_damage_and_respects_secret_order() {
    let mut a = team(&[unit("", 1, 10)]);
    let mut b = team(&[unit("", 9, 7)]);
    let mut r = Rng::new(9);
    b.traps = Traps::compile(&[
        "TB_Bacon_Secrets_15".into(),
        "TB_Bacon_Secrets_07".into(),
        "TB_Bacon_Secrets_04".into(),
    ]);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!(
        (
            b.n,
            b.b[0].health,
            b.b[1].attack,
            b.b[1].health,
            b.b[1].flags,
            b.b[2].flags
        ),
        (3, 7, 3, 3, 0, 2)
    );
    assert_eq!(b.traps.len, 0);
}
#[test]
fn attack_secrets_arm_before_opponent_immediate_swing_even_for_duo_survivor() {
    let mut a = power_side("TB_BaconShop_HP_069");
    a.minions[0].attack = 3;
    let mut b = power_side("TB_Bacon_Secrets_01");
    b.continuing = true;
    let z = run(Request {
        ours: a,
        theirs: b,
        cap: None,
        iterations: 64,
        seed: 4,
    });
    assert_eq!(z.ties, 64);
}
#[test]
fn trinkets_pick_distinct_eligible_units_before_applying_buffs() {
    let mut a = team(&[unit("", 3, 5); 7]);
    let mut b = team(&[]);
    let mut r = Rng::new(4);
    for i in 0..5 {
        a.b[i].tribes = 128 | UNDEAD;
    }
    a.b[6].attack = 1;
    for id in [
        "BG32_MagicItem_360",
        "BG35_MagicItem_711",
        "BG30_MagicItem_962",
    ] {
        Objective::parse(id)
            .unwrap()
            .resolve(&mut a, &mut b, &mut r)
            .unwrap();
    }
    assert_eq!(
        a.live()
            .iter()
            .filter(|v| has(v.flags, Keyword::Shield))
            .count(),
        4
    );
    assert!(has(a.b[0].flags, Keyword::Reborn) && has(a.b[4].flags, Keyword::Reborn));
    assert_eq!(a.live().iter().filter(|v| v.health == 10).count(), 2);
    assert_eq!(a.b[6].attack, 2);
    assert_eq!(a.b[6].flags, 0);
}
#[test]
fn piggy_bank_and_vanguard_use_titus_and_only_original_hosts() {
    let mut a = team(&[
        unit("BG25_354", 1, 7),
        unit("", 3, 4),
        unit("BG28_300", 3, 3),
    ]);
    a.b[1].tribes = 256;
    let mut b = team(&[]);
    let mut r = Rng::new(8);
    for id in [
        "BG30_MagicItem_310",
        "BG30_MagicItem_411",
        "BG32_MagicItem_306",
    ] {
        Objective::parse(id)
            .unwrap()
            .resolve(&mut a, &mut b, &mut r)
            .unwrap();
    }
    assert_eq!((a.b[0].health, a.generated_slots.len(), a.n), (14, 4, 7));
}
#[test]
fn murloc_tag_uses_unspent_hand_and_anvil_skips_all_type() {
    let mut a = team(&[unit("", 2, 3); 3]);
    a.b[0].tribes = 8;
    a.b[1].tribes = ALL;
    let h = [unit("", 40, 1), unit("", 6, 7)];
    a.hand = &h;
    a.spent = 1;
    for id in ["BG35_MagicItem_754", "BG30_MagicItem_403"] {
        Objective::parse(id)
            .unwrap()
            .apply(&mut a, &mut team(&[]), &mut Rng::new(2));
    }
    assert_eq!(
        (a.b[0].attack, a.b[1].attack, a.b[2].attack, a.b[2].health),
        (8, 8, 6, 9)
    );
}
#[test]
fn orb_and_twin_copy_highest_health_from_correct_side() {
    let mut a = team(&[unit("", 2, 7)]);
    let partner = [unit("", 7, 2), unit("", 4, 6)];
    a.partner = &partner;
    for id in [
        "BGDUO_MagicItem_003",
        "BG24_Reward_111",
        "BG30_MagicItem_902",
        "BG24_Reward_109",
    ] {
        Objective::parse(id)
            .unwrap()
            .apply(&mut a, &mut team(&[]), &mut Rng::new(1));
    }
    assert_eq!(
        (a.n, a.b[1].attack, a.b[1].flags, a.b[2].flags),
        (3, 4, 0, 2)
    );
    assert!(a.b[0].gold && a.b[2].gold && !a.b[1].gold);
}

#[test]
fn ice_block_preserves_combat_result_and_checks_lethal_after_cap() {
    for reverse in [true, false] {
        for (cap, hp, expected) in [(Some(5), 6, 5), (Some(5), 5, 0), (None, 6, 0), (None, 7, 6)] {
            let mut weak = power_side("TB_Bacon_Secrets_12");
            weak.health = hp;
            let mut strong = power_side("");
            strong.minions = vec![minion("", 40, 80)];
            let (ours, theirs) = if reverse {
                (strong, weak)
            } else {
                (weak, strong)
            };
            let result = run(Request {
                ours,
                theirs,
                cap,
                iterations: 129,
                seed: 1,
            });
            let (count, dead, d) = if reverse {
                (result.wins, result.their_deaths, result.dealt)
            } else {
                (result.losses, result.our_deaths, result.taken)
            };
            assert_eq!(
                (count, dead, d.min, d.max, d.total),
                (129, 0, expected, expected, 129 * i64::from(expected))
            );
        }
    }
}
#[test]
fn prevented_damage_is_a_real_zero_across_worker_merges() {
    let mut blocked = ResultData::default();
    blocked.losses = 1;
    blocked.taken.record(0, true);
    let mut hit = ResultData::default();
    hit.losses = 1;
    hit.taken.record(5, true);
    for (mut a, b) in [(blocked, hit), (hit, blocked)] {
        a.merge(b);
        a.merge(ResultData::default());
        assert_eq!(
            (a.losses, a.taken.min, a.taken.max, a.taken.total),
            (2, 0, 5, 5)
        );
    }
}
#[test]
fn ice_block_halts_later_damage_and_pain_triggers() {
    let mut a = team(&[]);
    a.traps.ice_health = 4;
    a.hurt_hero(2);
    a.hurt_hero(2);
    a.hurt_hero(1);
    assert!(a.traps.immune);
    assert_eq!((a.hero_loss, a.pain_points), (2, 2));
    let mut weak = power_side("TB_Bacon_Secrets_12");
    weak.health = 1;
    weak.minions = vec![minion("BG36_245", 1, 1), minion("BG32_892", 1, 1)];
    let mut strong = power_side("");
    strong.minions = vec![minion("", 100, 1000)];
    let z = run(Request {
        ours: weak,
        theirs: strong,
        cap: None,
        iterations: 64,
        seed: 1,
    });
    assert_eq!((z.losses, z.our_deaths, z.taken.total), (64, 0, 0));
}
#[test]
fn redemption_distinguishes_original_and_enchanted_body() {
    for (id, stats) in [
        ("TB_Bacon_Secrets_10", (2, 1, 0, false)),
        ("TB_Bacon_Secrets_10b", (8, 9, 1, true)),
    ] {
        let mut a = team(&[unit("", 2, 3)]);
        let mut r = Rng::new(1);
        a.traps = Traps::compile(&[id.into()]);
        a.gain(0, 6, 6);
        a.grant(0, 1);
        Objective::attach(&mut a, 0, EarthMemory);
        a.b[0].health = -5;
        settle(&mut a, &mut team(&[]), &mut r).unwrap();
        assert_eq!(a.n, 2);
        let v = a.b[1];
        assert_eq!((v.attack, v.health, v.flags, v.dr), stats);
        assert_eq!(a.traps.death_len, 0);
    }
}
#[test]
fn salvation_uses_second_death_even_in_same_wave_and_avenge_ignores_dead() {
    let mut a = team(&[unit("", 2, 3), unit("", 5, 6), unit("", 1, 1)]);
    a.traps = Traps::compile(&["TB_Bacon_Secrets_11".into(), "TB_Bacon_Secrets_08".into()]);
    a.b[0].health = 0;
    a.b[1].health = 0;
    settle(&mut a, &mut team(&[]), &mut Rng::new(3)).unwrap();
    assert_eq!(
        (
            a.n,
            a.b[0].attack,
            a.b[0].health,
            a.b[1].attack,
            a.b[1].health
        ),
        (2, 4, 3, 5, 6)
    );
    assert_eq!(a.traps.death_len, 0);
}
#[test]
fn redemption_waits_if_deathrattle_fills_board_and_keeps_attack_trap() {
    let mut a = team(&[unit("", 1, 2); 7]);
    let mut r = Rng::new(5);
    a.traps = Traps::compile(&["TB_Bacon_Secrets_10".into(), "TB_Bacon_Secrets_07".into()]);
    Objective::attach(&mut a, 2, EarthMemory);
    a.b[2].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!((a.n, a.traps.death_len, a.traps.len), (7, 1, 1));
    a.b[3].health = 0;
    settle(&mut a, &mut team(&[]), &mut r).unwrap();
    assert_eq!((a.n, a.traps.death_len, a.b[6].health), (7, 0, 1));
}
#[test]
fn fang_anklet_uses_snapshot_for_existing_and_new_beasts_only() {
    let mut s = power_side("BG35_MagicItem_701");
    s.counters.fang_attack = Some(4);
    assert!(Opening::from_side(&s).objectives.is_empty());
    s.counters.fang_health = Some(6);
    let mut beast = unit("", 2, 3);
    beast.tribes = BEAST;
    let mut a = team(&[beast, unit("", 1, 2)]);
    let mut r = Rng::new(1);
    Opening::from_side(&s).objectives[0]
        .resolve(&mut a, &mut team(&[]), &mut r)
        .unwrap();
    a.summon(2, beast, true, &mut r);
    assert_eq!(
        (a.b[0].attack, a.b[0].health, a.b[1].attack, a.b[2].health),
        (7, 10, 1, 10)
    );
    a.summon(3, beast, true, &mut r);
    assert_eq!((a.b[0].attack, a.b[2].attack, a.b[3].attack), (8, 8, 8));
}

#[test]
fn anklet_resume_does_not_reapply_or_scale_on_overflow() {
    let mut beast = unit("", 6, 8);
    beast.tribes = BEAST;
    let mut a = team(&[beast; 6]);
    let mut r = Rng::new(9);
    a.resume_anklet(Counters {
        fang_attack: Some(4),
        fang_health: Some(6),
        ..Default::default()
    });
    assert_eq!((a.b[0].attack, a.b[0].health), (6, 8));
    a.summon(6, unit("", 1, 1), true, &mut r);
    assert!(!a.summon(7, beast, true, &mut r));
    assert_eq!((a.beast, a.b[0].attack), ((4, 6), 6));
}
#[test]
fn reckoning_needs_three_actual_damage_and_is_consumed_once() {
    let mut a = team(&[unit("", 4, 50), unit("", 5, 50)]);
    let mut b = team(&[unit("", 1, 50)]);
    b.traps = Traps::compile(&["TB_Bacon_Secrets_14".into()]);
    let mut r = Rng::new(9);
    b.b[0].flags = 2 | 512;
    for health in [50, 48] {
        assert!(swing(&mut a, &mut b, 1, &mut r).unwrap());
        assert_eq!(b.b[0].health, health);
        assert!(b.traps.reckoning);
    }
    assert!(!swing(&mut a, &mut b, 2, &mut r).unwrap());
    assert_eq!((a.n, a.b[0].id, b.b[0].health), (1, 1, 45));
    b.b[0].flags = 0;
    assert!(swing(&mut a, &mut b, 1, &mut r).unwrap());
    assert!(!b.traps.reckoning);
}
#[test]
fn reckoning_can_destroy_defender_and_run_its_deathrattle() {
    let mut a = team(&[unit("", 1, 12)]);
    let mut b = team(&[unit("", 3, 50)]);
    let mut r = Rng::new(2);
    a.traps = Traps::compile(&["TB_Bacon_Secrets_14".into()]);
    Objective::attach(&mut b, 0, EarthMemory);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    assert_eq!((a.b[0].health, b.n, b.b[0].attack), (9, 1, 1));
    assert!(b.b[0].is(ELEMENTAL));
}
#[test]
fn reckoning_ignores_allied_damage_and_dead_sources_with_reused_slots() {
    let mut a = team(&[unit("", 4, 10)]);
    let mut b = team(&[unit("", 2, 40)]);
    let mut r = Rng::new(4);
    b.traps = Traps::compile(&["TB_Bacon_Secrets_14".into()]);
    b.damage_from(0, 3, b.b[0], false, true, &mut r);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 1);
    b.damage(0, 4, a.b[0], false, &mut r);
    a.b[0].health = 0;
    Objective::attach(&mut a, 0, EarthMemory);
    settle(&mut a, &mut b, &mut r).unwrap();
    assert!(b.traps.reckoning);
    assert!(a.b[0].is(ELEMENTAL));
}
#[test]
fn fermenter_waits_for_survivors_and_restores_original_order_once() {
    let mut a = team(&[
        unit("", 2, 4),
        unit("", 5, 6),
        unit("", 7, 8),
        unit("", 1, 1),
    ]);
    let mut b = team(&[]);
    let mut r = Rng::new(2);
    a.b[0].flags = 2;
    Objective::attach(&mut a, 1, EarthMemory);
    Objective::parse("BG35_MagicItem_732")
        .unwrap()
        .resolve(&mut a, &mut b, &mut r)
        .unwrap();
    assert_eq!((a.n, a.fermented.len()), (2, 3));
    assert!(a.b[0].is(ELEMENTAL));
    a.b[0].health = 0;
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(
        (a.n, a.b[0].attack, a.b[1].attack, a.b[2].attack),
        (3, 2, 5, 7)
    );
    assert_eq!(a.b[0].flags, 2);
    assert!(a.b[1].dr);
    assert!(a.fermented.is_empty());
    for v in &mut a.b[..a.n] {
        v.health = 0;
    }
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 1);
    assert!(a.b[0].is(ELEMENTAL));
}
#[test]
fn fermenter_respects_rebirth_before_return_and_short_boards() {
    let mut a = team(&[unit("", 4, 6)]);
    let mut b = team(&[]);
    let mut r = Rng::new(2);
    a.b[0].flags = 16;
    Objective::Fermenter
        .resolve(&mut a, &mut b, &mut r)
        .unwrap();
    assert_eq!((a.n, a.b[0].health, a.fermented.len()), (1, 1, 1));
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, a.b[0].health, a.b[0].flags), (1, 6, 16));
}

#[test]
fn frost_jar_marks_three_distinct_elementals_and_scales_with_plays() {
    let mut s = power_side("BG30_MagicItem_952");
    s.counters.elementals_played = Some(6);
    let mut a = team(&[unit("", 2, 3); 6]);
    let mut b = team(&[]);
    let mut r = Rng::new(8);
    a.counters(s.counters);
    for i in 0..4 {
        a.b[i].tribes = ELEMENTAL;
    }
    a.b[4].tribes = ALL;
    Opening::from_side(&s).objectives[0]
        .resolve(&mut a, &mut b, &mut r)
        .unwrap();
    assert_eq!(a.live().iter().filter(|v| v.dr).count(), 3);
    assert!(!a.b[5].dr);
    for v in &mut a.b[..a.n] {
        v.health = 0;
    }
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.n, 3);
    for v in a.live() {
        assert!(v.is(ELEMENTAL));
        assert_eq!((v.attack, v.health, v.tier), (14, 7, 5));
    }
}
#[test]
fn frost_globe_survives_duos_swap_and_repeats_with_titus_only() {
    let mut s = power_side("BG30_MagicItem_952");
    s.continuing = true;
    s.counters.elementals_played = Some(0);
    s.minions[0] = modified("", &[("BG30_MagicItem_952e", 0)]);
    s.minions[0].tribes = ELEMENTAL;
    s.minions.push(minion("BG25_354", 1, 7));
    let o = Opening::from_side(&s);
    assert!(o.objectives.is_empty());
    let mut a = team(&o.board);
    a.prepared = &o.prepared;
    a.counters(o.counters);
    a.b[0].health = 0;
    settle(&mut a, &mut team(&[]), &mut Rng::new(3)).unwrap();
    assert_eq!(a.n, 3);
    assert_eq!(
        a.live()
            .iter()
            .filter(|v| v.is(ELEMENTAL) && v.attack == 2 && v.health == 1)
            .count(),
        2
    );
}
#[test]
fn effigy_matches_mana_not_tier_and_keeps_zero_distinct_from_unknown() {
    let mut s = power_side("TB_Bacon_Secrets_05");
    s.continuing = true;
    let mut zero = minion("", 7, 9);
    zero.mana_cost = Some(0);
    zero.tier = 6;
    let mut five = minion("", 3, 4);
    five.mana_cost = Some(5);
    five.tier = 1;
    let mut reward = zero.clone();
    reward.attack = 90;
    reward.reward_pool = Some("protoss".into());
    s.random_shop = Some(vec![five, zero, reward, minion("", 100, 100)]);
    for (cost, expected) in [
        (Some(0), Some(7)),
        (Some(5), Some(3)),
        (None, None),
        (Some(2), None),
    ] {
        s.minions[0].mana_cost = cost;
        let o = Opening::from_side(&s);
        let mut a = team(&o.board);
        a.traps = o.traps;
        a.pools = o.pools.each_ref().map(Vec::as_slice);
        a.b[0].health = 0;
        settle(&mut a, &mut team(&[]), &mut Rng::new(1)).unwrap();
        assert_eq!(a.live().first().map(|v| v.attack), expected);
        assert_eq!(a.traps.death_len, 0);
    }
}
#[test]
fn effigy_skips_full_board_then_consumes_on_next_death() {
    let mut a = team(&[unit("", 1, 1); 7]);
    let mut b = team(&[]);
    let mut r = Rng::new(2);
    let mut v = unit("", 12, 12);
    v.mana_cost = Some(0);
    let pool = [v];
    a.pools[Pool::EffigyCost as usize] = &pool;
    a.traps = Traps::compile(&["TB_Bacon_Secrets_05".into()]);
    Objective::attach(&mut a, 0, EarthMemory);
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!(a.traps.death_len, 1);
    a.b[1].mana_cost = Some(0);
    a.b[1].health = 0;
    settle(&mut a, &mut b, &mut r).unwrap();
    assert_eq!((a.n, a.b[6].attack, a.traps.death_len), (7, 12, 0));
}

#[test]
fn lion_improves_after_cast_only_while_alive_and_only_for_later_beasts() {
    let mut a = team(&[unit("BG34_PreMadeChamp_004", 2, 2)]);
    let mut r = Rng::new(1);
    let mut beast = unit("", 1, 1);
    beast.tribes = BEAST;
    a.b[0].script = (Some(6), Some(5));
    a.summon(1, beast, true, &mut r);
    a.add_spells(1, &mut r);
    assert_eq!(a.b[0].script.0, Some(6));
    a.spell_cast(&mut r);
    a.summon(2, unit("BG34_PreMadeChamp_004_G", 2, 2), true, &mut r);
    a.spell_cast(&mut r);
    a.summon(3, beast, true, &mut r);
    assert_eq!((a.b[1].attack, a.b[1].health), (7, 6));
    assert_eq!((a.b[3].attack, a.b[3].health), (19, 18));
    a.b[0].health = 0;
    a.spell_cast(&mut r);
    a.summon(4, beast, true, &mut r);
    assert_eq!((a.b[4].attack, a.b[4].health), (13, 13));
}
#[test]
fn deep_beast_current_bonus_survives_upgrade_without_adding_old_progress() {
    let mut a = team(&[unit("BG35_602", 1, 2)]);
    a.b[0].script = (Some(7), Some(9));
    let mut beast = unit("", 1, 1);
    beast.tribes = ALL;
    let mut r = Rng::new(4);
    a.summon(1, beast, true, &mut r);
    a.upgrade_body(0);
    a.summon(2, beast, true, &mut r);
    a.summon(3, beast, true, &mut r);
    assert_eq!((a.b[1].attack, a.b[2].attack, a.b[3].attack), (10, 21, 23));
}
#[test]
fn surviving_golem_adds_one_star_and_has_no_tribe_or_inherited_keywords() {
    let mut a = team(&[unit("BG36_333", 8, 10)]);
    a.b[0].tier = 5;
    a.b[0].flags = 2;
    let mut b = team(&[unit("", 1, 2)]);
    swing(&mut a, &mut b, 1, &mut Rng::new(1)).unwrap();
    assert_eq!(
        (a.b[1].tier, a.b[1].tribes, a.b[1].flags, score(a.live(), 4)),
        (1, 0, 0, 10)
    );
}
#[test]
fn attached_mech_listeners_relay_and_drop_on_plain_rebirth() {
    let mut mech = unit("", 1, 5);
    mech.tribes = MECH;
    let mut boxer = unit("BG26_149", 1, 5);
    boxer.tribes = MECH;
    let mut a = team(&[mech, boxer]);
    let mut rng = Rng::new(4);
    for id in ["BGS_071", "BG37_178"] {
        a.magnetize(0, unit(id, 1, 1), true);
    }
    assert!(a.summon(2, mech, true, &mut rng));
    for i in 0..2 {
        assert_eq!((a.b[i].attack, a.b[i].flags), (5, 2));
    }
    a.damage(0, 1, mech, false, &mut rng);
    assert_eq!(a.spells, (2, 0));
    a.b[0] = a.b[0].original();
    assert!(a.summon(3, mech, true, &mut rng));
    assert_eq!((a.b[0].attack, a.b[1].attack), (1, 7));
}
#[test]
fn attached_boxer_reader_and_lancer_only_watch_future_magnets() {
    let mut mech = unit("", 1, 5);
    mech.tribes = MECH;
    let mut a = team(&[mech, mech]);
    for id in ["BG26_149", "BG31_177", "BG34_175"] {
        a.magnetize(0, unit(id, 1, 1), true);
    }
    assert_eq!((a.b[0].attack, a.b[1].attack), (7, 1));
    a.magnetize(1, mech, true);
    assert_eq!((a.b[0].attack, a.b[1].attack), (21, 15));
}
#[test]
fn attached_targeted_spells_and_golden_defense_keep_host_text() {
    let mut mech = unit("", 1, 20);
    mech.tribes = MECH;
    let mut a = team(&[mech, unit("", 1, 3), unit("", 1, 3)]);
    let mut rng = Rng::new(2);
    for id in ["BG37_173", "BG36_640", "BG37_182_G"] {
        a.magnetize(0, unit(id, 1, 1), true);
    }
    a.targeted_once(103796, 1, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health), (11, 28));
    attack_target(&mut team(&[unit("", 1, 30)]), &mut a, 1, 1, &mut rng).unwrap();
    assert_eq!((a.b[1].flags, a.b[2].flags), (2, 2));
}
#[test]
fn visible_opening_enchantments_survive_copy_without_reapplying_objectives() {
    let mut prepared = vec![];
    let mut u = Unit::compile_snapshot(
        &modified(
            "",
            &[
                ("BG20_HERO_282e2", 0),
                ("BG30_MagicItem_411e", 0),
                ("BG30_MagicItem_952e", 0),
            ],
        ),
        &mut vec![],
        &mut prepared,
        &mut vec![],
        0,
    );
    u.tribes = ALL;
    let mut a = team(&[u, unit("", 1, 4)]);
    a.prepared = &prepared;
    let mut b = team(&[]);
    let mut rng = Rng::new(5);
    for id in ["BG20_HERO_282p", "BG30_MagicItem_411", "BG30_MagicItem_952"] {
        Objective::parse(id)
            .unwrap()
            .apply(&mut a, &mut b, &mut rng);
    }
    assert!(!a.b[1].dr);
    a.copy_rattles(1, a.b[0], 1);
    assert_eq!(a.rattles(a.b[1].extra).len(), 3);
    a.trigger(a.b[1], 1, &mut b, &mut rng);
    assert_eq!(
        (a.b[0].attack, a.b[0].health, a.generated_slots.len()),
        (3, 13, 2)
    );
}
#[test]
fn attached_missions_count_independently_of_host_and_each_other() {
    let mut m = unit("", 1, 4);
    m.tribes = MECH;
    let pool = [m];
    let mut a = team(&[m]);
    a.pools[Pool::Magnetic as usize] = &pool;
    let mut rng = Rng::new(4);
    a.b[0].script.0 = Some(17);
    a.magnetize(0, unit("BG37_180", 1, 1), true);
    for i in 0..7 {
        if i == 1 {
            a.magnetize(0, unit("BG37_180_G", 1, 1), true);
        }
        a.grant(0, 2);
        a.damage(0, 1, m, false, &mut rng);
        assert_eq!(
            a.held().len(),
            match i {
                0..=3 => 0,
                4 => 2,
                _ => 6,
            }
        );
    }
    assert_eq!(a.b[0].script.0, Some(17));
}
#[test]
fn attached_prototype_waits_and_hammer_scales_with_next_magnet() {
    let mut m = unit("", 1, 4);
    m.tribes = MECH;
    let mut a = team(&[m; 7]);
    let mut rng = Rng::new(4);
    a.magnetize(0, unit("BG37_019", 1, 1), true);
    a.magnetize(0, unit("BG37_018_G", 1, 1), true);
    a.grant(0, 2);
    a.available_space(&mut rng);
    assert_eq!(a.automatons, 0);
    a.n = 5;
    a.available_space(&mut rng);
    a.available_space(&mut rng);
    assert_eq!((a.n, a.b[1].gold, a.b[1].flags), (6, true, 2));
    a.damage(0, 1, m, false, &mut rng);
    assert_eq!((a.b[2].attack, a.b[2].health), (3, 6));
}
#[test]
fn attached_rally_grows_on_each_attack_without_overwriting_script() {
    let mut m = unit("", 1, 4);
    m.tribes = MECH;
    let mut a = team(&[m]);
    let mut rng = Rng::new(4);
    a.b[0].script.0 = Some(3);
    a.magnetize(0, unit("BG34_320", 1, 1), true);
    let mut b = team(&[unit("", 1, 100)]);
    for expected in [10, 26] {
        swing(&mut a, &mut b, 1, &mut rng).unwrap();
        assert_eq!(a.b[0].attack, expected);
    }
    assert_eq!(a.b[0].script.0, Some(3));
}
#[test]
fn known_ship_crew_is_ordered_copyable_and_independent_of_board_space() {
    let mut side = power_side("");
    let mut ship = minion("BG34_Giant_074t_G", 4, 4);
    let mut first = minion("BG37_232", 4, 3);
    first.tribes = 128;
    let mut second = minion("BG33_826", 7, 8);
    second.tribes = 128;
    ship.crew = Some(vec![first, minion("", 22, 22), second]);
    side.minions = vec![ship];
    let o = Opening::from_side(&side);
    let mut a = team(&[unit("", 1, 1); 6]);
    a.stored = o.stored;
    a.copy_rattles(0, o.board[0], 1);
    let mut rng = Rng::new(1);
    assert_eq!(a.trigger(a.b[0], 1, &mut team(&[]), &mut rng), 1);
    assert_eq!(
        (a.b[1].attack, a.held().len(), a.held()[1].attack),
        (4, 2, 7)
    );
    assert_eq!(a.trigger(o.board[0], 1, &mut team(&[]), &mut rng), 0);
    assert_eq!(a.held().len(), 4);
    let empty = unit("BG34_Giant_074t", 3, 3);
    a.trigger(empty, 0, &mut team(&[]), &mut rng);
    assert_eq!(a.held().len(), 4);
}
#[test]
fn sale_satellite_uses_bonus_flags_and_doll_passes_one_copy() {
    let mut bot = unit("BG37_Giant_170_G", 14, 18);
    bot.flags = 1 | 2 | 16;
    bot.base.2 = 1;
    let mut a = team(&[bot, unit("BGDUO_115_G", 7, 9)]);
    let mut r = Rng::new(4);
    a.sell(0, &mut r);
    a.sell(0, &mut r);
    assert_eq!(
        (a.held().len(), a.held()[0].flags, a.held()[1].attack),
        (2, 19, 14)
    );
    assert_eq!((a.gifts.minions, a.gifts.health), (1, 9));
}
#[test]
fn sale_singleton_distinguishes_printed_cards_and_clears_buffs() {
    let mut single = unit("BG26_147", 3, 4);
    single.buff(4, 5);
    let mut a = team(&[
        unit("TB_BaconShop_HERO_91_Buddy_G", 2, 2),
        unit("BG26_146", 1, 1),
        unit("BG26_146_G", 2, 2),
        single,
    ]);
    a.sell(0, &mut Rng::new(3));
    assert_eq!(
        (a.held().len(), a.held()[0].attack, a.held()[1].health),
        (2, 3, 4)
    );
}
#[test]
fn sale_hats_transfer_only_accumulated_hats_and_dark_scout_defaults_to_two() {
    let mut a = team(&[
        unit("BG37_Giant_895", 7, 7),
        unit("TB_BaconShop_HERO_36_Buddy_G", 4, 4),
        unit("", 1, 1),
    ]);
    let mut one = unit("", 1, 1);
    one.tier = 1;
    let shop = [one, unit("", 5, 5)];
    a.pools[Pool::Shop as usize] = &shop;
    let mut rng = Rng::new(2);
    a.sell(0, &mut rng);
    assert_eq!((a.held()[0].attack, a.b[0].attack), (5, 8));
    assert_eq!(a.missing_pools, 1 << Pool::DarkGift as u8);
    a.sell(0, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health), (5, 5));
}
#[test]
fn zerg_discovery_sets_stats_without_polluting_shop_or_replacing_printed_text() {
    let mut bug = minion("BG31_HERO_811t5", 2, 2);
    bug.reward_pool = Some("zerg".into());
    let mut larva = bug.clone();
    larva.card = "BG31_HERO_811t".into();
    let pools = compile_pools(&[bug, larva]);
    assert!(pools[Pool::Shop as usize].is_empty());
    assert_eq!(pools[Pool::Zerg as usize].len(), 1);
    let mut a = team(&[unit("BG31_HERO_811_Buddy_G", 2, 2)]);
    a.pools[Pool::Zerg as usize] = &pools[Pool::Zerg as usize];
    a.sell(0, &mut Rng::new(1));
    assert_eq!(a.held().len(), 2);
    for u in a.held() {
        assert_eq!((u.attack, u.health, u.kind, u.dr), (6, 6, Bomb, true));
    }
}
#[test]
fn monkey_sale_consumes_spell_progress_and_only_prizes_use_hand_slots() {
    let mut a = team(&[
        unit("TB_BaconShop_HERO_38_Buddy_G", 1, 1),
        unit("BG36_344", 1, 2),
        unit("TB_BaconShop_HERO_94_Buddy_G", 1, 1),
        unit("BG24_HERO_100_Buddy_G", 1, 1),
        unit("", 1, 1),
    ]);
    a.b[0].script = (Some(1), Some(4));
    a.b[4].tribes = 128;
    let mut r = Rng::new(1);
    a.spell_cast(&mut r);
    a.sell(0, &mut r);
    assert_eq!((a.b[3].attack, a.b[3].health), (7, 7));
    a.sell(1, &mut r);
    a.sell(1, &mut r);
    assert_eq!((a.b[1].attack, a.b[1].health), (13, 13));
    assert!(a.held().is_empty());
    assert_eq!(a.generated_slots, [UNKNOWN_REWARD, UNKNOWN_REWARD]);
}
#[test]
fn buddy_sales_use_separate_seats_and_do_not_auto_magnetize() {
    let mut own = minion("BG31_HERO_802_Buddy", 3, 5);
    own.tribes = MECH;
    own.magnetic = true;
    own.reward_pool = Some("own_buddy".into());
    let mut partner = minion("BG31_HERO_811_Buddy", 5, 6);
    partner.reward_pool = Some("partner_buddy".into());
    let pools = compile_pools(&[own, partner]);
    for pool in [Pool::Shop, Pool::Mech, Pool::Magnetic] {
        assert!(pools[pool as usize].is_empty());
    }
    let mut a = team(&[
        unit("TB_BaconShop_HERO_40_Buddy_G", 2, 3),
        unit("BGDUO_HERO_100_Buddy", 2, 3),
        unit("", 4, 8),
    ]);
    a.b[2].tribes = MECH;
    let mut rng = Rng::new(2);
    for pool in [Pool::OwnBuddy, Pool::PartnerBuddy] {
        let i = pool as usize;
        a.pools[i] = &pools[i];
    }
    a.sell(0, &mut rng);
    a.sell(0, &mut rng);
    assert_eq!(
        a.held().iter().map(|u| u.kind).collect::<Vec<_>>(),
        vec![Probius, Probius, SellZerg]
    );
    assert!(!a.b[0].gold);
    let part = a.held()[0];
    a.magnetize(0, part, true);
    assert_eq!((a.b[0].gold, a.b[0].attack, a.b[0].health), (true, 11, 21));
}
#[test]
fn missing_buddy_cannot_use_other_seat_or_overflow_hand() {
    let mut a = team(&[
        unit("BGDUO_HERO_100_Buddy", 2, 3),
        unit("TB_BaconShop_HERO_40_Buddy_G", 2, 3),
    ]);
    let pool = [unit("BG31_HERO_802_Buddy", 1, 2)];
    a.pools[Pool::OwnBuddy as usize] = &pool;
    a.slots = &[-1; 9];
    let mut rng = Rng::new(6);
    a.sell(0, &mut rng);
    assert!(a.held().is_empty());
    a.sell(0, &mut rng);
    assert_eq!(a.held().len(), 1);
}
#[test]
fn refresh_sale_invalidates_eaten_slots_and_never_reuses_stale_offers() {
    let row = [unit("", 99, 99); 2];
    let mut high = unit("", 40, 40);
    high.tier = 5;
    let pool = [unit("", 3, 4), high];
    let mut rng = Rng::new(4);
    let mut a = team(&[unit("BG37_232", 4, 3), unit("BG37_232_G", 8, 6)]);
    a.tavern = &row;
    a.pools[Pool::Shop as usize] = &pool;
    a.eaten = 3;
    a.sell(0, &mut rng);
    a.buff_offers(2, 2, |_| true);
    assert_eq!(a.take_offer(&mut rng).unwrap().attack, 5);
    a.pools[Pool::Shop as usize] = &[];
    a.sell(0, &mut rng);
    assert!(a.take_offer(&mut rng).is_none());
    assert_eq!(row[0].attack, 99);
}
#[test]
fn special_mech_discovery_obeys_tier_and_applies_after_merging_only_once() {
    for (id, tier, expected) in [
        ("BG31_HERO_802_Buddy", 4, (9, 12, true)),
        ("BG34_Giant_677", 5, (12, 16, false)),
    ] {
        let mut part = minion(id, 3, 4);
        part.tribes = MECH;
        part.tier = tier;
        part.magnetic = true;
        let pools = compile_pools(&[part]);
        let mut a = team(&[unit("BG29_503", 1, 1), unit("", 3, 4)]);
        a.b[1].tribes = MECH;
        a.pools[Pool::Magnetic as usize] = &pools[Pool::Magnetic as usize];
        let mut r = Rng::new(1);
        a.tier = tier - 1;
        a.battlecry(1, &mut r);
        assert_eq!((a.b[1].attack, a.b[1].health), (3, 4));
        a.tier = tier;
        a.battlecry(1, &mut r);
        assert_eq!((a.b[1].attack, a.b[1].health, a.b[1].gold), expected);
        assert!(a.held().is_empty());
    }
    let mut a = team(&[unit("", 2, 4)]);
    a.b[0].tribes = MECH;
    a.magnetize(0, unit("BG34_Giant_677_G", 2, 3), true);
    assert_eq!((a.b[0].attack, a.b[0].health), (12, 21));
}
#[test]
fn chest_opens_at_full_hand_and_only_typed_eligible_prizes_enter_hand() {
    let mut a = team(&[unit("BG36_520_G", 1, 1), unit("BG34_Giant_327", 1, 2)]);
    a.b[0].tribes = 128;
    let mut pirate = unit("", 3, 5);
    pirate.tribes = 128;
    pirate.premium = (8, 11);
    let mut high = pirate;
    high.tier = 6;
    let pool = [unit("", 99, 99), pirate, high];
    a.pools[Pool::Shop as usize] = &pool;
    a.slots = &[-1, -1, -1, -1, -1, -1, -1, -1, -1, -5];
    let mut r = Rng::new(4);
    a.battlecry(1, &mut r);
    assert_eq!(a.held().len(), 1);
    let v = a.held()[0];
    assert_eq!((v.gold, v.attack, v.health), (true, 8, 11));
    assert_eq!((a.b[0].attack, a.b[0].health), (3, 4));
    a.battlecry(1, &mut r);
    assert!(a.generated_slots.is_empty());
    assert_eq!(a.adjusted_slots.as_ref().unwrap()[9], 0);
    assert!(!a.room_for_reward());
}
#[test]
fn chest_progress_survives_discard_copy_and_is_private_to_each_trial() {
    let mut a = team(&[unit("BG37_Giant_529", 2, 3)]);
    let mut r = Rng::new(2);
    let slots = [-1, -6];
    a.slots = &slots;
    a.chest(2, &mut r);
    assert!(a.discard_pair());
    assert!(a.generated_slots.contains(&-4));
    a.chest(1, &mut r);
    assert_eq!(a.generated_slots, [-1, -1]);
    assert_eq!(slots, [-1, -6]);
    a.chest(1, &mut r);
    assert_eq!(a.generated_slots.last(), Some(&-8));
}
#[test]
fn chest_rally_and_rattle_combine_and_hidden_timer_does_not_invent_rewards() {
    let mut a = team(&[unit("BG37_Giant_230_G", 2, 30)]);
    let mut b = team(&[unit("", 1, 40)]);
    let mut r = Rng::new(1);
    a.battlecry(1, &mut r);
    swing(&mut a, &mut b, 1, &mut r).unwrap();
    a.trigger(a.b[0], 1, &mut b, &mut r);
    assert_eq!(a.generated_slots, [-4]);
    a.battlecry(1, &mut r);
    assert_eq!(a.generated_slots, [-1]);
    let mut hidden = team(&[]);
    hidden.slots = &[-2];
    hidden.chest(2, &mut r);
    assert!(hidden.generated_slots.is_empty());
}
#[test]
fn spell_copies_respect_remaining_charges_and_gems_use_independent_partner_count() {
    let mut a = team(&[
        unit("BG34_PreMadeChamp_200_G", 2, 2),
        unit("BG34_PreMadeChamp_200", 1, 1),
        unit("BG20_HERO_103_Buddy", 1, 1),
    ]);
    a.b[0].script.0 = Some(1);
    a.b[1].script.0 = Some(0);
    let mut r = Rng::new(3);
    a.spell_cast(&mut r);
    a.spell_cast(&mut r);
    assert_eq!(a.generated_slots.len(), 2);
    a.trigger(unit("BGDUO_111_G", 1, 1), 0, &mut team(&[]), &mut r);
    assert_eq!((a.generated_slots.len(), a.gifts.other), (6, 2));
    a.hand_incomplete = true;
    a.trigger(unit("BGDUO_111", 1, 1), 0, &mut team(&[]), &mut r);
    assert_eq!((a.generated_slots.len(), a.gifts.other), (6, 3));
}
#[test]
fn refreshed_shop_keeps_persistent_buffs_but_drops_old_offer_only_spells() {
    let mut a = team(&[
        unit("BG27_016", 1, 1),
        unit("BG31_815_G", 1, 1),
        unit("BG35_152", 1, 1),
        unit("BG28_707", 1, 1),
        unit("BG36_762", 1, 1),
        unit("BG32_873", 1, 1),
        unit("BG37_232", 1, 1),
    ]);
    let mut v = unit("", 2, 4);
    v.tribes = ELEMENTAL;
    let row = [v];
    a.tavern = &row;
    a.pools[Pool::Shop as usize] = &row;
    let mut r = Rng::new(1);
    for id in 1..=3 {
        a.battlecry(id, &mut r);
    }
    a.targeted_spell(103796, 5, &mut r);
    a.hurt_hero(3);
    // Isolate the temporary buff from the separate Azerite spell listener.
    a.buff_offers(1, 2, |_| true);
    a.sell(6, &mut r);
    let x = a.take_offer(&mut r).unwrap();
    assert_eq!((x.attack, x.health), (26, 29));
    assert_eq!(row[0].attack, 2);
}
#[test]
fn staff_filters_tribes_and_refresh_bonuses_trigger_once_per_refresh() {
    let mut a = team(&[unit("", 1, 1), unit("BG36_344", 2, 3)]);
    a.b[0].tribes = 128;
    let mut pirate = unit("", 2, 4);
    pirate.tribes = 128;
    let mut high = pirate;
    high.tier = 6;
    high.attack = 99;
    let pool = [unit("", 40, 40), pirate, high];
    a.tavern = &pool;
    a.pools[Pool::Shop as usize] = &pool;
    let mut r = Rng::new(9);
    a.student_spell(126909, &mut r);
    a.student_spell(126909, &mut r);
    for _ in 0..2 {
        a.cast_preferred(100911, Some(1), &mut r);
        let row = a.modified_offers.as_ref().unwrap();
        assert!(row.iter().all(|x| x.is(128) && x.tier == 2));
        assert_eq!(row.iter().map(|v| v.attack).sum::<i32>(), 26);
    }
    a.student_spell(100910, &mut r);
    assert_eq!(a.b[0].attack, 3);
    assert!(a.generated_slots.is_empty());
}
#[test]
fn ooze_history_follows_new_cards_and_buffs_sleeping_god_once() {
    let mut old = unit("BG36_305", 2, 1);
    old.script = (Some(12), Some(6));
    let hand = [old];
    let mut t = team(&[unit("BG37_514_G", 1, 1)]);
    t.hand = &hand;
    t.slots = &[0];
    t.seed_hand_growth();
    let mut god = unit("BGFYM_000", 2, 3);
    god.script.0 = Some(3);
    t.prepare_god(Some(god));
    let mut rng = Rng::new(1);
    t.battlecry(1, &mut rng);
    assert!(t.discard_pair());
    assert_eq!((t.b[0].attack, t.b[0].health), (27, 14));
    assert_eq!((t.sleeping[0].0.attack, t.sleeping[0].0.health), (28, 16));
    t.add_spells(1, &mut rng);
    assert!(t.discard_pair());
    assert_eq!((t.b[0].attack, t.b[0].health), (43, 22));
    assert_eq!(hand[0].script, (Some(12), Some(6)));
}
#[test]
fn expired_ooze_tags_do_not_zero_first_discard() {
    let mut old = unit("BG36_305", 2, 1);
    old.script = (Some(0), Some(0));
    let hand = [old];
    let mut t = team(&[unit("", 1, 1)]);
    t.hand = &hand;
    t.slots = &[0, -1];
    t.seed_hand_growth();
    assert!(t.discard_pair());
    assert_eq!((t.b[0].attack, t.b[0].health), (3, 2));
}
#[test]
fn golden_growth_doubles_only_the_known_aura_and_copies_keep_it_once() {
    for (card, a, h) in [
        ("BG37_Giant_523", 8, 8),
        ("BGDUO31_208", 4, 4),
        ("BG37_007", 3, 6),
    ] {
        let mut t = team(&[unit(card, 1, 1)]);
        let mut rng = Rng::new(4);
        t.gain(0, 5, 7);
        t.add_spells(2, &mut rng);
        assert!(t.discard_pair());
        t.scribe_died();
        t.hurt_hero(3);
        t.upgrade_body(0);
        let expected = (7 + 2 * a, 9 + 2 * h);
        assert_eq!((t.b[0].attack, t.b[0].health), expected, "{card}");
        t.add_cards(1, Some(t.b[0]), &mut rng);
        assert!(t.pull(unit("", 1, 1), 1, &mut rng));
        assert_eq!((t.b[1].attack, t.b[1].health), expected, "{card}");
    }
}
#[test]
fn long_discard_chain_keeps_pair_identity_and_expires_old_reserves() {
    let hand = [unit("", 90, 90)];
    let mut t = team(&[unit("BG31_835", 1, 1)]);
    t.hand = &hand;
    t.slots = &[0, -1];
    assert!(t.discard_pair());
    let mut rng = Rng::new(1);
    for _ in 0..50 {
        t.add_cards(2, Some(unit("", 1, 1)), &mut rng);
        assert!(t.discard_pair());
    }
    assert!(!t.exhausted);
    assert_eq!(t.held()[0].attack, 90);
    assert_ne!(t.spent & 1, 0);
    t.add_cards(1, Some(unit("", 3, 4)), &mut rng);
    t.add_cards(1, Some(unit("", 7, 8)), &mut rng);
    t.reserves.push((1, t.generated_slots[0] as usize));
    assert!(t.summon(1, unit("BG37_Giant_529", 1, 1), true, &mut rng));
    assert!(t.discard_pair());
    let attacks: Vec<_> = t
        .generated_slots
        .iter()
        .map(|&i| t.held()[i as usize].attack)
        .collect();
    assert_eq!(attacks, vec![7, 3]);
    t.trigger(t.b[0], 0, &mut Team::default(), &mut rng);
    assert_eq!(t.n, 2);
}
#[test]
fn discarded_gems_return_as_ordinary_spells_without_another_generation_event() {
    let mut t = team(&[
        unit("BG20_HERO_103_Buddy", 1, 1),
        unit("BG37_Giant_529", 1, 1),
    ]);
    t.receive_gems(1, &mut Rng::new(1));
    assert_eq!(t.generated_slots, [-1, -1]);
    assert!(t.discard_pair());
    assert_eq!(t.generated_slots, [-1, -1]);
}
#[test]
fn known_capacity_with_hidden_identity_never_skips_an_unknown_discard() {
    let mut t = team(&[unit("BG37_516", 1, 1)]);
    t.hand_incomplete = true;
    t.slots = &[-1, -1, -1, -1, -1, -1, -1, -1, -9];
    t.b[0].script.0 = Some(2);
    t.add_spells(3, &mut Rng::new(1));
    assert_eq!(t.generated_slots, [-1]);
    assert_eq!(t.b[0].script.0, Some(1));
    assert!(!t.discard_pair());
    assert_eq!((t.consumed, t.discard_count), (0, 0));
    assert_eq!(t.generated_slots, [-1]);
}
#[test]
fn visible_pair_above_hidden_slot_advances_hand_listeners_on_return() {
    let mut t = team(&[
        unit("BG37_516_G", 1, 1),
        unit("BG37_Giant_529", 1, 1),
        unit("BG34_Giant_327", 1, 1),
    ]);
    t.b[2].tribes = 128;
    t.hand_incomplete = true;
    t.slots = &[-9, -1, -1];
    t.b[0].script.0 = Some(2);
    assert!(t.discard_pair());
    assert_eq!(t.spells, (10, 10));
    assert_eq!((t.b[2].attack, t.b[2].health), (5, 7));
    assert_eq!(t.generated_slots, [-1, -1]);
}
#[test]
fn pitcher_history_reaches_hand_later_draw_and_golden_sale_once() {
    let mut fire = unit("BG31_816", 4, 3);
    fire.script.0 = Some(4);
    let hand = [unit("BG31_816_G", 8, 6), unit("BG31_818", 3, 4)];
    let mut t = team(&[fire, unit("", 1, 1)]);
    t.hand = &hand;
    t.slots = &[0, 1];
    t.seed_hand_growth();
    let mut r = Rng::new(4);
    t.sell(0, &mut r);
    assert_eq!(t.held()[0].script.0, Some(10));
    assert_eq!(t.held()[1].script.1, None);
    t.add_cards(1, Some(unit("BG31_816", 4, 3)), &mut r);
    assert_eq!(t.held()[2].script.0, Some(5));
    assert!(t.pull(unit("", 1, 1), 1, &mut r));
    t.sell(1, &mut r);
    assert_eq!((t.b[0].attack, t.b[0].health), (15, 1));
    assert_eq!(t.held()[2].script.0, Some(6));
    assert_eq!(hand[0].script.0, None);
}
#[test]
fn combat_mission_uses_remaining_then_live_target_then_observed_default() {
    let mut r = Rng::new(1);
    let seven = [unit("", 1, 1)];
    let mut t = team(&[
        unit("BG37_324", 1, 1),
        unit("BG37_863", 1, 60),
        unit("BG36_763", 1, 1),
    ]);
    t.pools[Pool::Seven as usize] = &seven;
    t.damage_reward(0, 39, &mut r);
    t.damage(1, 14, Unit::default(), false, &mut r);
    assert!(t.generated_slots.is_empty());
    t.damage_reward(0, 1, &mut r);
    t.damage(1, 1, Unit::default(), false, &mut r);
    assert_eq!(t.generated_slots, [0, -1]);
    t.b[2].script = (None, Some(32));
    t.damage_reward(2, 30, &mut r);
    assert_eq!(t.b[2].script.0, Some(2));
    t.damage_reward(2, 2, &mut r);
    t.damage_reward(2, 50, &mut r);
    assert_eq!(t.generated_slots, [0, -1, -1]);
}
#[test]
fn a_lost_shield_is_not_a_completed_mission_but_script_completion_survives() {
    let mut pending = unit("BG35_814", 3, 6);
    pending.flags = 2;
    pending.script = (Some(7), Some(0));
    let mut done = unit("BG35_814", 3, 6);
    done.script = (Some(7), Some(1));
    let mut t = team(&[pending, done]);
    t.damage(0, 1, Unit::default(), true, &mut Rng::new(3));
    t.buff(3, 0, |_| true);
    assert_eq!(t.b[0].flags, 0);
    t.buff(1, 0, |_| true);
    assert_eq!((t.b[0].flags, t.b[1].flags), (2, 0));
}
#[test]
fn completed_hand_summon_does_not_repeat_full_board_reward() {
    let mut t = team(&[unit("", 1, 1); 6]);
    let mut done = unit("BG37_400", 1, 1);
    done.script = (Some(0), Some(2));
    t.summon(6, done, true, &mut Rng::new(1));
    assert_eq!((t.b[0].attack, t.b[0].health), (1, 1));
}
#[test]
fn golden_full_board_reward_scales_without_resetting_progress() {
    let mut t = team(&[unit("", 1, 1); 6]);
    t.b[0] = unit("BG37_400", 1, 1);
    t.b[0].script = (Some(1), Some(2));
    t.upgrade_body(0);
    t.summon(6, unit("", 1, 1), true, &mut Rng::new(1));
    assert_eq!((t.b[6].attack, t.b[6].health), (5, 3));
}
#[test]
fn generated_water_is_a_real_duplicate_for_singleton_discovery() {
    let mut t = team(&[
        unit("BGS_115", 1, 1),
        unit("BGS_115t", 3, 3),
        unit("TB_BaconShop_HERO_91_Buddy", 1, 1),
    ]);
    let mut rng = Rng::new(2);
    t.sell(0, &mut rng);
    assert!(t.pull(unit("", 1, 1), 2, &mut rng));
    t.sell(1, &mut rng);
    assert_eq!(t.held().len(), 1);
}
#[test]
fn attached_growth_resolves_individual_events_and_copied_hosts_diverge() {
    let mut m = unit("", 1, 100);
    m.tribes = MECH;
    let mut a = team(&[m, unit("TB_BaconShop_HERO_52_Buddy", 0, 10)]);
    let mut rng = Rng::new(1);
    let mut part = unit("BG34_320_G", 1, 1);
    part.script = (Some(12), Some(14));
    part.growth_step = 4;
    a.magnetize(0, part, true);
    let mut enemy = team(&[unit("", 0, 1000)]);
    let initial = a.b[0];
    swing(&mut a, &mut enemy, 1, &mut rng).unwrap();
    assert_eq!(
        (
            a.b[0].attack - initial.attack,
            a.b[0].health - initial.health
        ),
        (28, 34)
    );
    assert_eq!(a.b[0].magnetic_text.rallies, 1);
    a.summon(2, a.b[0], false, &mut rng);
    swing(&mut a, &mut enemy, 1, &mut rng).unwrap();
    assert_eq!(a.b[2].magnetic_text.rallies, 1);
    assert_eq!(a.b[0].magnetic_text.rallies, 2);
    assert!(!a.b[0].plain_copy().magnetic_text.has_rally);
}
#[test]
fn two_attached_hammers_scale_from_their_own_installation_and_trigger_twice() {
    let mut m = unit("", 1, 10);
    m.tribes = MECH;
    let mut a = team(&[m, unit("TB_BaconShop_HERO_52_Buddy", 1, 5)]);
    let mut rng = Rng::new(2);
    a.magnetize(0, unit("BG37_019", 1, 1), true);
    a.magnetize(0, unit("BG37_019_G", 1, 1), true);
    a.magnetize(0, unit("", 1, 1), true);
    let before = a.b[0];
    a.grant(0, 2);
    a.damage(0, 1, m, false, &mut rng);
    assert_eq!(
        (a.b[0].attack - before.attack, a.b[0].health - before.health),
        (7, 9)
    );
}
#[test]
fn attached_reader_uses_one_scaled_event_and_warp_reader_only_buffs_mechs() {
    let mut m = unit("", 1, 5);
    m.tribes = MECH;
    let mut t = team(&[m, m, unit("", 1, 1)]);
    let mut part = unit("BG34_Giant_120_G", 1, 1);
    part.script = (Some(12), Some(10));
    t.magnetize(0, part, true);
    t.magnetize(0, unit("BG31_177_G", 1, 1), true);
    let before = t.b[1];
    t.magnetize(1, unit("", 1, 1), true);
    assert_eq!(
        (t.b[1].attack - before.attack, t.b[1].health - before.health),
        (19, 13)
    );
    assert_eq!((t.b[2].attack, t.b[2].health), (1, 1));
}
#[test]
fn traveler_three_and_mothership_four_use_separate_reward_pools() {
    let mut t = team(&[
        unit("BG34_Giant_605", 1, 2),
        unit("BG34_Giant_598_G", 2, 4),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 1),
    ]);
    let mut r = Rng::new(9);
    let warp = [unit("", 3, 1)];
    let ship = [unit("", 7, 2)];
    t.pools[Pool::MinorWarp as usize] = &warp;
    t.pools[Pool::Protoss as usize] = &ship;
    settle(&mut t, &mut team(&[]), &mut r).unwrap();
    assert_eq!(t.held().iter().map(|u| u.attack).collect::<Vec<_>>(), [3]);
    t.b[2].health = 0;
    settle(&mut t, &mut team(&[]), &mut r).unwrap();
    assert_eq!(
        t.held().iter().map(|u| u.attack).collect::<Vec<_>>(),
        [3, 7, 7]
    );
}
#[test]
fn hand_aura_changes_highest_health_pick_without_doubling_on_summon() {
    let mut t = team(&[unit("BG37_328", 1, 1), unit("BG34_692", 1, 1)]);
    let mut beast = unit("", 12, 4);
    beast.tribes = BEAST | UNDEAD;
    let hand = [beast, unit("", 5, 6)];
    t.hand = &hand;
    t.slots = &[0, 1];
    t.counters(Counters {
        undead_attack: 10,
        ..Default::default()
    });
    let mut r = Rng::new(1);
    t.targeted_spell(104440, 1, &mut r);
    assert!(t.pull(unit("BG34_Giant_071", 1, 1), 2, &mut r));
    assert_eq!((t.b[2].attack, t.b[2].health), (18, 7));
    assert_eq!(hand[0].attack, 12);
}
#[test]
fn spell_listeners_keep_repeated_and_scaled_golden_bonuses_distinct() {
    let mut t = team(&[
        unit("BG27_005_G", 1, 1),
        unit("BG36_111_G", 1, 1),
        unit("TB_BaconShop_HERO_52_Buddy", 1, 1),
        unit("", 1, 1),
    ]);
    t.b[0].script = (Some(2), Some(99));
    t.b[1].script = (Some(8), Some(7));
    t.spell_cast(&mut Rng::new(1));
    assert_eq!((t.b[3].attack, t.b[3].health), (13, 11));
}
#[test]
fn carrier_uses_second_script_for_both_stats_when_first_is_absent() {
    let mut t = team(&[
        unit("BG31_HERO_802pt1", 1, 1),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
        unit("", 1, 0),
    ]);
    t.b[0].script = (None, Some(21));
    settle(&mut t, &mut team(&[]), &mut Rng::new(1)).unwrap();
    assert_eq!((t.b[1].attack, t.b[1].health), (21, 21));
}
#[test]
fn attached_fitness_only_counts_later_absorptions_on_its_host() {
    let mut m = unit("", 1, 1);
    m.tribes = MECH;
    let mut t = team(&[m, m]);
    t.magnetize(0, unit("BG37_170", 1, 1), true);
    t.magnetize(1, m, true);
    t.magnetize(0, unit("BG37_170_G", 1, 1), true);
    t.magnetize(0, m, true);
    assert_eq!(t.b[0].attack, 4);
    t.magnetize(0, m, true);
    assert_eq!(t.b[0].attack, 10);
    t.magnetize(0, m, true);
    assert_eq!((t.b[0].attack, t.b[0].health), (33, 33));
    t.magnetize(0, m, true);
    assert_eq!(t.b[0].attack, 34);
}
#[test]
fn boxer_relay_uses_new_listener_once_in_either_board_order() {
    let mut m = unit("", 1, 1);
    m.tribes = MECH;
    let mut boxer = unit("BG26_149", 1, 1);
    boxer.tribes = MECH;
    for (board, j) in [([m, boxer], 0), ([boxer, m], 1)] {
        let mut t = team(&board);
        t.magnetize(j, unit("BG31_177", 1, 1), true);
        assert_eq!((t.b[j].attack, t.b[1 - j].attack), (2, 5));
    }
}
#[test]
fn golden_limits_preserve_spent_uses_and_distinguish_double_payouts() {
    for id in [
        "BG37_Giant_811",
        "BG37_Giant_529",
        "BG37_110",
        "BG34_PreMadeChamp_200",
        "BG37_Giant_524",
    ] {
        let mut v = unit(id, 1, 1);
        let cap = if v.kind == OozeSpell { 2 } else { 3 };
        v.script = (Some(0), Some(cap));
        v.upgrade();
        let extra = if matches!(v.kind, GemResilience | DiscardCopy) {
            3
        } else {
            0
        };
        for _ in 0..extra {
            assert!(v.use_charge(3));
        }
        assert!(!v.use_charge(3));
        v.upgrade();
        assert!(!v.use_charge(3));
    }
}
#[test]
fn live_mission_payout_and_sales_cycle_are_independent() {
    let mut m = unit("", 1, 1);
    m.tribes = 8 | ELEMENTAL;
    let mut t = team(&[
        unit("BG34_Giant_320", 1, 1),
        unit("BG34_Giant_676", 1, 1),
        m,
        m,
        m,
    ]);
    t.b[0].script = (Some(1), Some(2));
    t.b[0].reward = (5, 3);
    t.b[0].upgrade();
    t.b[1].script = (Some(1), Some(3));
    let pool = [m];
    t.pools[Pool::Element as usize] = &pool;
    let mut rng = Rng::new(1);
    for _ in 0..3 {
        t.sell(2, &mut rng);
    }
    assert_eq!(t.spells, (20, 12));
    assert_eq!(t.held().len(), 1);
    assert_eq!((t.b[0].script.0, t.b[1].script.0), (Some(2), Some(1)));
}
#[test]
fn golden_witch_uses_snapshot_reward_once_without_resetting_progress() {
    let mut m = minion("BG37_037", 1, 1);
    m.script1 = Some(1);
    m.script2 = Some(8);
    m.reward_attack = Some(3);
    m.reward_health = Some(5);
    let mut t = team(&[Unit::from_card(&m)]);
    t.b[0].upgrade();
    let mut rng = Rng::new(1);
    t.echo_roar(1, &mut rng);
    t.echo_roar(1, &mut rng);
    assert_eq!(t.gems, (6, 10));
    assert_eq!(t.b[0].script.0, Some(0));
}
#[test]
fn full_board_preserves_reserve_and_successful_pull_frees_hand_slot() {
    let mut t = team(&[unit("", 1, 1); 7]);
    let hand = [unit("", 2, 3)];
    t.hand = &hand;
    t.slots = &[0, -1, -1, -1, -1, -1, -1, -1, -1, -1];
    t.reserves.push((1, 0));
    let mut rng = Rng::new(1);
    assert!(!t.summon_from_hand(0, 0, hand[0], &mut rng));
    assert_eq!((t.spent, t.reserves.len()), (0, 1));
    t.leave_play(6);
    assert!(t.pull(unit("", 1, 1), 2, &mut rng));
    t.add_spells(2, &mut rng);
    assert_eq!(
        (t.spent, t.reserves.len(), t.generated_slots.len()),
        (1, 0, 1)
    );
}
#[test]
fn golden_ooze_cast_respects_capacity_and_still_spends_last_charge() {
    let mut t = team(&[unit("BG37_Giant_524_G", 1, 1)]);
    t.b[0].script = (Some(1), Some(2));
    t.slots = &[-1; 9];
    let mut rng = Rng::new(1);
    t.echo_roar(1, &mut rng);
    assert_eq!(t.held().len(), 1);
    assert!(t.held()[0].kind == Ooze);
    assert!(t.discard_pair());
    t.echo_roar(1, &mut rng);
    assert!(t.generated_slots.is_empty());
}
#[test]
fn tidecaller_ignores_spent_murlocs_and_uses_live_payout() {
    let mut fish = unit("", 1, 2);
    fish.tribes = 8;
    let hand = [fish, fish];
    let mut t = team(&[unit("BG36_704", 1, 1), fish]);
    t.hand = &hand;
    t.spent = 1;
    t.b[0].script = (Some(5), Some(7));
    t.echo_roar(2, &mut Rng::new(1));
    assert_eq!(
        (t.held()[0].attack, t.held()[1].attack, t.b[1].health),
        (1, 6, 9)
    );
}
#[test]
fn missing_pool_counts_once_per_trial_even_when_both_sides_trigger() {
    let mut ours = power_side("");
    let mut theirs = power_side("");
    ours.minions = vec![minion("BG34_319", 1, 1)];
    theirs.minions = vec![minion("BGS_121", 1, 1)];
    let mut req = Request {
        ours,
        theirs,
        cap: None,
        iterations: 257,
        seed: 42,
    };
    let result = run(Request {
        ours: req.ours.clone(),
        theirs: req.theirs.clone(),
        ..req
    });
    assert_eq!(result.incomplete_samples, 257);
    assert_eq!(result.incomplete_wins,i64::from(result.wins));
    assert_eq!(
        result.missing_pools,
        (1 << Pool::Six as u8) | (1 << Pool::Element as u8)
    );
    let mut card = minion("foo", 1, 1);
    card.tier = 6;
    card.tribes = ELEMENTAL;
    req.ours.random_shop = Some(vec![card.clone()]);
    req.theirs.random_shop = Some(vec![card]);
    let complete = run(req);
    assert_eq!(
        (complete.incomplete_samples, complete.missing_pools),
        (0, 0)
    );
}
#[test]
fn blocked_draws_do_not_claim_missing_candidates() {
    let mut t = team(&[]);
    t.slots = &[-1; 10];
    let mut rng = Rng::new(1);
    t.draw(Pool::Seven, 2, &mut rng);
    assert_eq!(t.missing_pools, 0);
    assert!(t.discard_pair());
    t.draw(Pool::Seven, 2, &mut rng);
    assert_eq!(t.missing_pools, 1 << Pool::Seven as u8);
}
#[test]
fn repeated_pool_rows_do_not_reweight_or_erase_separate_rewards() {
    let m = minion("BG31_HERO_802pt", 1, 1);
    let mut reward = m.clone();
    reward.reward_pool = Some("protoss".into());
    let pools = compile_pools(&[
        m.clone(),
        m,
        reward.clone(),
        reward,
        minion("BG31_HERO_802pt_G", 2, 2),
    ]);
    assert_eq!(pools[Pool::Shop as usize].len(), 1);
    assert_eq!(pools[Pool::Protoss as usize].len(), 1);
}
#[test]
fn champion_rattle_and_low_tier_growth_share_live_bonuses_after_upgrade() {
    let mut t = team(&[unit("BG27_016", 1, 1), unit("BG35_152", 1, 1)]);
    t.b[0].script = (Some(5), Some(8));
    t.b[1].script = (Some(2), Some(4));
    t.b[0].upgrade();
    t.b[1].upgrade();
    let mut high = unit("", 1, 1);
    high.tier = 4;
    let row = [unit("", 1, 1), high];
    t.tavern = &row;
    let mut rng = Rng::new(9);
    t.battlecry(1, &mut rng);
    t.battlecry(2, &mut rng);
    t.trigger(t.b[0], 0, &mut team(&[]), &mut rng);
    let offers = t.modified_offers.unwrap();
    assert_eq!((offers[0].attack, offers[0].health), (25, 41));
    assert_eq!((offers[1].attack, offers[1].health), (21, 33));
}
#[test]
fn live_growth_stays_consistent_in_hand_on_board_after_gold_and_on_late_entry() {
    for (id, a, h) in [("BG37_Giant_523", 3, 5), ("BG37_007", 2, 7)] {
        let mut v = unit(id, 1, 1);
        v.script = (Some(a), Some(h));
        let hand = [v];
        let mut t = team(&[v]);
        t.hand = &hand;
        t.slots = &[0, -1, -1];
        assert!(t.discard_pair());
        t.hurt_hero(2);
        assert_eq!(
            (t.held()[0].attack, t.held()[0].health),
            (1 + 2 * a, 1 + 2 * h)
        );
        t.upgrade_body(0);
        assert_eq!((t.b[0].attack, t.b[0].health), (2 + 4 * a, 2 + 4 * h));
        let mut rng = Rng::new(1);
        t.add_cards(1, Some(v), &mut rng);
        assert!(t.pull(unit("", 1, 1), 1, &mut rng));
        assert_eq!((t.b[1].attack, t.b[1].health), (1 + 2 * a, 1 + 2 * h));
    }
}
#[test]
fn discover_growth_reads_health_channel_and_monkey_upgrade_keeps_progress() {
    let mut t = team(&[
        unit("TB_BaconShop_HERO_90_Buddy", 1, 1),
        unit("TB_BaconShop_HERO_38_Buddy", 1, 1),
    ]);
    t.b[0].script = (Some(99), Some(7));
    t.b[1].script = (Some(1), Some(5));
    t.discovered(None);
    let card = t.discovered(Some(unit("", 1, 1))).unwrap();
    assert_eq!((card.attack, card.health), (8, 8));
    t.upgrade_body(0);
    t.upgrade_body(1);
    assert_eq!(t.b[0].script, (Some(99), Some(18)));
    assert_eq!(t.b[1].script, (Some(1), Some(10)));
    t.spell_cast(&mut Rng::new(3));
    assert_eq!(t.b[1].script, (Some(2), Some(12)));
}
#[test]
fn previously_observed_ooze_growth_applies_without_old_hand_entity() {
    let mut t = team(&[unit("BG37_514_G", 1, 1)]);
    t.counters(Counters {
        ooze_step: Some(6),
        ..Default::default()
    });
    t.seed_hand_growth();
    t.battlecry(1, &mut Rng::new(1));
    assert!(t.discard_pair());
    assert_eq!((t.b[0].attack, t.b[0].health), (27, 14));
}
#[test]
fn golden_fixed_tier_sale_retains_progress_and_respects_remaining_room() {
    let mut v = unit("BG34_Giant_333", 2, 2);
    v.script.0 = Some(3);
    v.upgrade();
    assert_eq!(v.script.0, Some(6));
    let mut t = team(&[v]);
    t.slots = &[-1; 6];
    let mut seven = unit("", 7, 7);
    seven.tier = 7;
    let pool = [seven];
    t.pools[Pool::Seven as usize] = &pool;
    t.sell(0, &mut Rng::new(1));
    assert_eq!(t.held().len(), 4);
}
#[test]
fn lethal_hit_order_controls_second_kill_without_reordering_deathrattles() {
    let mut t = team(&[unit("BG34_Giant_593", 3, 3)]);
    let mut e = team(&[unit("", 1, 1), unit("", 2, 1), unit("", 3, 1)]);
    let mut rng = Rng::new(1);
    for i in [2, 0, 1] {
        e.damage(i, 2, t.b[0], false, &mut rng);
    }
    settle(&mut t, &mut e, &mut rng).unwrap();
    assert_eq!(t.held()[0].attack, 1);
}
#[test]
fn original_copy_restores_printed_text_but_not_silence_or_enchantments() {
    let mut victim = minion("BG34_319", 20, 12);
    victim.silenced = true;
    victim.base_attack = Some(4);
    victim.base_health = Some(3);
    let v = Unit::from_card(&victim);
    assert!(!v.cry && !v.rally && !v.dr);
    let normal = v.plain_copy();
    assert!(normal.cry && normal.rally && normal.dr);
    assert_eq!((normal.attack, normal.health), (4, 3));
}
#[test]
fn keyword_gems_apply_only_the_delta_since_snapshot_and_scale_on_gold() {
    let mut boar = unit("BG37_035", 1, 1);
    boar.cry = true;
    boar.script.0 = Some(6);
    let mut target = unit("", 1, 1);
    target.tribes = 256;
    target.flags = 1;
    let mut t = team(&[boar, target]);
    let mut rng = Rng::new(11);
    t.battlecry(1, &mut rng);
    assert_eq!(t.b[1].attack, 7);
    t.grant(1, 2);
    t.upgrade_body(0);
    t.battlecry(1, &mut rng);
    assert_eq!(t.b[1].attack, 23);
}
#[test]
fn gold_rewards_require_upgradable_candidates_and_actual_hand_space() {
    let mut rng = Rng::new(11);
    let bad = unit("BG33_890t", 1, 2);
    let mut valid = unit("normal", 3, 4);
    valid.premium = (8, 11);
    let pool = [bad, valid];
    let mut t = team(&[]);
    t.slots = &[-1; 9];
    t.pools[Pool::Demon as usize] = &pool;
    t.draw_gold(Pool::Demon, 2, &mut rng);
    assert_eq!(t.held().len(), 1);
    assert_eq!((t.held()[0].attack, t.held()[0].health), (8, 11));
    t.pools[Pool::Beast as usize] = &pool[..1];
    t.draw_gold(Pool::Beast, 1, &mut rng);
    assert_eq!(t.missing_pools, 0);
    assert!(t.discard_pair());
    t.draw_gold(Pool::Beast, 1, &mut rng);
    assert_eq!(t.missing_pools, 1 << Pool::Beast as u8);
}
#[test]
fn filtered_pool_failures_are_counted_only_for_eligible_triggers() {
    let mut rng = Rng::new(9);
    let mut high = minion("high", 1, 1);
    high.tribes = DEMON | MECH;
    high.tier = 6;
    let pools = compile_pools(&[high]);
    let mut t = team(&[unit("BG29_503", 1, 1), unit("BG26_525", 1, 1), unit("BG24_715", 1, 1)]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.battlecry(1, &mut rng);
    assert_eq!(t.missing_pools, 0);
    t.b[1].tribes = MECH;
    t.battlecry(1, &mut rng);
    t.battlecry(2, &mut rng);
    t.sell(2, &mut rng);
    assert_eq!(t.missing_pools, (1 << Pool::Magnetic as u8) | (1 << Pool::Demon as u8) | (1 << Pool::Shop as u8));
    assert!(t.held().is_empty());
    assert_eq!(t.hero_loss, 0);
}
#[test]
fn blocked_random_summons_keep_overflow_listeners_without_false_pool_gaps() {
    let mut t = team(&[unit("", 1, 1); BOARD]);
    t.b[0].kind = Overflow;
    let mut rng = Rng::new(1);
    let mut enemy = team(&[]);
    t.trigger(unit("BGS_008", 1, 1), 1, &mut enemy, &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health), (7, 5));
    t.b[0].kind = UndeadGrow;
    t.trigger(unit("TB_BaconShop_HERO_702_Buddy", 1, 1), 1, &mut enemy, &mut rng);
    assert_eq!((t.b[0].attack, t.b[0].health), (25, 23));
    assert_eq!(t.missing_pools, 0);
    t.trigger(unit("BG34_Giant_328", 1, 1), 1, &mut enemy, &mut rng);
    assert_eq!(t.missing_pools, 1 << Pool::Pirate as u8);
}
#[test]
fn full_hand_still_allows_demon_discovery_damage_but_not_a_blocked_scout_roll() {
    let pool = [unit("", 3, 4)];
    let mut t = team(&[unit("BG24_715", 1, 1), unit("BG26_525_G", 1, 1)]);
    t.slots = &[-1; 10];
    t.pools[Pool::Demon as usize] = &pool;
    let mut rng = Rng::new(5);
    t.sell(0, &mut rng);
    t.battlecry(2, &mut rng);
    assert_eq!((t.hero_loss, t.missing_pools, t.held().len()), (4, 0, 0));
}
#[test]
fn satellite_quality_does_not_multiply_inherited_stats_or_card_count() {
    for id in ["BG37_Giant_170", "BG37_Giant_170_G"] {
        let mut t = team(&[unit(id, 23, 14)]);
        t.b[0].flags = 512 | 16;
        t.sell(0, &mut Rng::new(2));
        assert_eq!(t.held().len(), 2);
        assert!(t.held().iter().all(|v| (v.attack, v.health, v.flags, v.gold) == (23, 14, 528, id.ends_with("_G"))));
    }
}
#[test]
fn activated_adventurer_is_not_a_battlecry_candidate_or_a_wyvern_target() {
    let mut card = minion("BG37_035", 5, 5);
    let pools = compile_pools(&[card.clone()]);
    assert!(pools[Pool::Cry as usize].is_empty());
    let mut t = team(&[Unit::from_card(&card), unit("", 1, 2)]);
    t.b[1].tribes = 256;
    t.trigger(unit("BG37_Giant_300", 1, 1), 1, &mut team(&[]), &mut Rng::new(4));
    assert_eq!(t.b[1].attack, 1);
    card.battlecry = true;
    assert_eq!(compile_pools(&[card])[Pool::Cry as usize].len(), 1);
}
#[test]
fn spell_discovery_separates_tavern_level_and_minimum_cost() {
    let mut cheap = minion("cheap", 0, 0);
    cheap.reward_pool = Some("tavern_spell".into());
    cheap.mana_cost = Some(2);
    let mut costly = cheap.clone();
    costly.card = "costly".into();
    costly.tier = 7;
    costly.mana_cost = Some(3);
    for (offers, missing) in [
        (vec![cheap.clone()], 1 << Pool::CostlySpell as u8),
        (vec![costly.clone()], 1 << Pool::TavernSpell as u8),
        (vec![cheap, costly], 0),
    ] {
        let pools = compile_pools(&offers);
        assert!(pools[Pool::Shop as usize].is_empty() && pools[Pool::Seven as usize].is_empty());
        let mut t = team(&[unit("BG28_550", 1, 1), unit("BG31_HERO_003_Buddy_G", 1, 1)]);
        t.pools = pools.each_ref().map(Vec::as_slice);
        let mut rng = Rng::new(2);
        t.battlecry(1, &mut rng);
        t.battlecry(2, &mut rng);
        assert_eq!(t.missing_pools, missing);
        assert_eq!(t.generated_slots, [-1, -1, -1]);
        assert!(t.held().is_empty());
    }
}
#[test]
fn current_roar_accepts_non_dragons_without_granting_end_turn_stats() {
    let mut t = team(&[unit("BG31_300_G", 1, 1), unit("BG32_892", 2, 4)]);
    let mut rng = Rng::new(3);
    t.battlecry(1, &mut rng);
    assert_eq!((t.hero_loss, t.b[1].attack, t.b[1].health), (2, 2, 4));
    t.b[0].dragon_only = true;
    t.battlecry(1, &mut rng);
    assert_eq!(t.hero_loss, 2);
}
#[test]
fn gold_targets_never_revive_casualties_or_infer_unknown_tiers() {
    let mut t = team(&[unit("BG25_034_G", 1, 1), unit("", 2, 4), unit("", 5, 7), unit("", 4, 6)]);
    t.b[1].tier = 0;
    t.b[2].tier = 7;
    t.b[3].health = 0;
    let mut rng = Rng::new(14);
    t.battlecry(1, &mut rng);
    assert!(t.live()[1..].iter().all(|v| !v.gold));
    t.trigger(unit("TB_BaconShop_HERO_41_Buddy", 1, 1), 0, &mut team(&[]), &mut rng);
    assert!(t.b[2].gold);
    assert_eq!(t.b[3].health, 0);
}
#[test]
fn same_identity_can_supply_both_six_and_seven_star_rewards() {
    let mut m = minion("repeated", 1, 2);
    m.tier = 6;
    let mut seven = m.clone();
    seven.tier = 7;
    let pools = compile_pools(&[m.clone(), seven.clone(), m, seven]);
    let mut t = team(&[unit("BG24_715_G", 1, 1)]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.b[0].script.0 = Some(7);
    let mut rng = Rng::new(14);
    t.sell(0, &mut rng);
    t.draw(Pool::Six, 1, &mut rng);
    assert_eq!(t.held().iter().map(|m| m.tier).collect::<Vec<_>>(), [7, 7, 6]);
    assert_eq!(t.missing_pools, 0);
}
#[test]
fn legacy_snapshots_do_not_let_deities_wake_or_resurrect_each_other() {
    let mut shop = Vec::new();
    for id in ["BGFYM_009", "BGFYM_000", "BGFYM_011"] {
        let mut m = minion(id, 1, 1);
        m.tribes = ABERRATION;
        shop.push(m);
    }
    let pools = compile_pools(&shop);
    let mut t = team(&pools[Pool::Shop as usize]);
    let mut enemy = team(&[]);
    let mut rng = Rng::new(1);
    for _ in 0..3 {
        t.b[0].health = 0;
        settle(&mut t, &mut enemy, &mut rng).unwrap();
    }
    assert_eq!((t.n, t.sleeping[0].2, t.aberrations), (0, 3, 0));
    assert!(unit("BGFYM_009_G", 1, 1).deity);
    assert!(!unit("BGFYM_005", 1, 1).deity);
}

#[test]
fn bonus_events_ignore_stealth_poison_and_duplicate_windfury() {
    let mut t = team(&[unit("", 1, 1), unit("BG37_887_G", 1, 1), unit("BG37_886", 1, 1)]);
    t.b[2].script.0 = Some(2);
    t.grant(0, 64 | 128 | 256 | 1024);
    assert_eq!((t.bonus_count(), t.b[1].attack, t.b[2].script.0), (0, 1, Some(2)));
    t.grant(0, 8);
    t.grant(0, 4);
    assert_eq!((t.bonus_count(), t.b[1].attack, t.b[2].script.0), (1, 7, Some(1)));
    t.grant(0, 32);
    assert_eq!((t.bonus_count(), t.b[1].health, t.held().len()), (2, 17, 1));
}
#[test]
fn golden_mantid_finishes_stat_gains_when_bonus_pool_runs_out() {
    let mut t = team(&[unit("BG22_402_G", 10, 10), unit("", 1, 1), unit("", 1, 1)]);
    t.b[0].flags = 1 | 2 | 4 | 16 | 32;
    t.b[1].tribes = BEAST;
    t.b[2].tribes = MECH;
    t.start(1, &mut team(&[]), &mut Rng::new(2));
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[0].flags), (30, 30, 567));
}
#[test]
fn golden_carrier_grows_after_each_four_deaths() {
    let mut t = team(&[unit("BG31_HERO_802pt1_G", 8, 24)]);
    t.b[0].script = (Some(4), Some(28));
    let mut rng = Rng::new(1);
    for value in [28, 42] {
        for _ in 0..4 { t.summon(t.n, unit("", 1, 0), false, &mut rng); }
        settle(&mut t, &mut team(&[]), &mut rng).unwrap();
        let v = t.b[1];
        assert_eq!((v.attack, v.health, v.gold), (value, value, true));
    }
}
#[test]
fn golden_greenskeeper_rescans_after_morph_but_locks_each_pair() {
    let shop = [unit("BG26_160", 1, 2)];
    let mut a = team(&[unit("BG34_Giant_041_G", 3, 6), unit("BG_CFM_315", 1, 1), unit("BG31_HERO_005_Buddy", 2, 2)]);
    a.tavern = &shop;
    swing(&mut a, &mut team(&[unit("", 1, 40)]), 1, &mut Rng::new(3)).unwrap();
    assert_eq!((a.n, a.gems), (4, (1, 0)));
}
#[test]
fn fish_cannot_chain_another_fishs_inherited_rattles() {
    for (source, target) in [(Fish, FishSkin), (FishSkin, Fish), (Fish, Fish)] {
        let mut t = team(&[Unit { kind: source, ..unit("", 1, 0) }, Unit { kind: target, ..unit("", 1, 1) }]);
        t.copy_rattles(0, unit("BG26_160", 1, 1), 1);
        settle(&mut t, &mut team(&[]), &mut Rng::new(2)).unwrap();
        assert_eq!((t.gems, t.b[0].extra), ((1, 0), 0));
    }
}
#[test]
fn only_the_upgraded_fish_excludes_its_golden_source() {
    let mut t = team(&[unit("BG26_160", 1, 0), unit("TB_BaconShop_HERO_41_Buddy", 1, 0),
        unit("TB_BaconShop_HP_105t", 2, 2), unit("TB_BaconShop_HP_105t_SKIN_A", 2, 2)]);
    settle(&mut t, &mut team(&[]), &mut Rng::new(2)).unwrap();
    assert!(!t.b[0].gold && t.b[1].gold);
    assert!(t.carries(t.b[0], GoldRight) && !t.carries(t.b[1], GoldRight));
    assert_eq!(t.rattles(t.b[1].extra).len(), 2);
    assert!(t.rattles(t.b[1].extra).iter().all(|v| v.kind == GemPower));
}
#[test]
fn wyvern_keeps_the_last_living_neighbors_across_a_death_wave() {
    let mut t = team(&[unit("BG26_159", 1, 2), unit("BG28_300", 1, 0),
        unit("BG37_Giant_300_G", 1, 0), unit("BG_CFM_315", 1, 1)]);
    settle(&mut t, &mut team(&[]), &mut Rng::new(2)).unwrap();
    assert_eq!((t.gems.1, t.n), (2, 6));
}
#[test]
fn hurricane_skips_pending_casualties_and_other_hurricanes() {
    let mut t = team(&[unit("BG21_HERO_030_Buddy", 1, 1), unit("BG26_160", 1, 0),
        unit("BG21_HERO_030_Buddy", 1, 1), unit("BG34_Giant_306", 1, 2), unit("BG28_300", 1, 1)]);
    t.copy_rattles(2, unit("BG26_160", 1, 1), 1);
    t.start(1, &mut team(&[]), &mut Rng::new(2));
    assert!(!t.carries(t.b[0], GemPower));
    assert!(t.carries(t.b[0], GemHealth) && t.carries(t.b[0], Skeletons));
}

#[test]
fn matching_buddies_never_feed_each_other_on_board_or_in_hand() {
    for id in ["TB_BaconShop_HERO_29_Buddy", "TB_BaconShop_HERO_39_Buddy"] {
        let mut t = team(&[unit(id, 1, 1), unit(&format!("{id}_G"), 2, 2), unit("", 1, 1)]);
        let held = [unit(id, 1, 1)];
        t.hand = &held;
        t.gain_hand(0, 1, 5, 0);
        t.gain(2, 1, 1);
        assert_eq!((t.b[0].health, t.b[1].health), (2, 4));
        t.gain(0, 0, 7);
        assert_eq!(t.b[1].health, 4);
    }
}
#[test]
fn sanctify_uses_both_spell_bonuses_and_only_buffs_shielded_targets() {
    let mut t = team(&[unit("BG37_173_G", 1, 1), unit("", 1, 1), unit("", 1, 1)]);
    t.b[1].flags = 2;
    t.spells = (2, 3);
    let mut rng = Rng::new(1);
    t.targeted_once(103796, 1, &mut rng);
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[1].health), (13, 11, 11));
    t.student_spell(122899, &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health, t.b[2].health), (19, 16, 1));
    assert_eq!(t.casts_since_snapshot, 4);
}
#[test]
fn reflected_sale_cannot_sell_a_second_target_after_the_first_leaves() {
    let mut t = team(&[unit("BG37_Giant_896", 1, 1), unit("", 2, 2), unit("", 3, 3)]);
    t.targeted_spell(100899, 3, &mut Rng::new(2));
    assert_eq!((t.n, t.casts_since_snapshot), (2, 1));
    assert!(t.pos(2).is_some());
}
#[test]
fn golden_sleepy_demon_halves_incoming_attack_only_once() {
    let mut defender = unit("BG37_006_G", 152, 167);
    defender.flags = Keyword::Resilient as u32;
    let mut t = team(&[defender]);
    let mut rng = Rng::new(2);
    for hit in [164, 18] { t.damage(0, hit, unit("", hit, 2), true, &mut rng); }
    assert_eq!(t.b[0].health, 76);
}

#[test]
fn chest_reward_stays_in_place_before_a_rightmost_discard() {
    let mut prize = unit("", 3, 5);
    prize.tribes = BEAST;
    let pool = [prize];
    let mut rng = Rng::new(1);
    for opening in [true, false] {
        let mut t = team(&[]);
        t.pools[Pool::Shop as usize] = &pool;
        if opening { t.slots = &[-4, -1, -1]; }
        else { t.generated_slots = vec![-4, -1, -1]; }
        t.chest(1, &mut rng);
        assert!(t.discard_pair());
        assert_eq!((t.held()[0].gold, t.spent), (true, 0));
        t.add_spells(9, &mut rng);
        assert!(!t.room_for_reward());
        assert!(t.summon_from_hand(0, 0, t.held()[0], &mut rng));
        assert!(t.room_for_reward());
    }
}
#[test]
fn deserter_portrait_shortens_new_boxes_not_existing_timers() {
    let mut s = power_side("BG36_MagicItem_363");
    s.effects = vec!["BG36_MagicItem_363".into(), "BG36_MagicItem_363".into()];
    let mut t = team(&[]);
    t.chest_discount = Opening::from_side(&s).chest_discount;
    let mut rng = Rng::new(3);
    t.chest(2, &mut rng);
    assert_eq!(t.generated_slots, [-6]);
    t.chest(1, &mut rng);
    assert_eq!(t.generated_slots, [-5]);
    t.chest(2, &mut rng);
    assert_eq!(t.generated_slots, [-1]);
    assert_ne!(t.missing_pools, 0);
}
#[test]
fn aphlass_preserves_earned_growth_on_upgrade_and_resets_it_on_rebirth() {
    let mut t = team(&[unit("BGFYM_005", 3, 6), unit("BGFYM_000", 1, 1)]);
    t.slots = &[-1; 4];
    t.b[0].script = (Some(4), Some(6));
    t.sleeping.push((unit("BGFYM_009", 2, 2), 1, 3));
    t.upgrade_body(0);
    assert!(t.discard_pair());
    assert_eq!((t.b[1].attack, t.b[1].health), (13, 17));
    assert_eq!((t.sleeping[0].0.attack, t.sleeping[0].0.health), (14, 18));
    t.b[0].flags = 16;
    t.b[0].health = 0;
    settle(&mut t, &mut team(&[]), &mut Rng::new(1)).unwrap();
    assert!(t.discard_pair());
    assert_eq!((t.b[1].attack, t.b[1].health), (19, 23));
}
#[test]
fn yshaarj_restores_max_stats_but_not_added_rattles_or_damage() {
    let mut m = unit("BGFYM_005", 3, 6);
    m.tribes = ABERRATION;
    m.buff(7, 11);
    m.health = 0;
    m.flags = 2;
    let mut t = team(&[m, m, unit("BGFYM_011", 1, 1)]);
    t.copy_rattles(0, unit("BG26_160", 1, 1), 1);
    let mut rng = Rng::new(7);
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    t.b[0].script.1 = Some(1);
    t.trigger(t.b[0], 1, &mut team(&[]), &mut rng);
    assert_eq!(t.n, 2);
    let v = t.b[1];
    assert_eq!((v.attack, v.health, v.max_health, v.flags, v.dr, v.extra), (10, 17, 17, 0, false, 0));
    t.upgrade_body(0);
    assert_eq!(t.b[0].script.1, Some(4));
}
#[test]
fn spell_copy_respects_spent_snapshot_and_reborn_refreshes_once() {
    let mut t = team(&[unit("BG28_HERO_800_Buddy_G", 1, 3)]);
    t.b[0].script.0 = Some(0);
    let mut rng = Rng::new(3);
    t.spell_cast(&mut rng);
    assert!(t.generated_slots.is_empty());
    t.b[0].flags = 16;
    t.b[0].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    t.spell_cast(&mut rng);
    t.spell_cast(&mut rng);
    assert_eq!(t.generated_slots, [-1, -1]);
}
#[test]
fn banana_and_hat_gains_fire_individually() {
    let mut t = team(&[unit("TB_BaconShop_HERO_38_Buddy", 1, 1),
        unit("TB_BaconShop_HERO_36_Buddy", 1, 1), unit("TB_BaconShop_HERO_29_Buddy", 1, 1)]);
    t.b[0].script.1 = Some(3);
    let mut rng = Rng::new(4);
    t.sell(0, &mut rng);
    assert_eq!((t.b[0].hats, t.b[0].attack, t.b[1].attack), (2, 6, 9));
    t.sell(0, &mut rng);
    assert_eq!((t.b[0].hats, t.b[0].attack), (2, 11));
}
#[test]
fn faceless_sale_filters_aberrations_and_obeys_last_free_slot() {
    let mut low = unit("BGFYM_005", 3, 6);
    low.tribes = ABERRATION;
    let pool = [Unit { tier: 6, ..low }, unit("BGFYM_009", 1, 1), low];
    let mut t = team(&[unit("BG36_308_G", 1, 1)]);
    t.slots = &[-1; 9];
    t.pools[Pool::Aberration as usize] = &pool;
    t.sell(0, &mut Rng::new(2));
    assert_eq!((t.held().len(), t.held()[0].tier, t.held()[0].deity), (1, 2, false));
}

#[test]
fn judge_rewinds_buff_the_meal_before_after_cast_devour_in_either_order() {
    let offers = [unit("", 1, 1)];
    for reverse in [false, true] {
        let mut t = team(&[
            unit("BG31_871", 1, 1), unit("BG32_892_G", 2, 2),
            unit("BG34_Giant_596", 1, 1), unit("TB_BaconShop_HERO_25_Buddy", 1, 1),
            unit("BG32_873", 1, 1), unit("", 1, 1),
        ]);
        if reverse { t.b.swap(0, 1); }
        t.b[5].tribes = DEMON;
        t.tavern = &offers;
        t.spell_cast(&mut Rng::new(4));
        assert_eq!((t.pain_points, t.hero_loss, t.eaten), (2, 0, 1));
        assert_eq!((t.b[3].attack, t.b[3].health), (3, 3));
        assert_eq!((t.b[5].attack, t.b[5].health), (6, 6));
    }
}
#[test]
fn generated_chest_survives_recycling_a_spent_index_to_its_left() {
    let mut prize = unit("", 3, 5);
    prize.tribes = BEAST;
    let pool = [prize];
    let mut t = team(&[]);
    t.pools[Pool::Shop as usize] = &pool;
    t.changed_hand = vec![prize; 32];
    t.spent = u32::MAX;
    t.generated_slots = vec![0, -4, -1];
    t.chest(1, &mut Rng::new(1));
    assert_eq!(t.generated_slots, [0, -1]);
    assert!(t.held()[0].gold);
    assert_eq!(t.spent & 1, 0);
}

#[test]
fn direct_boxer_target_does_not_echo_to_another_boxer() {
    let mut t = team(&[unit("BG26_149", 1, 1), unit("BG26_149_G", 2, 2), unit("", 3, 3)]);
    for m in &mut t.b[..3] { m.tribes = MECH; }
    t.magnetize(0, unit("", 2, 1), true);
    assert_eq!((t.b[0].attack, t.b[1].attack), (3, 2));
    t.magnetize(2, unit("", 2, 1), true);
    assert_eq!((t.b[0].attack, t.b[1].attack, t.b[2].attack), (5, 6, 5));
}
#[test]
fn magnet_listener_precedes_part_multiplier_and_host_upgrade() {
    for (part, stats) in [("BG34_Giant_677", (12, 8)), ("BG34_Giant_677_G", (18, 12))] {
        let mut t = team(&[unit("", 2, 2), unit("BG31_177", 1, 1)]);
        t.b[0].tribes = MECH;
        t.magnetize(0, unit(part, 1, 1), true);
        assert_eq!((t.b[0].attack, t.b[0].health), stats);
    }
    let mut t = team(&[unit("BG31_177", 2, 2)]);
    t.b[0].tribes = MECH;
    t.magnetize(0, unit("BG31_HERO_802_Buddy", 1, 1), true);
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[0].gold), (8, 6, true));
    t.magnetize(0, unit("", 1, 1), true);
    assert_eq!((t.b[0].attack, t.b[0].health), (15, 9));
}
#[test]
fn shop_morph_and_chameleon_share_golden_upgrade_without_a_summon() {
    let mut offer = unit("BG_TTN_401", 17, 15);
    offer.base = (3, 4, 0);
    let row = [offer];
    let mut t = team(&[unit("BG31_HERO_005_Buddy_G", 1, 1), unit("", 9, 0), unit("BG34_Giant_042_G", 1, 1)]);
    t.tavern = &row;
    t.automatons = 4;
    let mut rng = Rng::new(2);
    t.battlecry(1, &mut rng);
    t.start(3, &mut team(&[]), &mut rng);
    for i in [0, 2] {
        assert_eq!((t.b[i].attack, t.b[i].health, t.b[i].gold), (32, 25, true));
    }
    assert_eq!((t.automatons, t.eaten, t.serial), (4, 0, 3));
}

#[test]
fn hat_enchantments_stack_without_rebuffing_the_opening_body() {
    let mut host = modified("BG19_010", &[("TB_BaconShop_HP_042e", 14), ("TB_BaconShop_HP_042e", 0)]);
    host.attack = 18;
    host.health = 17;
    let mut input = power_side("");
    input.minions = vec![host, minion("", 2, 3)];
    let opening = Opening::from_side(&input);
    let mut t = team(&opening.board);
    assert_eq!((t.b[0].hats, t.b[0].attack, t.b[0].health), (15, 18, 17));
    assert_eq!(t.b[0].plain_copy().hats, 0);
    t.sell(0, &mut Rng::new(1));
    assert_eq!((t.b[0].hats, t.b[0].attack, t.b[0].health), (15, 17, 18));
}
#[test]
fn odd_sale_uses_living_neighbors_and_the_original_stat_snapshot() {
    let mut t = team(&[unit("TB_BaconShop_HERO_36_Buddy", 1, 1), unit("", 20, 0),
        unit("TB_BaconShop_HERO_38_Buddy", 7, 9), unit("", 2, 2)]);
    t.sell_and_share(2, 1, &mut Rng::new(9));
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[0].hats), (7, 8, 2));
    assert_eq!((t.b[2].attack, t.b[2].health), (6, 7));
    assert_eq!(t.b[1].health, 0);
    let mut t = team(&[unit("", 1, 1), unit("", 1_500_000_001, 7), unit("", 1, 1)]);
    t.sell_and_share(1, 2, &mut Rng::new(1));
    assert_eq!(t.b[0].attack, 1_500_000_002);
}
#[test]
fn monkey_restarts_a_cycle_and_rebirth_removes_accrued_bananas() {
    let mut t = team(&[unit("TB_BaconShop_HERO_38_Buddy_G", 2, 8),unit("", 1, 1)]);
    let mut rng = Rng::new(2);
    t.b[0].script = (Some(0), Some(0));
    for _ in 0..5 { t.spell_cast(&mut rng); }
    assert_eq!(t.b[0].script, (Some(1), Some(6)));
    t.b[0].flags = 16;
    t.b[0].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    t.sell(0, &mut rng);
    assert_eq!((t.b[0].attack, t.b[0].health), (3, 3));
}
#[test]
fn zerg_discovery_sets_six_after_buffs_and_advances_even_if_burned() {
    let mut t = team(&[unit("BG31_HERO_811_Buddy_G", 1, 1), unit("TB_BaconShop_HERO_90_Buddy", 1, 1)]);
    let mut bug = unit("BG31_HERO_811t4", 2, 2);
    bug.flags = 4;
    let bugs = [bug];
    t.pools[Pool::Zerg as usize] = &bugs;
    t.slots = &[-1; 9];
    t.sell(0, &mut Rng::new(2));
    assert_eq!((t.held().len(), t.b[0].script.1), (1, Some(6)));
    let v = t.held()[0];
    assert_eq!((v.attack, v.health, v.max_health, v.flags, v.kind), (6, 6, 6, 4, TierAttack));
    assert_eq!(v.plain_copy().attack, 2);
}
#[test]
fn sold_spell_pair_occupies_slots_without_casting_or_discovering() {
    let mut t = team(&[unit("BG36_100", 1, 1),unit("BG32_892", 1, 1),
        unit("BG36_344", 1, 1), unit("BG34_Giant_327", 1, 1)]);
    t.b[3].tribes = 128;
    let pool = [unit("", 0, 0)];
    t.pools[Pool::TavernSpell as usize] = &pool;
    t.sell(0, &mut Rng::new(3));
    assert_eq!((t.missing_pools, t.hero_loss, t.b[2].attack), (0, 0, 5));
    assert!(t.discard_pair());
    assert_eq!((t.discard_count, t.casts_since_snapshot), (2, 0));
}
#[test]
fn missing_sale_pool_keeps_unknown_cards_in_order_and_does_not_overflow() {
    let mut t = team(&[unit("BG36_308", 1, 1), unit("BG36_100", 1, 1)]);
    t.slots = &[-1; 8];
    t.sell(0, &mut Rng::new(4));
    assert_eq!(t.generated_slots, [-9, -9]);
    assert!(!t.discard_pair());
    t.sell(0, &mut Rng::new(5));
    assert_eq!(t.missing_pools, 1 << Pool::Aberration as u8);
    assert_eq!(t.consumed, 0);
}
#[test]
fn whelp_tag_is_independent_of_silence_chromatic_text_and_golden_token_suffix() {
    for (id, eligible) in [("BG24_300",true), ("BG34_630_Gt",true), ("BG34_402",true),
        ("BG34_Giant_091",true), ("BG22_HERO_305_Buddy",true), ("BG34_634t",false),
        ("BG34_638t",false), ("BG34_631",false), ("BG21_013",false)] {
        let mut t = team(&[unit("BG22_HERO_305_Buddy_G", 8, 4)]);
        let mut summoned = minion(id, 2, 2);
        summoned.silenced = true;
        assert!(t.summon(1, Unit::from_card(&summoned), true, &mut Rng::new(4)));
        assert_eq!(t.b[0].attack, if eligible { 12 } else { 8 }, "{id}");
    }
}
#[test]
fn singleton_excludes_generated_duplicates_and_strips_tentacle_attack() {
    let mut t = team(&[unit("TB_BaconShop_HERO_91_Buddy", 1, 1), unit("BG19_010_Gt", 4, 6)]);
    let mut rng = Rng::new(2);
    t.trigger(unit("BG19_010", 2, 1), 2, &mut team(&[]), &mut rng);
    t.trigger(unit("BG37_051", 32, 1), 3, &mut team(&[]), &mut rng);
    assert_eq!(t.b[3].attack, 33);
    t.leave_play(4);
    t.sell(0, &mut rng);
    let reward = t.held()[0];
    assert_eq!((reward.card_key, reward.attack, reward.health), (Unit::printed_key("BGFYM_002t"), 1, 1));
}

#[test]
fn creation_pools_obey_both_tier_limits_and_keep_higher_star_for_damage() {
    let mut rng = Rng::new(51);
    assert!(random_construct(0, &mut rng).is_none());
    for tier in 1..=6 {
        let mut seen = [false; 7];
        for _ in 0..1024 {
            let v = random_construct(tier, &mut rng).unwrap();
            assert!((1..=tier).contains(&v.tier));
            seen[v.tier as usize] = true;
        }
        assert!(seen[1..=tier as usize].iter().all(|x| *x));
    }
    let v = creation("BG28_300", 113913);
    assert_eq!((v.tier, v.attack, v.health, v.cry, v.dr), (2, 6, 2, true, true));
    let w = creation("BG34_694", 99577);
    assert_eq!((w.tier, w.attack, w.health, w.flags), (5, 8, 5, 16));
}
#[test]
fn logged_creation_preserves_displayed_stats_and_replays_only_the_attached_cry() {
    let mut m = modified("BG_LOE_012", &[("BG25_HERO_100pt", 95253)]);
    m.attack = 17;
    m.health = 24;
    let v = Unit::from_card(&m);
    assert_eq!((v.attack, v.health, v.base), (17, 24, (7, 11, 0)));
    let mut t = team(&[v, Team::skeleton(), unit("", 3, 3)]);
    t.battlecry(1, &mut Rng::new(2));
    assert_eq!((t.b[1].attack, t.b[1].health, t.b[2].attack), (3, 8, 3));
    assert_eq!(t.generated_slots.len(), 0);
    assert!(v.original().cry && v.original().dr);
}
#[test]
fn creation_summon_precedes_hand_listener_and_hand_copy_is_unbuffed() {
    let mut rng = Rng::new(31);
    let mut found = false;
    for _ in 0..100 {
        let mut a = Team::new(&[unit("BG34_Giant_327", 1, 1)], 2);
        a.trigger(unit("BG34_Giant_590", 3, 3), 1, &mut team(&[]), &mut rng);
        if a.b[1].is(128) {
            assert_eq!(a.b[1].attack, a.held()[0].attack + 2);
            assert_eq!(a.b[1].health, a.held()[0].health + 3);
            found = true;
            break;
        }
    }
    assert!(found);
}
#[test]
fn creation_aura_is_removed_and_restored_only_once_on_rebirth() {
    let mut t = team(&[Team::skeleton()]);
    let mut rng = Rng::new(2);
    t.summon(1, creation("BG33_115", 99578), true, &mut rng);
    t.summon(2, Team::skeleton(), true, &mut rng);
    assert_eq!((t.b[0].attack, t.b[2].attack), (2, 2));
    t.b[1].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((t.b[0].attack, t.b[2].attack), (2, 2));
    t.b[1].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((t.b[0].attack, t.b[1].attack), (1, 1));
}
#[test]
fn creation_avenge_and_knights_carry_over_across_waves() {
    let mut t = team(&[creation("BG25_003", 99578), creation("BG32_324", 99578)]);
    let mut enemy = team(&[]);
    let mut rng = Rng::new(64);
    for i in 1..=4 {
        t.trigger(creation("BG25_009", 99578), 2, &mut enemy, &mut rng);
        assert_eq!((t.b[2].attack, t.b[2].health), (4 * i, 2 * i));
        t.b[2].health = 0;
        settle(&mut t, &mut enemy, &mut rng).unwrap();
    }
    assert_eq!((t.b[0].flags, t.generated_slots.len()), (17, 1));
}
#[test]
fn cruiser_separate_shots_break_shield_and_reactors_pass_to_fish_once_each() {
    let m = modified("BG31_HERO_801pt", &[("BG31_HERO_801ptce", 9), ("BG31_HERO_801ptce", 3),
        ("BG31_HERO_801ptee", 2), ("BG31_HERO_801ptee", 5), ("BG31_HERO_801ptje", 0)]);
    let (mut prepared, mut ships) = (vec![], vec![]);
    let mut u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut ships, 0);
    u.flags = 16;
    let mut a = team(&[u, unit("TB_BaconShop_HP_105t", 1, 1), unit("TB_BaconShop_HERO_52_Buddy", 1, 1)]);
    a.ships = &ships;
    a.prepared = &prepared;
    let mut b = team(&[unit("", 1, 10)]);
    b.b[0].flags = 2;
    let mut rng = Rng::new(14);
    a.start(1, &mut b, &mut rng);
    assert_eq!((b.b[0].health, b.b[0].flags), (7, 0));
    a.b[0].health = 0;
    settle(&mut a, &mut b, &mut rng).unwrap();
    assert_eq!((a.b[0].health, a.b[0].flags, a.b[1].attack, a.b[1].health), (9, 0, 8, 10));
    assert_eq!(a.rattles(a.b[1].extra).len(), 2);
    a.trigger(a.b[1], 2, &mut b, &mut rng);
    assert_eq!((a.b[0].attack, a.b[0].health), (9, 18));
    assert!(a.ship_upgrades(a.b[0].original()).is_none());
}
#[test]
fn raptor_learns_opening_invocation_once_and_ignores_unrelated_doubling() {
    let u = Unit::from_card(&modified("BG22_HERO_001_Buddy", &[("BG22_HERO_001_Buddy_e", 80870),
        ("BG22_HERO_001_Buddy_e4", 0), ("BG22_HERO_001_Buddy_e", 42)]));
    let mut a = team(&[unit("", 1, 1), u]);
    let mut b = team(&[unit("", 1, 8)]);
    let mut rng = Rng::new(8);
    for (power, expected) in [("BG34_889", 4), ("BG22_HERO_001p_t2", 42), ("BG22_HERO_001p_t2", 42)] {
        Objective::parse(power).unwrap().resolve(&mut a, &mut b, &mut rng).unwrap();
        assert_eq!(a.b[1].script.0, Some(expected));
    }
    a.trigger(a.b[1], 2, &mut b, &mut rng);
    assert_eq!((a.b[0].attack, b.b[0].health), (16, 7));
}
#[test]
fn golden_raptor_replays_complete_cycles_in_recorded_order() {
    let u = Unit::from_card(&modified("BG22_HERO_001_Buddy_G", &[("BG22_HERO_001_Buddy_e1", 0),
        ("BG22_HERO_001_Buddy_e4", 0)]));
    let mut a = team(&[unit("", 1, 8); 7]);
    let mut b = team(&[unit("", 1, 8); 7]);
    let (mut expected_a, mut expected_b) = (team(a.live()), team(b.live()));
    a.trigger(u, 0, &mut b, &mut Rng::new(123));
    let mut rng = Rng::new(123);
    for _ in 0..2 {
        Objective::Earth.apply(&mut expected_a, &mut expected_b, &mut rng);
        Objective::Lightning.apply(&mut expected_a, &mut expected_b, &mut rng);
    }
    for i in 0..7 {
        assert_eq!(a.b[i].extra, expected_a.b[i].extra);
        assert_eq!(b.b[i].health, expected_b.b[i].health);
    }
}
#[test]
fn nzoth_sigil_ignores_clones_and_drops_temporary_enchantments_on_return() {
    let mut god = unit("BGFYM_009", 3, 7);
    god.script.1 = Some(1);
    let mut t = team(&[god, god, unit("", 1, 1), unit("", 1, 1), unit("", 1, 1)]);
    t.b[3].tribes = ABERRATION;
    t.buff_gods(2, 3, 0);
    t.gain(0, 50, 50);
    t.grant(0, 2 | 128);
    Objective::attach(&mut t, 0, EarthMemory);
    t.b[0].health = 0;
    t.b[1].health = 0;
    let mut rng = Rng::new(82);
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!(t.sleeping.len(), 1);
    let slot = t.live().iter().position(|v| v.is(ABERRATION)).unwrap();
    t.b[slot].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    let returned = t.b[slot];
    assert_eq!(returned.kind, Nzoth);
    assert_eq!((returned.attack, returned.health, returned.flags, returned.extra), (5, 10, 1, 0));
}
#[test]
fn golden_mimic_keeps_two_sources_and_their_own_premium_state() {
    let mut prepared = vec![];
    let m = modified("BG37_321_G", &[("BG35_604_G", 0), ("BG28_300", 0)]);
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut a = team(&[]);
    a.prepared = &prepared;
    a.trigger(u, 0, &mut team(&[]), &mut Rng::new(6));
    assert_eq!(a.n, 4);
    assert!(a.b[..2].iter().all(|v| v.gold && v.attack == 6));
    assert!(a.b[2..4].iter().all(|v| !v.gold && v.is(UNDEAD)));
}
#[test]
fn shudderling_skin_replays_modular_history_but_never_recurses() {
    let history = [unit("TB_BaconShop_HP_022t", 1, 1), creation("BG28_300", 113913)];
    let mut a = team(&[unit("TB_BaconShop_HP_022t_SKIN_C_G", 2, 2)]);
    a.history = &history;
    a.battlecry(1, &mut Rng::new(2));
    assert_eq!(a.n, 3);
    assert!(a.b[1..3].iter().all(|v| v.is(UNDEAD)));
}

#[test]
fn ritual_stacks_once_per_attachment_then_titus_repeats_each() {
    let mut t = team(&[unit("", 3, 5), unit("BG25_354", 1, 7)]);
    t.b[0].tribes = UNDEAD;
    let mut rng = Rng::new(72);
    for _ in 0..2 { t.student_spell(135260, &mut rng); }
    assert_eq!(t.trigger(t.b[0], 1, &mut team(&[]), &mut rng), 4);
    assert!(t.b[1..5].iter().all(|u| u.is(UNDEAD) && (u.attack, u.health) == (1, 1)));
}
#[test]
fn tides_and_queen_have_separate_gains_but_only_one_cast_each() {
    for tribe in [BEAST, NAGA, ALL] {
        let mut t = team(&[unit("", 1, 1), unit("BG34_Giant_064", 1, 1)]);
        t.b[0].tribes = tribe;
        t.spells = (1, 2);
        let mut rng = Rng::new(7);
        t.cast_preferred(120900, Some(1), &mut rng);
        let k = if tribe == BEAST { 1 } else { 2 };
        assert_eq!((t.b[0].attack, t.b[0].health), (1 + 4*k, 1 + 12*k));
        t.student_spell(130713, &mut rng);
        assert_eq!((t.b[0].attack, t.b[0].health), (1 + 7*k, 1 + 19*k));
        assert_eq!((t.b[1].attack, t.b[1].health, t.casts_since_snapshot), (4, 8, 2));
    }
}
#[test]
fn growth_absorption_uses_highest_remaining_buffed_offer_without_eating_it() {
    let mut t = team(&[unit("", 1, 1), unit("", 1, 1)]);
    t.b[1].tribes = ELEMENTAL;
    let row = [unit("", 99, 99), unit("", 20, 6), unit("", 10, 11)];
    t.tavern = &row;
    t.eaten = 1;
    t.random_spells = &[130311];
    let mut rng = Rng::new(7);
    t.student_spell(105276, &mut rng);
    t.targeted_spell(136070, 1, &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health), (13, 15));
    assert_eq!((t.b[0].attack, t.eaten, t.casts_since_snapshot), (1, 1, 4));
    t.eaten = 7;
    t.student_spell(130311, &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health), (13, 15));
}
#[test]
fn spellcraft_package_obeys_hand_limit_and_does_not_cast_rewards() {
    for slots in [0, 9, 10] {
        let mut t = team(&[]);
        t.slots = &[-1; 10][..slots];
        t.student_spell(110406, &mut Rng::new(7));
        assert_eq!(t.generated_slots, vec![-1; 3.min(10 - slots)]);
        assert_eq!(t.casts_since_snapshot, 1);
    }
}
#[test]
fn shop_spells_persist_per_cast_without_double_counting_dual_types() {
    let mut rng = Rng::new(21);
    for tribe in [BEAST | DEMON, ALL, NAGA, 0] {
        let mut t = team(&[unit("", 1, 1)]);
        t.b[0].tribes = BEAST | DEMON;
        let mut row = [unit("", 2, 4)];
        row[0].tribes = tribe;
        t.tavern = &row;
        t.pools[Pool::Shop as usize] = &row;
        t.spells = (1, 2);
        for spell in [105276, 130312, 105903] { t.student_spell(spell, &mut rng); }
        let (a, h) = if tribe == NAGA || tribe == 0 { (5, 8) } else { (9, 13) };
        let old = t.take_offer(&mut rng).unwrap();
        assert_eq!((old.attack, old.health), (a + 2, h + 4));
        t.spells = (5, 5);
        for _ in 0..2 {
            t.refresh_shop(0, &mut rng);
            let new = t.take_offer(&mut rng).unwrap();
            assert_eq!((new.attack, new.health), (a, h));
        }
        assert_eq!((row[0].attack, row[0].health), (2, 4));
    }
}
#[test]
fn blessing_updates_hand_selection_and_summons_once() {
    let mut beast = unit("", 2, 3);
    beast.tribes = BEAST;
    let mut t = team(&[beast]);
    let mut rng = Rng::new(7);
    t.spells = (1, 2);
    t.student_spell(136104, &mut rng);
    assert_eq!(t.hand_stats(beast), (5, 7));
    assert!(t.summon(1, beast, true, &mut rng));
    assert!(t.live().iter().all(|u| (u.attack, u.health) == (5, 7)));
}
#[test]
fn reef_explorer_uses_lobby_not_banned_half_of_dual_type() {
    let mut offers = [unit("", 2, 3), unit("", 3, 4)];
    offers[0].tribes = BEAST | DEMON;
    offers[1].tribes = NAGA;
    for seed in 1..=16 {
        let mut t = team(&[unit("BG23_016_G", 1, 1), unit("", 1, 1)]);
        t.b[1].tribes = BEAST;
        t.pools[Pool::Shop as usize] = &offers;
        t.counters(Counters { available_tribes: BEAST | NAGA, ..Default::default() });
        t.battlecry(1, &mut Rng::new(seed));
        assert_eq!(t.held().len(), 2);
        assert!(t.held().iter().all(|v| v.is(NAGA)));
    }
}
#[test]
fn reef_explorer_handles_all_type_offers_and_complete_boards() {
    let mut offers = [unit("", 2, 2)];
    offers[0].tribes = ALL;
    let mut t = team(&[unit("BG23_016", 1, 1), unit("", 1, 1)]);
    t.available_tribes = BEAST | NAGA;
    t.pools[Pool::Shop as usize] = &offers;
    let mut rng = Rng::new(3);
    t.battlecry(1, &mut rng);
    assert_eq!(t.held().len(), 1);
    t.pools[Pool::Shop as usize] = &[];
    for tribe in [ALL, BEAST | NAGA] {
        t.b[1].tribes = tribe;
        t.battlecry(1, &mut rng);
        assert_eq!(t.missing_pools, 0);
    }
    t.b[1].tribes = BEAST;
    t.battlecry(1, &mut rng);
    assert_ne!(t.missing_pools, 0);
}
#[test]
fn legacy_adventurer_can_target_itself_only_with_battlecry_tag() {
    let mut t = team(&[unit("BG37_035", 2, 3)]);
    t.b[0].tribes = 256;
    let mut rng = Rng::new(1);
    t.battlecry(1, &mut rng);
    assert_eq!(t.b[0].attack, 2);
    t.b[0].cry = true;
    t.battlecry(1, &mut rng);
    assert_eq!(t.b[0].attack, 4);
}

#[test]
fn client_spell_values_override_defaults_and_reach_automatic_casts() {
    let side: Side = serde_json::from_str(r#"{
        "Health":30,"Tier":5,"Minions":[],"Counters":{"AvailableTribes":65},
        "SpellStats":{"120900":[2,4],"130713":[3,5],"136104":[6,8],"126909":[7,9],
                      "105276":[2,3],"105903":[3,4],"130312":[4,5]}
    }"#).unwrap();
    let opening = Opening::from_side(&side);
    let mut t = team(&[unit("", 1, 1)]);
    t.b[0].tribes = BEAST;
    t.counters(opening.counters);
    t.spell_stats = Some(&opening.spell_stats);
    assert_eq!(t.available_tribes, BEAST | NAGA);
    let mut rng = Rng::new(1);
    let mut row = [unit("", 2, 4)];
    row[0].tribes = BEAST;
    t.tavern = &row;
    t.pools[Pool::Shop as usize] = &row;
    for id in [120900, 130713, 105276, 105903, 130312, 126909] { t.student_spell(id, &mut rng); }
    t.trigger(unit("BG34_Giant_362", 1, 0), 0, &mut team(&[]), &mut rng);
    assert_eq!((t.b[0].attack, t.b[0].health), (20, 30));
    let old = t.take_offer(&mut rng).unwrap();
    assert_eq!((old.attack, old.health), (11, 16));
    t.refresh_shop(0, &mut rng);
    let new = t.take_offer(&mut rng).unwrap();
    assert_eq!((new.attack, new.health), (15, 21));
}

#[test]
fn single_stat_spells_include_both_logged_bonuses() {
    // Power.log 2026-12-15: 20:19:25 Fortify, 20:57:45 Arrow, 20:18:08 / 20:19:39 bounties.
    for (spell, bonus, delta, count) in [
        (103791, (1, 1), (1, 4), 1), (100596, (2, 2), (6, 2), 1),
        (122182, (1, 1), (1, 5), 4), (122183, (1, 1), (5, 1), 4),
    ] {
        let mut t = team(&[unit("", 1, 1); 5]);
        t.spells = bonus;
        t.student_spell(spell, &mut Rng::new(23));
        let hit: Vec<_> = t.live().iter().filter(|v| (v.attack, v.health) != (1, 1)).collect();
        assert_eq!(hit.len(), count);
        for v in hit {
            assert_eq!((v.attack - 1, v.health - 1), delta);
            assert_eq!(has(v.flags, Keyword::Taunt), spell == 103791);
        }
        assert_eq!(t.casts_since_snapshot, 1);
    }
}

#[test]
fn spell_overrides_apply_per_hit_and_setting_stats_ignores_bonus() {
    let stats = SpellStats::from([(131218, [3, 5]), (117585, [1, 4]), (104601, [21, 24])]);
    let mut t = team(&[unit("", 1, 1); 3]);
    t.spell_stats = Some(&stats);
    t.spells = (1, 2);
    t.b[0].tribes = 8;
    t.b[1].tribes = 8;
    let mut rng = Rng::new(10);
    t.targeted_spell(131218, 1, &mut rng);
    assert_eq!(t.live().iter().map(|v| (v.attack, v.health)).collect::<Vec<_>>(), [(9,15), (5,8), (1,1)]);
    t.targeted_spell(117585, 3, &mut rng);
    assert_eq!((t.b[2].attack, t.b[2].health), (5, 13));
    t.b[2].gem_stats = (2, 4);
    t.targeted_spell(104601, 3, &mut rng);
    assert_eq!((t.b[2].attack, t.b[2].health, t.b[2].max_health, t.b[2].gem_stats), (21, 24, 24, (0, 0)));
    assert_eq!(t.casts_since_snapshot, 3);
}

#[test]
fn elemental_invocations_keep_their_own_values_and_keyword_gate() {
    let stats = SpellStats::from([(135222, [1, 2]), (135223, [2, 3]), (135224, [3, 4]), (135225, [4, 5])]);
    for (i, flag) in [Keyword::Shield, Keyword::Taunt, Keyword::Reborn, Keyword::Windfury].into_iter().enumerate() {
        let mut t = team(&[unit("", 1, 1); 2]);
        t.b[0].tribes = ELEMENTAL;
        t.spell_stats = Some(&stats);
        for id in [1, 2] { t.targeted_spell(135222 + i as i32, id, &mut Rng::new(2)); }
        assert!(t.live().iter().all(|v| (v.attack, v.health) == (2 + i as i32, 3 + i as i32)));
        assert_eq!((t.b[0].flags, t.b[1].flags), (flag as u32, 0));
    }
}

#[test]
fn automatic_rings_use_opening_values_on_either_side() {
    let mut caster = power_side("");
    caster.minions = vec![minion("BG36_245", 1, 1)];
    let mut opponent = power_side("");
    opponent.minions = vec![minion("", 3, 3)];
    let simulate = |a: &Side, b: &Side| run(Request { ours: a.clone(), theirs: b.clone(), cap: None, iterations: 128, seed: 99 });
    assert_eq!(simulate(&caster, &opponent).ties, 128);
    caster.spell_stats = Some(SpellStats::from([(109230, [1, 2])]));
    assert_eq!(simulate(&caster, &opponent).wins, 128);
    assert_eq!(simulate(&opponent, &caster).losses, 128);
}

#[test]
fn wyvern_replays_students_health_bounty_before_lethal_trade() {
    let mut ours = power_side("");
    let mut wyvern = minion("BG37_Giant_300", 1, 1);
    wyvern.deathrattle = true;
    let mut student = minion("BG33_890t", 1, 1);
    student.battlecry = true;
    student.script1 = Some(122182);
    ours.minions = vec![wyvern, student];
    ours.counters.spell_health = Some(1);
    let mut theirs = power_side("");
    theirs.minions = vec![minion("", 4, 3)];
    // Wyvern leaves the enemy at 2 HP. A 1/6 trades; a 2/6 kills it on first contact.
    for (attack, wins, ties) in [(0, 0, 128), (1, 128, 0)] {
        ours.counters.spell_attack = Some(attack);
        let result = run(Request { ours: ours.clone(), theirs: theirs.clone(), cap: None, iterations: 128, seed: 18 });
        assert_eq!((result.wins, result.ties, result.unresolved), (wins, ties, 0));
    }
}

#[test]
fn absorption_reads_shop_after_cast_triggers_and_before_bat_devours() {
    let mut t = team(&[unit("", 1, 1), unit("BG32_892_G", 1, 1),
        unit("BG32_873_G", 1, 1), unit("BG31_871", 1, 1), unit("", 1, 1)]);
    t.b[0].tribes = ELEMENTAL;
    t.b[4].tribes = DEMON;
    t.spells = (1, 1);
    let row = [unit("", 65, 70)];
    t.tavern = &row;
    t.student_spell(130311, &mut Rng::new(1));
    // Power.log: 65/70 -> 69/74 -> +36/+38; Bat Guard eats only afterwards.
    assert_eq!((t.b[0].attack, t.b[0].health), (37, 39));
    assert_eq!((t.eaten, t.casts_since_snapshot), (1, 1));
    assert_eq!((t.modified_offers.as_ref().unwrap()[0].attack, t.modified_offers.as_ref().unwrap()[0].health), (69, 74));
}

#[test]
fn nellie_summons_before_awarding_each_pirate_and_never_buffs_the_hand_copy() {
    let mut side = power_side("");
    let mut ship = minion("BG34_Giant_074t", 3, 3);
    let mut peggy = minion("BG34_Giant_327", 4, 5);
    peggy.tribes = 128;
    let mut next = minion("BG37_232", 4, 3);
    next.tribes = 128;
    ship.crew = Some(vec![peggy, next]);
    side.minions = vec![ship];
    let o = Opening::from_side(&side);
    for (occupied, gains) in [(0, 2), (9, 1), (10, 0)] {
        let mut a = team(&[]);
        a.stored = o.stored.clone();
        a.slots = &[-1; 10][..occupied];
        assert_eq!(a.trigger(o.board[0], 0, &mut team(&[]), &mut Rng::new(1)), 2);
        assert_eq!((a.b[0].attack, a.b[0].health), (4 + 2 * gains, 5 + 3 * gains));
        assert_eq!(a.b[1].attack, if gains == 2 { 6 } else { 4 });
        assert_eq!(a.held().len(), gains as usize);
        assert!(a.held().iter().all(|v| v.attack == 4));
    }
}
#[test]
fn useful_rewards_discard_and_copy_in_order_without_inventing_a_body() {
    let mut t = team(&[unit("BG37_Giant_529", 1, 1), unit("BG37_Giant_525", 3, 4)]);
    let hand = [unit("", 99, 99)];
    t.hand = &hand;
    t.slots = &[0];
    let mut r = Rng::new(4);
    t.trigger(unit("BG32_HERO_002_Buddy_G", 1, 1), 0, &mut team(&[]), &mut r);
    assert!(t.discard_pair_with(&mut r));
    assert_eq!(t.generated_slots, [UNKNOWN_REWARD, UNKNOWN_REWARD]);
    assert_eq!((t.consumed, t.spent, t.casts_since_snapshot, t.discard_count), (0, 0, 0, 2));
    assert_eq!((t.b[1].attack, t.b[1].health, t.held().len()), (3, 4, 1));
}
#[test]
fn hand_listeners_use_live_script_values_and_golden_repeat_vs_scaling() {
    let mut t = team(&[unit("BG34_Giant_327_G", 1, 1), unit("BG36_109", 1, 1), unit("", 1, 1)]);
    t.b[0].script = (Some(4), Some(5));
    t.b[1].script = (Some(6), Some(7));
    t.b[2].tribes = 128;
    t.b[2].deity = true;
    t.upgrade_body(1);
    t.add_spells(1, &mut Rng::new(3));
    assert_eq!((t.b[2].attack, t.b[2].health), (21, 25));
}
#[test]
fn devour_claw_belongs_to_the_eater_not_the_watcher_or_shop_thief() {
    let mut side = power_side("BG36_MagicItem_801");
    side.continuing = true;
    let mut meal = unit("", 3, 4);
    meal.flags = 1 | 2 | 512 | 1024;
    let row = [meal; 2];
    let mut t = team(&[unit("BG34_Giant_311_G", 1, 2), unit("BG34_Giant_311", 1, 2)]);
    t.counters(Opening::from_side(&side).counters);
    t.b[0].tribes = DEMON;
    t.tavern = &row;
    let mut rng = Rng::new(3);
    assert!(t.devour(0, 2, false, &mut rng));
    assert_eq!((t.b[0].attack, t.b[0].health, t.b[0].flags), (18, 23, 515));
    assert_eq!((t.b[1].attack, t.b[1].health, t.b[1].flags), (4, 6, 0));
    t.student_spell(104502, &mut rng);
    assert!(!t.devour(0, 1, true, &mut rng));
    assert_eq!((t.b[0].attack, t.b[1].attack, t.eaten), (18, 4, 3));
}
#[test]
fn dead_eaters_do_not_consume_offers_and_dead_watchers_do_not_gain() {
    let row = [unit("", 3, 5)];
    let mut t = team(&[unit("BG34_Giant_311", 1, 0), unit("", 2, 1)]);
    t.tavern = &row;
    let mut rng = Rng::new(13);
    assert!(!t.devour(0, 1, true, &mut rng));
    assert!(t.devour(1, 1, true, &mut rng));
    assert_eq!((t.b[0].attack, t.b[1].attack), (1, 5));
}
#[test]
fn fodder_uses_pending_quantities_without_rebuffing_current_offers() {
    let mut t = team(&[unit("", 1, 1)]);
    t.b[0].tribes = DEMON;
    let mut row = [unit("", 6, 8)];
    row[0].tribes = ELEMENTAL;
    let mut pool = [unit("", 1, 1)];
    pool[0].tribes = ELEMENTAL;
    t.tavern = &row;
    t.pools[Pool::Shop as usize] = &pool;
    t.counters(serde_json::from_str(r#"{"Fodder":[3,1,2],"ShopBuff":[2,3],"ElementalShopBuff":[3,4]}"#).unwrap());
    let mut rng = Rng::new(1);
    let old = t.take_offer(&mut rng).unwrap();
    assert_eq!((old.attack, old.health), (6, 8));
    for cumulative in [3, 4, 6, 6] {
        t.refresh_shop(0, &mut rng);
        assert_eq!((t.b[0].attack, t.b[0].health), (1 + 4 * cumulative, 1 + 5 * cumulative));
        let fresh = t.take_offer(&mut rng).unwrap();
        assert_eq!((fresh.attack, fresh.health), (6, 8));
    }
}

#[test]
fn fodder_battlecry_rally_gift_and_deathrattle_have_independent_windows() {
    let mut t = team(&[unit("BG37_Giant_304_G", 1, 99), unit("BG36_730", 1, 1), unit("BG35_150", 3, 4)]);
    t.b[0].install_gift(Gift::Feed, false);
    t.b[0].tribes = DEMON;
    let mut enemy = team(&[unit("", 0, 99)]);
    let mut rng = Rng::new(18);
    t.battlecry(3, &mut rng);
    t.battlecry(1, &mut rng);
    assert_eq!(t.fodder, [3, 3, 3]);
    t.feed_on_refresh(&mut rng);
    swing(&mut t, &mut enemy, 1, &mut rng).unwrap();
    assert_eq!(t.fodder, [6, 6, 3]);
    t.b[1].health = 0;
    settle(&mut t, &mut enemy, &mut rng).unwrap();
    assert_eq!(t.fodder, [7, 7, 4]);
    assert_eq!((t.b[0].attack, t.b[0].health), (7, 105));
}

#[test]
fn refresh_sale_consumes_prior_fodder_before_registering_new_listener() {
    let mut t = team(&[unit("BG37_232", 1, 1), unit("BG35_155_G", 1, 1), unit("", 1, 1)]);
    t.b[1].tribes = DEMON;
    let pool = [unit("", 2, 2)];
    t.pools[Pool::Shop as usize] = &pool;
    t.fodder = [1, 0, 0];
    let mut rng = Rng::new(3);
    t.sell(0, &mut rng);
    assert_eq!((t.b[0].attack, t.fodder), (3, [2, 0, 0]));
    for _ in 0..4 { t.queue_fodder(2, 1); }
    assert_eq!(t.fodder, [7, 0, 0]);
    t.sell(0, &mut rng);
    t.feed_on_refresh(&mut rng);
    assert_eq!((t.b[0].attack, t.fodder), (1, [0, 0, 0]));
}

#[test]
fn fodder_keeps_devour_bonuses_separate_and_ignores_dead_demons() {
    let mut t = team(&[unit("", 1, 0), unit("", 1, 1), unit("BG34_Giant_311_G", 1, 1)]);
    t.b[0].tribes = DEMON;
    t.b[1].tribes = ALL;
    t.devour_claws = 1;
    t.grow_shop(ShopGroup::LowTier, 3, 4);
    t.tribe_growth.push((DEMON, 1, 2));
    t.queue_fodder(1, 1);
    t.feed_on_refresh(&mut Rng::new(6));
    assert_eq!((t.b[0].attack, t.b[0].health), (1, 0));
    assert_eq!((t.b[1].attack, t.b[1].health), (12, 14));
    assert_eq!((t.b[2].attack, t.b[2].health), (13, 17));
}

#[test]
fn spell_fodder_uses_next_refresh_and_is_private_to_each_trial() {
    let mut ours = power_side("BG36_MagicItem_830");
    let mut demon = minion("BG37_Giant_503_G", 1, 1);
    demon.tribes = DEMON;
    ours.minions = vec![demon];
    let o = Opening::from_side(&ours);
    for _ in 0..2 {
        let mut t = team(&o.board);
        t.counters(o.counters);
        let mut rng = Rng::new(4);
        t.student_spell(104436, &mut rng);
        assert_eq!(t.fodder, [5, 0, 0]);
        t.student_spell(104494, &mut rng);
        assert_eq!((t.b[0].attack, t.b[0].health), (11, 11));
        assert_eq!(t.fodder, [5, 0, 0]);
        assert!(t.take_offer(&mut rng).is_none());
    }
}

#[test]
fn hunter_refills_depleted_shop_and_reserves_bounties_before_devour() {
    let pool = [unit("", 3, 4)];
    for (id, slots) in [("BG37_232", 4), ("BG37_232_G", 2)] {
        let mut t = team(&[unit(id, 4, 3), unit("BG31_871", 1, 1), unit("", 1, 1)]);
        t.b[2].tribes = DEMON;
        t.pools[Pool::Shop as usize] = &pool;
        let mut rng = Rng::new(2);
        t.sell(0, &mut rng);
        assert_eq!(t.modified_offers.as_ref().unwrap().len(), slots);
        t.student_spell(105903, &mut rng);
        assert_eq!((t.b[1].attack, t.b[1].health), (5, 7));
        assert_eq!(t.eaten.count_ones(), 1);
        assert!(t.generated_slots.is_empty());
    }
}
#[test]
fn upgraded_hunter_and_bounty_replacement_filter_before_gusts() {
    let mut offer = unit("", 4, 5);
    offer.tier = 3;
    let pool = [offer];
    for (id, expected) in [("BG37_Giant_233", 2), ("BG37_Giant_233_G", 0)] {
        let mut t = team(&[unit("BG37_232", 4, 3), unit(id, 1, 1)]);
        t.b[0].script.0 = Some(2);
        t.upgrade_body(0);
        t.pools[Pool::Shop as usize] = &pool;
        t.refresh_buffs.push((10, 10));
        t.sell(0, &mut Rng::new(4));
        let row = t.modified_offers.as_deref().unwrap();
        assert_eq!(row.len(), expected);
        assert_eq!(row.iter().map(|v| v.attack).sum::<i32>(), if expected == 0 { 0 } else { 18 });
        assert_eq!(t.missing_pools, 0);
    }
}

#[test]
fn golden_knight_caller_uses_one_slot_and_scales_from_opening_history() {
    let mut t = team(&[unit("BG25_008", 15, 9)]);
    t.b[0].base = (4, 2, 0);
    t.counters(serde_json::from_str(r#"{"KnightsLost":2}"#).unwrap());
    let mut rng = Rng::new(1);
    t.trigger(unit("BG25_009_G", 16, 1), 1, &mut team(&[]), &mut rng);
    assert_eq!((t.n, t.b[1].gold, t.b[1].attack, t.b[1].health), (2, true, 24, 12));
    assert_eq!((t.b[0].attack, t.b[0].health), (15, 9));
    t.upgrade_body(0);
    assert_eq!((t.b[0].attack, t.b[0].health), (27, 15));
    t.b[1].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!((t.knights_lost, t.b[0].attack, t.b[0].health), (3, 35, 19));
}
#[test]
fn knight_in_hand_grows_once_and_full_rebirth_counts_its_own_death() {
    let hand = [unit("BG25_008", 12, 6)];
    let mut t = team(&[Unit { flags: 16, full_reborn: true, ..hand[0] }]);
    t.hand = &hand;
    t.counters(Counters { knights_lost: Some(2), ..Default::default() });
    t.seed_hand_growth();
    t.b[0].health = 0;
    let mut rng = Rng::new(2);
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    let held = t.hand_body(0);
    assert_eq!((held.attack, held.health), (16, 8));
    t.summon(1, held, true, &mut rng);
    for v in t.live() { assert_eq!((v.attack, v.health), (16, 8)); }
    assert_eq!(t.n, 2);
}
#[test]
fn armor_stash_resets_only_remaining_armor_and_preserves_ice_block() {
    let mut t = team(&[]);
    t.counters(serde_json::from_str(r#"{"Armor":8}"#).unwrap());
    t.traps.ice_health = 10;
    let mut rng = Rng::new(3);
    t.student_spell(103785, &mut rng);
    assert_eq!((t.armor, t.hero_loss, t.pain_points), (Some(5), 3, 0));
    t.hurt_hero(6);
    assert_eq!((t.armor, t.hero_loss), (Some(0), 9));
    t.student_spell(103785, &mut rng);
    t.student_spell(103785, &mut rng);
    assert_eq!((t.armor, t.hero_loss, t.pain_points), (Some(5), 4, 6));
    assert_eq!(t.traps.final_hit(t.hero_loss, 5), 5);
    t.hurt_hero(6);
    assert!(t.traps.immune);
    assert_eq!((t.armor, t.hero_loss), (Some(5), 4));
}
#[test]
fn shudderling_replays_armor_stash_without_stacking_or_inventing_hidden_armor() {
    let history = [Unit { script: (Some(103785), None), ..unit("BG33_890t", 1, 1) }];
    for (armor, loss) in [(Some(0), -5), (Some(2), -3), (None, 0)] {
        let mut t = team(&[unit("TB_BaconShop_HP_022t_SKIN_C_G", 2, 2), unit("BG_LOE_077", 2, 4)]);
        t.counters(Counters { armor, ..Default::default() });
        t.history = &history;
        t.battlecry(1, &mut Rng::new(4));
        assert_eq!(t.hero_loss, loss);
    }
}

#[test]
fn dark_gift_openers_ignore_resolved_stat_enchantments_and_silence() {
    let mut m = modified("", &[("BG36_MidGameEffect_000t71e", 0), ("BG36_MidGameEffect_000t71e2", 19),
        ("BG36_MidGameEffect_000t7e2", 0), ("BG36_MidGameEffect_000t7e", 23)]);
    m.attack = 19;
    m.health = 23;
    for silent in [false, true] {
        m.silenced = silent;
        let u = Unit::compile_snapshot(&m, &mut vec![], &mut vec![], &mut vec![], 0);
        assert_eq!((u.attack, u.health), (19, 23));
        let mut a = team(&[u]);
        a.start(1, &mut Team::default(), &mut Rng::new(1));
        assert_eq!((a.b[0].attack, a.b[0].health), if silent { (19, 23) } else { (38, 46) });
    }
}

#[test]
fn dark_gift_sacrifices_use_last_attack_and_max_health_even_after_overkill() {
    let mut prepared = vec![];
    let m = modified("", &[("BG36_MidGameEffect_000te2", 0), ("BG36_MidGameEffect_000t2e2", 0)]);
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut a = team(&[u, unit("", 3, 5)]);
    a.prepared = &prepared;
    a.gain(0, 4, 7);
    a.b[0].health = -30;
    settle(&mut a, &mut Team::default(), &mut Rng::new(1)).unwrap();
    assert_eq!((a.n, a.b[0].attack, a.b[0].health), (1, 9, 21));
}

#[test]
fn dark_gift_open_rattle_counts_each_titus_repeat_and_never_a_phantom_source() {
    let mut prepared = vec![];
    let m = modified("", &[("BG36_MidGameEffect_000t5e2", 0), ("BG36_MidGameEffect_000t16e", 0)]);
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut watcher = unit("", 5, 6);
    watcher.install_gift(Gift::Deaths, false);
    let mut a = team(&[u, watcher, unit("BG25_354", 1, 7)]);
    a.prepared = &prepared;
    a.start(1, &mut Team::default(), &mut Rng::new(1));
    assert_eq!(a.generated_slots, [-1, -1]);
    assert_eq!((a.b[1].attack, a.b[1].health, a.n), (9, 10, 3));
}

#[test]
fn dark_gift_rebirth_keeps_stats_and_keywords_only_once() {
    let mut u = unit("", 33, 22);
    u.base = (2, 3, 0);
    u.flags = 1 | 4;
    u.install_gift(Gift::Reborn, true);
    let mut a = team(&[u]);
    for expected in [(33, 22, 5), (2, 1, 0)] {
        a.b[0].health = -20;
        settle(&mut a, &mut Team::default(), &mut Rng::new(3)).unwrap();
        assert_eq!((a.b[0].attack, a.b[0].health, a.b[0].flags), expected);
        a.grant(0, 16);
    }
}

#[test]
fn dark_gift_scout_uses_matching_tier_and_two_independent_golden_rewards() {
    let mut good = minion("BG_CFM_315", 3, 5);
    good.dark_gifts = Some(vec!["BG36_MidGameEffect_000t11".into(), "unknown".into()]);
    let mut other = minion("", 1, 1);
    other.tier = 1;
    let pools = compile_pools(&[other, good]);
    let mut a = team(&[unit("BG37_Giant_895_G", 1, 1)]);
    a.pools = pools.each_ref().map(Vec::as_slice);
    a.sell(0, &mut Rng::new(2));
    assert_eq!((a.held().len(), a.missing_pools), (4, 0));
    assert!(a.held().iter().all(|u| u.kind == Cat && u.has_gift(Gift::Copy)));
}

#[test]
fn dark_gift_growth_observes_brann_casts_and_only_unspent_hand_cards() {
    let mut v = unit("", 1, 1);
    for gift in [Gift::SmallCries, Gift::Spells, Gift::Discards] { v.install_gift(gift, false); }
    let mut a = team(&[v, unit("BG_LOE_077", 2, 4), unit("BG_CFM_315", 2, 2)]);
    let hand = [v, v];
    a.hand = &hand;
    a.slots = &[0, 1, -1];
    let mut rng = Rng::new(2);
    a.battlecry(3, &mut rng);
    assert_eq!(a.b[0].attack, 5);
    a.spell_cast(&mut rng);
    assert_eq!(a.held()[1].health, 8);
    a.generated_slots.clear();
    assert!(a.discard_pair_with(&mut rng));
    assert_eq!((a.b[0].attack, a.b[0].health), (14, 12));
    assert_eq!((a.held()[0].attack, a.held()[1].attack), (14, 8));
}

#[test]
fn dark_gift_shield_takes_three_hits_and_attack_immunity_expires() {
    let mut v = unit("", 1, 10);
    v.flags = 2;
    v.install_gift(Gift::Shield, false);
    v.install_gift(Gift::Immune, false);
    let mut a = team(&[v]);
    let mut b = team(&[unit("", 3, 10)]);
    let mut rng = Rng::new(1);
    swing(&mut a, &mut b, 1, &mut rng).unwrap();
    assert_eq!(a.b[0].layers, 2);
    for _ in 0..4 { swing(&mut b, &mut a, 1, &mut rng).unwrap(); }
    assert_eq!(a.b[0].health, 7);
}

#[test]
fn duo_scribe_history_applies_only_to_new_bodies_and_upgrade_delta() {
    let mut existing = unit("BGDUO31_208", 16, 16);
    existing.base = (4, 4, 0);
    let held = [existing];
    let mut t = team(&[existing]);
    t.hand = &held;
    t.counters(serde_json::from_str(r#"{"ScribesLost":3}"#).unwrap());
    t.seed_hand_growth();
    let mut rng = Rng::new(1);
    let from_hand = t.hand_body(0);
    t.summon(1, from_hand, true, &mut rng);
    t.summon(2, unit("BGDUO31_208", 4, 4), true, &mut rng);
    t.summon(3, unit("BGDUO31_208_G", 8, 8), true, &mut rng);
    assert_eq!(t.live().iter().map(|u| u.attack).collect::<Vec<_>>(), [16, 16, 16, 32]);
    t.upgrade_body(0);
    assert_eq!((t.b[0].attack, t.b[0].health), (32, 32));
    t.b[1].health = 0;
    settle(&mut t, &mut team(&[]), &mut rng).unwrap();
    assert_eq!(t.live().iter().map(|u| u.attack).collect::<Vec<_>>(), [40, 20, 40]);
}

#[test]
fn orc_conductor_upgrade_doubles_both_visible_bonuses_only_once() {
    let mut orc = unit("BGDUO_119", 4, 4);
    orc.script = (Some(8), Some(8));
    orc.upgrade();
    orc.upgrade();
    let mut t = team(&[orc, unit("", 1, 2)]);
    t.battlecry(1, &mut Rng::new(1));
    assert_eq!((t.b[1].attack, t.b[1].health), (17, 18));
}

#[test]
fn full_scribe_rebirth_keeps_prior_growth_and_gains_its_own_death_once() {
    let mut t = team(&[Unit { flags: 16, full_reborn: true, ..unit("BGDUO31_208", 19, 20) }]);
    t.counters(Counters { scribes_lost: Some(3), ..Default::default() });
    t.b[0].health = 0;
    settle(&mut t, &mut team(&[]), &mut Rng::new(1)).unwrap();
    assert_eq!((t.scribe_deaths, t.b[0].attack, t.b[0].health), (4, 23, 24));
}

#[test]
fn reserve_sales_use_each_demons_charges_and_never_the_sellers_own_demon() {
    let mut normal = unit("BGDUO33_150", 4, 7);
    normal.script.0 = Some(1);
    let mut gold = unit("BGDUO33_150_G", 8, 14);
    gold.script.0 = Some(2);
    let mut spent = normal;
    spent.script.0 = Some(0);
    let reserve = [normal, gold, spent];
    for pending in [false, true] {
        let mut t = team(&[normal, unit("", 5, 4), unit("", 3, 8), unit("", 50, 50)]);
        t.partner = &reserve;
        t.partner_pending = pending;
        for _ in 0..3 { t.sell(1, &mut Rng::new(9)); }
        assert_eq!((t.b[0].attack, t.b[0].health), (4, 7));
        assert_eq!((t.gifts.reserve_attack, t.gifts.reserve_health), if pending { (13, 16) } else { (0, 0) });
        assert_eq!(t.missing_pools, 0);
    }
}
#[test]
fn partner_stats_do_not_mutate_the_original_or_guess_hidden_charges() {
    let reserve = [unit("BGFYM_009", 4, 3), unit("BGDUO33_150", 4, 7)];
    let mut t = team(&[unit("BGDUO_701_G", 1, 3), unit("BGFYM_009", 4, 3), unit("", 3, 7)]);
    t.partner = &reserve;
    t.partner_pending = true;
    let mut rng = Rng::new(7);
    t.battlecry(1, &mut rng);
    t.sell(2, &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health), (12, 11));
    assert_eq!((t.gifts.reserve_attack, t.gifts.reserve_health), (8, 8));
    assert_eq!(t.missing_pools, 1 << Pool::PartnerState as u8);
    assert_eq!(reserve[0].attack, 4);
}
#[test]
fn doll_already_sold_does_not_pass_and_only_known_capacity_reports_overflow() {
    let mut spent = unit("BGDUO_115", 3, 4);
    spent.script.0 = Some(0);
    let mut ready = spent;
    ready.script.0 = Some(1);
    let mut t = team(&[spent, ready, unit("BGDUO_104_G", 1, 1)]);
    let mut r = Rng::new(1);
    t.sell(0, &mut r);
    assert_eq!(t.gifts.minions, 0);
    t.sell(0, &mut r);
    t.battlecry(3, &mut r);
    assert_eq!((t.gifts.minions, t.gifts.coins, t.partner_totals().overflow), (1, 2, 0));
    t.partner_free_slots = Some(1);
    assert_eq!(t.partner_totals().overflow, 2);
    assert_eq!(t.missing_pools, 0);
}
#[test]
fn replayed_shop_transformations_skip_consumed_slots_and_do_not_refresh() {
    let mut fish = minion("fish", 2, 3);
    fish.tribes = 8;
    fish.tier = 4;
    let mut intermediate = minion("body", 8, 5);
    intermediate.tier = 3;
    let pools = compile_pools(&[fish, intermediate]);
    let history = [unit("TB_BaconShop_HERO_02_Buddy", 1, 1), unit("TB_BaconShop_HERO_55_Buddy_G", 1, 1)];
    let shop = [unit("", 50, 60), unit("", 5, 3)];
    let mut t = team(&[unit("TB_BaconShop_HP_022t", 1, 1)]);
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.history = &history;
    t.tavern = &shop;
    t.eaten = 1;
    t.fodder = [2, 1, 0];
    t.refresh_buffs.push((100, 100));
    t.grow_shop(ShopGroup::All, 1, 2);
    let mut r = Rng::new(1);
    t.battlecry(1, &mut r);
    let result = t.take_offer(&mut r).unwrap();
    assert_eq!((result.tier, result.tribes, result.attack, result.health), (4, 8, 3, 5));
    assert!(t.take_offer(&mut r).is_none());
    assert_eq!(t.fodder, [2, 1, 0]);
    assert_eq!(t.missing_pools, 0);
}
#[test]
fn kodo_refresh_once_per_cry_preserves_distinct_tiers_and_applies_refresh_listeners() {
    let candidates: Vec<_> = (1..=7).map(|tier| {let mut m = minion("slot", 1, 1); m.tier = tier; m}).collect();
    let pools = compile_pools(&candidates);
    let mut t = team(&[unit("BG20_HERO_242_Buddy_G", 3, 3)]);
    t.tier = 7;
    t.pools = pools.each_ref().map(Vec::as_slice);
    t.fodder = [3, 2, 1];
    t.refresh_buffs.push((10, 10));
    t.battlecry(1, &mut Rng::new(5));
    let row = t.modified_offers.as_ref().unwrap();
    assert_eq!(row.iter().map(|v| v.tier).collect::<Vec<_>>(), [1,2,3,4,5,6,7]);
    assert_eq!(row.iter().map(|v| v.attack).sum::<i32>(), 17);
    assert_eq!(t.fodder, [2, 1, 0]);
}
#[test]
fn growth_gifts_apply_lifetime_and_trial_events_only_once_to_new_rewards() {
    for (index, suffix, event, atk, hp) in [(0,"28",Gift::Cries,3,3),(0,"28t",Gift::Cries,2,2),
        (1,"29",Gift::Deaths,2,2),(1,"29t",Gift::Deaths,1,1),(2,"30",Gift::Spells,3,3),
        (2,"30t",Gift::Spells,2,2),(3,"88",Gift::Discards,3,2)] {
        let mut m = minion("reward", 1, 2);
        m.dark_gifts = Some(vec![format!("BG36_MidGameEffect_000t{suffix}")]);
        let pools = compile_pools(&[m]);
        let mut t = team(&[unit("BG37_Giant_895", 3, 4)]);
        t.pools = pools.each_ref().map(Vec::as_slice);
        t.gift_history[index] = Some(11);
        t.gift_event(event);
        t.sell(0, &mut Rng::new(1));
        assert_eq!((t.held()[0].attack, t.held()[0].health), (1+12*atk, 2+12*hp));
        t.gift_event(event);
        assert_eq!((t.held()[0].attack, t.held()[0].health), (1+13*atk, 2+13*hp));
        assert_eq!(t.missing_pools, 0);
    }
}
#[test]
fn hidden_mimic_rattle_survives_copy_and_only_flags_when_triggered() {
    let m = modified("BG37_321_G", &[("BG37_321e", 999999), ("BG35_604", 0)]);
    let mut prepared = vec![];
    let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
    let mut t = team(&[u, unit("", 1, 1)]);
    t.prepared = &prepared;
    t.copy_rattles(1, t.b[0], 1);
    assert_eq!(t.missing_pools, 0);
    t.trigger(t.b[1], 2, &mut Team::default(), &mut Rng::new(2));
    assert_eq!(t.n, 4);
    assert_eq!(t.missing_pools, 1 << Pool::CopiedRattle as u8);
}
#[test]
fn known_empty_tavern_is_distinct_from_missing_and_full_hand_burns_unknown_reward() {
    let mut r = Rng::new(2);
    for hidden in [false,true] {
        let mut t = team(&[unit("BG32_HERO_002_Buddy", 1, 1)]);
        t.tavern_hidden = hidden;
        t.slots = &[-1; 10];
        t.trigger(t.b[0], 1, &mut Team::default(), &mut r);
        assert_eq!(t.missing_pools, 0);
        assert!(t.take_offer(&mut r).is_none());
        assert_eq!(t.missing_pools, if hidden { 1 << Pool::TavernSnapshot as u8 } else { 0 });
    }
}

#[test]
fn goldrinn_history_applies_to_new_beasts_but_never_twice_to_opening_cards() {
    let mut turtle = unit("BG19_010t", 2, 3);
    turtle.tribes = BEAST;
    let mut logged = turtle;
    logged.buff(46, 46);
    let hand = [logged];
    let mut t = team(&[logged]);
    t.hand = &hand;
    t.counters(Counters { beast_buff: Some([46, 46]), ..Default::default() });
    assert_eq!((t.b[0].attack, t.b[0].health), (48, 49));
    assert_eq!(t.hand_stats(t.hand_body(0)), (48, 49));
    let mut r = Rng::new(4);
    assert!(t.summon(1, turtle, true, &mut r));
    assert_eq!((t.b[1].attack, t.b[1].health), (48, 49));
    t.grow_all_beasts(2, 3);
    t.summon_from_hand(0, 2, t.hand_body(0), &mut r);
    assert!(t.live().iter().all(|u| (u.attack,u.health) == (50, 52)));
}
#[test]
fn completed_sigil_waits_for_a_free_slot_and_keeps_the_logged_stats() {
    let mut god = unit("BGFYM_011", 256, 248);
    god.script.0 = Some(0);
    let mut t = team(&[unit("", 2, 3); BOARD]);
    let mut rng = Rng::new(9);
    t.prepare_god(Some(god));
    t.available_space(&mut rng);
    assert_eq!(t.sleeping.len(), 1);
    t.buff_gods(6, 3, 0);
    t.leave_play(0);
    t.available_space(&mut rng);
    assert_eq!((t.b[6].attack, t.b[6].health), (262, 251));
    assert!(t.sleeping.is_empty());
}
#[test]
fn loaded_shot_waits_until_space_then_attacks_once_and_can_be_reborn() {
    let mut ammo = unit("BG25_001", 2, 1);
    ammo.flags = 17;
    ammo.base = (2, 1, 17);
    let row = [ammo];
    let mut t = team(&[unit("", 1, 1); BOARD]);
    let mut e = team(&[unit("", 1, 6)]);
    let mut r = Rng::new(1);
    t.shot_ready = true;
    t.pools[Pool::LoadedShot as usize] = &row;
    t.launch_shot(&mut e, &mut r).unwrap();
    assert!(t.shot_ready);
    t.b[0].health = 0;
    settle(&mut t, &mut e, &mut r).unwrap();
    assert_eq!((t.n, t.b[6].flags, e.b[0].health), (7, 1, 4));
    assert!(!t.shot_ready);
    assert_eq!(t.missing_pools, 0);
}
#[test]
fn hidden_ammo_is_estimated_only_from_eligible_shop_tiers_and_reported() {
    let mut high = unit("", 100, 1);
    high.tier = 6;
    let choices = [unit("", 2, 2), high];
    let mut t = team(&[]);
    t.shot_ready = true;
    t.pools[Pool::Shop as usize] = &choices;
    let mut e = team(&[unit("", 1, 5)]);
    t.launch_shot(&mut e, &mut Rng::new(5)).unwrap();
    assert_eq!((t.b[0].health, e.b[0].health), (1, 3));
    assert_eq!(t.missing_pools, 1 << Pool::LoadedShot as u8);
}

#[test]
fn relay_preserves_damage_and_identity_until_the_second_opponent() {
    let mut a = power_side("");
    a.minions = vec![minion("a", 8, 9)];
    let mut b = power_side("");
    b.minions = vec![minion("b", 3, 1)];
    let mut c = power_side("");
    c.minions = vec![minion("c", 6, 1)];
    let reserve = crate::pair(&mut b, c);
    let (left,right)=(Opening::from_side(&a),Opening::from_side(&b));
    let replay = || record(&left,&right,[None,Some(&reserve)],23).unwrap();
    let bytes = replay();
    assert_eq!(bytes,replay());
    let data:serde_json::Value=serde_json::from_slice(&bytes).unwrap();
    assert_eq!(data[0],0);
    let rows=data[1].as_array().unwrap();
    let next=rows.iter().find(|e|e["kind"]=="relay").unwrap();
    assert_eq!(next["swaps"],serde_json::json!([false,true]));
    assert_eq!(next["rows"][0][0][3],6);
    assert_eq!(next["rows"][0][0][0],rows[0]["rows"][0][0][0]);
    assert_eq!(rows.last().unwrap()["kind"],"end");
}
#[test]
fn simultaneous_clear_activates_both_reserves_once() {
    let mut a=power_side(""); let mut b=power_side("");
    let mut c=power_side(""); c.minions=vec![minion("c",9,10)];
    let x=crate::pair(&mut a,c); let y=crate::pair(&mut b,power_side(""));
    let (l,r)=(Opening::from_side(&a),Opening::from_side(&b));
    let bytes=record(&l,&r,[Some(&x),Some(&y)],9).unwrap();
    let data:serde_json::Value=serde_json::from_slice(&bytes).unwrap();
    assert!(data[0].as_i64().unwrap()>0);
    assert_eq!(data[1].as_array().unwrap().iter().filter(|v|v["kind"]=="relay").count(),1);
    assert_eq!(data[1].as_array().unwrap().iter().find(|v|v["kind"]=="relay").unwrap()["swaps"],serde_json::json!([true,true]));
    assert!(relay(&l,&r,[None,Some(&y)],&mut Rng::new(9),false).unwrap().strike<0);
}
#[test]
fn reserve_buffs_apply_only_to_precombat_snapshots() {
    let mut a=power_side("");
    let mut b=power_side("");
    let start=crate::pair(&mut a,power_side(""));
    b.counters.reserve_used=true;
    let seen=crate::pair(&mut a,b);
    let mut rng=Rng::new(9);
    for (next,h) in [(&start,7),(&seen,4)] {
        let mut team=prepare(&start,true,&rng,false);
        team.waiting_events.push(WaitingEvent::Feast(0,2,3));
        rotate(&mut team,next,true,&mut rng,false);
        assert_eq!(team.b[0].health,h);
    }
}

#[test]
fn relay_restores_coin_in_order_and_respects_full_hand() {
    let mut receiver=power_side("");
    receiver.hand_slots=vec![-1;9];
    receiver.counters.reserve_used=true;
    receiver.counters.before_relay_hand=true;
    let mut sender=power_side("");
    let next=crate::pair(&mut sender,receiver);
    let start=Opening::from_side(&sender);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.pass_coins(1);
    t.pass_minion(unit("BG32_330",4,6));
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!(t.generated_slots,[-1]);
    assert!(t.held().is_empty());
    assert_eq!(t.missing_pools,0);
}
#[test]
fn observed_hand_is_never_credited_twice() {
    let mut receiver=power_side("");
    receiver.hand_slots=vec![-1;3];
    receiver.counters.reserve_used=true;
    let mut sender=power_side("");
    let next=crate::pair(&mut sender,receiver);
    let start=Opening::from_side(&sender);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.pass_coins(1);
    rotate(&mut t,&next,true,&mut rng,false);
    assert!(t.generated_slots.is_empty());
    assert_eq!(t.missing_pools,1u64 << Pool::RelayCoin as u8);
}
#[test]
fn transferred_minion_is_available_for_discard_and_hand_triggers() {
    let mut receiver=power_side("");
    receiver.minions=vec![minion("BG34_Giant_327",2,2)];
    receiver.minions[0].tribes=128;
    let mut sender=power_side("");
    let next=crate::pair(&mut sender,receiver);
    let start=Opening::from_side(&sender);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.pass_minion(unit("BG32_330",4,6));
    t.pass_coins(1);
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!(t.generated_slots,[0,-1]);
    assert_eq!(t.held()[0].kind,Scout);
    assert_eq!((t.b[0].attack,t.b[0].health),(6,8));
    assert!(t.discard_pair());
}
#[test]
fn relay_final_hit_uses_the_active_seats_ice_block() {
    let mut ours=power_side("");
    ours.minions=vec![minion("",30,30)];
    let mut theirs=power_side("");
    theirs.health=3;
    let mut reserve=power_side("TB_Bacon_Secrets_12");
    reserve.health=3;
    let next=crate::pair(&mut theirs,reserve);
    let result=crate::run_with(Request{ours,theirs,iterations:257,seed:42,cap:None},[None,Some(next)]);
    assert_eq!(result.wins,257);
    assert_eq!((result.their_deaths,result.dealt.total),(0,0));
}

#[test]
fn relay_scribe_deaths_reach_board_hand_and_later_summons_once() {
    let mut first=power_side("");
    first.counters.scribes_lost=Some(2);
    let mut reserve=power_side("");
    reserve.counters.scribes_lost=Some(3);
    reserve.counters.reserve_used=true;
    reserve.counters.before_relay_board=true;
    reserve.counters.before_relay_hand=true;
    reserve.minions=vec![minion("BGDUO31_208",12,12)];
    reserve.hand=vec![minion("BGDUO31_208_G",24,24)];
    reserve.hand_slots=vec![0];
    let next=crate::pair(&mut first,reserve);
    let start=Opening::from_side(&first);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.scribe_died();
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!((t.scribe_deaths,t.b[0].attack,t.held()[0].health),(3,16,32));
    t.summon(1,unit("BGDUO31_208",4,4),true,&mut rng);
    assert_eq!(t.b[1].attack,16);
    t.scribe_died();
    assert_eq!((t.b[0].health,t.held()[0].attack),(20,40));
}
#[test]
fn observed_scribe_board_is_not_buffed_again_when_only_hand_is_reconstructed() {
    let mut first=power_side("");
    let mut reserve=power_side("");
    reserve.counters.scribes_lost=Some(3);
    reserve.counters.reserve_used=true;
    reserve.counters.before_relay_hand=true;
    reserve.minions=vec![minion("BGDUO31_208",16,16)];
    reserve.hand=vec![minion("BGDUO31_208",12,12)];
    reserve.hand_slots=vec![0];
    let next=crate::pair(&mut first,reserve);
    let start=Opening::from_side(&first);
    let mut rng=Rng::new(2);
    let mut t=prepare(&start,true,&rng,false);
    t.scribe_died();
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!((t.scribe_deaths,t.b[0].health,t.held()[0].attack),(3,16,16));
}
#[test]
fn relay_feast_triggers_health_listener_for_each_sale() {
    let mut first=power_side("");
    let mut reserve=power_side("");
    let mut demon=minion("BGDUO33_150_G",8,14);
    demon.script1=Some(2);
    reserve.minions=vec![demon,minion("TB_BaconShop_HERO_52_Buddy",2,3)];
    let next=crate::pair(&mut first,reserve);
    let start=Opening::from_side(&first);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    for _ in 0..3 {t.partner_sale(unit("",3,5));}
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!((t.b[0].attack,t.b[0].health),(14,26));
}
#[test]
fn relay_gems_copy_only_until_full_and_deity_buff_reaches_sleeping_god() {
    let mut first=power_side("");
    let mut reserve=power_side("");
    let mut god=minion("BGFYM_009",5,6);god.script1=Some(2);
    reserve.sleeping_god=Some(god);
    reserve.minions=vec![minion("BG20_HERO_103_Buddy",2,3)];
    reserve.hand_slots=vec![-1;8];
    let next=crate::pair(&mut first,reserve);
    let start=Opening::from_side(&first);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.queue_delivery(Delivery::Gem,1);
    t.buff_team_gods(4);
    t.pass_minion(unit("",4,5));
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!(t.generated_slots,[-1,-1]);
    assert_eq!((t.sleeping[0].0.attack,t.sleeping[0].0.health),(9,10));
}
#[test]
fn observed_mirage_resolves_at_start_without_regilding_or_rolling_a_partner() {
    let mut side = power_side("");
    let mut sandy = minion("BGDUO_125_G", 2, 4);
    let mut body = minion("BG28_300_G", 17, 23);
    body.golden = true;
    body.deathrattle = true;
    sandy.stored_minion = Some(Box::new(body));
    side.minions = vec![sandy];
    let opening = Opening::from_side(&side);
    let mut rng = Rng::new(4);
    let mut t = prepare(&opening, true, &rng, false);
    assert_eq!(t.b[0].kind, SandMirage);
    assert!(!t.b[0].dr);
    t.start(1, &mut team(&[]), &mut rng);
    assert_eq!(t.b[0].kind, effect("BG28_300"));
    assert_eq!((t.b[0].attack, t.b[0].health), (17, 23));
    assert!(t.b[0].gold && t.b[0].dr);
    assert_eq!(t.missing_pools, 0);
}

#[test]
fn mirage_distinguishes_verified_empty_partner_from_missing_snapshot() {
    for known in [true,false] {
        let mut side=power_side("");side.minions=vec![minion("BGDUO_125",1,2)];
        side.partner=known.then(Vec::new);
        let opening=Opening::from_side(&side);
        let mut rng=Rng::new(4);
        let mut t=prepare(&opening,true,&rng,false);
        t.start(1,&mut team(&[]),&mut rng);
        assert_eq!(t.missing_pools,if known {0} else {1<<Pool::PartnerBoard as u8});
    }
}

#[test]
fn observed_sleeping_god_is_not_rewound_with_the_board() {
    let mut first=power_side("");
    let mut reserve=power_side("");
    reserve.counters.reserve_used=true;
    reserve.counters.before_relay_board=true;
    let mut god=minion("BGFYM_009",9,10);god.script1=Some(2);
    reserve.sleeping_god=Some(god);
    let next=crate::pair(&mut first,reserve);
    let start=Opening::from_side(&first);
    let mut rng=Rng::new(7);
    let mut t=prepare(&start,true,&rng,false);
    t.buff_team_gods(4);
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!((t.sleeping[0].0.attack,t.sleeping[0].0.health),(9,10));
}
#[test]
fn orc_reports_unknown_progress_only_with_a_target() {
    let mut rng=Rng::new(1);
    let mut alone=team(&[unit("BGDUO_119",4,4)]);
    alone.battlecry(1,&mut rng);
    assert_eq!(alone.missing_pools,0);
    let mut t=team(&[unit("BGDUO_119",4,4),unit("",1,2)]);
    t.battlecry(1,&mut rng);
    assert_eq!(t.missing_pools,1<<Pool::OrcProgress as u8);
    assert_eq!((t.b[1].attack,t.b[1].health),(3,4));
}
#[test]
fn golden_mirage_upgrades_shared_scribe_history_once() {
    let mut side=power_side("");
    side.counters.scribes_lost=Some(2);
    side.minions=vec![minion("BGDUO_125_G",2,4)];
    let mut scribe=minion("BGDUO31_208",12,12);
    scribe.base_attack=Some(4);scribe.base_health=Some(4);
    side.partner=Some(vec![scribe]);
    let opening=Opening::from_side(&side);
    let mut rng=Rng::new(4);
    let mut t=prepare(&opening,true,&rng,false);
    t.start(1,&mut team(&[]),&mut rng);
    assert_eq!((t.b[0].attack,t.b[0].health),(24,24));
}

#[test]
fn hero_markers_do_not_consume_mimic_discoveries() {
    for marker in ["BGDUO_HERO_101pe2", "BG25_HERO_103pe"] {
        let mut prepared = vec![];
        let m = modified("BG37_321", &[(marker, 1), ("BG35_604", 42)]);
        let u = Unit::compile_snapshot(&m, &mut vec![], &mut prepared, &mut vec![], 0);
        let mut t = team(&[]);
        t.prepared = &prepared;
        t.trigger(u, 0, &mut team(&[]), &mut Rng::new(6));
        assert_eq!((t.n, t.missing_pools), (2, 0));
    }
}

#[test]
fn catalog_tavern_spells_reach_student_and_shudderling_handlers() {
    // Check routing, including client-only cards when a local snapshot is supplied.
    // Effect-specific tests cover stats, targets and timing separately.
    let path = std::env::var_os("LGW_TEST_CATALOG").map(std::path::PathBuf::from)
        .unwrap_or_else(|| std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../data/cards.json"));
    let data: serde_json::Value = serde_json::from_slice(&std::fs::read(path).unwrap()).unwrap();
    let cards = data["cards"].as_array().or_else(|| data["Cards"].as_array()).unwrap();
    let mut count = 0;
    for c in cards {
        if c["cardType"] != "spell" || c["isTimewarped"] == true ||
            !c["categories"].as_array().is_some_and(|a| a.iter().any(|v| v == "tavern")) { continue; }
        let id = c["id"].as_i64().unwrap() as i32;
        let history = [Unit { script: (Some(id), None), ..unit("BG33_890t", 1, 1) }];
        for replay in [false,true] {
            let mut host = if replay { unit("TB_BaconShop_HP_022t", 1, 1) } else { history[0] };
            host.tribes = ALL;
            host.tier = 1;
            let target = Unit { tier: 2, tribes: ALL, ..unit("", 3, 4) };
            let mut t = team(&[host, target]);
            t.random_spells = &[109230];
            t.history = &history;
            t.battlecry(1, &mut Rng::new(42));
            assert_eq!(t.missing_pools & (1 << Pool::SpellEffect as u8), 0, "spell {id}, replay {replay}");
            assert!(t.casts_since_snapshot > 0, "no cast for {id}, replay {replay}");
        }
        count += 1;
    }
    assert!(count >= 70);
    println!("Checked {count} tavern spells directly and via replay");
}

#[test]
fn logged_and_generated_automatons_only_gain_new_summons_in_hand() {
    let mut side = power_side("");
    side.minions.clear();
    side.counters.automatons = Some(3);
    side.hand = vec![minion("BG_TTN_401", 17, 12)]; // includes +2/+2 from another source
    side.hand_slots = vec![0];
    let open = Opening::from_side(&side);
    let mut rng = Rng::new(5);
    let mut t = prepare(&open, true, &rng, false);
    t.add_cards(1, Some(unit("BG_TTN_401_G", 6, 8)), &mut rng);
    assert_eq!((t.held()[1].attack, t.held()[1].health), (30, 20));
    t.machine(0, unit("", 1, 1), 0, &mut rng);
    assert_eq!((t.held()[0].attack, t.held()[0].health), (21, 14));
    assert_eq!((t.held()[1].attack, t.held()[1].health), (38, 24));
    assert!(t.summon_from_hand(0, 1, t.hand_body(0), &mut rng));
    assert_eq!((t.b[1].attack, t.b[1].health, t.automatons), (21, 14, 5));
    assert!(t.summon_from_hand(1, 2, t.hand_body(1), &mut rng));
    assert_eq!((t.b[2].attack, t.b[2].health, t.automatons), (46, 28, 6));
    assert_eq!((t.b[1].attack, t.b[1].health), (25, 16));
}

#[test]
fn attached_automaton_tracks_history_and_future_summons_without_counting_magnets() {
    let mech = Unit { tribes: MECH, ..unit("", 1, 2) };
    let mut t = team(&[unit("BG29_503", 1, 1), mech]);
    t.automatons = 3;
    let pool = [Unit { tribes: MECH, ..unit("BG_TTN_401", 3, 4) }];
    let mut rng = Rng::new(5);
    t.magnetize(1, pool[0], true);
    assert_eq!((t.b[1].attack, t.b[1].health, t.automatons), (16, 12, 3));
    t.summon(2, Unit { tribes: MECH, ..unit("BG26_149", 2, 3) }, true, &mut rng);
    t.magnetize(1, unit("BG_TTN_401_G", 6, 8), true);
    assert_eq!((t.b[1].attack, t.b[2].attack, t.automatons), (46, 32, 3));
    t.machine(3, mech, 0, &mut rng);
    assert_eq!((t.b[1].attack, t.b[2].attack, t.automatons), (58, 40, 4));
    assert_eq!(t.b[1].original().magnetic_text.automatons, 0);
    while t.n < BOARD { t.summon(t.n, mech, true, &mut rng); }
    assert!(!t.machine(0, mech, 0, &mut rng));
    assert_eq!((t.b[1].attack, t.b[2].attack, t.automatons), (58, 40, 4));
}

#[test]
fn recorded_constructs_use_composite_tier_and_retain_live_stats() {
    // First visible instances in the December 15 log; some already had buffs.
    for (body, part, tier, atk, hp) in [
        ("BG26_RLK_833", 95246, 1, 2, 3), ("BG_GIL_681", 99578, 2, 5, 5),
        ("BG_GIL_681", 99160, 3, 5, 6), ("BG34_697", 99161, 3, 7, 9),
        ("BG28_300", 99159, 2, 2, 6), ("BG34_697", 103579, 5, 9, 10),
        ("BG25_014", 99161, 5, 9, 9), ("BG25_003", 99577, 3, 9, 3),
    ] {
        let mut m = modified(body, &[("BG25_HERO_100pt", part)]);
        m.tier = 0; m.attack = atk; m.health = hp;
        let u = Unit::from_card(&m);
        assert_eq!((u.tier, u.attack, u.health), (tier, atk, hp));
        m.tier = 6;
        assert_eq!(Unit::from_card(&m).tier, 6);
    }
}

#[test]
fn partner_discard_skips_warped_cards_before_spending_charges() {
    let mut side = power_side("");
    side.minions = vec![minion("BGDUO_700", 5, 6)];
    let mut warp = minion("BG34_PreMadeChamp_004", 40, 40);
    warp.timewarped = true;
    side.hand = vec![minion("", 4, 7), warp];
    side.hand_slots = vec![-1, 0, 1, WARP_SPELL];
    assert!(crate::valid_side(&side));
    let opening = Opening::from_side(&side);
    let mut t = prepare(&opening, true, &Rng::new(2), false);
    assert!(t.discard_pair());
    assert_eq!((t.discard_count, t.gifts.minions, t.gifts.other), (2, 0, 0));
    assert!(t.discard_pair());
    assert_eq!((t.gifts.minions, t.gifts.attack, t.gifts.health, t.gifts.other), (1, 4, 7, 0));
    assert_eq!(t.b[0].script.0, Some(0));
    t.upgrade_body(0);
    assert_eq!(t.b[0].script.0, Some(1));
    for invalid in [-3, -10, -12, 2] {
        side.hand_slots = vec![invalid];
        assert!(!crate::valid_side(&side));
    }
}

#[test]
fn minor_warp_draws_stay_ineligible_after_discard_copy() {
    let mut m = minion("warp", 4, 7);
    m.tier = 3;
    m.reward_pool = Some("minor_minion".into());
    let mut spell = minion("spell", 0, 0);
    spell.tier = 3;
    spell.reward_pool = Some("minor_spell".into());
    let pools = compile_pools(&[m, spell]);
    let mut t = team(&[unit("BGDUO_700_G", 1, 1), unit("BG37_Giant_529", 1, 1)]);
    for entry in &pools[Pool::MinorWarp as usize] {
        t.pools[Pool::MinorWarp as usize] = std::slice::from_ref(entry);
        t.draw(Pool::MinorWarp, 1, &mut Rng::new(1));
    }
    assert!(t.discard_pair());
    assert!(t.discard_pair());
    assert_eq!((t.discard_count, t.gifts.minions, t.gifts.other), (4, 0, 0));
    assert_eq!(t.b[0].script.0, None);
}

#[test]
fn mirror_monster_passes_only_on_discovery_and_respects_waiting_capacity() {
    let mut first = power_side("");
    let mut reserve = power_side("");
    reserve.hand_slots = vec![-1; 9];
    let next = crate::pair(&mut first, reserve);
    let open = Opening::from_side(&first);
    let mut rng = Rng::new(7);
    let mut t = prepare(&open, true, &rng, false);
    let mirror = unit("BGDUO_108_G", 8, 8);
    t.add_cards(1, Some(mirror), &mut rng);
    assert_eq!(t.gifts.minions, 0);
    let reward = t.discovered(Some(mirror));
    t.add_cards(1, reward, &mut rng);
    assert_eq!((t.held().len(), t.gifts.minions), (2, 2));
    rotate(&mut t, &next, true, &mut rng, false);
    assert_eq!((t.held().len(), t.held()[0].attack, t.gifts.minions), (1, 8, 0));
}

#[test]
fn partner_majority_excludes_banned_and_dead_tribes() {
    let dragon = Unit { tribes: DRAGON, ..unit("", 9, 1) };
    let mech = Unit { tribes: MECH, ..unit("", 3, 1) };
    let dead = Unit { tribes: BEAST, ..unit("", 8, 0) };
    let partner = [dragon, dragon, mech, dead, dead];
    let pool = [dragon, mech];
    let mut t = team(&[]);
    t.available_tribes = MECH | BEAST;
    t.partner = &partner;
    t.pools[Pool::Shop as usize] = &pool;
    t.partner_draw(2, true);
    assert_eq!((t.gifts.attack, t.gifts.minions, t.missing_pools), (6, 2, 0));
    t.partner = &[];
    t.partner_draw(1, true);
    assert_eq!(t.missing_pools, 1 << Pool::PartnerBoard as u8);
}

#[test]
fn dark_scout_skips_ineligible_history_rewards_when_other_gifts_exist() {
    let mut inactive = minion("inactive", 9, 9);
    inactive.dark_gifts = Some(vec!["BG36_MidGameEffect_000t28".into()]);
    let mut good = minion("BG_CFM_315", 2, 3);
    good.dark_gifts = Some(vec!["BG36_MidGameEffect_000t11".into()]);
    let pools = compile_pools(&[inactive, good]);
    for seed in 1..=24 {
        let mut t = team(&[unit("BG37_Giant_895", 1, 1)]);
        t.pools = pools.each_ref().map(Vec::as_slice);
        t.gift_history[0] = Some(0);
        t.sell(0, &mut Rng::new(seed));
        assert_eq!((t.held().len(), t.held()[0].kind, t.missing_pools), (2, Cat, 0));
    }
}

#[test]
fn relay_nested_rattles_use_sender_records_even_when_handles_collide() {
    let mut sender = power_side("");
    let mut receiver = power_side("");
    let mut saved = minion("BG37_Giant_825", 3, 6);
    saved.stored_minion = Some(Box::new(modified("BG37_321", &[("BG37_900e", 0), ("BG35_604", 0)])));
    sender.minions = vec![minion("TB_BaconShop_HP_105t", 1, 1), saved.clone()];
    saved.stored_minion = Some(Box::new(modified("", &[("BG37_900e", 0)])));
    receiver.minions = vec![saved];
    let next = crate::pair(&mut sender, receiver);
    let start = Opening::from_side(&sender);
    let mut rng = Rng::new(17);
    let mut t = prepare(&start, true, &rng, false);
    t.copy_rattles(0, t.b[1], 1);
    t.targeted_spell(119471, t.b[0].id, &mut rng);
    rotate(&mut t, &next, true, &mut rng, false);
    let fish = t.held()[0];
    assert_ne!(t.rattles(fish.extra)[0].stored, t.b[0].stored);
    let mut enemy = team(&[]);
    assert_eq!(t.trigger(fish, 1, &mut enemy, &mut rng), 1);
    assert_eq!(t.trigger(t.b[1], 2, &mut enemy, &mut rng), 3);
    assert!(t.b[2].is(UNDEAD) && t.b[4].is(BEAST));
    assert_eq!(t.missing_pools, 0);
}
#[test]
fn relay_copies_keep_cruiser_upgrades_and_magnetic_listeners() {
    let mut sender = power_side("");
    let mut receiver = power_side("");
    sender.minions = vec![modified("BG31_HERO_801pt", &[("BG31_HERO_801ptce", 9)])];
    receiver.minions = vec![modified("BG31_HERO_801pt", &[("BG31_HERO_801ptce", 2)])];
    let next = crate::pair(&mut sender, receiver);
    let start = Opening::from_side(&sender);
    let mut rng = Rng::new(11);
    let mut t = prepare(&start, true, &rng, false);
    t.b[0].tribes = MECH;
    t.magnetize(0, unit("BG31_177", 1, 1), false);
    t.pass_minion(t.b[0]);
    t.pass_minion(t.b[0]);
    rotate(&mut t, &next, true, &mut rng, false);
    assert_eq!(t.ship_upgrades(t.b[0]).unwrap().cannons, [2]);
    let copy = t.held()[0];
    assert_eq!(t.ship_upgrades(copy).unwrap().cannons, [9]);
    assert_eq!((t.relay_ships.len(), t.magnetic_bonuses.len()), (1, 1));
    t.b[0] = copy;
    t.magnetize(0, unit("", 1, 1), false);
    assert_eq!((t.b[0].attack, t.b[0].health), (copy.attack + 4, copy.health + 2));
    assert_eq!(t.held()[1].magnetic_text.absorbed, copy.magnetic_text.absorbed);
    assert!(t.ship_upgrades(copy.original()).is_none());
}
#[test]
fn invalid_relay_reference_does_not_alias_or_consume_a_full_hand() {
    for full in [false, true] {
        let mut sender = power_side("");
        let mut receiver = power_side("");
        if full { receiver.hand_slots = vec![-1; 10]; }
        let next = crate::pair(&mut sender, receiver);
        let start = Opening::from_side(&sender);
        let mut rng = Rng::new(2);
        let mut t = prepare(&start, true, &rng, false);
        let mut invalid = unit("", 2, 2);
        invalid.stored = 1;
        t.stored.push([invalid, Unit::default()]);
        t.pass_minion(invalid);
        rotate(&mut t, &next, true, &mut rng, false);
        assert!(t.held().is_empty());
        assert_eq!(t.missing_pools, if full { 0 } else { 1 << Pool::RelayHand as u8 });
        assert_eq!(t.generated_slots.len(), usize::from(!full));
    }
}
#[test]
fn first_sale_is_spent_on_the_doll_received_by_partner() {
    let mut sender = power_side("");
    sender.minions = vec![minion("BGDUO_115", 3, 4)];
    let next = crate::pair(&mut sender, power_side(""));
    let start = Opening::from_side(&sender);
    let mut rng = Rng::new(4);
    let mut t = prepare(&start, true, &rng, false);
    t.b[0].script.0 = Some(1);
    t.sell(0, &mut rng);
    rotate(&mut t, &next, true, &mut rng, false);
    let mut replay = team(&[t.held()[0]]);
    replay.sell(0, &mut rng);
    assert_eq!((replay.gifts.minions, replay.missing_pools), (0, 0));
}
#[test]
fn partner_random_rattle_uses_shared_shop_without_borrowing_personal_rewards() {
    let mut sender = power_side("");
    let mut buddy = minion("TB_BaconShop_HERO_02_Buddy", 4, 3);
    buddy.reward_pool = Some("own_buddy".into());
    let mut seven = minion("BG29_611", 99, 99);
    seven.tier = 7;
    sender.random_shop = Some(vec![minion("BG29_611", 8, 6), minion("", 3, 4), seven, buddy]);
    let next = crate::pair(&mut sender, power_side(""));
    let start = Opening::from_side(&sender);
    let mut rng = Rng::new(31);
    let mut t = prepare(&start, true, &rng, false);
    t.trigger(unit("BGDUO31_203_G", 2, 2), 0, &mut team(&[]), &mut rng);
    rotate(&mut t, &next, true, &mut rng, false);
    assert_eq!(t.held().len(), 2);
    assert!(t.held().iter().all(|u| u.attack == 8));
    assert!(t.pools[Pool::OwnBuddy as usize].is_empty());
    assert_eq!(t.pools[Pool::Rattle as usize].len(), 1);
    assert_eq!(t.trigger(t.held()[0], 1, &mut team(&[]), &mut rng), 1);
    assert_eq!(t.missing_pools, 0);
    let mut own = power_side("");
    own.random_shop = Some(vec![minion("", 11, 5)]);
    let explicit = crate::pair(&mut sender, own);
    assert_eq!(explicit.pools[Pool::Shop as usize][0].attack, 11);
}

#[test]
fn mirage_and_orb_choose_after_sale_without_spending_the_reserve_buff() {
    let mut active = power_side("");
    active.minions = vec![minion("BGDUO_125", 1, 2)];
    let mut reserve = power_side("");
    let mut feast = minion("BGDUO33_150", 4, 5);
    feast.script1 = Some(1);
    reserve.minions = vec![minion("", 10, 11), feast];
    let next = crate::pair(&mut active, reserve);
    let opening = Opening::from_side(&active);
    let mut rng = Rng::new(29);
    let mut t = prepare(&opening, true, &rng, false);
    let mut enemy = team(&[]);
    Objective::Orb.apply(&mut t, &mut enemy, &mut rng);
    assert_eq!(t.b[1].health, 11);
    t.partner_sale(unit("", 3, 9));
    t.start(1, &mut enemy, &mut rng);
    Objective::Orb.apply(&mut t, &mut enemy, &mut rng);
    for v in [t.b[0], t.b[2]] {
        assert_eq!((v.kind, v.attack, v.health), (PartnerFeast, 7, 14));
    }
    assert_eq!(t.partner[1].health, 5);
    rotate(&mut t, &next, true, &mut rng, false);
    assert_eq!((t.b[1].attack, t.b[1].health), (7, 14));
}
#[test]
fn orb_and_gloop_copy_shared_growth_once_and_keep_later_deaths() {
    let mut active = power_side("");
    let mut reserve = power_side("");
    reserve.counters.scribes_lost = Some(2);
    reserve.minions = vec![minion("BGDUO31_208", 12, 12), minion("", 10, 14)];
    reserve.minions[0].tier = 5;
    let next = crate::pair(&mut active, reserve);
    let opening = Opening::from_side(&active);
    let mut rng = Rng::new(30);
    let mut t = prepare(&opening, true, &rng, false);
    let mut enemy = team(&[]);
    t.scribe_died();
    Objective::Orb.apply(&mut t, &mut enemy, &mut rng);
    Objective::Gloop(1).resolve(&mut t, &mut enemy, &mut rng).unwrap();
    assert_eq!(t.scribe_deaths, 3);
    for v in t.live() { assert_eq!((v.kind, v.attack, v.health), (Scribe, 16, 16)); }
    t.scribe_died();
    assert_eq!((t.b[0].health, t.b[1].health), (20, 20));
    rotate(&mut t, &next, true, &mut rng, false);
    assert_eq!((t.b[0].health, t.scribe_deaths), (20, 4));
}
#[test]
fn observed_reserve_is_not_buffed_twice_or_used_to_predict_prior_deaths() {
    for rewind in [false, true] {
        let mut active = power_side("");
        let mut reserve = power_side("");
        reserve.counters.reserve_used = true;
        reserve.counters.before_relay_board = rewind;
        reserve.counters.scribes_lost = Some(11);
        reserve.minions[0].deity = true;
        let next = crate::pair(&mut active, reserve);
        let opening = Opening::from_side(&active);
        let mut rng = Rng::new(31);
        let mut t = prepare(&opening, true, &rng, false);
        assert_eq!(t.scribe_deaths, 0);
        t.buff_team_gods(7);
        Objective::Orb.apply(&mut t, &mut team(&[]), &mut rng);
        let expected = if rewind { 11 } else { 4 };
        assert_eq!(t.b[1].health, expected);
        rotate(&mut t, &next, true, &mut rng, false);
        assert_eq!(t.b[0].health, expected);
    }
}
#[test]
fn orb_and_gloop_distinguish_hidden_and_empty_boards() {
    for known in [false, true] {
        for effect in [Objective::Orb, Objective::Gloop(1)] {
            let mut t = team(&[unit("", 1, 2)]);
            t.partner_known = known;
            effect.resolve(&mut t, &mut team(&[]), &mut Rng::new(5)).unwrap();
            assert_eq!(t.n, 1);
            assert_eq!(t.missing_pools, if known { 0 } else { 1 << Pool::PartnerBoard as u8 });
        }
    }
}

#[test]
fn legacy_golden_ids_replay_brann_kalecgos_and_silence() {
    let mut rng = Rng::new(91);
    let mut t = team(&[unit("TB_BaconUps_045",4,8),unit("TB_BaconUps_109",8,24),unit("TB_BaconUps_093",2,2)]);
    t.battlecry(3, &mut rng);
    assert_eq!((t.n, t.b[1].attack, t.b[1].health), (6, 26, 42));
    assert!(t.live()[3..].iter().all(|v| v.gold && v.attack == 2 && v.is(BEAST)));
    let mut m = minion("TB_BaconUps_045", 4, 8);
    m.silenced = true;
    let muted = Unit::from_card(&m);
    assert_eq!((muted.kind, muted.original().kind), (Plain, Brann));
    assert_eq!(muted.card_key, unit("BG_LOE_077_G",4,8).card_key);
    assert_eq!(printed_id("TB_BaconUps_999999"), "TB_BaconUps_999999");
    assert!(compile_pools(&[minion("TB_BaconUps_085",12,12)])[Pool::Shop as usize].is_empty());
}
#[test]
fn mimic_golden_goldrinn_grows_board_hand_and_future_beasts_once() {
    let mut m = modified("BG37_321", &[("TB_BaconUps_085", 0)]);
    m.deathrattle = true;
    let mut side = power_side("");
    side.minions = vec![m, minion("TB_BaconUps_135",8,6)];
    side.hand = vec![minion("TB_BaconUps_093t",2,2)];
    let opening = Opening::from_side(&side);
    let mut rng = Rng::new(8);
    let mut t = prepare(&opening, true, &rng, false);
    t.trigger(t.b[0], 1, &mut team(&[]), &mut rng);
    assert_eq!((t.b[1].attack, t.b[1].health), (20,18));
    assert_eq!(t.hand_stats(t.hand_body(0)), (14,14));
    t.summon_from_hand(0,2,t.hand_body(0),&mut rng);
    assert_eq!((t.b[2].attack,t.b[2].health,t.missing_pools),(14,14,0));
}
#[test]
fn missing_rewards_preserve_hand_order_on_direct_cast_and_shudderling_replay() {
    let mut rng = Rng::new(12);
    for spell in [105265,105264,119718,122864,126957,103793,117670,110400,117671] {
        let history = [Unit { script: (Some(spell),None), ..unit("BG33_890t",1,2) }];
        for replay in [false,true] {
            let mut t = team(&[if replay {unit("TB_BaconShop_HP_022t",1,1)} else {history[0]}, unit("BG34_Giant_327",2,2)]);
            t.history = &history;
            t.b[0].tribes = 128;
            t.slots = &[-1;9];
            t.battlecry(1,&mut rng);
            assert_eq!(t.generated_slots, [-9], "{spell} {replay}");
            assert_eq!((t.b[0].attack,t.b[0].health),(3,if replay {4} else {5}), "{spell} {replay}");
            assert!(!t.discard_pair());
            assert_eq!(t.consumed, 0);
            if spell == 117671 { assert_eq!(t.gifts.unknown,2); }
        }
    }
}
#[test]
fn all_construct_pairs_restore_original_text_and_stats_after_silence() {
    for (i, body) in BODIES.iter().enumerate() {
        for (j, part) in PARTS.iter().enumerate() {
            let expected = construct(i,j);
            let mut m = modified(body.0, &[("BG25_HERO_100pt",part.0)]);
            m.silenced = true;
            m.tier = 0;
            let original = Unit::from_card(&m).original();
            assert_eq!((original.base, original.tribes, original.tier, original.cry, original.rally, original.dr),
                (expected.base, expected.tribes, expected.tier, expected.cry, expected.rally, expected.dr), "{} {}",body.0,part.0);
        }
    }
}
#[test]
fn dark_scout_full_hand_can_still_pass_mirror_monster_to_reserve() {
    let mut a = power_side("");
    a.hand_slots = vec![-1;10];
    a.minions = vec![minion("BG37_Giant_895",1,1)];
    a.minions[0].script1 = Some(4);
    let mut mirror = minion("BGDUO_108",4,4);
    mirror.tier = 4;
    a.random_shop = Some(vec![mirror]);
    let next = crate::pair(&mut a,power_side(""));
    let opening = Opening::from_side(&a);
    let mut rng = Rng::new(6);
    let mut t = prepare(&opening,true,&rng,false);
    t.sell(0,&mut rng);
    assert!(t.generated_slots.is_empty());
    assert_eq!(t.gifts.minions,1);
    rotate(&mut t,&next,true,&mut rng,false);
    assert_eq!(t.held()[0].kind, MirrorMonster);
}

#[test]
fn guided_trace_respects_legal_targets_and_isolates_random_runs() {
    let mut a=power_side("");
    a.minions=vec![minion("a",3,4),minion("b",3,4)];
    let mut b=power_side("");
    b.minions=vec![minion("c",3,4),minion("d",3,4)];
    let left=Opening::from_side(&a);
    let choice=|side,slot| Choice(1,side,0,slot,[["a","b"],["c","d"]].map(|ids|
        ids.map(|id|(id.to_string(),false,3,4)).to_vec()),None);
    let run=|right:&Opening,c| {
        let bytes=guided(&left,right,[None,None],42,vec![c]).unwrap();
        serde_json::from_slice::<serde_json::Value>(&bytes).unwrap()
    };
    let right=Opening::from_side(&b);
    let baseline=record(&left,&right,[None,None],42).unwrap();
    for side in [1,2] {
        for slot in [0,1] {assert_eq!(run(&right,choice(side,slot))[2],1);}
    }
    let mut stale=choice(1,1);
    stale.4[0][0].2+=1;
    assert_eq!(run(&right,stale)[2],0);
    assert_eq!(run(&right,choice(1,7))[2],0);
    assert_eq!(record(&left,&right,[None,None],42).unwrap(),baseline);
    b.minions[0].keywords=1;
    assert_eq!(run(&Opening::from_side(&b),choice(1,1))[2],0);
    b.minions[0].keywords=128;
    assert_eq!(run(&Opening::from_side(&b),choice(1,0))[2],0);
}

#[test]
fn guided_first_attack_checks_the_board_after_hand_summons() {
    let mut a=power_side("");
    a.minions=vec![minion("a",3,4),minion("b",3,4)];
    let mut b=power_side("");
    b.minions=vec![minion("c",3,4)];
    b.hand=vec![minion("BG32_330",2,3)];
    b.hand_slots=vec![0];
    let left=Opening::from_side(&a);
    let right=Opening::from_side(&b);
    let observed=Choice(1,2,0,1,[vec![("a".into(),false,3,4),("b".into(),false,3,4)],
        vec![("c".into(),false,3,4),("BG32_330".into(),false,2,3)]],None);
    let bytes=guided(&left,&right,[None,None],42,vec![observed]).unwrap();
    let data:serde_json::Value=serde_json::from_slice(&bytes).unwrap();
    assert_eq!(data[2],1);
    let random=record(&left,&right,[None,None],42).unwrap();
    let data:serde_json::Value=serde_json::from_slice(&random).unwrap();
    assert_eq!(data[1].as_array().unwrap().iter().find(|e|e["kind"]=="attack").unwrap()["side"],1);
}

#[test]
fn chromatic_whelps_recover_missing_tribe_in_archived_boards() {
    for id in ["BG34_634t","BG34_635t","BG34_636t","BG34_637t","BG34_638t"] {
        assert!(Unit::from_card(&minion(id,4,6)).is(DRAGON));
    }
    assert!(!Unit::from_card(&minion("unknown",4,6)).is(DRAGON));
}
#[test]
fn replay_infers_guardian_health_and_rage_only_from_legal_candidates() {
    let run=|a:&Side,b:&Side,row:Vec<(&str,i32,i32)>,shields:Vec<u32>| {
        let choice=Choice(1,2,0,0,[vec![("a".into(),false,3,4)],row.into_iter().map(|(id,x,y)|(id.into(),false,x,y)).collect()],Some([vec![0],shields]));
        let bytes=guided(&Opening::from_side(a),&Opening::from_side(b),[None,None],42,vec![choice]).unwrap();
        let data:serde_json::Value=serde_json::from_slice(&bytes).unwrap();
        data[2].as_u64().unwrap()
    };
    let mut a=power_side(""); a.minions=vec![minion("a",3,4)];
    let mut b=power_side(""); b.minions=vec![minion("BG34_635t",4,6),minion("BG34_638t",6,4),minion("BG24_500",3,2)];
    assert_eq!(run(&a,&b,vec![("BG34_635t",6,8),("BG34_638t",6,4),("BG24_500",3,2)],vec![2,0,0]),1);
    assert_eq!(run(&a,&b,vec![("BG34_635t",4,6),("BG34_638t",8,6),("BG24_500",3,2)],vec![0,2,0]),1);
    b.minions=vec![minion("b",3,4),minion("c",4,5)];
    a.effects=vec!["BG28_573".into()];
    assert_eq!(run(&a,&b,vec![("b",3,1),("c",4,5)],vec![0,0]),1);
    assert_eq!(run(&a,&b,vec![("b",3,4),("c",4,1)],vec![0,0]),1);
    a.effects.clear(); b.effects=vec!["TB_BaconShop_HP_103".into()]; b.tier=2;
    b.random_shop=Some(vec![minion("d",2,3),minion("e",4,5)]);
    for (id,x,y,n) in [("d",2,3,1),("e",4,5,1),("absent",4,5,0)] {
        assert_eq!(run(&a,&b,vec![("b",3,4),("c",4,5),(id,x,y)],vec![0,0,0]),n);
    }
}

#[test]
fn reborn_at_last_attack_slot_gets_a_turn_but_older_slot_stays_spent() {
    for last in [1, 3] {
        let mut dead = unit("a", 3, 0);
        dead.flags = Keyword::Reborn as u32;
        dead.attacked = true;
        let mut side = team(&[dead, unit("b", 2, 2)]);
        side.last_regular_attacker = last;
        settle(&mut side, &mut Team::default(), &mut Rng::new(42)).unwrap();
        assert_eq!(side.n, 2);
        assert_eq!(next_attacker(&mut side.b[..2]), Some(if last == 1 { 0 } else { 1 }));
    }
}
#[test]
fn deathrattle_replacement_of_last_attacker_is_not_skipped() {
    let mut dead = unit("BG29_611", 2, 0);
    dead.attacked = true;
    dead.dr = true;
    let mut side = team(&[dead, unit("b", 2, 2)]);
    side.last_regular_attacker = 1;
    settle(&mut side, &mut Team::default(), &mut Rng::new(42)).unwrap();
    assert!(side.n >= 2);
    assert_eq!(next_attacker(&mut side.b[..side.n]), Some(0));
}

#[test]
fn ozumat_waits_for_a_real_vacancy_and_never_resummons() {
    let mut a = team(&[unit("a", 2, 4); BOARD]);
    let mut b = team(&[]);
    let mut rng = Rng::new(42);
    Objective::Tentacle(14).resolve(&mut a, &mut b, &mut rng).unwrap();
    a.available_space(&mut rng);
    assert_eq!(a.pending_tentacle, Some(14));
    a.b[2].health = 0;
    settle(&mut a, &mut b, &mut rng).unwrap();
    assert_eq!(a.n, BOARD);
    let token = a.b[BOARD - 1];
    assert_eq!((token.attack, token.health, token.flags), (14, 14, 1));
    assert_eq!(token.card_key, Unit::printed_key("BG23_HERO_201pt"));
    a.b[BOARD - 1].health = 0;
    settle(&mut a, &mut b, &mut rng).unwrap();
    assert_eq!(a.n, BOARD - 1);
}
#[test]
fn cthun_wakes_at_the_triggering_aberration_slot() {
    let mut dying = unit("a", 1, 0);
    dying.tribes = ABERRATION;
    let mut a = team(&[unit("b", 1, 3), dying, unit("c", 2, 4)]);
    let mut god = unit("BGFYM_000", 10, 12);
    god.script.0 = Some(1);
    a.prepare_god(Some(god));
    settle(&mut a, &mut Team::default(), &mut Rng::new(42)).unwrap();
    assert_eq!(a.b[1].kind, Cthun);
    assert_eq!((a.b[0].attack, a.b[2].attack), (6, 7));
}

#[test]
fn partial_chest_needs_visible_progress_and_legal_pool() {
    let mut scout = unit("BG32_330", 3, 3);
    scout.tribes = 8;
    scout.tier = 5;
    let pool = [scout];
    let mut a = team(&[]);
    a.hand_incomplete = true;
    a.trace_side = 1;
    a.replay_chest_scout = true;
    a.pools[Pool::Shop as usize] = &pool;
    let mut rng = Rng::new(23);
    a.chest(1, &mut rng);
    assert!(a.held().is_empty());
    a.partial_chest = 2;
    a.chest(1, &mut rng);
    assert_eq!(a.partial_chest, 1);
    a.chest(1, &mut rng);
    assert!(a.held().is_empty());
    assert_eq!(a.pending_scouts, 0);
    assert_eq!(rng.0, 23);
}

#[test]
fn relay_summons_only_new_scout_from_partial_hand() {
    let mut a = power_side("");
    // Outnumber the opening opponent so the rally resolves before relay.
    a.minions = vec![minion("BG37_Giant_230", 10, 20), minion("ally", 1, 1)];
    a.hand = vec![minion("BG32_330", 4, 4)];
    a.hand_incomplete = true;
    a.counters.chest_remaining = 1;
    let mut scout = minion("BG32_330", 3, 3);
    scout.tribes = 8;
    scout.tier = 1;
    a.random_shop = Some(vec![scout]);
    let mut b = power_side("");
    b.minions = vec![minion("b", 1, 1)];
    let mut c = power_side("");
    c.minions = vec![minion("c", 1, 1)];
    let reserve = crate::pair(&mut b, c);
    let bytes = record(&Opening::from_side(&a), &Opening::from_side(&b), [None, Some(&reserve)], 42).unwrap();
    let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
    let events = data[1].as_array().unwrap();
    let mut summons = events.iter().skip_while(|e| e["kind"] != "relay").filter(|e| e["kind"] == "summon");
    let summon = summons.next().expect("new golden scout at relay");
    let row = summon["rows"][0].as_array().unwrap();
    let v = row.last().unwrap();
    assert_eq!((v[2].as_i64(), v[3].as_i64(), v[5].as_bool()), (Some(12), Some(12), Some(true)));
    assert!(summons.next().is_none());
    let summon_index = events.iter().position(|e| std::ptr::eq(e, summon)).unwrap();
    let resolved = events.get(summon_index + 1).expect("post-listener summon snapshot");
    assert_eq!(resolved["kind"], "summonResolve");
    assert_eq!(resolved["side"], summon["side"]);
    assert_eq!(resolved["source"], summon["source"]);
}

#[test]
fn guided_rally_selects_either_tribe_representative_but_never_both() {
    let mut a = power_side("");
    let mut rally = minion("BG34_320", 1, 9);
    rally.tribes = BEAST;
    rally.script1 = Some(8);
    rally.script2 = Some(8);
    let mut dragon = minion("d", 2, 3);
    dragon.tribes = DRAGON;
    a.minions = vec![rally, dragon.clone(), dragon];
    let mut b = power_side("");
    b.minions = vec![minion("b", 1, 100)];
    let left = Opening::from_side(&a);
    let right = Opening::from_side(&b);
    for (x, y, matched) in [(8, 0, 2), (0, 8, 2), (8, 8, 1)] {
        let first = Choice(1, 1, 0, 0, [vec![("BG34_320".into(),false,1,9),
            ("d".into(),false,2,3),("d".into(),false,2,3)], vec![("b".into(),false,1,100)]], None);
        let next = Choice(1, 2, 0, 0, [vec![("BG34_320".into(),false,9,16),
            ("d".into(),false,2+x,3+x),("d".into(),false,2+y,3+y)], vec![("b".into(),false,1,91)]], None);
        let bytes = guided(&left, &right, [None,None], 42, vec![first,next]).unwrap();
        let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
        assert_eq!(data[2], matched, "{x}/{y}");
    }
}

#[test]
fn guided_cthun_splits_remainders_independently_and_rejects_extra_points() {
    let mut a = power_side("");
    let mut dying = minion("a", 1, 1);
    dying.tribes = ABERRATION;
    a.minions = vec![dying, minion("b", 1, 3), minion("c", 2, 4)];
    let mut god = minion("BGFYM_000", 11, 13);
    god.script1 = Some(1);
    a.sleeping_god = Some(god);
    let mut b = power_side("");
    b.minions = vec![minion("enemy", 2, 100)];
    let left = Opening::from_side(&a);
    let right = Opening::from_side(&b);
    for (x, y, expected) in [(1,0,2), (0,1,2), (1,1,1), (0,0,1)] {
        let first = Choice(1,1,0,0,[vec![("a".into(),false,1,1),("b".into(),false,1,3),
            ("c".into(),false,2,4)],vec![("enemy".into(),false,2,100)]],None);
        let next = Choice(1,2,0,0,[vec![("BGFYM_000".into(),false,11,13),("b".into(),false,6+x,9+y),
            ("c".into(),false,7+y,10+x)],vec![("enemy".into(),false,2,99)]],None);
        let bytes = guided(&left,&right,[None,None],42,vec![first,next]).unwrap();
        let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
        assert_eq!(data[2],expected,"{x}/{y}");
        let events=data[1].as_array().unwrap();
        let resolved=events.iter().find(|e| e["kind"]=="summonResolve").unwrap();
        let row=resolved["rows"][0].as_array().unwrap();
        assert_eq!(row[1][2].as_i64().unwrap()+row[2][2].as_i64().unwrap(),14);
        assert_eq!(row[1][3].as_i64().unwrap()+row[2][3].as_i64().unwrap(),20);
    }
}

#[test]
fn guided_dark_gifts_transfer_only_the_source_stats_to_one_survivor() {
    for (gift, atk, hp) in [("BG36_MidGameEffect_000te2", 2, 0), ("BG36_MidGameEffect_000t2e2", 0, 9)] {
        let mut a = power_side("");
        a.minions = vec![modified("a", &[(gift, 0)]), minion("b", 1, 3), minion("c", 2, 4)];
        let mut b = power_side("");
        b.minions = vec![minion("enemy", 20, 100)];
        let left = Opening::from_side(&a);
        let right = Opening::from_side(&b);
        for (x, y, expected) in [(1,0,2), (0,1,2), (1,1,1), (0,0,1)] {
            let first = Choice(1,1,0,0,[vec![("a".into(),false,2,9),("b".into(),false,1,3),
                ("c".into(),false,2,4)],vec![("enemy".into(),false,20,100)]],None);
            let next = Choice(1,2,0,0,[vec![("b".into(),false,1+atk*x,3+hp*x),
                ("c".into(),false,2+atk*y,4+hp*y)],vec![("enemy".into(),false,20,98)]],None);
            let bytes = guided(&left,&right,[None,None],42,vec![first,next]).unwrap();
            let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
            assert_eq!(data[2],expected,"{gift} {x}/{y}");
        }
    }
}

#[test]
fn duke_reborn_reapplies_discard_history_without_rebuffing_visible_copies() {
    for (count, bonus) in [(None, 0), (Some(14), 42), (Some(17), 51), (Some(18), 54)] {
        let mut duke = unit("BG37_Giant_523", 3, 3);
        duke.script = (Some(3), Some(3));
        duke.buff(90, 74);
        duke.flags |= Keyword::Reborn as u32;
        let hand = [duke];
        let mut t = team(&[duke]);
        t.hand = &hand;
        t.counters(Counters { discard_count: count, ..Default::default() });
        t.seed_hand_growth();
        for mut copy in [t.b[0], t.held()[0]] {
            t.sync_growth(&mut copy);
            assert_eq!((copy.attack, copy.health), (93, 77));
        }
        t.b[0].health = -44;
        settle(&mut t, &mut Team::default(), &mut Rng::new(42)).unwrap();
        assert_eq!((t.b[0].attack, t.b[0].health), (3 + bonus, 1 + bonus));
    }
}

#[test]
fn flanks_pass_regular_initiative_even_when_the_power_owner_outnumbers_the_enemy() {
    let mut owner = power_side("TB_BaconShop_HP_069");
    owner.minions = vec![minion("l", 1, 20), minion("m", 1, 20), minion("r", 1, 20)];
    let mut enemy = power_side("");
    enemy.minions = vec![minion("e", 2, 30)];
    for (a, b, expected) in [(&owner, &enemy, [1, 1, 2, 1]), (&enemy, &owner, [2, 2, 1, 2])] {
        let bytes = record(&Opening::from_side(a), &Opening::from_side(b), [None, None], 42).unwrap();
        let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
        let sides: Vec<_> = data[1].as_array().unwrap().iter().filter(|e| e["kind"] == "attack")
            .take(4).map(|e| e["side"].as_i64().unwrap()).collect();
        assert_eq!(sides, expected);
    }
}

#[test]
fn blocked_flanks_leave_ordinary_initiative_intact() {
    let mut owner = power_side("TB_BaconShop_HP_069");
    let mut blocked = minion("blocked", 1, 10);
    blocked.keywords = Keyword::CantAttack as u32;
    owner.minions = vec![blocked.clone(), minion("m", 3, 10), blocked];
    let enemy = power_side("");
    let bytes = record(&Opening::from_side(&owner), &Opening::from_side(&enemy), [None, None], 42).unwrap();
    let data: serde_json::Value = serde_json::from_slice(&bytes).unwrap();
    let first = data[1].as_array().unwrap().iter().find(|e| e["kind"] == "attack").unwrap();
    assert_eq!(first["side"], 1);
    assert_eq!(first["source"], 2);
}

#[test]
fn caretaker_four_blocked_skeletons_stack_team_and_undead_bonuses() {
    let mut t = team(&[unit("", 1, 1); BOARD - 1]);
    t.b[0] = unit("BG30_129", 4, 10);
    t.undead = 1;
    t.trigger(unit("BG34_Giant_618", 1, 1), 0, &mut team(&[]), &mut Rng::new(8));
    assert_eq!(t.n, BOARD);
    assert_eq!(t.undead, 5);
    let skeleton = t.live().iter().find(|v| v.card_key == Unit::printed_key("BG_ICC_026t")).unwrap();
    assert_eq!((skeleton.attack, skeleton.health), (18, 9));
    assert_eq!((t.b[6].attack, t.b[6].health), (13, 9));
}

#[test]
fn overflow_uses_logged_values_and_golden_highest_health_bonus_once() {
    let mut t = team(&[unit("", 1, 1); BOARD - 1]);
    t.b[0] = unit("BG30_124_G", 1, 1);
    t.b[0].script = (Some(6), Some(6));
    t.b[1] = unit("BG37_039_G", 1, 40);
    t.b[2] = unit("BG30_129", 1, 1);
    t.b[2].script = (Some(2), Some(2));
    let mut u = unit("", 1, 1);
    u.tribes = UNDEAD;
    let mut rng = Rng::new(1);
    assert!(t.summon(t.n, u, true, &mut rng));
    assert_eq!(t.b[0].attack, 7);
    assert!(!t.summon(t.n, u, true, &mut rng));
    assert_eq!((t.b[0].attack, t.b[0].health), (27, 27));
    assert_eq!((t.b[1].attack, t.b[1].health), (27, 66));
}

#[test]
fn revealed_and_estimated_cannon_ammo_receive_undead_attack_once() {
    for known in [true, false] {
        let mut doll = unit("BGDUO_115", 3, 4);
        doll.tribes = ALL;
        let pool = [doll];
        let mut t = team(&[]);
        t.undead = 3;
        t.shot_ready = true;
        t.pools[if known { Pool::LoadedShot } else { Pool::Shop } as usize] = &pool;
        let mut enemy = team(&[unit("", 1, 10)]);
        t.launch_shot(&mut enemy, &mut Rng::new(42)).unwrap();
        assert_eq!((t.b[0].attack, enemy.b[0].health), (6, 4));
    }
}

#[test]
fn initiative_counts_follow_board_size_and_merge() {
    for (count, expected) in [(1, None), (2, Some(1025))] {
        let mut req: Request = serde_json::from_str(r#"{"Ours":{"Health":30,"Tier":1,"Minions":[]},"Theirs":{"Health":30,"Tier":1,"Minions":[]},"Iterations":1025,"Seed":7}"#).unwrap();
        req.ours.minions = vec![minion("A",9,9); count];
        req.theirs.minions = vec![minion("B",1,1)];
        let result = run(req);
        assert_eq!(result.wins, 1025);
        assert_eq!(result.first_samples, result.first_wins);
        if let Some(n) = expected { assert_eq!(result.first_samples,n); }
        else { assert!((400..625).contains(&result.first_samples)); }
    }
}
