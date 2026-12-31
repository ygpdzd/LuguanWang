using System;
using System.Linq;
using LuguanWang.Game;

namespace LuguanWang.Ui.Codex
{
    internal sealed partial class StatsWindow
    {
        private string ShopCard(ShopMinion m) => NameOf(m.CardId) + (m.Attack == null && m.Health == null ? "" :
            $"  {m.Attack?.ToString() ?? "?"}/{m.Health?.ToString() ?? "?"}");

        private string IncludedBuffs(ShopMinion m)
        {
            if (m.Bonuses is not { Count: > 0 }) return null;
            string Source(string id) => id switch
            {
                "BGDUO_121e" => "堕落者信使",
                "BG35_152e" => "虚空幼犬训练师",
                "BG_ShopBuff_Ench" => "酒馆通用",
                "BG_ShopBuff_MultiRace_Ench" => "多种族酒馆加成",
                _ => NameOf(id)
            };
            string initial = null;
            if (m.Bonuses.FirstOrDefault(b => b.Origin > 0)?.Origin is int id &&
                _panel.Store.All.FirstOrDefault(c => c.Id == id)?.Name is { Length: > 0 } name)
                initial = $"\n酒馆通用加成的初始来源：{name}";
            return "已包含：" + string.Join(" · ", m.Bonuses.Select(b => Source(b.Source) + "\u00A0" + Pair(b.Attack, b.Health).Replace("/", "\u2060/\u2060"))) + initial;
        }

        private string CounterText(StepDoc s)
        {
            if (s.Outcome is not { After: int after } r) return null;
            if (s.CardId is "BG37_022" or "BG37_022_G")
            {
                if (r.Required is not > 0 || after < 0 || after > r.Required) return $"还需打出 {after} 张随从牌";
                int total = r.Required.Value;
                string from = r.Before is int prev && prev >= 0 && prev <= total ? $"{total - prev}/{total} → " : "";
                return $"随从进度  {from}{total - after}/{total}" + (after > 0 ? $" · 还差 {after} 张" : r.Reset ? $" · 已重置为 0/{total}" : " · 已达成");
            }
            string count = r.Before.HasValue ? $"{r.Before} → {after}" : $"累计 {after}";
            return $"下次刷新的恶魔饲料  {count} 个";
        }

        private string OutcomeText(StepDoc step)
        {
            var r = step.Outcome;
            if (r == null) return null;
            if (r.Offers?.Count > 0) return "刷新酒馆，额外加入：" + string.Join("、", r.Offers.Select(o => $"{NameOf(o.CardId)}（{o.Cost} 费）"));
            if (r.Stolen != null) return "偷取入手：" + ShopCard(r.Stolen) + "\n" + IncludedBuffs(r.Stolen);
            if (r.Meals?.Count > 0) return string.Join("\n", r.Meals.Select(m => NameOf(m.ConsumerCard) + " 吞噬 " + ShopCard(m.Food)));
            string counter = CounterText(step);
            if (r.Rewards?.Count > 0) counter += "\n入手：" + string.Join("、", r.Rewards.Select(c => NameOf(c.CardId)));
            return counter;
        }

        private void AddRecruitResult(EffectBranch branch, StepDoc source)
        {
            var r = source.Outcome;
            if (r == null) return;
            if (r.Offers != null)
                foreach (var offer in r.Offers)
                    branch.Children.Add(new(offer.CardId, "酒馆新增  ·  " + NameOf(offer.CardId), $"{offer.Cost} 费"));
            if (r.Stolen is { } stolen)
                branch.Children.Add(new(stolen.CardId, "偷取入手  ·  " + ShopCard(stolen), IncludedBuffs(stolen)) { Direct = true });
            if (r.Meals != null)
                foreach (var meal in r.Meals)
                {
                    string title = NameOf(meal.ConsumerCard) + "  吞噬  " + ShopCard(meal.Food);
                    branch.Children.Add(new(meal.Food.CardId, title, IncludedBuffs(meal.Food)));
                }
            if (CounterText(source) is { } counter)
            {
                branch.Detail = counter;
                if (r.Before is int before && r.After is int after && before != after)
                {
                    int delta = r.Required > 0 ? before - after : after - before;
                    branch.Amount = delta.ToString("+0;-0;0");
                }
            }
            if (r.Rewards != null)
                foreach (var reward in r.Rewards)
                    branch.Children.Add(new(reward.CardId, "获得  ·  " + NameOf(reward.CardId)) { Color = Skin.Gain });
        }

        private string CardEffect(StepDoc s)
        {
            // A rule is a fallback description, never proof that a random reward
            // reached the hand or that a shop minion was consumed.
            if (s.CardId is "BG37_022" or "BG37_022_G")
                return $"每使用 3 张随从牌，随机获取{(s.CardId.EndsWith("_G", StringComparison.Ordinal) ? "两" : "一")}张等级 3 的酒馆法术牌";
            if (s.CardId is "BG31_871" or "BG31_871_G")
                return s.Outcome?.Meals?.Count > 0 ? (s.CardId == "BG31_871_G" ? "吞噬获得双倍属性" : "吞噬获得属性") : "未确认吞噬目标";
            if (s.Outcome?.After != null) return null;
            var text = ResolveCard(s.CardId)?.CurrentRules(s.CardId?.EndsWith("_G", StringComparison.Ordinal) == true);
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (var part in text.Split('。', '；'))
            {
                var rule = part.Trim().Replace("\n", "");
                int comma = rule.IndexOf('，');
                if (comma > 1 && comma < rule.Length - 1 && (rule.StartsWith("每当") || rule.StartsWith("在") && rule[comma - 1] is '后' or '时'))
                    return "卡面效果：" + rule[(comma + 1)..];
            }
            return null;
        }
    }
}
