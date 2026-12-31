using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using LuguanWang.Data;
using LuguanWang.Game;

namespace LuguanWang.Ui.Match;

// One atomic frame fits the existing room limit: 12 bytes + 15 three-byte card IDs.
internal sealed class WatchFrame
{
    internal const string Prefix="局面1|";
    internal const string Pause=Prefix+"暂停";
    private readonly byte[] _bytes;
    internal readonly List<string> Keys=new();
    private WatchFrame(byte[] bytes)=>_bytes=bytes;
    internal int Turn=>_bytes[0];
    internal int Seat=>_bytes[1];
    internal bool Combat=>_bytes[2]!=0;
    internal int Tier=>_bytes[3];
    internal int Gold=>_bytes[4];
    internal int Shop=>_bytes[5]>>4;
    internal int Board=>_bytes[5]&15;
    internal int Phase=>Turn*2+(Combat?1:0);
    internal string Revision=>Convert.ToHexString(_bytes,6,6);
    private string _wire;
    internal string Wire=>_wire??=Prefix+Convert.ToBase64String(_bytes);
    internal int CardAt(int i)=>_bytes[12+i*3] | (_bytes[13+i*3]<<8) | ((_bytes[14+i*3]&127)<<16);
    internal bool Golden(int i)=>(_bytes[14+i*3]&128)!=0;
    internal string Reference(int i)=>"R:"+Revision+":"+i;
    internal string Resolve(string reference)
    {
        for(int i=0;i<Keys.Count;i++)
            if(reference==Reference(i))return Keys[i];
        return null;
    }
    internal static WatchFrame Parse(string wire)
    {
        Span<byte> bytes=stackalloc byte[57];
        if(!wire.StartsWith(Prefix,StringComparison.Ordinal) || wire.Length>80 ||
           !Convert.TryFromBase64Chars(wire.AsSpan(Prefix.Length),bytes,out int n) || n<12 ||
           bytes[0]==0 || bytes[1]==0 || bytes[2]>1 || bytes[5]>>4>8 || (bytes[5]&15)>7 ||
           bytes[2]==1 && bytes[5]!=0 || n!=12+3*((bytes[5]>>4)+(bytes[5]&15)))return null;
        return new(bytes[..n].ToArray());
    }
    internal static WatchFrame Capture(MatchState state,CardStore store)
    {
        if(state is not {Live:true,Turn:>0 and <=255,Settlement:null} || state.GameStateTag==3 || state.StepTag is 14 or 15)return null;
        int seat=state.Spectating?state.WatchedSeat:state.LocalPlayerId;
        if(seat is <=0 or >255)return null;
        var targets=WatchTarget.Layout(state,new Size(1920,1080));
        var board=targets.Where(t=>t.Suggestion=="注意").OrderBy(t=>t.Center.X).ToArray();
        var shop=targets.Where(t=>t.Suggestion=="购买").OrderBy(t=>t.Center.X).ToArray();
        var bytes=new byte[12+3*(shop.Length+board.Length)];
        bytes[0]=(byte)state.Turn;bytes[1]=(byte)seat;bytes[2]=(byte)(state.Combat?1:0);
        bytes[3]=(byte)Math.Clamp(state.Tier,0,255);bytes[4]=(byte)Math.Clamp(state.Gold,0,255);
        bytes[5]=(byte)((shop.Length<<4)|board.Length);
        var frame=new WatchFrame(bytes);
        ulong revision=14695981039346656037UL;
        void Add(string id,WatchTarget target,bool golden)
        {
            int offset=12+3*frame.Keys.Count;
            frame.Keys.Add(target.Key);
            foreach(char c in target.Key)revision=unchecked((revision^c)*1099511628211UL);
            string plain=CombatLog.PrintedId(id);
            int db=store?.ByExternalId(plain)?.Id??0;
            if(db is <=0 or >0x7fffff)return;
            bytes[offset]=(byte)db;bytes[offset+1]=(byte)(db>>8);
            bytes[offset+2]=(byte)((db>>16)|(golden || plain!=id?128:0));
        }
        for(int i=0;i<shop.Length;i++)Add(state.ShopOffers.Find(c=>c.Position==i+1).CardId,shop[i],false);
        for(int i=0;i<board.Length;i++)
        {
            var m=state.RecruitBoard.Find(c=>c.Position==i+1);
            Add(m.CardId,board[i],m.Golden);
        }
        for(int i=0;i<6;i++)bytes[6+i]=(byte)(revision>>(8*i));
        return frame;
    }
}
