using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace LuguanWang.Data
{
    // Windows Unity bundle shipped with Hearthstone. No game process or network access is needed.
    internal static class ClientCardReader
    {
        private const int SimplifiedChinese = 12;
        private const int CardType = 202, Attack = 47, Health = 45, Cost = 48, Tier = 1440, Race = 200;
        private const int GoldenId = 1429, BaseMinionId = 1471, PoolMinion = 1456, DraftHero = 1491;
        private const int PoolSpell = 3081, TimewarpPool = 4408, SpellSchool = 1635, HeroPowerOwner = 2376;
        private const int DuosOnly = 3166, SolosOnly = 3167;
        private static readonly int[] ScriptNumbers = [2, 3, 2889, 2919, 2920, 2921];
        private static readonly Regex Placeholder = new(@"\{(\d+)\}", RegexOptions.Compiled);
        private static readonly Regex Space = new(@"\s+", RegexOptions.Compiled);
        private static readonly Dictionary<int, string> Keywords = new()
        {
            [189] = "Windfury", [190] = "Taunt", [191] = "Stealth", [194] = "Divine Shield",
            [217] = "Deathrattle", [218] = "Battlecry", [240] = "Immune", [363] = "Poisonous",
            [415] = "Discover", [849] = "Magnetic", [1085] = "Reborn", [1207] = "Windfury",
            [2853] = "Venomous", [3744] = "End of Turn", [4204] = "Rally", [4983] = "Resilient"
        };

        private sealed record Row(int Id, string ExternalId, string Name, string Text, int Builder);

        internal static List<Card> Read(string path, IReadOnlyList<Card> baseline, out Dictionary<string, string> historyNames)
        {
            var manager = new AssetsManager();
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var bundle = manager.LoadBundleFile(stream, path, unpackIfPacked: true);
                var assets = manager.LoadAssetsFileFromBundle(bundle, 0, loadDeps: false);
                var manifest = manager.GetBaseField(assets, assets.file.GetAssetsOfType(AssetClassID.AssetBundle).Single());
                var tables = manifest["m_Container"]["Array"].Children.ToDictionary(
                    x => Path.GetFileNameWithoutExtension(x["first"].AsString), x => x["second"]["asset"]["m_PathID"].AsLong);
                var tags = new Dictionary<int, Dictionary<int, int>>();
                foreach (var record in manager.GetBaseField(assets, tables["CARD_TAG"])["Records"]["Array"].Children)
                {
                    // Reference tags are effects a card mentions, not keywords it possesses.
                    if (record["m_isReferenceTag"].AsBool) continue;
                    int id = record["m_cardId"].AsInt;
                    if (!tags.TryGetValue(id, out var values)) tags[id] = values = new();
                    int tag = record["m_tagId"].AsInt;
                    if (tag > 0) values[tag] = record["m_tagValue"].AsInt;
                }
                var rows = new Dictionary<int, Row>();
                // The collection excludes enchantments, skins, tokens and retired cards.
                // Keep their localized names separately so they cannot enter shop pools.
                historyNames = new(StringComparer.Ordinal);
                foreach (var record in manager.GetBaseField(assets, tables["CARD"])["Records"]["Array"].Children)
                {
                    int id = record["m_ID"].AsInt;
                    if (id <= 0) continue;
                    string key = record["m_noteMiniGuid"].AsString, name = Localized(record, "m_name");
                    if (!string.IsNullOrEmpty(key) && !string.IsNullOrWhiteSpace(name) && name != key &&
                        (key.StartsWith("BG", StringComparison.Ordinal) || key.StartsWith("EBG", StringComparison.Ordinal) ||
                         key.StartsWith("TB_Bacon", StringComparison.Ordinal)))
                    {
                        // Internal-only names can contain localization notes or an
                        // untranslated developer label in the zhCN column.
                        string display = name.Replace("[DNT]", "").Replace("(DNT)", "").Replace("（DNT）", "").Trim();
                        if (display.Any(c => c is >= '一' and <= '鿿') && !display.Contains('_'))
                            historyNames[key] = display;
                    }
                    if (!tags.ContainsKey(id)) continue;
                    rows.Add(id, new Row(id, key, name,
                        Localized(record, "m_textInHand"), record["m_cardTextBuilderType"].AsInt));
                }
                if (baseline.Count == 0 || rows.Count < 1000 || baseline.Count(c => rows.ContainsKey(c.Id)) * 2 < baseline.Count)
                    throw new InvalidDataException("Unexpected client card table; refusing to replace the bundled codex.");
                return Merge(baseline, rows, tags);
            }
            finally { manager.UnloadAll(); }
        }

        private static string Localized(AssetTypeValueField record, string name)
        {
            var variants = record[name]["m_locValues"]["Array"].Children;
            return variants.Count > SimplifiedChinese ? variants[SimplifiedChinese].AsString : null;
        }

        private static List<Card> Merge(IReadOnlyList<Card> baseline, Dictionary<int, Row> rows,
            Dictionary<int, Dictionary<int, int>> tags)
        {
            var result = JsonSerializer.Deserialize<List<Card>>(JsonSerializer.SerializeToUtf8Bytes(baseline));
            var known = result.Select(c => c.Id).ToHashSet();
            foreach (var card in result) Update(card);
            var candidateHeroes = rows.Values.Where(r => Value(tags[r.Id], DraftHero) == 1).Select(r => r.Id).ToHashSet();
            foreach (var row in rows.Values)
            {
                if (known.Contains(row.Id) || string.IsNullOrWhiteSpace(row.Name)) continue;
                var t = tags[row.Id];
                string type = null, category = null;
                // Add stock with an affirmative pool flag. The bundle also contains retired cards,
                // hero variants and tokens, so a BG prefix or a tavern tier alone is insufficient.
                switch (Value(t, CardType))
                {
                    case 3 when candidateHeroes.Contains(row.Id): type = "hero"; break;
                    case 4 when Value(t, BaseMinionId) == null && Value(t, TimewarpPool) == 1: type = "minion"; category = "timewarped"; break;
                    case 4 when Value(t, BaseMinionId) == null && Value(t, PoolMinion) == 1: type = "minion"; category = "tavern"; break;
                    case 42 when Value(t, TimewarpPool) == 1: type = "spell"; category = "timewarped"; break;
                    case 42 when Value(t, PoolSpell) == 1 && Value(t, SpellSchool) == 9: type = "spell"; category = "tavern"; break;
                }
                if (type == null) continue;
                var card = new Card { Id = row.Id, Name = row.Name, Type = type,
                    Tribes = new(), Categories = category == null ? new() : new() { category }, UseLiveText = true };
                Update(card);
                result.Add(card);
            }
            return result.OrderBy(c => c.Id).ToList();

            void Update(Card card)
            {
                if (!rows.TryGetValue(card.Id, out var row) || !tags.TryGetValue(card.Id, out var t)) return;
                var before = (card.Name, Normalize(card.Text), card.Attack, card.Health, card.Cost.GetValueOrDefault(), card.Tier);
                card.ExternalId = string.IsNullOrWhiteSpace(row.ExternalId) ? card.ExternalId : row.ExternalId;
                if (!string.IsNullOrWhiteSpace(row.Name) && row.Name != row.ExternalId) card.Name = row.Name;
                card.Text = Rules(row, t) ?? card.Text;
                if (card.IsSpell)
                    card.SpellStats = Value(t, ScriptNumbers[0]) is int a && Value(t, ScriptNumbers[1]) is int h
                        ? [a, h] : null;
                card.Attack = Value(t, Attack) ?? (card.IsMinion ? 0 : card.Attack);
                card.Health = Value(t, Health) ?? card.Health;
                card.Cost = Value(t, Cost);
                card.Tier = Value(t, Tier) ?? card.Tier;
                if (Tribe(Value(t, Race)) is string tribe)
                {
                    // Additional races can be encoded separately; retain known dual tribes.
                    if (card.Tribes == null || card.Tribes.Count < 2 || !card.Tribes.Contains(tribe)) card.Tribes = new() { tribe };
                }
                else if (card.IsMinion) card.Tribes = new();
                card.DuosOnly = Value(t, DuosOnly) is int duo ? duo == 1 : card.DuosOnly;
                card.SolosOnly = Value(t, SolosOnly) is int solo ? solo == 1 : card.SolosOnly;
                if (Value(t, HeroPowerOwner) is int hero && rows.TryGetValue(hero, out _) && card.IsHeroPower)
                    card.ParentId ??= hero;
                if (card.IsTrinket) card.TrinketTier = Value(t, SpellSchool) switch { 11 => "lesser", 12 => "greater", _ => card.TrinketTier };
                card.Timewarped = card.HasCategory("timewarped");
                card.Keywords = (card.Keywords ?? new()).Where(k => !Keywords.ContainsValue(k))
                    .Concat(Keywords.Where(k => Value(t, k.Key) > 0).Select(k => k.Value)).Distinct().ToList();
                if (Value(t, GoldenId) is int gold && rows.TryGetValue(gold, out var golden) && tags.TryGetValue(gold, out var g))
                {
                    card.GoldenId = gold;
                    card.GoldenText = Rules(golden, g);
                    card.GoldenAttack = Value(g, Attack) ?? (card.IsMinion ? 0 : null);
                    card.GoldenHealth = Value(g, Health);
                    card.GoldenCost = Value(g, Cost);
                }
                card.UseLiveText |= before != (card.Name, Normalize(card.Text), card.Attack, card.Health, card.Cost.GetValueOrDefault(), card.Tier);
            }
        }

        private static int? Value(Dictionary<int, int> tags, int tag) => tags.TryGetValue(tag, out var val) ? val : null;
        private static string Normalize(string s) => Space.Replace(s ?? "", "");
        private static string Rules(Row row, Dictionary<int, int> tags)
        {
            if (row.Text == null) return null;
            string text = Space.Replace(row.Text.Replace("[x]", "").Replace('_', ' ').Replace("<b><b>", "<b>").Replace("</b></b>", "</b>"), " ").Trim();
            if (!Placeholder.IsMatch(text)) return text;
            // Each of these builders substitutes the corresponding numeric script tag into its default rules.
            int count = row.Builder switch { 7 => 1, 26 => 2, 28 => 6, 40 => 4, _ => 0 };
            if (count == 0 || Placeholder.Matches(text).Any(m => !int.TryParse(m.Groups[1].Value, out int i) || i >= count)) return null;
            return Placeholder.Replace(text, m => (Value(tags, ScriptNumbers[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)]) ?? 0)
                .ToString(CultureInfo.InvariantCulture));
        }

        private static string Tribe(int? race) => race switch
        {
            11 => "Undead", 14 => "Murloc", 15 => "Demon", 17 => "Mech", 18 => "Elemental", 20 => "Beast",
            21 => "Totem", 23 => "Pirate", 24 => "Dragon", 26 => "All", 43 => "Quilboar", 92 => "Naga", 126 => "Aberration", _ => null
        };
    }
}
