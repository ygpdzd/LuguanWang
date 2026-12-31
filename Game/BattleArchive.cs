using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using LuguanWang.Data;

namespace LuguanWang.Game;

// Local sidecars are deliberately outside the synced game document.
internal sealed record BattleBody(int Id, string Card, int Attack, int Health, int Flags, bool Gold)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ConstructPart { get; init; }
}
internal sealed record BattleMoment(int Exchange, string Kind, int Controller, int Source, int Target,
    BattleBody[][] Rows, string Time, string Cause = null)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int DamageFrom {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int HitAmount {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public CombatGain[] Gains {get;init;}
    [JsonIgnore] public int HomeSeat { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public int AwaySeat { get; init; }
}
internal sealed record BattlePool(CombatMinion[] Shop, int[] Spells, IReadOnlyDictionary<int,int[]> Values);
internal sealed record BattleFrame(CombatOpening Opening, string[] Pools, int Seed, LiveOdds[] Displayed = null);
internal sealed record BattleFile(int Version, uint Schema, string Engine, string Started, string Hero, int Local,
    string[] Tribes, BattleFrame[] Frames, BattleMoment[] Events);
internal static class BattleArchive
{
    private static readonly object Gate=new();
    private static Task pending=Task.CompletedTask;
    internal static void Drain()
    {
        Task writes;
        lock(Gate) writes=pending;
        if(!writes.Wait(TimeSpan.FromSeconds(3))) Diag.Log.Write("battle archive: pending writes on exit");
    }
    internal static void Enqueue(Action save)
    {
        lock(Gate) pending=pending.ContinueWith(_=> {
            try { save(); } catch(Exception ex) { Diag.Log.Write("battle archive: "+ex.Message); }
        },TaskScheduler.Default);
    }
    internal static string Root => string.IsNullOrWhiteSpace(CodexSettings.BattleDirectory)
        ? RecordPaths.Battles
        : CodexSettings.BattleDirectory;
    private static readonly Lazy<string> Engine = new(() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory,"luguan_combat.dll")))));
    private static string Key(string started, string hero, int local, int round) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{started}|{hero}|{local}|{round}")));
    private static void Store(string file, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var output = File.Create(tmp))
            using (var gz = new GZipStream(output,CompressionLevel.Fastest)) gz.Write(data);
            File.Move(tmp,file,true);
        } finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    private static byte[] Read(string file)
    {
        using var input = File.OpenRead(file);
        using var gz = new GZipStream(input,CompressionMode.Decompress);
        using var output = new MemoryStream();
        byte[] block = new byte[65536];
        int n;
        while ((n=gz.Read(block))>0) {
            if (output.Length+n>32*1024*1024) throw new InvalidDataException();
            output.Write(block,0,n);
        }
        return output.ToArray();
    }
    internal static void Save(CardStore store, string started, string hero, int local, string[] tribes,
        CombatOpening[] frames, BattleMoment[] events)
    {
        string root=Root;
        var pools=new CombatPools(store);
        var state=new MatchState(); state.Available.AddRange(tribes);
        var saved=frames.Select(frame => {
            var keys=new List<string>();
            var sides=frame.Sides.Select(raw => {
                // Only the offline archive may use a partner revealed in a later exchange.
                var source=raw;
                if(frame.Duos && raw.PartnerBuddyId==0 && raw.Seat>0) {
                    var partners=frames.SelectMany(f=>f.Sides).Where(s=>!s.Continuing && !s.Ghost &&
                        s.Controller==raw.Controller && s.Seat>0 && s.Seat!=raw.Seat).ToArray();
                    if(partners.Length==1 && partners[0].BuddyId>0)
                        source=raw with {PartnerBuddyId=partners[0].BuddyId};
                }
                var side=pools.Build(source,state,frame.Duos,frame.Anomaly,frame.Round);
                var bytes=JsonSerializer.SerializeToUtf8Bytes(new BattlePool(side.RandomShop,side.RandomSpells,side.SpellStats));
                string key=Convert.ToHexString(SHA256.HashData(bytes));
                var file=Path.Combine(root,"pools",key+".gz");
                if (!File.Exists(file)) Store(file,bytes);
                keys.Add(key);
                return side with { RandomShop=null, RandomSpells=null, SpellStats=null };
            }).ToArray();
            return new BattleFrame(frame with { Sides=sides },keys.ToArray(),unchecked((int)frame.At.Ticks ^ (frame.Round << 16)),
                frame.Audit.DisplayHistory(local));
        }).ToArray();
        var doc=new BattleFile(1,CombatNative.ExpectedSchema,Engine.Value,started,hero,local,tribes,saved,events);
        Store(Path.Combine(root,"rounds",Key(started,hero,local,frames[0].Round)+".gz"),JsonSerializer.SerializeToUtf8Bytes(doc));
    }
    internal static BattleFile Load(string started,string hero,int local,int round)
    {
        string root=Root;
        var path=Path.Combine(root,"rounds",Key(started,hero,local,round)+".gz");
        if (!File.Exists(path)) return null;
        var doc=JsonSerializer.Deserialize<BattleFile>(Read(path));
        if (doc?.Version!=1 || doc.Started!=started || doc.Hero!=hero || doc.Local!=local || doc.Frames is not {Length: >=1 and <=3})
            throw new InvalidDataException("回放版本或身份不匹配");
        int ordinal=0;
        foreach(var f in doc.Frames) {
            if (f.Opening.Exchange!=++ordinal) throw new InvalidDataException();
            if(f.Opening.Round!=round || f.Pools.Length!=2 || f.Opening.Sides.Count!=2) throw new InvalidDataException();
            var sides=f.Opening.Sides.ToArray();
            for(int i=0;i<2;i++) {
                var key=f.Pools[i];
                if(key.Length!=64 || !key.All(Uri.IsHexDigit)) throw new InvalidDataException();
                var data=Read(Path.Combine(root,"pools",key+".gz"));
                if(Convert.ToHexString(SHA256.HashData(data))!=key) throw new InvalidDataException("卡池校验失败");
                var pool=JsonSerializer.Deserialize<BattlePool>(data);
                sides[i]=sides[i] with {RandomShop=pool.Shop, RandomSpells=pool.Spells, SpellStats=pool.Values};
            }
            doc.Frames[f.Opening.Exchange-1]=f with { Opening=f.Opening with {Sides=sides} };
        }
        return doc;
    }
    internal static bool SameEngine(BattleFile f) => f.Schema==CombatNative.ExpectedSchema && f.Engine==Engine.Value;
}
