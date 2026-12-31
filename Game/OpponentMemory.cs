using System;
using System.Collections.Generic;
using System.Linq;

namespace LuguanWang.Game;

// Lives on the watcher thread, outside the lifetime of a Unity GameState. Only frozen
// openings are retained. The recorder and HUD see the same snapshots before publish.
internal sealed class OpponentMemory
{
    private sealed record Entry(int Turn, List<MinionInfo> Board, bool FromLog);
    private readonly Dictionary<int,Entry> _last=new();
    private int _game,_me,_scene,_turn,_rejoinedTurn;
    private bool _watching;

    private static MinionInfo Copy(MinionInfo source, int position = 0)
    {
        var copy = new MinionInfo
        {
            EntityId = source.EntityId,
            CardId = source.CardId,
            Attack = source.Attack,
            Health = source.Health,
            Golden = source.Golden,
            Position = position > 0 ? position : source.Position,
            Deity = source.Deity,
            DeityProgress = source.DeityProgress
        };
        copy.Keywords.AddRange(source.Keywords);
        copy.Buffs.AddRange(source.Buffs.Select(b => new BuffInfo
        {
            EntityId = b.EntityId, CardId = b.CardId, SourceCardId = b.SourceCardId,
            Attack = b.Attack, Health = b.Health
        }));
        return copy;
    }

    private static List<MinionInfo> CopyBoard(IEnumerable<MinionInfo> board)
        => board?.OrderBy(m => m.Position).Select(m => Copy(m)).ToList() ?? new();

    private static List<MinionInfo> OpeningBoard(CombatSide side)
    {
        var board = side.Minions?.Select((m, i) =>
        {
            var card = new MinionInfo
            {
                Position = i + 1, CardId = m.Card, Attack = m.Attack, Health = m.Health,
                Golden = m.Golden, Deity = m.Deity, DeityProgress = m.Script1
            };
            card.Keywords.AddRange(CombatLog.HistoryKeywords.Where(k => (m.Keywords & k.Flag) != 0)
                .Select(k => k.Text));
            return card;
        }).ToList() ?? new();

        // SleepingGod is not a PLAY minion entity, so it is absent from Sides[].Minions.
        // Keep it as an eighth visual slot after the seven ordinary combat copies.
        if (side.SleepingGod is { } god && !board.Any(m => m.Deity || m.CardId == god.Card))
        {
            var card = new MinionInfo
            {
                Position = board.Count + 1, CardId = god.Card, Attack = god.Attack,
                Health = god.Health, Golden = god.Golden, Deity = true, DeityProgress = god.Script1
            };
            card.Keywords.AddRange(CombatLog.HistoryKeywords.Where(k => (god.Keywords & k.Flag) != 0)
                .Select(k => k.Text));
            board.Add(card);
        }
        return board;
    }

    private static List<MinionInfo> AddOpeningDeity(List<MinionInfo> board, CombatSide side)
    {
        if (side.SleepingGod is not { } god || board.Any(m => m.Deity || m.CardId == god.Card)) return board;
        var result = CopyBoard(board);
        result.Add(new MinionInfo
        {
            Position = result.Count + 1, CardId = god.Card, Attack = god.Attack, Health = god.Health,
            Golden = god.Golden, Deity = true, DeityProgress = god.Script1,
            Keywords = { }
        });
        result[^1].Keywords.AddRange(CombatLog.HistoryKeywords.Where(k => (god.Keywords & k.Flag) != 0)
            .Select(k => k.Text));
        return result;
    }

