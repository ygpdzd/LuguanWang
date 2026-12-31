using System;
using System.Collections.Generic;
using System.Linq;

namespace LuguanWang.Game;

internal sealed partial class MatchReader
{
    // Game account IDs stay in this reader. Only the display part of the BattleTag
    // reaches the HUD, never a real name, discriminator or account identifier.
    private readonly record struct PresenceId(long High,long Low);
    private readonly Dictionary<PresenceId,string> _viewerNames=new();

    private static PresenceId Presence(Mono m,long account)
    {
        long entity=m.Obj(account,"<EntityId>k__BackingField");
        if(entity==0)return default;
        long hi=m.FieldAddr(entity,"high_"),lo=m.FieldAddr(entity,"low_");
        if(hi==0 || lo==0)return default;
        long high=m.M.Ptr(hi),low=m.M.Ptr(lo);
        return high==0 || low==0 ? default : new(high,low);
    }

    internal static string DisplayAlias(string name)
    {
        if(string.IsNullOrWhiteSpace(name))return null;
        int number=name.IndexOf('#');
        if(number>=0)name=name[..number];
        name=name.Trim();
        return name.Length is 0 or >64 || name.Any(char.IsControl)?null:name;
    }

    private static string BattleName(Mono m,long account) =>
        DisplayAlias(m.Str(m.Obj(account,"m_battleTag"),"m_name"));

    private void ResolveViewers(Mono m,long presence,HashSet<PresenceId> wanted)
    {
        foreach(var id in _viewerNames.Keys.Where(x=>!wanted.Contains(x)).ToArray())_viewerNames.Remove(id);
        if(_viewerNames.Count==wanted.Count)return;
        var owners=new Dictionary<PresenceId,PresenceId>();
        foreach(var pair in m.RefMap(m.Obj(presence,"m_gameAccounts"),8192))
        {
            var id=Presence(m,pair.Key);
            if(!wanted.Contains(id) || _viewerNames.ContainsKey(id))continue;
            string name=BattleName(m,pair.Value);
            if(name!=null)_viewerNames[id]=name;
            else
            {
                var owner=Presence(m,m.Obj(pair.Value,"m_ownerId"));
                if(owner!=default)owners[owner]=id;
            }
            if(_viewerNames.Count+owners.Count==wanted.Count)break;
        }
        if(owners.Count==0)return;
        foreach(var pair in m.RefMap(m.Obj(presence,"m_accounts"),8192))
        {
            if(!owners.Remove(Presence(m,pair.Key),out var id))continue;
            if(BattleName(m,pair.Value) is {} name)_viewerNames[id]=name;
            if(owners.Count==0)break;
        }
    }

    private long FindGameManager(Mono m)
    {
        if(_serviceManager==0)
            _serviceManager=m.ClassIn("Blizzard.T5.ServiceLocator","Blizzard.T5.Services.ServiceManager");
        long runtime=m.StaticObj(_serviceManager,"s_runtimeServices");
        long cls=m.Class("GameMgr");
        if(cls==0 || runtime==0)return 0;
        foreach(long entry in m.ReferenceValues(m.Obj(runtime,"m_services")))
        {
            long service=m.Obj(entry,"<Service>k__BackingField");
            if(service!=0 && m.ClassOf(service)==cls)return service;
        }
        return 0;
    }

    private void ReadSpectators(Mono m,MatchState state,ref bool spectator)
    {
        long manager=m.StaticObj("SpectatorManager","s_instance");
        if(manager==0)return;
        long friendly=m.Obj(manager,"m_spectateeFriendlySide");
        // A pending invitation alone does not turn a personal game into an observation.
        if(!spectator && friendly!=0 && (m.Int(FindGameManager(m),"m_spectator")&255)==1)spectator=true;
        long set=m.Obj(manager,"m_gameServerKnownSpectators");
        if(spectator?friendly==0:m.Int(set,"_count")<=0){_viewerNames.Clear();return;}
        long presence=m.StaticObj("BnetPresenceMgr","s_instance");
        var self=Presence(m,m.Obj(presence,"m_myGameAccountId"));
        var ids=new HashSet<PresenceId>();
        if(spectator)ids.Add(Presence(m,friendly));
        else
        {
            int count=m.Int(set,"_count"),last=m.Int(set,"_lastIndex"),version=m.Int(set,"_version");
            long slots=m.Obj(set,"_slots");
            if(count is <1 or >64 || last<count || last>256 || last>m.ArrayLen(slots))return;
            byte[] raw=m.M.Bytes(slots+0x20,last*16);
            if(raw==null)return;
            foreach(long item in SpectatorSlots(raw))ids.Add(Presence(m,item));
            if(version!=m.Int(set,"_version"))return;
            state.ViewerCount=count;
        }
        ids.Remove(default);
        if(ids.Remove(self) && !spectator)state.ViewerCount--;
        ResolveViewers(m,presence,ids);
        if(spectator)state.WatchedName=_viewerNames.Values.FirstOrDefault();
        else state.ViewerNames=_viewerNames.Values.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }

    // Unity Mono HashSet<T>.Slot: hashCode, next, reference. Removed slots have a negative hash.
    internal static IEnumerable<long> SpectatorSlots(byte[] raw)
    {
        for(int i=0;i+16<=raw.Length;i+=16)
            if(BitConverter.ToInt32(raw,i)>=0 && BitConverter.ToInt64(raw,i+8) is >0 and var value)
                yield return value;
    }
}
