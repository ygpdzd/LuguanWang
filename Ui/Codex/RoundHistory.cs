using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        private readonly DockPanel _roundNav = new() { Visibility = Visibility.Collapsed };
        private readonly ContentControl _roundBack = new();
        private readonly StackPanel _roundItems = new();
        private readonly ScrollViewer _roundRail = new() { Width = 168,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 12, 0) };

        private static List<CombatPlayerSnapshotDoc> OpeningSides(GameDoc game, TurnDoc turn, int number)
        {
            // Prefer each seat's frozen formation independently. A partial opening can be
            // missing a partner even when the earlier recorder has a verified snapshot.
            var sides = turn?.Opening?.ToList() ?? new();
            if (!sides.Any(s => s.Local) && turn?.RecruitBoard != null)
                sides.Add(new() { Local = true, Hero = game.Hero, PlayerId = game.LocalPlayerId, Board = turn.RecruitBoard });
            var known = game.Opponents?.FirstOrDefault(x => x.Turn == number)?.Players;
            if (known != null)
                foreach (var p in known.Where(x => x.Board?.Count > 0 && x.PlayerId > 0 && x.PlayerId != game.LocalPlayerId))
                {
                    if (sides.Any(x => x.PlayerId == p.PlayerId)) continue;
                    if (game.Duos && !game.SeatAware && turn?.Opening != null) continue;
                    sides.Add(new() { PlayerId = p.PlayerId, Hero = p.Hero,
                        Board = p.Board.Select(m => new CombatMinionSnapshotDoc { Position = m.Position, CardId = m.CardId,
                            Golden = m.Golden, Keywords = m.Keywords, Attack = m.Attack, Health = m.Health,
                            Deity = m.Deity, DeityProgress = m.DeityProgress,
                            Effects = m.Effects?.Select(e => new MinionEffectDoc { CardId = e.CardId,
                                SourceCardId = e.SourceCardId, Attack = e.Attack, Health = e.Health }).ToList() }).ToList() });
                }
            if (turn?.Combat != null && (!game.Duos || game.SeatAware || turn.Opening == null))
                foreach (var frame in turn.Combat)
                    foreach (var side in frame.Players ?? new())
                        if (side.PlayerId > 0 && side.Board?.Count > 0 && !sides.Any(x => x.PlayerId == side.PlayerId ||
                            (x.Local && side.Local) || (x.Teammate && side.Teammate))) sides.Add(side);

            return sides;
        }

        private void EnrichOpeningSides(GameDoc game, TurnDoc turn, int number,
            List<CombatPlayerSnapshotDoc> sides)
        {
            // Older game documents did not store the hero power or every opening spell.
            // Read the selected turn only; the combat sidecar has the exact entities.
            try
            {
                var archive = BattleArchive.Load(turn?.ArchiveStart ?? game.StartedAt, game.Hero,
                    game.LocalPlayerId, number);
                var recorded = archive?.Frames?.FirstOrDefault()?.Opening.Sides;
                if (recorded != null)
                    foreach (var side in sides)
                    {
                        var source = recorded.FirstOrDefault(x => x.Seat == side.PlayerId);
                        if (source == null) continue;
                        side.HeroPower = source.HeroPower;
                        var spells = source.Effects?.Where(id => id.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal)
                                || _panel.Store.ByExternalId(id)?.IsSpell == true)
                            .Distinct(StringComparer.Ordinal).ToList();
                        if (spells is { Count: > 0 }) side.OpeningEffects = spells;
                    }
            }
            catch (Exception ex) { Diag.Log.Write("round opening enrichment: " + ex.Message); }
        }

        private static (string Caption, Brush Ink) RoundVerdict(TurnDoc t)
        {
            string damage = t?.CombatDamage?.ToString() ?? "—";
            return t?.Result switch
            {
                "win" => ("胜  造成 " + damage, Skin.Gain),
                "loss" => ("负  受到 " + damage, Skin.Loss),
                "tie" => ("平局  0", Skin.Muted),
                _ => ("未记录", Skin.Muted)
            };
        }

        private Border RoundButton(int number, TurnDoc t, string hero, string enemy, Action select)
        {
            var line = new DockPanel();
            var portraits = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AddThumb(portraits, hero, true, 27);
            if (!string.IsNullOrEmpty(enemy)) AddThumb(portraits, enemy, true, 27);
            else portraits.Children.Add(new TextBlock { Text = "?", Width = 27, Foreground = Skin.Muted,
                VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center });
            DockPanel.SetDock(portraits, Dock.Right);
            line.Children.Add(portraits);
            var text = new StackPanel();
            text.Children.Add(Skin.Label($"第 {number} 回合", 12, Skin.Text));
            var (caption, ink) = RoundVerdict(t);
            text.Children.Add(Skin.Label(caption, 11, ink));
            line.Children.Add(text);
            var item = new Border { Child = line, Padding = new Thickness(8, 7, 3, 7), Margin = new Thickness(0, 0, 4, 5),
                Cursor = Cursors.Hand, CornerRadius = new CornerRadius(8), Background = Skin.Surface };
            item.MouseLeftButtonUp += (_, e) => { e.Handled = true; select(); };
            return item;
        }

        private FrameworkElement Lineup(CombatPlayerSnapshotDoc side, string caption, bool enemy, bool oldFrame)
        {
            var container = new StackPanel();
            var header = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            AddThumb(header, side?.Hero, true, 26);
            header.Children.Add(Skin.Label(caption + "   ", 12, enemy ? Skin.Loss : Skin.Gain));
            if (!string.IsNullOrEmpty(side?.Hero)) header.Children.Add(Skin.Label(NameOf(side.Hero), 12, Skin.Text));
            if (oldFrame) header.Children.Add(Skin.Label("    首次可见", 11, Skin.Muted));
            container.Children.Add(header);
            if (side?.Board is { Count: > 0 } board) container.Children.Add(Formation(board, 63));
            else container.Children.Add(Skin.Label(side?.Board != null ? "空场" : "未记录阵容", 12, Skin.Muted));
            var power = side?.HeroPower > 0
                ? _panel.Store.All.FirstOrDefault(card => card.Id == side.HeroPower)
                : null;
            if (power != null)
            {
                var skill = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 10, 0) };
                AddThumb(skill, power.ExternalId, true, 21);
                skill.Children.Add(Skin.Label("英雄技能  " + power.Name, 11, Skin.Accent));
                container.Children.Add(skill);
            }
            if (side?.TriggeredEffects != null || side?.OpeningEffects != null)
            {
                var effects = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
                var actual = side.TriggeredEffects ?? new();
                var ready = new List<string>(side.OpeningEffects ?? new());
                foreach (string id in actual) ready.Remove(id);
                void Effect(string id, bool fired)
                {
                    var label = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
                    AddThumb(label, id, true, 21);
                    label.Children.Add(Skin.Label((fired ? "已触发  " : "开战时  ") + NameOf(id), 11, fired ? Skin.Accent : Skin.Muted));
                    effects.Children.Add(label);
                }
                foreach (string id in actual) Effect(id, true);
                foreach (string id in ready) Effect(id, false);
                if (effects.Children.Count > 0) container.Children.Add(effects);
            }
            return new Border { Child = container, Background = Skin.Surface, CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 10, 7), Margin = new Thickness(0, 0, 0, 6) };
        }

        private static CombatPlayerSnapshotDoc RoundOpponent(TurnDoc turn, List<CombatPlayerSnapshotDoc> sides) =>
            sides.FirstOrDefault(s => !s.Local && !s.Teammate && s.PlayerId > 0 && s.PlayerId == turn?.OpponentSeat)
            ?? sides.FirstOrDefault(s => !s.Local && !s.Teammate);

        private void ShowOpening(Panel host, GameDoc game, TurnDoc turn, List<CombatPlayerSnapshotDoc> sides)
        {
            host.Children.Clear();
            EnrichOpeningSides(game, turn, turn?.Turn ?? 0, sides);
            var enemy = RoundOpponent(turn, sides);
            var mine = sides.FirstOrDefault(s => s.Local);
            bool uncertain = game.Duos && !game.SeatAware && turn?.Opening == null && turn?.RecruitBoard == null;
            var ally = sides.FirstOrDefault(s => s.Teammate);
            var enemyMate = sides.FirstOrDefault(s => !s.Local && !s.Teammate && s != enemy);
            bool FirstSeen(CombatPlayerSnapshotDoc s) => s != null && turn?.Opening?.Contains(s) != true &&
                !(s.Local && turn?.RecruitBoard != null);
            void Team(bool hostile, CombatPlayerSnapshotDoc main, CombatPlayerSnapshotDoc mate)
            {
                string name = hostile ? "敌方" : uncertain ? "本方 · 归属未确认" : "我方";
                var lead = Lineup(main ?? new() { Hero = hostile ? null : game.Hero }, name, hostile, FirstSeen(main));
                if (!game.Duos) { host.Children.Add(lead); return; }
                var partner = Lineup(mate, hostile ? "敌方队友" : "我方队友", hostile, FirstSeen(mate));
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.Children.Add(lead);
                row.Children.Add(partner);
                bool expanded = false;
                void Layout()
                {
                    bool wide = row.ActualWidth >= 510 && !expanded;
                    Grid.SetColumnSpan(lead, wide ? 1 : 2);
                    Grid.SetColumnSpan(partner, wide ? 1 : 2);
                    Grid.SetColumn(partner, wide ? 1 : 0);
                    Grid.SetRow(partner, wide ? 0 : 1);
                    lead.Margin = new Thickness(0, 0, wide ? 3 : 0, 6);
                    partner.Margin = new Thickness(wide ? 3 : 0, 0, 0, 6);
                    row.Cursor = row.ActualWidth >= 510 ? Cursors.Hand : Cursors.Arrow;
                }
                row.SizeChanged += (_, e) => { if (e.WidthChanged) Layout(); };
                row.MouseLeftButtonUp += (_, e) =>
                {
                    if (row.ActualWidth < 510) return;
                    e.Handled = true;
                    expanded = !expanded;
                    Layout();
                };
                Layout();
                host.Children.Add(row);
            }
            Team(true, enemy, enemyMate);
            Team(false, mine, ally);
        }

        private static string PhaseName(string phase) => phase switch
        {
            "recruit" => "准备阶段", "combat" => "战斗阶段", _ => "阶段未确认"
        };

        // Older clients recorded the PLAY target, each POWER resolution and both zone
        // changes separately. Reconcile only within one turn, player, phase and entity.
        // The original on-disk recording and the index remain untouched.
        private static GameDoc PrepareHistory(GameDoc game)
        {
            if (game?.Turns == null) return game;
            var seats = game.Turns.Where(t => t.Opening != null).SelectMany(t => t.Opening)
                .Where(p => !p.Local && p.PlayerId > 0).GroupBy(p => p.PlayerId)
                .ToDictionary(g => g.Key, g => g.All(p => p.Teammate) ? "队友" : g.All(p => !p.Teammate) ? "对手" : null);
            foreach (var turn in game.Turns)
            {
                // Older versions logged every premium snapshot as an action. Those
                // observations do not establish how or when the card became golden.
                turn.Steps?.RemoveAll(s => s.Action == "golden");
                if (turn.Steps is not { Count: > 0 } steps) continue;
                CleanShopChanges(steps, game.LocalPlayerId);
                var remove = new HashSet<int>();
                // Battlecry evidence is complete only at BLOCK_END, sometimes on a later poll.
                // Keep the credit on the original activation, even across nested effects.
                var activations = new Dictionary<(int Id, string Phase, string Action), StepDoc>();
                for (int i = 0; i < steps.Count; i++)
                {
                    var s = steps[i];
                    if (s.Action is "cast" or "autoCast" && s.PlayerId > 0 && s.PlayerId != game.LocalPlayerId)
                        s.ControllerRole = seats.GetValueOrDefault(s.PlayerId);
                    if (s.PlayerId != game.LocalPlayerId || game.LocalPlayerId <= 0) { s.Aura = null; continue; }
                    if (s.Action is "played" or "trigger") activations[(s.EntityId, s.Phase, s.Action)] = s;
                    if (s.Action == "aura" && s.Aura != null &&
                        activations.Remove((s.EntityId, s.Phase, s.Tag), out var owner) && owner.CardId == s.CardId && owner.Aura == null)
                    {
                        owner.Aura = s.Aura;
                        remove.Add(i);
                    }
                    if (s.Action == "gain" && s.Aura != null && i > 0 && steps[i - 1] is { Action: "gain", Aura: { } prior } previous &&
                        !remove.Contains(i - 1) && !string.IsNullOrEmpty(s.At) && previous.At == s.At && previous.EntityId == s.EntityId &&
                        previous.Phase == s.Phase && prior.Source == s.Aura.Source && prior.Kind == s.Aura.Kind &&
                        (prior.Attack > 0) != (s.Aura.Attack > 0))
                    {
                        previous.Aura = prior with { Attack = prior.Attack + s.Aura.Attack, Health = prior.Health + s.Aura.Health };
                        remove.Add(i);
                    }
                }
                // Attach each observed resolution to the latest play of that exact entity.
                // The log can cross a timestamp or poll boundary during the same play.
                var spells = new Dictionary<(int Entity, int Player, string Phase), StepDoc>();
                for (int i = 0; i < steps.Count; i++)
                {
                    var step = steps[i];
                    if (step.EntityId <= 0) continue;
                    var key = (step.EntityId, step.PlayerId, step.Phase);
                    if (step.Action == "cast") spells[key] = step;
                    else if (step.Action == "resolution" && spells.TryGetValue(key, out var spell) &&
                        spell.CardId == step.CardId && spell.TargetEntityId == step.TargetEntityId)
                    {
                        spell.Resolutions++;
                        remove.Add(i);
                    }
                }
                var candidates = steps.Select((step, index) => (step, index))
                    .Where(x => x.step.EntityId > 0 && !string.IsNullOrEmpty(x.step.CardId)
                        && x.step.Action is "cast" or "played" or "target")
                    .GroupBy(x => (x.step.EntityId, x.step.CardId, Player: x.step.PlayerId > 0 ? x.step.PlayerId : game.LocalPlayerId,
                        Phase: x.step.Phase ?? "recruit"));
                foreach (var source in candidates)
                {
                    if (!source.Any(x => x.step.Action != "target")) continue;
                    // Very old cast records omitted the timestamp and owner. Only infer
                    // their timestamp if there is a single possible time for this entity.
                    var stamps = source.Select(x => x.step.At).Where(t => !string.IsNullOrEmpty(t)).Distinct().Take(2).ToArray();
                    string inferred = stamps.Length == 1 ? stamps[0] : null;
                    foreach (var packet in source.GroupBy(x => string.IsNullOrEmpty(x.step.At) ? inferred : x.step.At))
                    {
                        if (string.IsNullOrEmpty(packet.Key)) continue;
                        var uses = packet.Where(x => x.step.Action != "target").ToList();
                        if (uses.Count == 0 || uses.Any(x => x.step.Action != uses[0].step.Action)) continue;
                        var first = uses[0];
                        var use = first.step;
                        // Already-targeted actions are authoritative. Never collapse separate
                        // recorded plays merely because the client timestamp is identical.
                        if (uses.Count > 1 && uses.Any(x => x.step.TargetEntityId > 0)) continue;
                        if (uses.Count > 1 && use.Action == "cast")
                            foreach (var duplicate in uses.Skip(1)) remove.Add(duplicate.index);
                        else if (uses.Count > 1) continue;
                        var targets = packet.Where(x => x.step.Action == "target" && x.step.TargetEntityId > 0).ToList();
                        if (targets.Count == 0) continue;
                        use.At = packet.Key;
                        if (use.PlayerId == 0) use.PlayerId = source.Key.Player;
                        if (use.TargetEntityId == 0)
                        {
                            var aim = targets[0].step;
                            use.TargetEntityId = aim.TargetEntityId;
                            use.TargetCardId = aim.TargetCardId;
                            use.TargetPlayer = aim.TargetPlayer;
                        }
                        // Legacy targeted spells logged PLAY as a target before the first
                        // hand exit and each POWER as a target before the final zone change.
                        // Require both boundaries, a single target and the original event order.
                        if (use.Action == "cast" && use.Resolutions == 0 && uses.Count == 2 &&
                            targets[0].index < first.index && targets.Count > 1 &&
                            targets.Skip(1).All(x => x.index > first.index && x.index < uses[1].index &&
                                x.step.TargetEntityId == use.TargetEntityId))
                            use.Resolutions = targets.Count - 1;
                        // Distinct secondary targets must remain visible.
                        var seen = new HashSet<int> { use.TargetEntityId };
                        foreach (var target in targets)
                        {
                            if (seen.Add(target.step.TargetEntityId))
                                (use.OtherTargets ??= new()).Add(target.step);
                            remove.Add(target.index);
                        }
                        int start = Math.Min(first.index, targets[0].index);
                        if (start != first.index)
                        {
                            steps[start] = use;
                            remove.Remove(start);
                            remove.Add(first.index);
                        }
                    }
                }
                // Attach the transformation to the same actor. A random shop target
                // is an outcome, not a second play or a manually selected target.
                var causes = new Dictionary<(int, string, string), StepDoc>();
                for (int i = 0; i < steps.Count; i++)
                {
                    var s = steps[i];
                    if (remove.Contains(i) || s.EntityId <= 0 || s.PlayerId != game.LocalPlayerId) continue;
                    var key = (s.EntityId, s.CardId, s.Phase);
                    if (s.Action is "played" or "cast" or "trigger" or "target") causes[key] = s;
                    if (s.Action != "gild" || s.TargetEntityId <= 0) continue;
                    if (causes.TryGetValue(key, out var cause) && cause.At == s.At && !string.IsNullOrEmpty(s.At))
                    {
                        (cause.Gilds ??= new()).Add(s);
                        remove.Add(i);
                    }
                }
                // These attached enchantments notify the engine when the minion
                // leaves the shop. A notification by itself grants no new stats.
                var parents = steps.Where(s => s.Parent > 0).Select(s => (s.Chain, s.Parent)).ToHashSet();
                // Only filter after restoring triples and attaching real outcomes. A
                // separate stat change or a trigger with an identified result survives.
                for (int i = 0; i < steps.Count; i++)
                {
                    var step = steps[i];
                    bool passive = step.Action == "trigger" && step.CardId is "BGDUO_121e" or "BG_ShopBuff_Ench" or "BG_ShopBuff_MultiRace_Ench" &&
                        !parents.Contains((step.Chain, step.Node)) && step.Outcome == null;
                    if ((SystemTrigger(step) || passive) && step.TargetEntityId <= 0 && string.IsNullOrEmpty(step.TargetCardId) &&
                        step.Aura == null && !IsGild(step) && step.OtherTargets?.Count is not > 0 &&
                        (string.IsNullOrEmpty(step.EffectCardId) || step.EffectCardId == step.CardId ||
                            PlayRecorder.IsEngineTrigger(step.EffectCardId))) remove.Add(i);
                }
                if (remove.Count > 0) turn.Steps = steps.Where((_, i) => !remove.Contains(i)).ToList();
                LinkActions(turn, game.LocalPlayerId);
                // Neither the number of POWER blocks alone nor the final lineup identifies
                // the source. Require a single eligible minion observed at cast time.
                foreach (var spell in turn.Steps)
                {
                    if (spell.Action != "cast" || spell.Phase != "recruit" || game.LocalPlayerId <= 0 ||
                        spell.PlayerId != game.LocalPlayerId || spell.TargetPlayer != game.LocalPlayerId ||
                        spell.TargetEntityId <= 0 || spell.OtherTargets?.Count > 0) continue;
                    spell.Aura = (spell.RepeatSource, spell.Resolutions) switch
                    {
                        ("BG35_883", 2) or ("BG35_883_G", 3) => new(spell.RepeatSource, "cast", spell.Resolutions - 1, 1), _ => null
                    };
                }
            }
            return game;
        }

        internal static void CheckShopCleanupForTest()
        {
            static StepDoc Change(int chain, int player, int before, int after, string phase = "recruit") => new()
            {
                Action = "change", Phase = phase, Chain = chain, PlayerId = 7, CardId = "BG37_232",
                EntityId = 20, TargetEntityId = 21, TargetCardId = "BG32_860", TargetPlayer = player,
                Tag = "ATK", OldValue = before, NewValue = after, At = "10:00:00.000"
            };
            var reroll = Change(0, 15, 3, 0);
            reroll.CardId = "TB_BaconShop_8p_Reroll_Button";
            var buff = Change(9, 15, 3, 6);
            var keep = new[] { buff, Change(10, 15, 6, 0), Change(11, 15, 0, 6),
                Change(9, 7, 3, 0), Change(9, 7, 0, 3), Change(9, 15, 3, 0, "combat"), Change(9, 15, 0, 3, "combat") };
            var changes = new List<StepDoc> { reroll, Change(9, 15, 3, 0), Change(9, 15, 0, 3) };
            changes.AddRange(keep);
            CleanShopChanges(changes, 7);
            if (!changes.SequenceEqual(keep) || !buff.TargetShop || changes.Skip(3).Any(s => s.TargetShop))
                throw new InvalidOperationException("Shop refresh reset was not filtered or a real shop buff was lost");
        }

        private static string AuraKey(AuraCredit a) => "aura:" + a.Source + ":" + a.Kind;
        private static string AuraArt(string id) => id == "TB_BaconUps_045" ? "BG_LOE_077" : id;
        private string AuraName(string id) => id switch
        {
            "BG35_883" => "巴琳达", "BG35_883_G" => "金色巴琳达",
            "BG_LOE_077" => "铜须", "TB_BaconUps_045" or "BG_LOE_077_G" => "金色铜须",
            "BG25_354" => "瑞文戴尔", "BG25_354_G" => "金色瑞文戴尔",
            "BG26_ICC_901" => "达卡莱", "BG26_ICC_901_G" => "金色达卡莱",
            _ => NameOf(id)
        };
        private static string AuraAmount(AuraCredit a) => a.Kind switch
        {
            "cast" => $"额外施放 {a.Extra} 次",
            "battlecry" => $"战吼 +{a.Extra} 次",
            "end" => $"回合结束 +{a.Extra} 次",
            "deathrattle" => $"亡语 +{a.Extra} 次",
            "gemStats" => $"鲜血宝石 +{a.Attack}/+{a.Health}",
            "temporaryStats" => $"法术在场加成 +{a.Attack}/+{a.Health}",
            "spellStats" => $"酒馆法术 +{a.Attack}/+{a.Health}",
            _ => "其他加成"
        };
        private static List<AuraCredit> AuraGroups(IEnumerable<StepDoc> steps) => steps.Where(s => s.Aura != null)
            .Select(s => s.Aura).GroupBy(a => (a.Source, a.Kind)).Select(group =>
                new AuraCredit(group.Key.Source, group.Key.Kind, group.Sum(a => a.Extra), group.Sum(a => a.Base),
                    group.Sum(a => a.Attack), group.Sum(a => a.Health))).OrderByDescending(a => a.Extra).ToList();

        private static readonly (string Key, string Title)[] EventFilters =
        {
            ("bought", "购买"), ("sold", "卖出"), ("played", "打出"), ("cast", "施放"), ("autoCast", "自动施放"), ("shopBuff", "酒馆增益"), ("triple", "三连"), ("gild", "点金"),
            ("attack", "攻击"), ("summon", "召唤"), ("death", "死亡"), ("left", "离场"), ("target", "单独指向"),
            ("trigger", "效果触发"), ("stats", "攻防变化"), ("damage", "伤害变化"), ("keyword", "关键词"),
            ("system", "系统"), ("other", "其他")
        };

        private static string EventKind(StepDoc step) => step.Action switch
        {
            "trigger" when SystemTrigger(step) => "system",
            "gain" => "stats",
            "change" when step.Tag is "ATK" or "HEALTH" or "ARMOR" => "stats",
            "change" when step.Tag == "DAMAGE" => "damage",
            "change" when step.Tag is "TAUNT" or "WINDFURY" or "DIVINE_SHIELD" or "POISONOUS" or "VENOMOUS"
                or "REBORN" or "STEALTH" => "keyword",
            "bought" or "sold" or "played" or "cast" or "autoCast" or "shopBuff" or "triple" or "gild" or "attack" or "summon" or "death" or
                "left" or "target" or "trigger" => step.Action,
            _ => "other"
        };

        private static bool HasAim(StepDoc step) => step.TargetEntityId > 0 &&
            step.Action is "played" or "cast" or "target" or "attack";

        private static bool IsGild(StepDoc step) => step.Action == "gild" || step.Gilds?.Count > 0;
        private static bool Highlight(StepDoc step) => IsGild(step) || step.Action is "bought" or "played" or "sold" or "cast" or
            "triple" or "gild" or "autoCast" or "shopBuff" or "attack" or "death" or "summon" || (step.Action == "target" && step.TargetEntityId > 0);

        private static Dictionary<string, List<StepDoc>> PhaseGroups(IEnumerable<StepDoc> steps, TurnDoc turn)
        {
            var result = new Dictionary<string, List<StepDoc>> { ["recruit"] = new(), ["combat"] = new() };
            string firstFight = turn?.Combat?.FirstOrDefault()?.At;
            string lastShop = turn?.Snapshots?.LastOrDefault()?.At;
            foreach (var step in steps)
            {
                var phase = step.Phase;
                if (phase is not ("combat" or "recruit"))
                {
                    // Older records used the same event for SETASIDE and GRAVEYARD. Keep it
                    // in the full timeline, but never fabricate a kill or sale from a zone exit.
                    if (step.Action == "death") step.Action = "left";
                    if (step.Action is "played" or "cast" or "triple" or "gild" or "sold" or "bought") phase = "recruit";
                    else if (!string.IsNullOrEmpty(step.At) && !string.IsNullOrEmpty(firstFight) &&
                        string.CompareOrdinal(step.At, firstFight) >= 0) phase = "combat";
                    else if (!string.IsNullOrEmpty(step.At) && !string.IsNullOrEmpty(lastShop) &&
                        string.CompareOrdinal(step.At, lastShop) <= 0) phase = "recruit";
                    else phase = "unknown";
                }
                if (!result.TryGetValue(phase, out var list)) result[phase] = list = new();
                list.Add(step);
            }
            if (result["recruit"].Count == 0 && turn?.Snapshots?.Count is not > 0) result.Remove("recruit");
            if (result["combat"].Count == 0 && turn?.Combat?.Count is not > 0 && result.Count > 1) result.Remove("combat");
            if (result.Count == 0) result["combat"] = new();
            return result;
        }
    }
}