    internal void Apply(MatchState state,Action<string> log=null,
        IReadOnlyList<CombatOpening> earlier=null)
    {
        int me=state.Spectating?state.WatchedSeat:state.LocalPlayerId;
        if(me<=0 || state.Turn<=0 || state.GameHandle==0)return;
        bool newScene=_scene!=state.SceneVersion;
        if(_game!=state.GameHandle || me!=_me || _watching!=state.Spectating)
        {
            _last.Clear();
            _rejoinedTurn=_turn=0;
        }
        else if(newScene)
        {
            _rejoinedTurn=state.Combat && _turn==state.Turn ? state.Turn : 0;
            log?.Invoke($"board capture: same game restored {_last.Count} opponents at turn {state.Turn}");
        }
        _game=state.GameHandle;_me=me;_watching=state.Spectating;
        _scene=state.SceneVersion;_turn=state.Turn;
        int mate=state.Players.Find(p=>p.PlayerId==me)?.TeammateId??0;
        bool Enemy(int seat)=>seat>0 && seat!=me && seat!=mate &&
            !state.Players.Any(p=>p.PlayerId==seat && p.TeammateId==me);
        if(state.Combat)
        {
            foreach(var (seat,board) in state.OpeningFightBoards)
            {
                if(!Enemy(seat) || board.Count==0)continue;
                if(_last.TryGetValue(seat,out var saved) && saved.Turn==state.Turn &&
                   (!saved.FromLog || _rejoinedTurn==state.Turn || board.Count<saved.Board.Count))continue;
                _last[seat]=new(state.Turn,CopyBoard(board),false);
            }
        }
        // A disconnect can happen between the setup transition and the first combat
        // frame. The power log already has a frozen opening in that interval, so process
        // it even when the newly rebuilt GameState reports Combat=false.
        var current=state.PredictionOpening;
        if(current!=null && current.Round==state.Turn)
        {
            if(current.Duos && earlier!=null)
                foreach(var previous in earlier)
                    if(previous.Duos && previous.Match==current.Match && previous.Round==current.Round &&
                       previous.Exchange<current.Exchange) Capture(previous);
            Capture(current);
        }

        void Capture(CombatOpening opening)
        {
            if(opening.Sides.Count!=2 || !opening.Sides.Any(s=>s.Controller==me)) return;
            foreach(var side in opening.Sides)
            {
                int seat=side.Seat;
                if(side.Controller==me || side.Continuing || !Enemy(seat))continue;
                var board = OpeningBoard(side);
                if(board.Count is <1 or >8 ||
                    board.Any(m=>string.IsNullOrEmpty(m.CardId) || m.Health<=0))continue;
                var player=state.Players.Find(p=>p.PlayerId==seat);
                bool paired=opening.Duos && player!=null && state.Players.Any(p=>
                    (p.CurrentOpponent || p.PlayerId==state.OpponentPlayerId) && Enemy(p.PlayerId) &&
                    (p.TeammateId==seat || player.TeammateId==p.PlayerId));
                if(player==null || (!player.CurrentOpponent && seat!=state.OpponentPlayerId && !paired) ||
                   (!string.IsNullOrEmpty(side.HeroCard) && !string.IsNullOrEmpty(player.HeroCardId) &&
                    MatchReader.NormHero(side.HeroCard)!=MatchReader.NormHero(player.HeroCardId)))continue;
                if(_last.TryGetValue(seat,out var prior) && prior.Turn==state.Turn && !prior.FromLog)
                {
                    // A first memory poll after an attack may have only the survivors.
                    // Recover the frozen roster, retaining attachments only for an
                    // unambiguous matching copy with unchanged stats.
                    if(board.Count(m=>!m.Deity)>prior.Board.Count(m=>!m.Deity))
                    {
                        foreach(var card in board.Where(m=>!m.Deity))
                        {
                            bool Same(MinionInfo m)=>m.CardId==card.CardId && m.Golden==card.Golden &&
                                m.Attack==card.Attack && m.Health==card.Health;
                            if(board.Count(Same)!=1 || prior.Board.Count(Same)!=1) continue;
                            card.Buffs.AddRange(Copy(prior.Board.First(Same)).Buffs);
                        }
                        _last[seat]=new(state.Turn,board,true);
                        continue;
                    }
                    var merged = AddOpeningDeity(prior.Board, side);
                    if (merged.Count != prior.Board.Count) _last[seat]=new(state.Turn,merged,false);
                    continue;
                }
                if(prior==null || prior.Turn!=state.Turn || board.Count>prior.Board.Count)
                    _last[seat]=new(state.Turn,board,true);
            }
        }
        foreach(var (seat,saved) in _last)
        {
            if(saved.Turn>state.Turn || !Enemy(seat))continue;
            state.LastBoards[seat]=saved.Board;
            if(state.Combat && saved.Turn==state.Turn)
            {
                state.OpeningFightBoards[seat]=saved.Board;
                if(saved.FromLog)state.LogOpeningSeats.Add(seat);
            }
        }
    }

