using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using LuguanWang.Game;

namespace LuguanWang.Ui.Match;

// Keys identify an entity, never its slot. Only an explicit ping leaves the client.
internal sealed record WatchTarget(string Key, string Suggestion, Point Center, double HalfWidth, double HalfHeight, string MinionId = null)
{
    internal const string Prefix = "标记1|";
    internal bool Hit(Point p) => Math.Abs(p.X-Center.X)<=HalfWidth && Math.Abs(p.Y-Center.Y)<=HalfHeight;
    internal Point Anchor => new(Center.X + HalfWidth*.58,Center.Y - HalfHeight*.55);

    internal static List<WatchTarget> Layout(MatchState m, Size size)
    {
        var result = new List<WatchTarget>();
        if (m is not { Live:true, Combat:false, AlternateShop:false, Turn:>0, Settlement:null }
            || size.Width<=0 || size.Height<=0) return result;
        int seat=m.Spectating ? m.WatchedSeat : m.LocalPlayerId;
        if(seat<=0)return result;
        double w=size.Width,h=size.Height,scale=ShopGlowWindow.BoardScale(w,h);
        string scope=FormattableString.Invariant($"{m.Turn}:{seat}:");
        void Card(bool lower,int count,int pos,int id,string card,bool minion=true)
        {
            if(id<=0 || string.IsNullOrEmpty(card))return;
            var key=scope+(lower?"B":"S")+FormattableString.Invariant($"{id}:{card}");
            if(key.Length>55)return;
            result.Add(new(key,lower?"注意":"购买",ShopGlowWindow.Slot(w,h,count,pos,lower),59*scale,75*scale,minion ? card : null));
        }
        var board=m.RecruitBoard;
        if(board is { Count:>0 and <=7 } && board.All(c=>c.Position>=1 && c.Position<=board.Count)
            && board.Select(c=>c.Position).Distinct().Count()==board.Count
            && board.Select(c=>c.EntityId).Distinct().Count()==board.Count)
            foreach(var c in board)Card(true,board.Count,c.Position,c.EntityId,c.CardId);

        var shop=m.ShopOffers.OrderBy(c=>c.Position).ToArray();
        if(shop.Length is 0 or >8 || shop.Where((c,i)=>c.Position!=i+1).Any()
            || shop.Any(c=>string.IsNullOrEmpty(c.CardId) || m.ShopEntities.GetValueOrDefault(c.Position)<=0)
            || m.ShopEntities.Values.Distinct().Count()!=shop.Length)return result;
        foreach(var c in shop)Card(false,shop.Length,c.Position,m.ShopEntities[c.Position],c.CardId,c.Minion);

        // Button advice about an old shop is unsafe even within the same turn.
        ulong row=14695981039346656037UL;
        foreach(var c in shop)
        {
            row=unchecked((row^(uint)m.ShopEntities[c.Position])*1099511628211UL);
            foreach(char ch in c.CardId)row=unchecked((row^ch)*1099511628211UL);
        }
        void Button(string action,double dx,double dy) =>
            result.Add(new(scope+FormattableString.Invariant($"{action}:{m.Tier}:{row:X}"),action,
                new Point(w/2+dx*scale,h/2+dy*scale),61*scale,64*scale));
        Button("升本",-220,-333);
        Button("刷新",207,-333);
        Button("冻结",340,-333);
        return result;
    }

    internal static void CheckForTest()
    {
        var m=new MatchState{Live=true,Turn=6,Spectating=true,WatchedSeat=2,RecruitBoard=new(){
            new(){EntityId=11,CardId="A",Position=1},new(){EntityId=12,CardId="A",Position=2}}};
        m.ShopOffers.Add((1,"SPELL",false));m.ShopEntities[1]=33;
        var a=Layout(m,new Size(1920,1080));
        var key=a.Single(t=>t.Hit(new Point(890,586))).Key;
        var freeze=a.Single(t=>t.Suggestion=="冻结").Key;
        m.LocalPlayerId=2;m.Spectating=false;
        m.RecruitBoard[0].Position=2;m.RecruitBoard[1].Position=1;
        var b=Layout(m,new Size(1280,720));
        if(b.Single(t=>t.Key==key).Center.X<=640 || !b.Any(t=>t.Key==freeze))throw new Exception("watch target relocation");
        m.ShopEntities[1]=34;m.RecruitBoard[0].EntityId=13;
        if(Layout(m,new Size(1280,720)).Any(t=>t.Key==key || t.Key==freeze || t.Key==a[2].Key))
            throw new Exception("watch replaced target");
        m.Turn++;
        if(Layout(m,new Size(1280,720)).Any(t=>a.Any(old=>old.Key==t.Key)))throw new Exception("watch stale turn");
        m.Combat=true;
        if(Layout(m,new Size(1280,720)).Count!=0)throw new Exception("watch combat");
    }
}
