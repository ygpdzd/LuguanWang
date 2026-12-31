use super::*;

// Only the primary enchantment is an ongoing effect. For example, 71e2 is the
// attack already gained from 71e, and must never double the attack again.
macro_rules! gifts {
    ($($name:ident => ($spell:literal, $enchant:literal)),+ $(,)?) => {
        #[derive(Clone, Copy, PartialEq, Eq, Debug)]
        pub(super) enum Gift { $($name),+ }
        impl Gift {
            const ALL: &'static [Self] = &[$(Self::$name),+];
            pub(super) fn enchant(id: &str) -> Option<Self> {
                match id.strip_prefix("BG36_MidGameEffect_000t")? {
                    $($enchant => Some(Self::$name),)+ _ => None,
                }
            }
            pub(super) fn candidates(ids: &[String]) -> u64 {
                ids.iter().fold(0, |mask, id| mask | match id.strip_prefix("BG36_MidGameEffect_000t") {
                    $(Some($spell) => 1u64 << Self::$name as u8,)+ _ => 0,
                })
            }
        }
    }
}

gifts! {
    AttackGift => ("", "e2"), HealthGift => ("2", "2e2"), Majority => ("3", "3e2"),
    Hatch => ("4", "4e2"), Spell => ("5", "5e2"), DoubleHealth => ("7", "7e2"),
    Left => ("9", "9e2"), EndCry => ("10", "10e2"), Copy => ("11", "11e"),
    Reborn => ("12", "12e"), Harpy => ("13", "13e"), Golden => ("14", "14e"),
    Shield => ("15", "15e"), OpenRattle => ("16", "16e"), Replicate => ("18", "18e"),
    Reverse => ("21", "21e"), AllTribes => ("22", "22e"),
    Cries => ("28", "28e"), Deaths => ("29", "29e"), Spells => ("30", "30e"),
    SmallCries => ("28t", "28te"), SmallDeaths => ("29t", "29te"), SmallSpells => ("30t", "30te"),
    Tarecgosa => ("50", "50e"), Grow => ("51", "51e"), Refresh => ("52", "52e"),
    Immune => ("60", "60e"), Golem => ("61", "61e"), Spellcraft => ("62", "62e"),
    Play => ("64", "64e"), BigPlay => ("64t", "64te"), Magnet => ("65", "65e"),
    Feed => ("66", "66e"), Venom => ("69", "69e"), DoubleAttack => ("71", "71e"),
    Titan => ("72", "72e"), Sturdy => ("73", "73e"), Sword => ("74", "74e"),
    Guard => ("75", "75e"), Activate => ("78", "78e"), Stealth => ("79", "79e"),
    Gems => ("80", "80e"), Triple => ("81", "81e"), Kin => ("82", "82e"),
    Discards => ("88", "88e"), Worship => ("89", "89e"), Clone => ("90", "90e"),
}

impl Gift {
    pub(super) fn rattle(self) -> Option<Rattle> {
        let kind = match self {
            Self::AttackGift => GiftAttack,
            Self::HealthGift => GiftHealth,
            Self::Spell => GiftSpell,
            Self::Golem => GiftGolem,
            Self::Refresh => GiftRefresh,
            _ => return None,
        };
        Some(Rattle {
            cunning: false,
            kind,
            gold: false,
            stored: 0,
            script: (None, None),
        })
    }
    fn bit(self) -> u64 {
        1u64 << self as u8
    }
    // Order shared with CombatLog.GiftHistory. Small and regular variants
    // use the same lifetime count but have different multipliers.
    fn history(self) -> Option<(usize, Gift)> {
        match self {
            Self::Cries | Self::SmallCries => Some((0, Self::Cries)),
            Self::Deaths | Self::SmallDeaths => Some((1, Self::Deaths)),
            Self::Spells | Self::SmallSpells => Some((2, Self::Spells)),
            Self::Discards => Some((3, Self::Discards)),
            _ => None,
        }
    }
    fn growth(self, active: u64) -> (i32, i32) {
        let has = |gift: Gift| i32::from(active & gift.bit() != 0);
        let n = match self {
            Self::Cries => 3 * has(Self::Cries) + 2 * has(Self::SmallCries),
            Self::Deaths => 2 * has(Self::Deaths) + has(Self::SmallDeaths),
            Self::Spells => 3 * has(Self::Spells) + 2 * has(Self::SmallSpells),
            Self::Discards => return (3 * has(self), 2 * has(self)),
            _ => 0,
        };
        (n, n)
    }
}