    internal static void CheckForTest()
    {
        var cache=new OpponentMemory();
        MatchState Frame(int scene,int turn,bool combat,int game=11)
        {
            var s=new MatchState{Live=true,GameHandle=game,SceneVersion=scene,LocalPlayerId=1,Turn=turn,
                Combat=combat,Duos=true,OpponentPlayerId=3};
            s.Players.Add(new PlayerInfo{PlayerId=1,Local=true,TeammateId=2});
            s.Players.Add(new PlayerInfo{PlayerId=2,TeammateId=1});
            s.Players.Add(new PlayerInfo{PlayerId=3,CurrentOpponent=true});
            s.Players.Add(new PlayerInfo{PlayerId=4,CurrentOpponent=true});
            return s;
        }
        var first=Frame(1,6,true);
        var full=Enumerable.Range(1,7).Select(i=>new MinionInfo{Position=i,CardId="A"+i,Attack=42,Health=30}).ToList();
        full[0].Keywords.Add("圣盾");full[0].Buffs.Add(new BuffInfo{SourceCardId="BUFF"});
        first.OpeningFightBoards[3]=full;
        cache.Apply(first);
        var relay=Frame(2,6,true);
        relay.OpeningFightBoards[3]=full.Skip(4).ToList();
        relay.CurrentFightBoards[3]=relay.OpeningFightBoards[3];
        relay.OpeningFightBoards[4]=new(){new(){CardId="B"}};
        cache.Apply(relay);
        if(relay.OpeningFightBoards[3].Count!=7 || relay.CurrentFightBoards[3].Count!=3)
            throw new Exception("reconnect changed opening or replay");
        var shop=Frame(3,7,false);cache.Apply(shop);
        if(shop.LastBoards.Count!=2 || shop.LastBoards[3][0].Buffs.Single().SourceCardId!="BUFF" ||
            !shop.LastBoards[3][0].Keywords.Contains("圣盾") || shop.OpeningFightBoards.Count!=0)
            throw new Exception("reconnect lost duos boards");
        var next=Frame(3,7,true);
        CombatSide Side(int controller,int seat)=>new(controller,seat,true,30,3,
            new[]{new CombatMinion("NEW",3,4,2,CombatKeyword.Reborn,true,false,false)},
            Array.Empty<string>(),0,Array.Empty<CombatMinion>(),false,null,Array.Empty<int>());
        next.PredictionOpening=new CombatOpening(1,7,DateTime.Now,true,null,0,new[]{Side(1,2),Side(12,3)});
        cache.Apply(next);
        if(next.LastBoards.Count!=2 || !next.LogOpeningSeats.Contains(3) ||
           !next.LastBoards[3].Single().Keywords.Contains("复生") || next.LastBoards.ContainsKey(2))
            throw new Exception("reconnect log fallback");
        var later=Frame(3,7,true);later.OpeningFightBoards[3]=new(){new(){CardId="NEW",Attack=3,Health=4}};
        cache.Apply(later);
        if(later.LogOpeningSeats.Count!=0 || later.LastBoards[3]!=later.OpeningFightBoards[3])
            throw new Exception("memory opening must supersede provisional log");
        var other=Frame(4,7,false,12);cache.Apply(other);
        if(other.LastBoards.Count!=0)throw new Exception("reconnect mixed games");

        // A slow poll jumped over the first pairing. Recover both visible
        // opponents but do not treat a later surviving row as another opening.
        var pairs=new OpponentMemory();
        var second=Frame(1,9,true,15);
        second.Players[2].CurrentOpponent=false;
        second.Players[2].TeammateId=4;
        second.OpponentPlayerId=4;
        var a=Side(12,3);
        var extra=new CombatMinion("EXTRA",6,7,2,CombatKeyword.Taunt,false,false,false);
        var early=new CombatOpening(8,9,DateTime.Now,true,null,0,
            new[]{Side(1,2),a with {Minions=a.Minions.Append(extra).ToArray()}});
        second.PredictionOpening=early with {Exchange=2,Sides=new[]{Side(1,1),Side(12,4)}};
        if(MatchWatcher.SelectOpening(second,early,second.PredictionOpening,early.At)!=second.PredictionOpening)
            throw new Exception("missing seats rewound the relay prediction");
        second.CombatSeats[12]=4;
        if(MatchWatcher.SelectOpening(second,null,early,early.At)!=null ||
            MatchWatcher.SelectOpening(second,second.PredictionOpening,early,early.At)!=second.PredictionOpening)
            throw new Exception("stale prediction after opponent change");
        second.CombatSeats.Clear();
        var survivor=new MinionInfo{CardId="EXTRA",Attack=6,Health=7,Position=1};
        survivor.Buffs.Add(new BuffInfo{SourceCardId="SOURCE"});
        second.OpeningFightBoards[3]=new(){survivor};
        second.CurrentFightBoards[3]=new(){survivor};
        pairs.Apply(second,earlier:new[]{early});
        if(second.LastBoards.Count!=2 || second.LastBoards[3].Count!=2 ||
           second.LastBoards[3][1].Buffs.Single().SourceCardId!="SOURCE" ||
           second.CurrentFightBoards[3].Count!=1 || !second.LogOpeningSeats.Contains(3))
            throw new Exception("missed relay or incomplete opening");
        var isolated=Frame(1,9,true,15);
        isolated.PredictionOpening=second.PredictionOpening;
        new OpponentMemory().Apply(isolated,earlier:new[]{early with {Match=7},early with {Exchange=3}});
        if(isolated.LastBoards.ContainsKey(3)) throw new Exception("wrong match or future relay");
        var frozen=Frame(1,10,true,15);
        frozen.OpeningFightBoards[3]=new(){survivor};
        pairs.Apply(frozen);
        survivor.Health=0;
        survivor.Buffs.Clear();
        var after=Frame(1,11,false,15);
        pairs.Apply(after);
        if(after.LastBoards[3][0].Health!=7 || after.LastBoards[3][0].Buffs.Count!=1)
            throw new Exception("combat updates changed frozen board");

        var deityCache = new OpponentMemory();
        var deityFrame = Frame(1,8,false,21);
        CombatSide DeitySide(int controller, int seat) => new(controller, seat, true, 30, 3,
            new[] { new CombatMinion("MINION", 7, 8, 2, CombatKeyword.Taunt, false, false, false) },
            Array.Empty<string>(), 0, Array.Empty<CombatMinion>(), false, null, Array.Empty<int>(),
            SleepingGod: new CombatMinion("BGFYM_000", 42, 57, 6, CombatKeyword.None, false, false, false,
                Deity: true, Script1: 2));
        deityFrame.PredictionOpening = new CombatOpening(1, 8, DateTime.Now, false, null, 0,
            new[] { DeitySide(1, 1), DeitySide(3, 3) });
        deityFrame.Players.Add(new PlayerInfo { PlayerId = 1, Local = true });
        deityFrame.Players.Add(new PlayerInfo { PlayerId = 3, CurrentOpponent = true });
        deityCache.Apply(deityFrame);
        if (!deityFrame.LastBoards.TryGetValue(3, out var deityBoard) ||
            deityBoard.Count != 2 || deityBoard[1].CardId != "BGFYM_000" ||
            deityBoard[1].Attack != 42 || deityBoard[1].Health != 57 ||
            !deityBoard[1].Deity || deityBoard[1].DeityProgress != 2)
            throw new Exception("deity stats were not captured");
        var rejoined = Frame(2, 8, false, 21);
        deityCache.Apply(rejoined);
        if (!rejoined.LastBoards.TryGetValue(3, out var restored) || restored.Count != 2 ||
            restored[1].Attack != 42 || restored[1].Health != 57)
            throw new Exception("deity stats were not restored after reconnect");
    }
}
