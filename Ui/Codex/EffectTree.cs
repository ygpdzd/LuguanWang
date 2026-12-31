using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        private sealed class EffectBranch(string card, string title, string detail = null, string amount = null)
        {
            public readonly string Card = card;
            public string Title = title, Detail = detail, Amount = amount, Reason;
            public bool Direct, Triggered;
            public Brush Color = Skin.Text;
            public readonly List<EffectBranch> Children = new();
        }

        private static bool IsStat(StepDoc s) => s.Action == "change" && s.Tag is "ATK" or "HEALTH";

        private static EffectBranch StatBranch(string card, string title, StepDoc first, StepDoc second)
        {
            var a = first.Tag == "ATK" ? first : second;
            var h = first.Tag == "HEALTH" ? first : second;
            if (a == null || h == null)
            {
                string tag = a == null ? "生命" : "攻击";
                return new(card, title, $"{tag}  {first.OldValue?.ToString() ?? "?"} → {first.NewValue}",
                    (first.NewValue - first.OldValue)?.ToString("+0;-0;0"));
            }
            string old = (a.OldValue?.ToString() ?? "?") + "/" + (h.OldValue?.ToString() ?? "?");
            return new(card, title, $"{old} → {a.NewValue}/{h.NewValue}",
                a.OldValue == null && h.OldValue == null ? null : Pair(a.NewValue - a.OldValue, h.NewValue - h.OldValue));
        }

        private static string Controller(StepDoc spell, int localId) => spell.PlayerId <= 0 ? "未确认" :
            spell.PlayerId == localId ? "你" : spell.ControllerRole ?? $"玩家 {spell.PlayerId}";

        private string CastCredit(StepDoc spell, int localId)
        {
            string player = Controller(spell, localId);
            if (spell.Action == "cast") return $"{player} · 手牌施放";
            string source = string.IsNullOrWhiteSpace(spell.EffectCardId) ? "未确认" : NameOf(spell.EffectCardId);
            string label = ResolveCard(spell.EffectCardId)?.IsSpell == true ? "触发法术" : "施放者";
            return $"{label}：{source}  ·  归属：{player}";
        }

        private string CastCondition(StepDoc trigger)
        {
            if (trigger.CardId is "BG28_707" or "BG28_707_G") return "每当你施放一个酒馆法术";
            string rules = ResolveCard(trigger.CardId)?.CurrentRules(trigger.CardId?.EndsWith("_G", StringComparison.Ordinal) == true);
            return rules?.Split('。', '；', '，').Select(t => t.Trim()).FirstOrDefault(t => t is
                "每当你施放一个酒馆法术" or "每当你施放一个法术" or "在你施放一个酒馆法术后" or "在你施放一个法术后");
        }

        private string TriggerReason(StepDoc trigger, StepDoc cause, int localId)
        {
            // The controller alone does not prove a 'when you cast' reaction.
            // Require the actual trigger inside that play or the announced spell's scope.
            if (CastCondition(trigger) is { } condition)
            {
                if (trigger.PlayerId <= 0 || cause.PlayerId != trigger.PlayerId || cause.Action is not ("cast" or "autoCast") ||
                    (cause.Action == "cast" && (trigger.Node == 0 || trigger.Parent != 0 || trigger.CastEntity != 0)) ||
                    (condition.Contains("酒馆") && ResolveCard(cause.CardId)?.HasCategory("tavern") != true)) return "触发条件：" + condition;
                return $"{condition} · 「{NameOf(cause.CardId)}」计入{Controller(cause, localId)}的施法";
            }
            if (trigger.CardId is "BG37_173" or "BG37_173_G")
                return cause.Action == "cast" && cause.TargetEntityId == trigger.EntityId && cause.PlayerId == trigger.PlayerId && cause.TargetPlayer == trigger.PlayerId
                    ? $"{Controller(cause, localId)}对本随从施放了「{NameOf(cause.CardId)}」" : "触发条件：在你对本随从施放法术后";
            var card = ResolveCard(trigger.CardId);
            var rules = card?.CurrentRules(trigger.CardId?.EndsWith("_G", StringComparison.Ordinal) == true);
            if (string.IsNullOrWhiteSpace(rules)) return null;
            foreach (var clause in rules.Split('。', '；'))
            {
                string text = clause.Trim().Replace("\n", "");
                int end = text.IndexOf('，');
                if (end is > 1 and <= 36 && (text.StartsWith("每当") || text.StartsWith("在") &&
                    (text[end - 1] == '后' || text[end - 1] == '时'))) return "触发条件：" + text[..end];
            }
            return null;
        }

        private List<EffectBranch> EffectTree(StepDoc root, int localId)
        {
            var steps = root.Linked;
            var nodes = steps.Where(s => s.Node > 0).GroupBy(s => s.Node).Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.First());
            // Older records have no block IDs. An exact spell entity still identifies
            // its own changes; a repeated card name or timestamp does not.
            var spells = steps.Where(s => s.Action == "autoCast" && s.EntityId > 0).ToLookup(s => s.EntityId);
            StepDoc Owner(StepDoc s)
            {
                // The announcement precedes the generated POWER, so a reaction
                // to the cast can have a lower node number than the spell itself.
                if (s.Action == "trigger" && s.CastEntity > 0 && CastCondition(s) != null &&
                    s.Parent > 0 && spells[s.CastEntity].Count() == 1 && spells[s.CastEntity].First() is { } cast &&
                    cast.Parent == s.Parent && cast.PlayerId == s.PlayerId && cast.Node > s.Node) return cast;
                if (s.Parent > 0 && (s.Node == 0 || s.Parent < s.Node) && nodes.TryGetValue(s.Parent, out var owner)) return owner;
                if (s.Parent == 0 && IsStat(s) && spells[s.EntityId].Count() == 1) return spells[s.EntityId].First();
                return root;
            }
            var children = steps.ToLookup(Owner);
            var branches = new Dictionary<StepDoc, EffectBranch> { [root] = new(null, null) };
            foreach (var s in steps.Where(s => s.Action is "trigger" or "autoCast"))
            {
                var branch = new EffectBranch(s.CardId, NameOf(s.CardId)) { Triggered = true };
                if (s.Action == "autoCast")
                {
                    branch.Title = "自动施放  " + branch.Title;
                    branch.Color = TrackColors["autoCast"];
                    var count = s.Spell?.Targets?.Count ?? 0;
                    if (count > 0) branch.Detail = s.CardId == "BG33_817" ? $"命中 {count} 个己方圣盾随从" : $"命中 {count} 个目标";
                    if (s.CardId == "BG33_817" && s.Spell?.Script1 != null && s.Spell.Script2 != null)
                        branch.Amount = (count > 1 ? "各 " : "") + Pair(s.Spell.Script1, s.Spell.Script2);
                    branch.Reason = CastCredit(s, localId);
                }
                else
                {
                    branch.Color = TrackColors["trigger"];
                    var cause = Owner(s);
                    branch.Reason = TriggerReason(s, cause, localId);
                    if (s.CardId is "BG37_232" or "BG37_232_G" && cause.Action == "sold" && cause.EntityId == s.EntityId)
                    {
                        branch.Reason = "出售本随从时";
                        branch.Title += "  →  刷新酒馆";
                        if (s.Outcome?.Offers is not { Count: > 0 })
                            branch.Detail = s.CardId == "BG37_232_G" ? "卡面效果：额外加入 4 张 1 费悬赏令" : "卡面效果：额外加入 2 张 1 费悬赏令";
                    }
                    if (s.CardId is "BG37_022" or "BG37_022_G") branch.Reason = CardEffect(s);
                    if (s.CardId is "BG35_155" or "BG35_155_G" && cause.Action == "sold")
                        branch.Reason = $"出售「{NameOf(cause.CardId)}」后";
                    if (s.CardId is "BG31_871" or "BG31_871_G") branch.Title += "  ·  " + CardEffect(s);
                    if (s.TargetEntityId > 0) branch.Detail = "目标  " + NameOf(s.TargetCardId);
                    if (s.Aura != null) branch.Detail = (branch.Detail + "  " + AuraName(s.Aura.Source) + "（推断） " + AuraAmount(s.Aura)).Trim();
                }
                branches.Add(s, branch);
            }
            foreach (var (source, branch) in branches)
            {
                AddRecruitResult(branch, source);
                var list = children[source].ToList();
                var targets = source.Action == "autoCast" ? source.Spell?.Targets : null;
                var observed = new HashSet<int>();
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (branches.TryGetValue(s, out var nested))
                    {
                        if (s.Action == "trigger" && s.Outcome == null && !children.Contains(s) && !IsGild(s) && s.TargetEntityId == 0)
                        {
                            int start = i;
                            while (i + 1 < list.Count && list[i + 1] is { Action: "trigger", TargetEntityId: 0 } next &&
                                next.EntityId == s.EntityId && next.CardId == s.CardId && next.EffectCardId == s.EffectCardId &&
                                next.Aura == s.Aura && next.Outcome == null && !children.Contains(next) && !IsGild(next)) i++;
                            if (i > start) nested.Title += $"  ×{i - start + 1}";
                        }
                        branch.Children.Add(nested);
                    }
                    else if (s.Action == "shopBuff" && s.Shop is { } shop)
                    {
                        string effect = NameOf(s.TargetCardId);
                        string delta = shop.OldAttack == null && shop.OldHealth == null ? null : Pair(shop.Attack - shop.OldAttack, shop.Health - shop.OldHealth);
                        if (source.Action == "trigger" && source.EntityId == s.EntityId && list.Count == 1 && branch.Detail == null)
                        {
                            branch.Title += "  →  " + effect;
                            branch.Detail = ShopText(shop);
                            branch.Amount = delta;
                        }
                        else branch.Children.Add(new(s.CardId, NameOf(s.CardId) + "  →  " + effect, ShopText(shop), delta));
                    }
                    else if (IsStat(s))
                    {
                        var next = i + 1 < list.Count ? list[i + 1] : null;
                        bool paired = next != null && IsStat(next) && next.Tag != s.Tag && next.At == s.At &&
                            next.EntityId == s.EntityId && next.TargetEntityId == s.TargetEntityId && next.TargetCardId == s.TargetCardId;
                        bool chosen = s.TargetEntityId > 0 && s.TargetEntityId == root.TargetEntityId;
                        bool hit = root.Spell?.Targets?.Any(t => t.Id == s.TargetEntityId && t.CardId == s.TargetCardId) == true;
                        bool direct = source == root && s.EntityId == root.EntityId && (chosen || hit);
                        string role = !direct ? "" : chosen ? "指定目标  ·  " : root.CardId == "BG35_149" && s.TargetPlayer == root.PlayerId
                            ? "己方鱼人  ·  " : "法术命中  ·  ";
                        var result = StatBranch(s.TargetCardId, role + TargetName(s, 0), s, paired ? next : null);
                        result.Direct = direct;
                        branch.Children.Add(result);
                        observed.Add(s.TargetEntityId);
                        if (paired) i++;
                    }
                    else
                    {
                        string card = s.TargetCardId ?? s.CardId;
                        string detail = s.Action == "change" ? $"{ObservedTagLabel(s.Tag)}  {s.OldValue?.ToString() ?? "?"} → {s.NewValue}" : null;
                        bool direct = s.Action == "change" && source == root && root.EntityId == s.EntityId && root.CardId != "BG35_149" &&
                            s.TargetEntityId > 0 && (s.TargetEntityId == root.TargetEntityId || root.Spell?.Targets?.Any(t => t.Id == s.TargetEntityId) == true);
                        string name = s.TargetShop ? TargetName(s, 0) : NameOf(card);
                        branch.Children.Add(new(card, ActionLabel(s.Action) + "  " + name, detail) { Direct = direct });
                    }
                }
                if (source.Action == "trigger" && branch.Children.Count == 0 && branch.Detail == null && branch.Reason != null &&
                    source.CardId is not ("BG31_871" or "BG31_871_G" or "BG37_022" or "BG37_022_G")) branch.Detail = CardEffect(source);
                if (targets != null)
                    foreach (var target in targets.Where(t => !observed.Contains(t.Id)))
                        branch.Children.Add(new(target.CardId, NameOf(target.CardId)));
            }
            var effects = branches[root].Children;
            if (root.Action == "cast" && effects.Any(b => b.Direct) && root.Outcome?.Stolen == null)
            {
                var direct = new EffectBranch(null, root.CardId == "BG35_149" ? "直接效果  ·  强化指定随从和己方鱼人" : "直接效果") { Color = TrackColors["stats"] };
                direct.Children.AddRange(effects.Where(b => b.Direct));
                effects.RemoveAll(b => b.Direct);
                var indirect = new EffectBranch(null, "间接效果  ·  施法引发的联动") { Color = TrackColors["trigger"] };
                indirect.Children.AddRange(effects.Where(b => b.Triggered));
                effects.RemoveAll(b => b.Triggered);
                // Never turn an unassigned change into a confirmed trigger just because
                // it shares the play. Keep it visible outside both causal groups.
                if (indirect.Children.Count > 0) effects.Insert(0, indirect);
                effects.Insert(0, direct);
            }
            return effects;
        }

        private static readonly Brush BranchLine = Skin.Alpha(Color.FromRgb(169, 185, 208), 105);

        private FrameworkElement TreeRows(List<EffectBranch> branches, int depth, bool expand)
        {
            var rows = new StackPanel();
            int shown = 0;
            void More()
            {
                int limit = Math.Min(shown + 8, branches.Count);
                for (; shown < limit; shown++)
                {
                    var b = branches[shown];
                    bool last = shown == branches.Count - 1;
                    var line = new Grid { Width = depth > 4 ? 17 : 33 };
                    line.Children.Add(new Border { BorderBrush = BranchLine, BorderThickness = new Thickness(1, 0, 0, 1),
                        CornerRadius = new CornerRadius(0, 0, 0, 7), Height = 22, VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(depth == 0 ? 17 : 12, 0, 3, 0) });
                    if (!last) line.Children.Add(new Border { Width = 1, Background = BranchLine,
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(depth == 0 ? 17 : 12, 13, 0, 0) });
                    var row = new DockPanel();
                    row.Children.Add(line);
                    var body = new StackPanel();
                    row.Children.Add(body);
                    var header = new DockPanel { MinHeight = 43, Background = Brushes.Transparent };
                    var arrow = Skin.Label("", 16, Skin.Muted);
                    arrow.Width = 18;
                    arrow.TextAlignment = TextAlignment.Center;
                    DockPanel.SetDock(arrow, Dock.Right);
                    header.Children.Add(arrow);
                    if (b.Amount != null)
                    {
                        var amount = Skin.Label(b.Amount, 13, b.Amount.StartsWith('-') ? Skin.Loss : Skin.Gain);
                        amount.FontWeight = FontWeights.SemiBold;
                        amount.Margin = new Thickness(6, 0, 4, 0);
                        DockPanel.SetDock(amount, Dock.Right);
                        header.Children.Add(amount);
                    }
                    AddThumb(header, b.Card, false, 26);
                    var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 3, 0, 3) };
                    if (!string.IsNullOrEmpty(b.Reason))
                    {
                        var reason = Skin.Label(b.Reason, 11, Skin.Text);
                        reason.TextWrapping = TextWrapping.Wrap;
                        reason.Margin = new Thickness(0, 1, 0, 2);
                        copy.Children.Add(reason);
                    }
                    var title = Skin.Label(b.Title, 12, b.Color);
                    title.TextWrapping = TextWrapping.Wrap;
                    copy.Children.Add(title);
                    if (!string.IsNullOrEmpty(b.Detail))
                    {
                        var detail = Skin.Label(b.Detail, 11, Skin.Muted);
                        detail.TextWrapping = TextWrapping.Wrap;
                        copy.Children.Add(detail);
                    }
                    header.Children.Add(copy);
                    body.Children.Add(header);
                    if (b.Children.Count > 0)
                    {
                        header.Cursor = Cursors.Hand;
                        header.MouseEnter += (_, _) => header.Background = Skin.Surface;
                        header.MouseLeave += (_, _) => header.Background = Brushes.Transparent;
                        void Open(bool open)
                        {
                            arrow.Text = open ? "⌄" : "›";
                            if (open && body.Children.Count == 1)
                                body.Children.Add(TreeRows(b.Children, depth + 1, expand && depth < 3));
                            if (body.Children.Count > 1) body.Children[1].Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                        }
                        Open(expand);
                        header.MouseLeftButtonUp += (_, e) =>
                        {
                            e.Handled = true;
                            Open(body.Children.Count == 1 || body.Children[1].Visibility == Visibility.Collapsed);
                        };
                    }
                    rows.Children.Add(row);
                }
                if (shown >= branches.Count) return;
                var more = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    Padding = new Thickness(33, 6, 0, 6), Child = Skin.Label($"展开更多  ·  剩余 {branches.Count - shown} 项", 11, Skin.Accent) };
                more.MouseLeftButtonUp += (_, e) => { e.Handled = true; rows.Children.Remove(more); More(); };
                rows.Children.Add(more);
            }
            More();
            return rows;
        }

        private FrameworkElement LinkedRow(StepDoc root, int localId)
        {
            var steps = root.Linked;
            var body = new StackPanel();
            var top = (Border)ActionRow(root, localId, true);
            top.Padding = top.Margin = new Thickness(0);
            var head = new DockPanel();
            void AddTotal(string label, int? a, int? h)
            {
                if (a == null && h == null) return;
                var total = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 22, 0) };
                total.Children.Add(Skin.Label(label, 10, Skin.Muted));
                var value = Skin.Label(Pair(a, h), 14, a < 0 || h < 0 ? Skin.Loss : Skin.Gain);
                value.FontWeight = FontWeights.SemiBold;
                total.Children.Add(value);
                DockPanel.SetDock(total, Dock.Right);
                head.Children.Add(total);
            }
            var stats = steps.Where(s => IsStat(s) && root.TargetEntityId > 0 && s.TargetEntityId == root.TargetEntityId).ToList();
            if (stats.Count > 0)
            {
                int? Total(string tag)
                {
                    var values = stats.Where(s => s.Tag == tag).ToList();
                    return values.LastOrDefault()?.NewValue - values.FirstOrDefault()?.OldValue;
                }
                AddTotal("目标合计", Total("ATK"), Total("HEALTH"));
            }
            var buffs = steps.Where(s => s.Action == "shopBuff" && s.Shop != null).ToList();
            if (buffs.Count > 1 && buffs.All(s => s.TargetEntityId == buffs[0].TargetEntityId && s.TargetCardId == buffs[0].TargetCardId &&
                s.Shop.Attack.HasValue && s.Shop.Health.HasValue && s.Shop.OldAttack.HasValue && s.Shop.OldHealth.HasValue))
            {
                string effect = NameOf(buffs[0].TargetCardId).Replace("酒馆增益", "酒馆");
                AddTotal($"{effect} ×{buffs.Count}", buffs.Sum(s => s.Shop.Attack - s.Shop.OldAttack), buffs.Sum(s => s.Shop.Health - s.Shop.OldHealth));
            }
            head.Children.Add(top);
            body.Children.Add(head);
            body.Children.Add(TreeRows(EffectTree(root, localId), 0, steps.Count <= 32));
            if (steps.Count > 0) body.Children.Add(Fold($"联动明细  ·  {steps.Count} 条", () => EventList(steps, Runs(steps), localId)));
            return new Border { Background = Skin.SurfaceRaised, CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 2), Margin = new Thickness(0, 0, 0, 7), Child = body };
        }
    }
}