impl Unit {
    pub(super) fn has_gift(&self, gift: Gift) -> bool {
        self.active_gifts & gift.bit() != 0
    }
    pub(super) fn gift_rally(&self) -> bool {
        self.active_gifts & (Gift::Majority.bit() | Gift::Gems.bit() | Gift::Feed.bit()) != 0
    }
    // Logged stats and keywords include the flat part of a gift. Only a card
    // generated during simulation needs those amounts applied from scratch.
    pub(super) fn install_gift(&mut self, gift: Gift, generated: bool) {
        if gift == Gift::AllTribes {
            if self.tribes != 0 && self.tribes != ALL {
                return;
            }
            self.tribes = ALL;
        }
        self.active_gifts |= gift.bit();
        if gift == Gift::Shield && has(self.flags, Keyword::Shield) {
            self.layers = 2;
        }
        if !generated {
            return;
        }
        match gift {
            Gift::AttackGift => self.buff(10, 0),
            Gift::HealthGift => self.buff(0, 10),
            Gift::Hatch => self.buff(6, 6),
            Gift::DoubleHealth => self.buff(0, 15),
            Gift::DoubleAttack => self.buff(15, 0),
            Gift::Sturdy => self.buff(5, 5),
            Gift::Titan => self.buff(1000, 0),
            Gift::Golden => self.upgrade(),
            Gift::Harpy => self.flags |= 2 | 4,
            Gift::Reborn => self.flags |= 16,
            Gift::Venom => self.flags |= 32,
            Gift::Stealth => self.flags |= 128,
            _ => {}
        }
    }
}

impl Team<'_> {
    // Existing stats include all earlier events. Advance only for actual new
    // triggers, including repetitions, while skipping cards already discarded.
    pub(super) fn gift_event(&mut self, event: Gift) {
        if let Some((i, _)) = event.history() {
            self.gift_events[i] = self.gift_events[i].saturating_add(1);
        }
        for i in 0..self.n {
            let u = &self.b[i];
            if u.active_gifts == 0 || u.health <= 0 {
                continue;
            }
            let (a, h) = event.growth(u.active_gifts);
            if a > 0 {
                self.gain(i, a, h);
            }
        }
        for i in 0..self.held().len() {
            let active = self.held()[i].active_gifts;
            if active == 0 || self.spent & (1 << i) != 0 {
                continue;
            }
            let (a, h) = event.growth(active);
            if a > 0 {
                self.gain_hand(i, a, h, 0);
            }
        }
    }

    pub(super) fn eligible_gifts(&self) -> u64 {
        let mut mask = u64::MAX;
        // History gifts are offered only after at least one corresponding event.
        // A trigger earlier in this same trial may have just made a gift eligible.
        for (index, variants) in [
            Gift::Cries.bit() | Gift::SmallCries.bit(), Gift::Deaths.bit() | Gift::SmallDeaths.bit(),
            Gift::Spells.bit() | Gift::SmallSpells.bit(), Gift::Discards.bit(),
        ].into_iter().enumerate() {
            if self.gift_history[index].unwrap_or(0) == 0 && self.gift_events[index] == 0 {
                mask &= !variants;
            }
        }
        mask
    }

    pub(super) fn scout_reward(&mut self, mut card: Unit, rng: &mut Rng) {
        let mask = card.gift_options & self.eligible_gifts();
        let mut copies = 1;
        if mask == 0 {
            self.missing(Pool::DarkGift);
        } else {
            let index = rng.next(mask.count_ones() as usize);
            let gift = Gift::ALL
                .iter()
                .copied()
                .filter(|&g| mask & (1u64 << g as u8) != 0)
                .nth(index)
                .unwrap();
            card.install_gift(gift, true);
            if let Some((i, event)) = gift.history() {
                if self.gift_history[i].is_none() { self.missing(Pool::GiftHistory); }
                let count = self.gift_history[i].unwrap_or(0).saturating_add(self.gift_events[i]);
                let (a, h) = event.growth(card.active_gifts);
                card.buff(a.saturating_mul(count), h.saturating_mul(count));
            }
            if let Some(rattle) = gift.rattle() {
                if self.inherited.len() >= 512 {
                    self.exhausted = true;
                    return;
                }
                self.inherited.push(vec![rattle]);
                card.extra = (self.prepared.len() + self.inherited.len()) as u16;
                card.dr = true;
            }
            if gift == Gift::Copy {
                copies = 2;
            }
        }
        let reward = self.discovered(Some(card));
        self.add_cards(copies, reward, rng);
    }

    pub(super) fn gift_start(&mut self, id: u32, enemy: &mut Team, rng: &mut Rng) {
        let Some(i) = self.pos(id) else { return };
        let active = self.b[i].active_gifts;
        for gift in [
            Gift::DoubleHealth,
            Gift::DoubleAttack,
            Gift::Triple,
            Gift::Left,
            Gift::Worship,
            Gift::OpenRattle,
            Gift::Clone,
        ] {
            if active & gift.bit() == 0 {
                continue;
            }
            let Some(i) = self.pos(id) else { return };
            let u = self.b[i];
            match gift {
                Gift::DoubleHealth => self.gain(i, 0, u.health),
                Gift::DoubleAttack => self.gain(i, u.attack, 0),
                Gift::Triple => self.multiply_body(i, 2),
                Gift::Left => {
                    if let Some(v) = self.b[..i].iter().rev().find(|v| v.health > 0) {
                        self.gain(i, v.attack, 0);
                    }
                }
                Gift::OpenRattle if u.dr => {
                    self.trigger(u, i + 1, enemy, rng);
                }
                Gift::Clone => {
                    self.summon(i + 1, u, false, rng);
                }
                Gift::Worship => {
                    if let Some(v) = self
                        .live()
                        .iter()
                        .find(|v| v.deity && v.health > 0 && v.id != u.id)
                    {
                        self.gain(i, v.attack, v.health);
                    }
                }
                _ => {}
            }
        }
    }
}
