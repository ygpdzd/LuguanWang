using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using LuguanWang.Game;

namespace LuguanWang.Data;

internal sealed class MinionBuild
{
    public string Id { get; set; }
    public string Name { get; set; }
    public List<string> Cards { get; set; } = new();
    public int GoldenMask { get; set; }
    internal bool Gold(int index) => index < 7 && (GoldenMask & (1 << index)) != 0;
    public int Rating { get; set; } = 3;
    public string Note { get; set; }
    public bool Active { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Small local library of player-authored Battlegrounds builds.</summary>
internal static class BuildLibrary
{
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuguanWang", "builds.json");
    private static List<MinionBuild> _items;

    private static void EnsureLoaded()
    {
        if (_items != null) return;
        lock (Gate)
        {
            if (_items != null) return;
            try { _items = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<MinionBuild>>(File.ReadAllText(FilePath)) ?? new() : new(); }
            catch { _items = new(); }
        }
    }

    internal static IReadOnlyList<MinionBuild> All()
    {
        EnsureLoaded();
        lock (Gate) return _items.Select(Copy).ToArray();
    }

    internal static event Action Changed;
    internal static MinionBuild Selected()
    {
        EnsureLoaded();
        lock (Gate) return _items.Where(x => x.Active).OrderByDescending(x => x.UpdatedAt).FirstOrDefault() is { } b ? Copy(b) : null;
    }

    internal static bool[] Progress(MinionBuild build, IEnumerable<MinionInfo> board)
    {
        var owned = (board ?? []).Where(m => !string.IsNullOrEmpty(m.CardId))
            .Select(m => (Id: CombatLog.PrintedId(m.CardId), m.Golden)).ToList();
        var done = new bool[build.Cards.Count];
        foreach (int i in Enumerable.Range(0, done.Length).OrderByDescending(build.Gold))
        {
            int hit = owned.FindIndex(m => m.Id == build.Cards[i] && (!build.Gold(i) || m.Golden));
            if (hit < 0) continue;
            done[i] = true;
            owned.RemoveAt(hit);
        }
        return done;
    }

    internal static string Code(MinionBuild b) =>
        "LGW1:" + Uri.EscapeDataString(b.Name) + ":" + string.Join(",", b.Cards.Select((id,i) => (b.Gold(i) ? "*" : "") + id));

    internal static MinionBuild Decode(string code, CardStore store)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 2048) return null;
        var parts = code.Trim().Split(':');
        if (parts.Length != 3 || parts[0] != "LGW1") return null;
        var name = Uri.UnescapeDataString(parts[1]).Trim();
        if (name.Length is 0 or > 64 || name.Any(char.IsControl)) return null;
        var result = new MinionBuild { Name = name };
        foreach (var token in parts[2].Split(','))
        {
            if (result.Cards.Count >= 7) return null;
            bool gold = token.StartsWith('*');
            string id = gold ? token[1..] : token;
            if (store.ByExternalId(id) is not { IsMinion: true }) return null;
            if (gold) result.GoldenMask |= 1 << result.Cards.Count;
            result.Cards.Add(id);
        }
        return result;
    }

    internal static IEnumerable<string> MissingCards(MatchState match)
    {
        var b = Selected();
        if (b == null) yield break;
        var done = Progress(b, match.RecruitBoard);
        for (int i = 0; i < done.Length; i++) if (!done[i]) yield return b.Cards[i];
    }

    internal static bool Add(string name, IEnumerable<string> cards, int rating, string note, int goldenMask = 0, bool active = false)
    {
        var ids = cards?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? new();
        if (ids.Count is 0 or > 7 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 64) return false;
        EnsureLoaded();
        lock (Gate)
        {
            var previous = _items.Where(x => x.Active).ToList();
            if (active) foreach (var old in previous) old.Active = false;
            _items.Add(new MinionBuild { Id = Guid.NewGuid().ToString("N"), Name = name.Trim(), Cards = ids, Active = active, GoldenMask = goldenMask,
                Rating = Math.Clamp(rating, 1, 5), Note = note?.Trim(), UpdatedAt = DateTime.Now });
            if (!SaveLocked())
            {
                _items.RemoveAt(_items.Count - 1);
                foreach (var old in previous) old.Active = true;
                return false;
            }
        }
        Changed?.Invoke();
        return true;
    }

    internal static void SetActive(string id, bool active)
    {
        EnsureLoaded();
        lock (Gate)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            if (item == null) return;
            foreach (var old in _items) old.Active = false;
            item.Active = active;
            item.UpdatedAt = DateTime.Now;
            SaveLocked();
        }
        Changed?.Invoke();
    }

    internal static void SetRating(string id, int rating)
    {
        EnsureLoaded();
        lock (Gate)
        {
            var item = _items.FirstOrDefault(x => x.Id == id);
            if (item == null) return;
            item.Rating = Math.Clamp(rating, 1, 5);
            item.UpdatedAt = DateTime.Now;
            SaveLocked();
        }
    }

    internal static void Remove(string id)
    {
        EnsureLoaded();
        lock (Gate) { _items.RemoveAll(x => x.Id == id); SaveLocked(); }
        Changed?.Invoke();
    }

    private static MinionBuild Copy(MinionBuild x) => new() { Id = x.Id, Name = x.Name, Cards = x.Cards?.ToList() ?? new(),
        GoldenMask = x.GoldenMask, Rating = x.Rating, Note = x.Note, Active = x.Active, UpdatedAt = x.UpdatedAt };

    private static bool SaveLocked()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, true);
            return true;
        }
        catch (Exception ex) { Diag.Log.Write("build library save: " + ex.Message); return false; }
    }
}
