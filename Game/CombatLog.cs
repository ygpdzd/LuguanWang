using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LuguanWang.Data;

namespace LuguanWang.Game
{
    // The two setup transitions bracket the exchange of combat copies. Freeze the board at the
    // transition itself: an entire fight may arrive in one filesystem read.
    internal sealed partial class CombatLog
    {
        // The engine embeds the same DBF aliases for older, already saved battles.
        private static readonly Dictionary<string,string> GoldenIds = LoadGoldenIds();
        private static Dictionary<string,string> LoadGoldenIds()
        {
            using var input = typeof(CombatLog).Assembly.GetManifestResourceStream("Combat.GoldenIds");
            using var reader = new System.IO.StreamReader(input);
            var map = new Dictionary<string,string>(StringComparer.Ordinal);
            while (reader.ReadLine() is string line)
            {
                var fields = line.Split('\t');
                map.Add(fields[0], fields[1]);
            }
            return map;
        }
        internal static string PrintedId(string id) => id.EndsWith("_G", StringComparison.Ordinal)
            ? id[..^2] : GoldenIds.GetValueOrDefault(id, id);

        private sealed class Entity
        {
            public string Card = "", Zone = "", Type = "";
            public long AttachmentOrder;
            public int Id, Controller, CreatedTurn, SecretOrder, SecretTurn, OriginalShip, AttackLockTurn;
            public readonly Dictionary<string, int> Tags = new(StringComparer.Ordinal);
            public int Get(string key) => Tags.GetValueOrDefault(key);
        }

        private const string Setup = "BACON_COMBAT_SETUP", SoloSetup = "BACON_BATTLEGROUNDS_SETUP";
        private static readonly Regex Header = new(@"^(?:FULL_ENTITY - Creating ID=(?<id>\d+)|(?:SHOW_ENTITY|FULL_ENTITY|CHANGE_ENTITY) - Updating (?:Entity=)?(?:\[(?<br>[^\]]*?\bid=(?<bid>\d+)[^\]]*)\]|(?<id>\d+)))\s*(?:CardID=(?<card>\S*))?", RegexOptions.Compiled);
        private static readonly Regex Change = new(@"^(?:TAG_CHANGE|HIDE_ENTITY -)\s+Entity=(?<entity>\[[^\]]*\]|.*?)\s+tag=(?<tag>\w+) value=(?<value>[-\w]+)", RegexOptions.Compiled);
        private static readonly Regex Initial = new(@"^tag=(\w+) value=([-\w]+)", RegexOptions.Compiled);
        private static readonly Regex Game = new(@"^GameEntity EntityID=(\d+)", RegexOptions.Compiled);
        private static readonly Regex Player = new(@"^Player EntityID=(\d+) PlayerID=(\d+)", RegexOptions.Compiled);
        private static readonly Regex Bracket = new(@"\bid=(?<id>\d+) zone=(?<zone>\w+) zonePos=(?<pos>\d+) cardId=(?<card>\S*) player=(?<side>\d+)", RegexOptions.Compiled);
        private readonly Dictionary<int, Entity> _entities = new();
        private readonly Dictionary<int, HashSet<Entity>> _attached = new();
        // Named TAG_CHANGE events are keyed by the active hero, not by a reusable opponent controller.
        private readonly Dictionary<string, int> _namedSeats = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Entity> _namedCounters = new(StringComparer.Ordinal);
        private readonly Dictionary<int, int> _oozeSteps = new();
        private readonly Dictionary<int, List<CombatMinion>> _battlecries = new();
        private readonly Stack<(int Depth, int Entity, int Seat, int Index)> _pendingStudents = new();
        // Cache only pirates already revealed by a previous trigger of this exact ship.
        private readonly Dictionary<int, List<CombatMinion>> _crew = new();
        private sealed record ShipTrigger(int Source, int Depth, List<Entity> Created);
        private readonly Stack<ShipTrigger> _shipTriggers = new();
        private int _blockDepth;
        private long _attachmentSequence;
        private readonly HashSet<int> _controllers = new();
        private Entity _current, _game;
        private int _gameId, _turn, _soloSetup, _duosSetup, _match, _secretOrder;
        private bool _attack, _duos;
        private readonly Action<CombatOpening> _captured;
        private readonly CardStore _cards;
        private readonly Dictionary<int, int> _lastSwing = new();
        private readonly List<CombatOpening> _exchanges = new();
        // Watch only entities present at this exchange's opening. An opponent
        // controller can represent a different player after the next relay.
        private readonly Dictionary<int,(int Owner,int Index,bool Hand)> _unrevealed = new();
        private Entity _revealing;
        private bool _packetAttack, _packetHealth;
        // The logger can emit the entire round before the first attack is shown.
        internal CombatOpening ForDisplay(int round, IReadOnlyDictionary<int,int> seats)
        {
            if (Latest?.Round != round) return null;
            if (!Latest.Duos) return _exchanges[0];
            if (seats.Count == 0) return _exchanges.FirstOrDefault();
            return _exchanges.FirstOrDefault(frame => frame.Sides.All(side =>
                !seats.TryGetValue(side.Controller, out int active) || active == side.Seat));
        }
        // The log may run ahead of the renderer. Only return exchanges up to
        // the one already selected for display, never a future relay.
        internal IReadOnlyList<CombatOpening> EarlierExchanges(CombatOpening current)
        {
            if (current is not { Duos:true, Exchange:>1 } || current.Exchange>_exchanges.Count ||
                !ReferenceEquals(_exchanges[current.Exchange-1],current)) return Array.Empty<CombatOpening>();
            return _exchanges.GetRange(0,current.Exchange-1);
        }

        public CombatOpening Latest { get; private set; }

        public CombatLog(Action<CombatOpening> captured = null, CardStore cards = null)
        {
            _captured = captured;
            _cards = cards;
        }

        public void Reset()
        {
            _liveRow.Clear(); _rounds.Clear(); _shopBoards.Clear(); _pendingDamage = 0;
            _crew.Clear(); _shipTriggers.Clear(); _effectSources.Clear(); _blockDepth = 0;
            _attachmentSequence = 0;
            _battlecries.Clear(); _pendingStudents.Clear(); _oozeSteps.Clear();
            _attached.Clear(); _entities.Clear(); _namedCounters.Clear(); _namedSeats.Clear(); _controllers.Clear(); _current = _game = null;
            _gameId = _turn = _soloSetup = _duosSetup = _secretOrder = 0;
            _attack = _duos = false;
            Latest = null; _exchanges.Clear(); _shotSources.Clear(); _creating = null; _lastSwing.Clear();
            _unrevealed.Clear(); _revealing = null;
            _tavern = null; _tavernSeat = 0; _reserve = null;
            _match++;
        }

        private static bool IsShudderling(string id) => id is "TB_BaconShop_HP_022t" or "TB_BaconShop_HP_022t_G"
            or "TB_BaconShop_HP_022t_SKIN_C" or "TB_BaconShop_HP_022t_SKIN_C_G";

        private void RememberPlay(string line)
        {
            // Only inspect the source. DragSell and DragBuy can have a HAND target.
            int end = line.IndexOf("] EffectCardId=", StringComparison.Ordinal);
            if (end < 0 || _turn <= 0 || _turn % 2 == 0) return;
            var match = Bracket.Match(line[..end]);
            if (!match.Success || match.Groups["zone"].Value != "HAND") return;
            int seat = Number(match.Groups["side"].Value);
            string id = match.Groups["card"].Value;
            if (seat <= 0 || id.Length == 0 || IsShudderling(id)) return;
            int entityId = Number(match.Groups["id"].Value);
            if (entityId <= 0) return;
            CombatMinion card;
            if (_entities.TryGetValue(entityId, out var entity) && entity.Type.Length != 0)
            {
                if (entity.Controller != seat || entity.Type != "MINION" || entity.Card != id) return;
                card = Snapshot(entity);
            }
            else
            {
                // PLAY may precede SHOW_ENTITY. Only use a known minion with the
                // exact identity from the source bracket, never the spell's target.
                string printed = PrintedId(id);
                if (_cards?.ByExternalId(printed) is not { IsMinion: true } known ||
                    (entity != null && (entity.Get("SILENCED") > 0 || entity.Controller > 0 && entity.Controller != seat ||
                     entity.Card.Length > 0 && entity.Card != id))) return;
                card = PrintedMinion(known) with { Card = id, Golden = id != printed };
                if (id != printed) card = card with { Attack = known.GoldenAttack ?? card.Attack * 2,
                    Health = known.GoldenHealth ?? card.Health * 2, BaseAttack = known.GoldenAttack ?? card.Attack * 2,
                    BaseHealth = known.GoldenHealth ?? card.Health * 2 };
            }
            if (!card.Battlecry || card.Silenced) return;
            if (!_battlecries.TryGetValue(seat, out var history)) _battlecries[seat] = history = new();
            history.Add(card);
            if (id is "BG33_890t" or "BG33_890t_G" && card.Script1 is not > 0)
                _pendingStudents.Push((_blockDepth + 1, entityId, seat, history.Count - 1));
        }

        public void Read(string line, DateTime at)
        {
            CounterGain = default;
            if (line == "CREATE_GAME") { Reset(); return; }
            // Reconnect snapshots put HERO_ENTITY on the numeric player, but
            // subsequent counter changes use the name in this roster record.
            if (line.StartsWith("PlayerID=", StringComparison.Ordinal))
            {
                const string separator = ", PlayerName=";
                int end = line.IndexOf(separator, StringComparison.Ordinal);
                if (end > 9 && int.TryParse(line.AsSpan(9, end - 9), out int seat) && seat > 0)
                {
                    string name = line[(end + separator.Length)..].Trim();
                    if (name.Length > 0)
                    {
                        _namedSeats[name] = _namedSeats.TryGetValue(name, out int prior) && prior != seat ? 0 : seat;
                        if (_namedSeats[name] == 0) _namedCounters.Remove(name);
                    }
                }
                return;
            }
            if (_revealing != null && !line.StartsWith("tag=", StringComparison.Ordinal))
            {
                RevealOpeningCard(_revealing);
                _revealing = null;
            }
            if (_creating != null && !line.StartsWith("tag=", StringComparison.Ordinal))
            {
                RevealShot(_creating);
                _creating = null;
            }
            if (_current != null && !line.StartsWith("tag=",StringComparison.Ordinal) && _current.Type=="MINION" &&
                _current.Zone=="PLAY" && Latest is {} open && open.Round*2==_turn && _duosSetup==0 && _soloSetup==0 &&
                open.Sides.Any(s=>s.Controller==_current.Controller) && _liveRow.Add(_current) && _rounds.TryGetValue(open.Round,out var history))
                Moment(open,history,"summon",_current.Controller,_current.Get("CREATOR"),_current.Id,at,_current.Card);
            TrackResult(line,at);
            if (line.StartsWith("BLOCK_START BlockType=PLAY Entity=[", StringComparison.Ordinal)) RememberPlay(line);
            if (line.StartsWith("BLOCK_START ", StringComparison.Ordinal))
            {
                _blockDepth++;
                PushEffect(line);
                if (line.StartsWith("BLOCK_START BlockType=TRIGGER ", StringComparison.Ordinal) &&
                    line.Contains("cardId=BG34_Giant_074t", StringComparison.Ordinal) &&
                    line.Contains("TriggerKeyword=DEATHRATTLE", StringComparison.Ordinal))
                {
                    var source = Bracket.Match(line);
                    if (source.Success && source.Groups["card"].Value is "BG34_Giant_074t" or "BG34_Giant_074t_G")
                        _shipTriggers.Push(new(Number(source.Groups["id"].Value), _blockDepth, new()));
                }
            }
            else if (line.StartsWith("BLOCK_END", StringComparison.Ordinal))
            {
                if (_pendingStudents.TryPeek(out var student) && student.Depth == _blockDepth) _pendingStudents.Pop();
                if (_shipTriggers.TryPeek(out var trigger) && trigger.Depth == _blockDepth)
                    SaveCrew(_shipTriggers.Pop());
                _effectSources.TryPop(out _);
                _blockDepth = Math.Max(0, _blockDepth - 1);
            }
            if (line.StartsWith("BLOCK_START BlockType=ATTACK ", StringComparison.Ordinal)) _attack = true;
            if (line.StartsWith("BLOCK_", StringComparison.Ordinal)) { _current = null; return; }
            var m = Change.Match(line);
            if (m.Success)
            {
                _current = null;
                string target = m.Groups["entity"].Value, tag = Canonical(m.Groups["tag"].Value), value = m.Groups["value"].Value;
                if (target == "GameEntity" || (Number(target) is > 0 and var id && id == _gameId))
                {
                    if (_game == null) return;
                    Set(_game, tag, value);
                    int n = Number(value);
                    // Nested attacks from powers and deathrattles do not advance the regular cursor.
                    if (tag == "PROPOSED_ATTACKER" && _duos && _blockDepth == 1 && _turn % 2 == 0 &&
                        _entities.TryGetValue(n, out var attacker) && attacker.Type == "MINION" && attacker.Zone == "PLAY")
                        _lastSwing[attacker.Controller] = n;
                    if (tag == "PROPOSED_DEFENDER") TrackHeroAttack(n,at);
                    else if (tag == "TURN" && n != _turn)
                    {
                        if (_turn > 0 && _turn % 2 == 0 && n == _turn + 1 && _rounds.TryGetValue(_turn / 2, out var finished))
                            finished.Complete = true;
                        _pendingDamage = 0;
                        _unrevealed.Clear();
                        _lastSwing.Clear();
                        CaptureTavern(n);
                        _shipTriggers.Clear(); _pendingStudents.Clear();
                        _turn = n; _attack = false; _soloSetup = _duosSetup = 0;
                    }
                    else if (tag == SoloSetup || tag == Setup)
                    {
                        int previous = tag == SoloSetup ? _soloSetup : _duosSetup;
                        if (tag == SoloSetup) _soloSetup = n; else _duosSetup = n;
                        if (previous == 1 && n == 0 && (!_attack || _duos) && _turn > 0 && _turn % 2 == 0 &&
                            (tag == SoloSetup ? !_duos : _duos)) Freeze(at);
                    }
                    return;
                }
                Entity e = target.StartsWith("[", StringComparison.Ordinal) ? ReadBracket(target) : Find(Number(target));
                if (e != null) {
                    int previousValue=tag is "ATK" or "HEALTH" or "DAMAGE"?e.Get(tag):0;
                    Set(e, tag, value);
                    if (e.Type=="MINION" && Latest is {} frame && frame.Round*2==_turn && _duosSetup==0 && _soloSetup==0 &&
                        _rounds.TryGetValue(frame.Round,out var round)) {
                        if (tag=="NUM_ATTACKS_THIS_TURN" && Number(value)>0 && e.Id==_game?.Get("PROPOSED_ATTACKER"))
                            ConfirmAutomatonGrowth(round, frame, e.Id);
                        if (tag=="ZONE" && value=="PLAY" && frame.Sides.Any(s=>s.Controller==e.Controller) && _liveRow.Add(e))
                            Moment(frame,round,"summon",e.Controller,e.Get("CREATOR"),e.Id,at,e.Card);
                        // PLAY can arrive before the slot, including the last summon of the fight.
                        if (tag=="ZONE_POSITION" && e.Get("ZONE_POSITION") is >=1 and <=7 && _liveRow.Contains(e) &&
                            round.Moments.LastOrDefault() is {Kind:"summon"} enter && enter.Exchange==frame.Exchange &&
                            enter.Target==e.Id && enter.Controller==e.Controller && !enter.Rows.Any(r=>r.Any(v=>v.Id==e.Id)))
                            round.Moments[^1]=enter with {Rows=MomentRows(frame)};
                        if (tag=="ZONE" && value=="GRAVEYARD" && _liveRow.Remove(e)) Moment(frame,round,"death",e.Controller,e.Id,0,at,e.Card);
                        if (tag is "ATK" or "HEALTH" && previousValue>=0)
                            AttributeGain(round,frame,e,tag,e.Get(tag)-previousValue);
                        if (tag=="DAMAGE" && e.Get(tag)>previousValue && _liveRow.Contains(e)) {
                            int index=round.Moments.Count;
                            Moment(frame,round,"damage",e.Controller,0,e.Id,at,e.Card);
                            if(round.Moments.Count>index) {
                                int source=EffectMinion(true,e);
                                round.Moments[index]=round.Moments[index] with {
                                    DamageFrom=source>0?source:-1,HitAmount=e.Get(tag)-previousValue
                                };
                            }
                        }
                    }
                }
                else if (tag is "HERO_ENTITY" or "GemAttack" or "GemHealth" or "SpellAttack" or "SpellHealth" or "ElementalsPlayed" or "4768")
                {
                    if (_namedSeats.TryGetValue(target, out int seat) && seat == 0) return;
                    if (!_namedCounters.TryGetValue(target, out var named)) _namedCounters[target] = named = new Entity();
                    if (seat > 0 && !named.Tags.ContainsKey("HERO_ENTITY"))
                    {
                        var owner = _entities.Values.FirstOrDefault(x => x.Type == "PLAYER" && x.Controller == seat);
                        if (owner?.Get("HERO_ENTITY") is > 0 and var initialHero)
                            named.Tags["HERO_ENTITY"] = initialHero;
                    }
                    if (named.Tags.TryGetValue(tag, out int before) && int.TryParse(value, out int after) && after > before &&
                        tag is "SpellAttack" or "SpellHealth" or "GemAttack" or "GemHealth")
                    {
                        if (_entities.TryGetValue(named.Get("HERO_ENTITY"), out var hero) && hero.Zone == "PLAY" &&
                            hero.Controller > 0 && hero.Controller == hero.Get("PLAYER_ID"))
                            CounterGain = (hero.Controller, tag, after - before);
                        else if (_turn % 2 == 1 && named.Get("HERO_ENTITY") == 0)
                            // Recruit logs can omit HERO_ENTITY. Only accept a direct effect
                            // whose own controller and card family identify this increase.
                            CounterGain = (0, tag, after - before);
                    }
                    Set(named, tag, value);
                }
                return;
            }

            m = Initial.Match(line);
            if (m.Success)
            {
                if (_current != null)
                {
                    Set(_current, Canonical(m.Groups[1].Value), m.Groups[2].Value);
                    if (_revealing != null)
                    {
                        _packetAttack |= m.Groups[1].Value == "ATK";
                        _packetHealth |= m.Groups[1].Value == "HEALTH";
                    }
                    if (_current == _game && m.Groups[1].Value == "TURN") _turn = Number(m.Groups[2].Value);
                }
                return;
            }

            m = Header.Match(line);
            if (m.Success)
            {
                int id = Number(m.Groups["id"].Value);
                if (id > 0) _current = Find(id);
                else _current = ReadBracket(m.Groups["br"].Value);
                if (_shotSources.Count > 0 && line.StartsWith("FULL_ENTITY - Creating", StringComparison.Ordinal)) _creating = _current;
                if (_current != null && _unrevealed.TryGetValue(_current.Id, out var pending) &&
                    m.Groups["card"].Value.Length > 0 && (pending.Hand
                        ? line.StartsWith("SHOW_ENTITY", StringComparison.Ordinal) && _current.Zone == "HAND"
                        : line.StartsWith("CHANGE_ENTITY", StringComparison.Ordinal) && _current.Zone == "PLAY" &&
                          PrintedId(_current.Card) == "BGDUO_125"))
                {
                    _revealing = _current;
                    _packetAttack = _packetHealth = false;
                }
                if (_current != null && m.Groups["card"].Value is { Length: > 0 } card) _current.Card = card;
                return;
            }
            _current = null;
            m = Game.Match(line);
            if (m.Success) { _gameId = Number(m.Groups[1].Value); _current = _game = Find(_gameId); return; }
            m = Player.Match(line);
            if (m.Success)
            {
                int side = Number(m.Groups[2].Value);
                _controllers.Add(side);
                _current = Find(Number(m.Groups[1].Value));
                if (_current != null) { _current.Controller = side; _current.Type = "PLAYER"; }
            }
        }

        private Entity Find(int id)
        {
            if (id <= 0) return null;
            if (!_entities.TryGetValue(id, out var e)) _entities[id] = e = new Entity { Id = id, CreatedTurn = _turn };
            return e;
        }

        private Entity ReadBracket(string text)
        {
            var m = Bracket.Match(text);
            if (!m.Success) return null;
            int id = Number(m.Groups["id"].Value);
            if (id <= 0) return null;
            // The descriptor is a cached pre-state and often repeats across several tag changes.
            // Reapplying it after a ZONE or CONTROLLER update can resurrect departed minions.
            bool known = _entities.TryGetValue(id, out var e);
            e ??= Find(id);
            if (m.Groups["card"].Value is { Length: > 0 } card && e.Card.Length == 0) e.Card = card;
            if (!known)
            {
                e.Zone = m.Groups["zone"].Value;
                e.Controller = Number(m.Groups["side"].Value);
                e.Tags["ZONE_POSITION"] = Number(m.Groups["pos"].Value);
            }
            return e;
        }

        private void Set(Entity e, string tag, string value)
        {
            if (tag == "ZONE")
            {
                if (e.Zone != value && _revealing != e) _unrevealed.Remove(e.Id);
                if (value == "SECRET" && (e.Zone != value || e.SecretOrder == 0))
                {
                    e.SecretOrder = ++_secretOrder;
                    e.SecretTurn = _turn > 0 ? _turn : (_game?.Get("TURN") ?? 0);
                }
                e.Zone = value;
            }
            else if (tag == "CARDTYPE") e.Type = value;
            else if (tag == "CONTROLLER")
            {
                if (e.Controller != Number(value)) _unrevealed.Remove(e.Id);
                e.Controller = Number(value);
            }
            else if (int.TryParse(value, out int n))
            {
                if (tag == "ATTACHED" && e.Get(tag) != n)
                {
                    if (_attached.TryGetValue(e.Get(tag), out var old)) old.Remove(e);
                    if (n > 0)
                    {
                        if (!_attached.TryGetValue(n, out var group)) _attached[n] = group = new();
                        group.Add(e);
                        e.AttachmentOrder = ++_attachmentSequence;
                    }
                }
                // The client clears COPIED_FROM_ENTITY_ID when tearing down combat copies.
                if (tag == "COPIED_FROM_ENTITY_ID" && n > 0 && e.Card is "BG34_Giant_074t" or "BG34_Giant_074t_G")
                    e.OriginalShip = n;
                // CREATOR can precede CARDTYPE, CONTROLLER and ZONE. Resolve the
                // whole entity at the end of this ship's own deathrattle block.
                if (tag == "CREATOR" && n > 0 && _shipTriggers.TryPeek(out var trigger) && n == trigger.Source &&
                    trigger.Created.Count < 64 && !trigger.Created.Contains(e)) trigger.Created.Add(e);
                if (tag == "CANT_ATTACK") e.AttackLockTurn = _turn;
                e.Tags[tag] = n;
                if (n > 0 && tag is "SCRIPT_DATA_NUM_1" or "BACON_EVOLUTION_CARD_ID" &&
                    _pendingStudents.TryPeek(out var student) && student.Entity == e.Id &&
                    e.Card is "BG33_890t" or "BG33_890t_G" && (e.Controller == 0 || e.Controller == student.Seat))
                {
                    var history = _battlecries[student.Seat];
                    var source = history[student.Index];
                    if (source.Script1 is not > 0 || tag == "SCRIPT_DATA_NUM_1")
                        history[student.Index] = source with { Script1 = n };
                }
                if (tag == "BACON_DUO_TEAMMATE_PLAYER_ID" && n > 0) _duos = true;
            }
            // Only a recruiting hand belongs to a stable player; combat controllers are reused.
            if (e.Card == "BG36_305" && e.Zone == "HAND" && e.Controller > 0 && _turn % 2 == 1 &&
                e.Get("SCRIPT_DATA_NUM_2") is > 0 and var step && e.Get("SCRIPT_DATA_NUM_1") == 2L * step &&
                (!_oozeSteps.TryGetValue(e.Controller, out var saved) || saved < step))
                _oozeSteps[e.Controller] = step;
        }

        // Eliminated opponents have a combat hero but no COPIED_FROM_ENTITY_ID on that hero.
        private static bool IsGhost(Entity e) => e.Card is "TB_BaconShop_HERO_KelThuzad" or "TB_BaconShop_HERO_Deathwhisper";

        private IEnumerable<Entity> Attachments(Entity host)
        {
            if (_attached.TryGetValue(host.Id, out var direct))
                foreach (var e in direct) yield return e;
            int original = host.Get("COPIED_FROM_ENTITY_ID");
            if (original != host.Id && _attached.TryGetValue(original, out var prior))
                foreach (var e in prior) yield return e;
        }

        private Entity SavedMinion(Entity host)
        {
            return Attachments(host).Where(e => e.Card.StartsWith("BG37_Giant_825e", StringComparison.Ordinal)
                    && e.Zone is "PLAY" or "SETASIDE")
                .OrderByDescending(e => e.Get("ATTACHED") == host.Id).ThenByDescending(e => e.Id)
                .Select(e => _entities.GetValueOrDefault(e.Get("SCRIPT_DATA_NUM_1")))
                .FirstOrDefault(e => e != null && e != host && e.Type == "MINION" && e.Card.Length > 0 && e.Get("HEALTH") > e.Get("DAMAGE"));
        }

        // A combat copy can reveal only a subset of the original enchantments. Match
        // each repeated application once, keeping the order of the recruiting host.
        private int CreatorRoot(Entity effect)
        {
            int creator = effect.Get("CREATOR");
            if (creator <= 0) creator = effect.Get("DISPLAYED_CREATOR");
            for (int i = 0; i < 8 && creator > 0 && _entities.TryGetValue(creator, out var source); i++)
            {
                int prior = source.Get("COPIED_FROM_ENTITY_ID");
                if (prior <= 0 || prior == creator) break;
                creator = prior;
            }
            return creator;
        }

        private CombatModifier MimicSource(Entity effect)
        {
            int link = effect.Get("TAG_SCRIPT_DATA_ENT_1");
            if (link > 0 && _entities.TryGetValue(link, out var source) && source.Type == "MINION")
            {
                string id = PrintedId(source.Card);
                var card = _cards?.ByExternalId(id);
                if (card is { IsMinion: true } && card.HasKeyword("Deathrattle"))
                {
                    bool gold = source.Card != id || source.Get("PREMIUM") > 0;
                    return new CombatModifier(gold ? id + "_G" : id, gold && card.GoldenId > 0 ? card.GoldenId.Value : card.Id);
                }
            }
            // NUM_2 is the discovery's card DBF id. Older logs may only contain NUM_1.
            int value = effect.Get("SCRIPT_DATA_NUM_2");
            if (value <= 0) value = effect.Get("SCRIPT_DATA_NUM_1");
            var known = value > 0 ? _cards?.All.FirstOrDefault(c => (c.Id == value || c.GoldenId == value)
                && c.IsMinion && c.HasKeyword("Deathrattle")) : null;
            return string.IsNullOrEmpty(known?.ExternalId) ? new CombatModifier(effect.Card, value)
                : new CombatModifier(known.ExternalId + (known.GoldenId == value ? "_G" : ""), value);
        }

        private IEnumerable<Entity> MergeAttachments(Entity host, Entity[] active)
        {
            if (host.Get("COPIED_FROM_ENTITY_ID") <= 0 || active.Length < 2) return active;
            var direct = active.Where(e => e.Get("ATTACHED") == host.Id).ToArray();
            if (direct.Length == 0 || direct.Length == active.Length) return active;
            var merged = new List<Entity>();
            var used = new HashSet<int>();
            foreach (var original in active.Where(e => e.Get("ATTACHED") != host.Id))
            {
                bool repeated = original.Card is "BG37_321e" or "BG31_HERO_801ptce" or "BG31_HERO_801ptde"
                    or "BG31_HERO_801ptee" or "BG22_HERO_001_Buddy_e" or "BG32_172e" or "BG32_172_Ge"
                    or "BG35_341e" or "BG35_341_Ge" or "BG37_900e";
                if (!repeated && direct.Any(e => e.Card == original.Card)) continue;
                int source = CreatorRoot(original);
                var match = direct.FirstOrDefault(e => e.Card == original.Card && !used.Contains(e.Id) &&
                    e.Get("COPIED_FROM_ENTITY_ID") == original.Id);
                if (match == null)
                {
                    // Same card and amount can come from two distinct casters.
                    var candidates = direct.Where(e => e.Card == original.Card && !used.Contains(e.Id) &&
                        e.Get("COPIED_FROM_ENTITY_ID") == 0 && (original.Card == "BG37_321e"
                            ? MimicSource(e) == MimicSource(original)
                            : e.Get("SCRIPT_DATA_NUM_1") == original.Get("SCRIPT_DATA_NUM_1")));
                    if (source > 0) match = candidates.FirstOrDefault(e => CreatorRoot(e) == source);
                    match ??= candidates.FirstOrDefault(e => source <= 0 || CreatorRoot(e) <= 0);
                }
                if (match != null) used.Add(match.Id);
                // Some linked copies have no source ID of their own.
                merged.Add(match == null || (original.Card == "BG37_321e" && MimicSource(match).Card == original.Card &&
                    (MimicSource(original).Card != original.Card || MimicSource(match).Value <= 0))
                    ? original : match);
            }
            merged.AddRange(direct.Where(e => !used.Contains(e.Id)));
            return merged;
        }

        // Only follow explicit links between snapshots of the same unsilenced card.
        // A slot or the nearest matching name is not proof of identity.
        private IEnumerable<Entity> CopySources(Entity host)
        {
            var node = host;
            for (int hop = 0; hop < 8; hop++)
            {
                int link = node.Get("COPIED_FROM_ENTITY_ID");
                if (link <= 0 || link == host.Id || link == node.Id || !_entities.TryGetValue(link, out var prior) ||
                    prior.Card != host.Card || prior.Type != "MINION" || prior.Get("SILENCED") != 0) yield break;
                yield return prior;
                node = prior;
            }
        }

        private CombatModifier WithOrigin(CombatModifier modifier, Entity effect, Entity host)
        {
            int creator = effect.Get("DISPLAYED_CREATOR");
            if (creator <= 0) creator = effect.Get("CREATOR");
            _entities.TryGetValue(creator, out var source);
            return modifier with { Origin = new ModifierOrigin(effect.Id, host.Id, creator, source?.Card, effect.Get("ATTACHED")) };
        }

        private CombatModifier[] CombatModifiers(Entity host, string id, Entity parts)
        {
            if (host.Get("SILENCED") > 0) return null;
            int part = parts.Get("MODULAR_ENTITY_PART_2") > 0 ? parts.Get("MODULAR_ENTITY_PART_1") : 0;
            if (part == 0 && !_attached.ContainsKey(host.Id) && !_attached.ContainsKey(host.Get("COPIED_FROM_ENTITY_ID"))) return null;
            bool Relevant(Entity e) => e.Card.StartsWith("BG36_MidGameEffect_000t", StringComparison.Ordinal) || e.Card is "TB_BaconShop_HP_042e" or "TB_BaconShop_HERO_36_Buddy_e" or "BG20_HERO_282e2" or "BG30_MagicItem_411e" or "BG30_MagicItem_952e" or "BGDUO_HERO_101pe2" or "BG25_HERO_103pe" or "BG20_GEMe2" or "BG37_900e" or "BG22_HERO_001p_t1e" or
                "BG32_172e" or "BG32_172_Ge" or "BG35_341e" or "BG35_341_Ge" || id switch
            {
                "BG22_HERO_001_Buddy" => e.Card is "BG22_HERO_001_Buddy_e" or "BG22_HERO_001_Buddy_e1" or "BG22_HERO_001_Buddy_e2" or "BG22_HERO_001_Buddy_e3" or "BG22_HERO_001_Buddy_e4",
                "BG31_HERO_801pt" => e.Card is "BG31_HERO_801ptce" or "BG31_HERO_801ptde" or "BG31_HERO_801ptee" or "BG31_HERO_801ptie" or "BG31_HERO_801ptje",
                "BG37_321" => e.Card == "BG37_321e",
                _ => false
            };
            var active = Attachments(host).Where(e => e.Zone == "PLAY" && Relevant(e))
                .OrderBy(e => e.AttachmentOrder).ThenBy(e => e.Id).ToArray();
            if (active.Length == 0 && part == 0) return null;
            // A copied enchantment shadows only its own type. Keep repeated casts on the same host.
            var result = new List<CombatModifier>();
            if (part > 0) result.Add(new("BG25_HERO_100pt", part, parts.Get("MODULAR_ENTITY_PART_2")));
            foreach (var e in MergeAttachments(host, active))
            {
                int value = e.Get("SCRIPT_DATA_NUM_1");
                // The invisible BG20_GEMe mirrors this aggregate. Never add them together.
                if (e.Card == "BG20_GEMe2")
                {
                    if (value > 0 && e.Get("SCRIPT_DATA_NUM_2") > 0)
                        result.Add(WithOrigin(new CombatModifier(e.Card, value, e.Get("SCRIPT_DATA_NUM_2")), e, host));
                }
                else if (e.Card is "TB_BaconShop_HP_042e" or "TB_BaconShop_HERO_36_Buddy_e")
                {
                    // Some visible hats carry the entire stack, others have no public amount.
                    // Keep the latter distinguishable for the prediction details.
                    result.Add(WithOrigin(new CombatModifier(e.Card, value > 0 ? value : e.Get("SCRIPT_DATA_NUM_2")), e, host));
                }
                else if (e.Card == "BG32_172e" && e.Get("3528") == 1 && e.Get("SCRIPT_DATA_NUM_2") > 0)
                    result.Add(WithOrigin(new CombatModifier(e.Card, value, e.Get("SCRIPT_DATA_NUM_2")), e, host));
                else if (e.Card == "BG37_321e")
                    result.Add(WithOrigin(MimicSource(e), e, host));
                else result.Add(WithOrigin(new CombatModifier(e.Card, value), e, host));
            }
            return result.Count == 0 ? null : result.ToArray();
        }

        internal static void CheckAttachmentOrigins(CardStore cards)
        {
            var log = new CombatLog();
            void Feed(string line) => log.Read(line, DateTime.UnixEpoch);
            void Add(int id, string card, int host = 0, int creator = 0, int copy = 0)
            {
                Feed($"FULL_ENTITY - Creating ID={id} CardID={card}");
                Feed("tag=ZONE value=PLAY");
                Feed("tag=CARDTYPE value=" + (host == 0 ? "MINION" : "ENCHANTMENT"));
                if (copy > 0) Feed($"tag=COPIED_FROM_ENTITY_ID value={copy}");
                if (host == 0) return;
                Feed($"tag=ATTACHED value={host}");
                Feed($"tag=CREATOR value={creator}");
                Feed("tag=SCRIPT_DATA_NUM_1 value=7");
            }
            Feed("CREATE_GAME");
            Add(10, "BG37_321");
            Add(11, "BG37_321", copy: 10);
            Add(20, "A"); Add(21, "A"); Add(22, "A", copy: 20);
            Add(90, "BG37_321e", 10, 20);
            Add(80, "BG37_321e", 10, 21);
            Add(70, "BG37_321e", 11, 21);
            var host = log._entities[11];
            int[] Ids() => log.CombatModifiers(host, host.Card, host).Select(m => m.Origin.EffectId).ToArray();
            if (!Ids().SequenceEqual(new[] { 90, 70 })) throw new InvalidOperationException("Wrong caster or attachment order");
            Add(60, "BG37_321e", 11, 22);
            if (!Ids().SequenceEqual(new[] { 60, 70 })) throw new InvalidOperationException("Copied caster counted twice");
            Add(50, "BG37_321e", 11, 21);
            if (!Ids().SequenceEqual(new[] { 60, 70, 50 })) throw new InvalidOperationException("Repeated cast lost");
            Feed("TAG_CHANGE Entity=11 tag=SILENCED value=1");
            if (log.CombatModifiers(host, host.Card, host) != null) throw new InvalidOperationException("Silenced host retained effects");
            log = new CombatLog(cards: cards);
            Feed("CREATE_GAME");
            var samples = cards.All.Where(c => c.IsMinion && c.HasKeyword("Deathrattle") && c.GoldenId > 0 &&
                !string.IsNullOrEmpty(c.ExternalId)).Take(2).ToArray();
            Add(10, "BG37_321_G");
            Add(20, samples[0].ExternalId);
            Feed("tag=PREMIUM value=1");
            Add(30, "BG37_321e", 10);
            Feed($"tag=TAG_SCRIPT_DATA_NUM_2 value={samples[1].Id}");
            Feed("tag=TAG_SCRIPT_DATA_ENT_1 value=20");
            Add(31, "BG37_321e", 10);
            Feed($"tag=TAG_SCRIPT_DATA_NUM_2 value={samples[1].Id}");
            host = log._entities[10];
            var resolved = log.CombatModifiers(host, PrintedId(host.Card), host);
            if (!resolved.Select(m => m.Card).SequenceEqual(new[] { samples[0].ExternalId + "_G", samples[1].ExternalId }))
                throw new InvalidOperationException("Wrong copied Deathrattle source or order");
        }

        private void SaveCrew(ShipTrigger trigger)
        {
            if (!_entities.TryGetValue(trigger.Source, out var ship) || ship.Controller <= 0) return;
            var summoned = new List<CombatMinion>();
            var acquired = new List<CombatMinion>();
            foreach (var e in trigger.Created)
            {
                if (e.Controller != ship.Controller || e.Type != "MINION" || e.Get("CREATOR") != ship.Id ||
                    e.Zone is not ("PLAY" or "HAND") || string.IsNullOrEmpty(e.Card) ||
                    _cards?.ByExternalId(e.Card) is not { IsMinion: true } pirate ||
                    !(pirate.IsTribe("Pirate") || pirate.IsEveryTribe)) continue;
                (e.Zone == "PLAY" ? summoned : acquired).Add(PrintedMinion(pirate));
            }
            // Summon and acquisition are separate entities for the same pirate.
            // Only extend a matching prefix, never double-count the two channels.
            static bool Prefix(List<CombatMinion> a, List<CombatMinion> b) => a.Count <= b.Count &&
                a.Select(m => m.Card).SequenceEqual(b.Take(a.Count).Select(m => m.Card));
            var revealed = Prefix(summoned, acquired) ? acquired : summoned;
            if (revealed.Count == 0) return;
            int key = ShipKey(ship);
            if (!_crew.TryGetValue(key, out var prior) || prior.Count < revealed.Count && Prefix(prior, revealed))
                _crew[key] = revealed;
        }

        private static int ShipKey(Entity ship) => ship.Get("COPIED_FROM_ENTITY_ID") is > 0 and var original ? original : ship.OriginalShip > 0 ? ship.OriginalShip : ship.Id;
        private static bool PrintedBattlecry(string id, Card card) => id == "TB_BaconShop_HERO_02_Buddy" ||
            (id != "BG37_035" && card?.HasKeyword("Battlecry") == true);
        private CombatMinion Snapshot(Entity e) => SnapshotChain(e, null);
        private CombatMinion SnapshotChain(Entity e, HashSet<int> path)
        {
            string cardId = PrintedId(e.Card);
            CombatMinion stored = null;
            if (cardId == "BG37_Giant_825" && e.Get("SILENCED") == 0 && (path?.Count ?? 0) < 8)
            {
                path ??= new();
                path.Add(e.Id);
                if (SavedMinion(e) is { } saved && !path.Contains(saved.Id)) stored = SnapshotChain(saved, path);
            }
            var card = _cards?.ByExternalId(cardId);
            bool golden = e.Get("PREMIUM") > 0 || e.Card != cardId;
            // The attendant's trigger light goes out when the copy is spent.
            // EXHAUSTED tracks attacks and is unrelated to the once-per-turn spell.
            int? script1 = e.Tags.TryGetValue("SCRIPT_DATA_NUM_1", out int s1) ? s1 : null;
            if (cardId is "BG28_HERO_800_Buddy" or "BGDUO_115")
            {
                script1 = e.Tags.TryGetValue("TRIGGER_VISUAL", out int ready) && ready is 0 or 1 ? ready : null;
                if (cardId == "BGDUO_115" && !e.Tags.ContainsKey("TRIGGER_VISUAL"))
                    foreach (var source in CopySources(e))
                        if (source.Tags.TryGetValue("TRIGGER_VISUAL", out int known))
                        {
                            if (known is 0 or 1) script1 = known;
                            break;
                        }
            }
            else if (cardId == "BG33_890t" && script1 is not > 0)
            {
                if (e.Get("BACON_EVOLUTION_CARD_ID") is > 0 and var ownSpell) script1 = ownSpell;
                else foreach (var source in CopySources(e))
                {
                    if (source.Get("SCRIPT_DATA_NUM_1") is > 0 and var spell) { script1 = spell; break; }
                    if (source.Get("BACON_EVOLUTION_CARD_ID") is > 0 and var evolution) { script1 = evolution; break; }
                }
            }
            else if (cardId == "BG37_Giant_895" && script1 is not (>= 1 and <= 7))
            {
                foreach (var source in CopySources(e))
                    if (source.Get("SCRIPT_DATA_NUM_1") is >= 1 and <= 7 and var level) { script1 = level; break; }
            }
            // Both component IDs must come from one entity. Never splice different constructs.
            var parts = e;
            if (e.Get("COPIED_FROM_ENTITY_ID") > 0 && e.Get("MODULAR_ENTITY_PART_1") == 0 &&
                e.Get("MODULAR_ENTITY_PART_2") == 0 && e.Get("SILENCED") == 0)
                foreach (var source in CopySources(e))
                    if (source.Get("MODULAR_ENTITY_PART_1") > 0 && source.Get("MODULAR_ENTITY_PART_2") > 0)
                    {
                        parts = source;
                        break;
                    }
            int tier = e.Get("TECH_LEVEL");
            if (tier <= 0 && parts.Get("MODULAR_ENTITY_PART_1") is > 0 and var part && parts.Get("MODULAR_ENTITY_PART_2") > 0)
                tier = CombatNative.ConstructTier(cardId, part);
            if (tier <= 0) tier = card?.Tier ?? 0;
            return new CombatMinion(e.Card, e.Get("ATK"), e.Get("HEALTH") - e.Get("DAMAGE"),
                tier, Keywords(e), golden, stored != null || e.Get("DEATHRATTLE") > 0,
                e.Get("SILENCED") > 0, CombatTribes.FromNames(card?.Tribes),
                IsDeity(cardId, card?.Text), golden ? card?.GoldenAttack : card?.Attack,
                golden ? card?.GoldenHealth : card?.Health, PrintedKeywords(card, golden), card?.HasKeyword("Rally") == true,
                script1,
                e.Tags.TryGetValue(cardId is "TB_BaconShop_HERO_38_Buddy" or "BG34_Giant_300" or "BG26_174" ? "SCRIPT_DATA_NUM_3" : "SCRIPT_DATA_NUM_2", out int s2) ? s2 : null, card?.GoldenAttack, card?.GoldenHealth,
                e.Get("BATTLECRY") > 0 || PrintedBattlecry(cardId, card),
                GrowthStep: cardId == "BG34_320" && e.Tags.TryGetValue("SCRIPT_DATA_NUM_3", out int previous) &&
                    previous >= 0 && s1 > previous ? s1 - previous : null, StoredMinion: stored, Modifiers: CombatModifiers(e, cardId, parts),
                Crew: cardId == "BG34_Giant_074t" && e.Get("SILENCED") == 0 && _crew.TryGetValue(ShipKey(e), out var crew) ? crew.ToArray() : null,
                RewardAttack: cardId is "BG37_037" or "BG34_Giant_320" && e.Tags.TryGetValue("SCRIPT_DATA_NUM_3", out int ra) ? ra : null,
                RewardHealth: cardId is "BG37_037" or "BG34_Giant_320" && e.Tags.TryGetValue("SCRIPT_DATA_NUM_4", out int rh) ? rh : null,
                DragonOnly: DragonOnly(card), Timewarped: card?.Timewarped == true, ManaCost: card?.Cost ?? (e.Tags.TryGetValue("COST", out int cost) && cost >= 0 ? cost : null));
        }

        // Finley and other power swaps use the active power's owner, not the hero skin.
        private int PowerBuddy(IEnumerable<string> effects, int fallbackPower)
        {
            if (_cards == null) return 0;
            var powers = effects.Select(_cards.ByExternalId).Where(c => c?.IsHeroPower == true).ToArray();
            if (powers.Length == 0 && fallbackPower > 0)
                powers = _cards.All.Where(c => c.IsHeroPower && c.Id == fallbackPower).ToArray();
            int result = 0;
            foreach (var power in powers)
            {
                var node = power;
                for (int hop = 0; hop < 8 && node?.ParentId is int parent && !node.IsHero; hop++)
                    node = _cards.All.FirstOrDefault(c => c.Id == parent);
                if (node?.IsHero != true || _cards.CompanionOf(node) is not { IsMinion: true } buddy) continue;
                if (result != 0 && result != buddy.Id) return 0;
                result = buddy.Id;
            }
            return result;
        }

        private (List<CombatMinion> Hand,List<int> Slots,bool Incomplete,bool Ordered) ReadHand(Entity[] held,bool copy)
        {
            // -1: spell, -2: chest with hidden progress, -4..-8: chest with 1..5 turns left. A missing identity or ambiguous position
            // must never let a discard skip over a hidden card to reach a known minion.
            var hand = new List<CombatMinion>();
            var slots = new List<int>();
            bool incomplete = copy;
            // A hidden identity still occupies a slot if the local sequence is contiguous.
            // Never infer capacity for a combat copy or a row with missing positions.
            bool ordered = !copy && held.Length <= 10;
            foreach (var e in held)
            {
                if (e.Get("ZONE_POSITION") != slots.Count + 1) ordered = false;
                if (e.Type.Length == 0 || e.Card.Length == 0)
                {
                    incomplete = true;
                    slots.Add(-9); // Unknown identity, not a spell.
                    continue;
                }
                if (e.Type != "MINION")
                {
                    // Preserve the discard restriction even when only a spell slot is stored.
                    if (_cards?.ByExternalId(e.Card)?.Timewarped == true)
                    {
                        slots.Add(-11);
                        continue;
                    }
                    int turns = e.Get("SCRIPT_DATA_NUM_1");
                    slots.Add(e.Card != "BG36_520t" ? -1 : turns is >= 1 and <= 5 ? -3 - turns : -2);
                    continue;
                }
                var minion = Snapshot(e);
                if (e.Card.Length == 0 || !e.Tags.ContainsKey("ATK") || minion.Health <= 0 || minion.Tier is < 1 or > 7)
                {
                    incomplete = true;
                    slots.Add(-9);
                    continue;
                }
                slots.Add(hand.Count);
                hand.Add(minion);
            }
            return (hand,slots,incomplete,ordered);
        }

        private sealed record Reserve(int Seat, int Teammate, CombatMinion[] Board, int? Free, int Buddy, WaitingHand Waiting);
        private Reserve _reserve;
        private CombatMinion[] _tavern;
        private int _tavernSeat;
        // The controller that runs Bob in recruitment is reused by combat opponents.
        // Capture before TURN swaps the entities, and bind to the actual recruiting seat.
        private void CaptureTavern(int nextTurn)
        {
            _tavern = null; _tavernSeat = 0; _reserve = null;
            if (_turn <= 0 || nextTurn != _turn + 1 || nextTurn % 2 != 0) return;
            var heroes = _entities.Values.Where(e => e.Zone == "PLAY" && e.Type == "HERO").ToArray();
            var bob = heroes.Where(e => e.Card.StartsWith("TB_BaconShopBob", StringComparison.Ordinal) && e.Controller > 0).ToArray();
            if (bob.Length != 1) return;
            var players = heroes.Where(e => e.Controller > 0 && e.Controller != bob[0].Controller &&
                e.Get("PLAYER_ID") == e.Controller && e.Get("BACON_COMBAT_PHASE_HERO") == 0).ToArray();
            if (players.Length != 1) return;
            RecordShopBoard(nextTurn, players[0]);
            if (_duos)
            {
                // The local player can be waiting while their teammate uses this same
                // controller. Freeze the visible recruiting row before either side attacks.
                int seat = players[0].Controller;
                int teammate = _entities.Values.FirstOrDefault(e => e.Type == "PLAYER" && e.Controller == seat)
                    ?.Get("BACON_DUO_TEAMMATE_PLAYER_ID") ?? 0;
                var board = _entities.Values.Where(e => e.Controller == seat && e.Zone == "PLAY" && e.Type == "MINION")
                    .OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
                if (teammate > 0 && teammate != seat && board.Length <= 7 && !board.Where((e, i) =>
                    e.Get("ZONE_POSITION") != i + 1 || e.Card.Length == 0 || e.Get("HEALTH") <= e.Get("DAMAGE") ||
                    !e.Tags.ContainsKey("ATK") || e.Get("ATTACKING") > 0 || e.Get("DEFENDING") > 0).Any())
                {
                    var held = _entities.Values.Where(e => e.Controller == seat && e.Zone == "HAND")
                        .OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
                    var (hand,slots,incomplete,ordered)=ReadHand(held,false);
                    var waiting=ordered?new WaitingHand(hand.ToArray(),slots.ToArray(),incomplete):null;
                    int? free=ordered?10-slots.Count:null;
                    var powers = _entities.Values.Where(e => e.Controller == seat && e.Zone == "PLAY" && e.Type == "HERO_POWER")
                        .Select(e => e.Card).ToArray();
                    _reserve = new(seat, teammate, board.Select(Snapshot).ToArray(), free, PowerBuddy(powers, players[0].Get("HERO_POWER")),waiting);
                }
            }
            var row = _entities.Values.Where(e => e.Controller == bob[0].Controller && e.Zone == "PLAY" &&
                e.Type == "MINION" && e.Get("ZONE_POSITION") > 0).OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
            if (row.Length > 7 || row.Select(e => e.Get("ZONE_POSITION")).Distinct().Count() != row.Length ||
                row.Any(e => e.Card.Length == 0 || e.Get("COPIED_FROM_ENTITY_ID") > 0 || e.Get("HEALTH") <= e.Get("DAMAGE"))) return;
            _tavernSeat = players[0].Controller;
            _tavern = row.Select(Snapshot).ToArray();
        }

        private CombatMinion SleepingGod(int controller, CombatMinion[] board)
        {
            if (_cards == null || board.Any(m => m.Deity)) return null;
            var secrets = _entities.Values.Where(e => e.Controller == controller && e.Zone == "SECRET" &&
                e.Card == "BG_OldGod" && (e.Get("SCRIPT_DATA_NUM_1") is > 0 and <= 4 ||
                    (e.Tags.GetValueOrDefault("SCRIPT_DATA_NUM_1", -1) == 0 && e.Get("QUEST_PROGRESS_TOTAL") is > 0 and <= 4 &&
                     e.Get("QUEST_PROGRESS") >= e.Get("QUEST_PROGRESS_TOTAL") && e.Get("EXHAUSTED") == 0))).Take(2).ToArray();
            if (secrets.Length != 1) return null;
            var e = secrets[0];
            int dbid = e.Get("BACON_EVOLUTION_CARD_ID");
            if (dbid == 0) dbid = e.Get("SCRIPT_DATA_NUM_6");
            string id = dbid switch { 130610 or 134633 => "BGFYM_000", 132510 or 135991 => "BGFYM_009",
                132532 or 134634 => "BGFYM_011", _ => null };
            if (id == null || _cards.ByExternalId(id) is not { } card || !e.Tags.TryGetValue("SCRIPT_DATA_NUM_2", out int atk)
                || e.Get("SCRIPT_DATA_NUM_3") <= 0 || atk < 0) return null;
            bool gold = dbid is 134633 or 135991 or 134634;
            return PrintedMinion(card) with { Attack = atk, Health = e.Get("SCRIPT_DATA_NUM_3"), Golden = gold,
                Deity = true, Script1 = e.Get("SCRIPT_DATA_NUM_1") };
        }

        // These enchantments expose the player's lifetime counter, not a per-card
        // delta. Equal observations are duplicates; conflicting observations are unknown.
        private int?[] GiftHistory(IEnumerable<Entity> hosts)
        {
            int?[] counts = null;
            int conflicts = 0;
            foreach (var host in hosts)
            {
                if (host.Get("SILENCED") > 0 || !_attached.TryGetValue(host.Id, out var attached)) continue;
                foreach (var e in attached)
                {
                    if (e.Zone != "PLAY" || e.Controller != host.Controller || !e.Tags.TryGetValue("SCRIPT_DATA_NUM_2", out int n) || n < 0) continue;
                    int index = e.Card switch
                    {
                        DarkGiftRules.Prefix + "28e" or DarkGiftRules.Prefix + "28te" => 0,
                        DarkGiftRules.Prefix + "29e" or DarkGiftRules.Prefix + "29te" => 1,
                        DarkGiftRules.Prefix + "30e" or DarkGiftRules.Prefix + "30te" => 2,
                        DarkGiftRules.Prefix + "88e" => 3,
                        _ => -1
                    };
                    if (index < 0 || (conflicts & (1 << index)) != 0) continue;
                    counts ??= new int?[4];
                    if (counts[index] is int prior && prior != n) { conflicts |= 1 << index; counts[index] = null; }
                    else counts[index] = n;
                }
            }
            return counts;
        }

        private Dictionary<int,int> _shotSources = new();
        private Entity _creating;

        internal static void CheckLiveReveals(CardStore cards)
        {
            var log = new CombatLog(cards: cards);
            void Feed(string line) => log.Read(line, DateTime.UnixEpoch);
            void Add(int id, int owner, string type, string card, string zone, int position)
            {
                Feed($"FULL_ENTITY - Creating ID={id} CardID={card}");
                Feed($"tag=CONTROLLER value={owner}");
                Feed($"tag=CARDTYPE value={type}");
                Feed($"tag=ZONE value={zone}");
                Feed($"tag=ZONE_POSITION value={position}");
            }
            Feed("CREATE_GAME");
            Feed("GameEntity EntityID=1");
            Feed("tag=TURN value=2");
            foreach (int p in new[] { 1, 2 })
            {
                Feed($"Player EntityID={p+1} PlayerID={p}");
                Feed($"tag=BACON_DUO_TEAMMATE_PLAYER_ID value={p+2}");
                Add(10+p,p,"HERO","hero","PLAY",0);
                Feed($"tag=PLAYER_ID value={p}");
                Feed("tag=HEALTH value=30");
            }
            Add(21,1,"MINION","BGDUO_125","PLAY",1);
            Feed("tag=ATK value=1"); Feed("tag=HEALTH value=2");
            Add(22,2,"MINION","BG28_300","PLAY",1);
            Feed("tag=ATK value=3"); Feed("tag=HEALTH value=6");
            Add(31,2,"MINION","","HAND",1);
            Add(32,2,"MINION","","HAND",2);
            Feed("TAG_CHANGE Entity=GameEntity tag=BACON_COMBAT_SETUP value=1");
            Feed("TAG_CHANGE Entity=GameEntity tag=BACON_COMBAT_SETUP value=0");
            CombatOpening Current() => log.ForDisplay(1,new Dictionary<int,int>());
            var blind = Current() ?? throw new InvalidOperationException("Missing test opening");
            void Reveal(string kind, int id)
            {
                Feed($"{kind}_ENTITY - Updating Entity={id} CardID=BG28_300");
                Feed("tag=TECH_LEVEL value=1"); Feed("tag=ATK value=8"); Feed("tag=HEALTH value=9");
                Feed("BLOCK_END");
            }
            Reveal("CHANGE",21);
            Feed("TAG_CHANGE Entity=22 tag=DAMAGE value=4");
            Reveal("SHOW",32);
            Reveal("SHOW",32);
            Add(33,2,"MINION","","HAND",3);
            Reveal("SHOW",33);
            var frame = Current();
            var enemy = frame.Sides.Single(s => s.Controller == 2);
            if (frame.Revision != 2 || frame.Original != blind || blind.Sides.Any(s => s.Hand.Count != 0) ||
                blind.Sides.Single(s => s.Controller == 1).Minions[0].StoredMinion != null ||
                frame.Sides.Single(s => s.Controller == 1).Minions[0].StoredMinion?.Attack != 8 ||
                enemy.Minions[0].Health != 6 || enemy.Hand.Count != 1 || !enemy.HandIncomplete ||
                !enemy.HandSlots.SequenceEqual(new[] {-9,0}) || !ReferenceEquals(log._rounds[1].Exchanges[0], blind))
                throw new InvalidOperationException("Live revision changed the opening or another slot");
            Feed("TAG_CHANGE Entity=GameEntity tag=TURN value=3");
            Reveal("SHOW",31);
            if (Current() != frame) throw new InvalidOperationException("Late reveal crossed a round boundary");
        }

        private void RevealOpeningCard(Entity e)
        {
            if (!_unrevealed.Remove(e.Id, out var watch) || Latest == null || _turn != Latest.Round * 2 ||
                _duosSetup != 0 || _soloSetup != 0 || watch.Owner != e.Controller || e.Type != "MINION" ||
                !_packetAttack || !_packetHealth || e.Get("DAMAGE") != 0 || e.Get("HEALTH") <= 0 ||
                e.Zone != (watch.Hand ? "HAND" : "PLAY")) return;
            var frame = _exchanges[^1];
            var side = frame.Sides.Single(s => s.Controller == watch.Owner);
            var revealed = Snapshot(e);
            if (revealed.Tier is < 1 or > 7) return;
            if (watch.Hand)
            {
                var slots = (int[])side.HandSlots.Clone();
                if (slots.Length > 0)
                {
                    if (watch.Index >= slots.Length || slots[watch.Index] != -9) return;
                    slots[watch.Index] = side.Hand.Count;
                }
                side = side with { Hand = side.Hand.Append(revealed).ToArray(), HandSlots = slots,
                    HandIncomplete = slots.Length == 0 || slots.Contains(-9) };
            }
            else
            {
                if (PrintedId(e.Card) == "BGDUO_125") return;
                var row = side.Minions.ToArray();
                // Keep Sandy in the opening: resolve its observed body at its own
                // start-of-combat step, never as an extra start-of-combat trigger.
                row[watch.Index] = row[watch.Index] with { StoredMinion = revealed };
                side = side with { Minions = row };
            }
            _exchanges[^1] = frame with { Revision = frame.Revision + 1, Original = Latest,
                Sides = frame.Sides.Select(s => s.Controller == watch.Owner ? side : s).ToArray() };
        }

        // Only trust the initial summon packet. Later tags include combat buffs and damage.
        private void RevealShot(Entity e)
        {
            if (Latest == null || _turn != Latest.Round * 2 || e.Type != "MINION" || e.Zone != "PLAY" ||
                e.Card.Length == 0 || !e.Tags.ContainsKey("ATK") || e.Get("HEALTH") <= e.Get("DAMAGE") ||
                !_shotSources.TryGetValue(e.Get("CREATOR"), out int controller) || controller != e.Controller) return;
            var frame = _exchanges[^1];
            var missile = Snapshot(e);
            if (missile.Tier is < 1 or > 7) return;
            _shotSources.Remove(e.Get("CREATOR"));
            var sides = frame.Sides.Select(s => s.Controller != controller ? s : s with {
                LoadedShot = missile with { Keywords = missile.Keywords & ~CombatKeyword.CantAttack },
                BattlecryHistory = s.BattlecryHistory ?? (s.Seat == controller && IsShudderling(missile.Card) &&
                    _battlecries.TryGetValue(controller, out var played) ? played.ToArray() : null)
            }).ToArray();
            _exchanges[^1] = frame with { Sides = sides, Revision = frame.Revision + 1, Original = Latest };
            // Keep live hand/transform observations out of the replay's opening.
            if (_rounds.TryGetValue(frame.Round,out var r) && r.Exchanges.Count==frame.Exchange)
            {
                var replay = r.Exchanges[^1];
                var observed = sides.Single(s => s.Controller == controller);
                r.Exchanges[^1] = replay with { Sides = replay.Sides.Select(s => s.Controller != controller ? s :
                    s with { LoadedShot = observed.LoadedShot, BattlecryHistory = observed.BattlecryHistory }).ToArray() };
            }
        }

        private void Freeze(DateTime at)
        {
            var sides = new List<CombatSide>(2);
            var sources = new Dictionary<int,int>();
            var frozen = new List<Entity>();
            var watch = new Dictionary<int,(int Owner,int Index,bool Hand)>();
            var previous = Latest?.Round == _turn / 2 ? Latest : null;
            foreach (int controller in _controllers)
            {
                var active = _entities.Values.Where(e => e.Controller == controller && e.Zone == "PLAY").ToArray();
                var heroes = active.Where(e => e.Type == "HERO" && e.Get("PLAYER_ID") > 0 && e.Get("HEALTH") > 0).ToArray();
                var copies = heroes.Where(e => e.CreatedTurn == _turn && e.Get("BACON_COMBAT_PHASE_HERO") > 0 &&
                    (e.Get("COPIED_FROM_ENTITY_ID") > 0 || IsGhost(e))).ToArray();
                var candidates = copies.Length > 0 ? copies : heroes.Where(e =>
                    e.Get("PLAYER_ID") == controller && e.Get("BACON_COMBAT_PHASE_HERO") == 0).ToArray();
                if (candidates.Length != 1) continue;
                var hero = candidates[0];
                bool copy = copies.Length == 1;
                var prior = previous?.Sides.FirstOrDefault(s => s.Controller == controller);
                bool continuing = prior?.Seat == hero.Get("PLAYER_ID");
                var cards = active.Where(e => e.Type == "MINION" && (!copy || continuing ||
                    (e.CreatedTurn == _turn && e.Get("COPIED_FROM_ENTITY_ID") > 0)))
                    .OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
                // Presence of the combat hero and the ordered active game zones establishes a
                // real empty board; unresolved cards or missing slots are missing data instead.
                if (cards.Length > 7 || cards.Where((e, i) => e.Card.Length == 0 || e.Get("ZONE_POSITION") != i + 1 ||
                    e.Get("HEALTH") <= e.Get("DAMAGE") || e.Get("ATTACKING") > 0 || e.Get("DEFENDING") > 0).Any()) continue;
                int health = hero.Get("HEALTH") - hero.Get("DAMAGE") + hero.Get("ARMOR");
                int tier = hero.Get("PLAYER_TECH_LEVEL");
                if (tier == 0)
                    tier = _entities.Values.FirstOrDefault(e => e.Type == "PLAYER" && e.Controller == controller)?.Get("PLAYER_TECH_LEVEL") ?? 0;
                var minions = cards.Select(Snapshot).ToArray();
                // The recruitment lock on the local board can survive the setup
                // marker. A whole row locked before combat still attacks normally.
                if (!copy && cards.Length > 0 && cards.All(e => e.Get("CANT_ATTACK") > 0 && e.AttackLockTurn < _turn))
                    for (int i = 0; i < cards.Length; i++)
                    {
                        string id = cards[i].Card;
                        var printed = _cards?.ByExternalId(PrintedId(id));
                        if (printed == null || printed.PlainText?.Contains("无法攻击") == true || printed.PlainText?.Contains("不能攻击") == true) continue;
                        minions[i] = minions[i] with { Keywords = minions[i].Keywords & ~CombatKeyword.CantAttack };
                    }
                var held = _entities.Values.Where(e => e.Controller == controller && e.Zone == "HAND")
                    .OrderBy(e => e.Get("ZONE_POSITION")).ToArray();
                var (hand,slots,incomplete,ordered)=ReadHand(held,copy);
                for (int i = 0; i < held.Length; i++)
                    if (slots[i] == -9 && (!copy || held[i].CreatedTurn == _turn))
                        watch[held[i].Id] = (controller, i, true);
                if (_duos && !continuing)
                    for (int i = 0; i < cards.Length; i++)
                        if (!minions[i].Silenced && PrintedId(cards[i].Card) == "BGDUO_125")
                            watch[cards[i].Id] = (controller, i, false);
                // Only the current seat's visible pre-combat objectives. A duos survivor
                // can retain its SECRET entities until the entire round has ended.
                var objectives = _entities.Values.Where(e => !continuing && e.Zone == "SECRET" &&
                    e.Controller == controller && e.SecretOrder > 0 &&
                    (e.SecretTurn == _turn || (e.SecretTurn == _turn - 1 && hero.Get("PLAYER_ID") == controller)) &&
                    e.Card is "BG28_573" or "BG34_889" or "BG31_889")
                    .OrderBy(e => e.SecretOrder).Select(e => e.Card);
                // A visible secret can outlive its recruitment turn or the first duos exchange.
                // A reused opponent controller must not inherit a previous seat's hidden cards.
                var traps = _entities.Values.Where(e => e.Zone == "SECRET" && e.Controller == controller &&
                    e.Card.StartsWith("TB_Bacon_Secrets_", StringComparison.Ordinal) &&
                    (!copy || e.SecretTurn == _turn) && e.SecretOrder > 0).OrderBy(e => e.SecretOrder).Select(e => e.Card);
                // Rage is an activated power; owning it alone does not summon a minion.
                var effects = active.Where(e => e.Card != "TB_BaconShop_HP_103" || e.Get("BACON_HERO_POWER_ACTIVATED") > 0)
                    .Where(e => e.Type is "HERO_POWER" or "BATTLEGROUND_TRINKET" or "BATTLEGROUND_OBJECTIVE" ||
                    e.Get("BACON_TRINKET") > 0 || e.Get("SECRET") > 0 || e.Get("QUEST") > 0 ||
                    e.Card is "BG24_Reward_109" or "BG24_Reward_111").Select(e => e.Card)
                    .GroupBy(id => id).SelectMany(g => g.Take(g.Key is "BG36_MagicItem_363" or "BG36_MagicItem_801" or "BG36_MagicItem_830" ? 4 : 1))
                    .Concat(objectives).Concat(traps).ToArray();
                var player = _entities.FirstOrDefault(pair => pair.Value.Controller == controller && pair.Value.Type == "PLAYER");
                var named = _namedCounters.Values.Where(entry =>
                    _entities.TryGetValue(entry.Get("HERO_ENTITY"), out var linked) && ReferenceEquals(hero, linked)).Take(2).ToArray();
                int? Counter(string tag)
                {
                    if (named.Length == 1 && named[0].Tags.TryGetValue(tag, out int current)) return current;
                    return !copy && player.Value != null && player.Value.Tags.TryGetValue(tag, out int n) ? n : null;
                }
                // Combat controllers rotate. Only the current exchange's copied player
                // enchantments can describe an opponent, never the controller's own history.
                int? PlayerHistory(string card)
                {
                    if (player.Key == 0 || !_attached.TryGetValue(player.Key, out var attached)) return null;
                    int? result = null;
                    foreach (var e in attached)
                    {
                        if (e.Card != card || e.Zone != "PLAY" || e.Controller != controller ||
                            (copy && (e.CreatedTurn != _turn || e.Get("COPIED_FROM_ENTITY_ID") <= 0)) ||
                            (!copy && e.Get("COPIED_FROM_ENTITY_ID") > 0) ||
                            !e.Tags.TryGetValue("SCRIPT_DATA_NUM_1", out int n) || n < 0) continue;
                        if (result.HasValue && result != n) return null;
                        result = n;
                    }
                    return result;
                }
                // Only player enchantments describe future rolls. The current offers already
                // contain the corresponding per-minion enchantments in their displayed stats.
                int[] ShopCounters(string card, int size, string other = null)
                {
                    if (player.Key == 0 || !_attached.TryGetValue(player.Key, out var attached)) return null;
                    int[] total = null;
                    foreach (var e in attached)
                    {
                        if ((e.Card != card && e.Card != other) || e.Zone != "PLAY" || e.Controller != controller ||
                            (copy && (e.CreatedTurn != _turn || e.Get("COPIED_FROM_ENTITY_ID") <= 0)) ||
                            (!copy && e.Get("COPIED_FROM_ENTITY_ID") > 0)) continue;
                        total ??= new int[size];
                        for (int i = 0; i < size; i++)
                            total[i] = (int)Math.Min(int.MaxValue, (long)total[i] + Math.Max(0, e.Get(i switch {
                                0 => "SCRIPT_DATA_NUM_1", 1 => "SCRIPT_DATA_NUM_2", _ => "SCRIPT_DATA_NUM_3" })));
                    }
                    return total;
                }
                int undead = ShopCounters("BG25_011pe", 1)?[0] ?? 0;
                int? automatons = PlayerHistory("BG_TTN_401pe");
                // Wax Warband: script 1 is the remaining gold, script 3 is the current +X/+X.
                int? waxBonus = null;
                if (!continuing && effects.Contains("TB_BaconShop_HP_037a"))
                {
                    var powers = active.Where(e => e.Type == "HERO_POWER" && e.Card == "TB_BaconShop_HP_037a").Take(2).ToArray();
                    if (powers.Length == 1 && powers[0].Get("SCRIPT_DATA_NUM_3") is > 0 and var bonus) waxBonus = bonus;
                }
                int? fangAttack = null, fangHealth = null;
                if (effects.Contains("BG35_MagicItem_701"))
                {
                    var anklets = active.Where(e => e.Card == "BG35_MagicItem_701").Take(2).ToArray();
                    if (anklets.Length == 1 && anklets[0].Get("SCRIPT_DATA_NUM_1") is > 0 and var a &&
                        anklets[0].Get("SCRIPT_DATA_NUM_2") is > 0 and var h)
                        (fangAttack, fangHealth) = (a, h);
                }
                var tentacles = active.Where(e => e.Type == "HERO_POWER" && e.Card == "BG23_HERO_201p").Take(2).ToArray();
                int? tentacle = null;
                if (!continuing && tentacles.Length == 1 && tentacles[0].Get("TRIGGER_VISUAL") > 0 &&
                    tentacles[0].Get("SCRIPT_DATA_NUM_1") is > 0 and var size) tentacle = size;
                var cannons = active.Where(e => e.Type == "HERO_POWER" && e.Card is "BG22_HERO_000p" or "BG22_HERO_000p_Alt")
                    .Where(e => e.Get("BACON_HERO_POWER_ACTIVATED") > 0 && e.Get("TRIGGER_VISUAL") > 0).Take(2).ToArray();
                CombatMinion shot = null;
                if (cannons.Length == 1 && _entities.TryGetValue(cannons[0].Get("TAG_SCRIPT_DATA_ENT_1"), out var loaded) &&
                    loaded.Type == "MINION" && loaded.Card.Length > 0 && loaded.Get("HEALTH") > loaded.Get("DAMAGE") && loaded.Tags.ContainsKey("ATK"))
                {
                    var missile = Snapshot(loaded);
                    shot = missile with { Keywords = missile.Keywords & ~CombatKeyword.CantAttack };
                }
                if (!continuing && cannons.Length == 1 && shot == null) sources[cannons[0].Id] = controller;
                // A copied hand can reveal a chest without revealing the other slots.
                var boxes = held.Where(e => e.Card == "BG36_520t" && e.Get("ZONE_POSITION") is >= 1 and <= 10 &&
                    (!copy || e.CreatedTurn == _turn)).Take(2).ToArray();
                var box = boxes.Length == 1 && boxes[0].Get("SCRIPT_DATA_NUM_1") is >= 1 and <= 5 ? boxes[0] : null;
                var counters = new CombatCounters(Counter("GemAttack"), Counter("GemHealth"), Counter("SpellAttack"), Counter("SpellHealth"), undead, automatons, waxBonus, fangAttack, fangHealth, Counter("ElementalsPlayed"),
                    !copy && hero.Get("PLAYER_ID") == controller && _oozeSteps.TryGetValue(controller, out var ooze) ? ooze : null,
                    DiscardCount: Counter("4768"), KnightsLost: PlayerHistory("BG25_008pe"), Armor: Math.Max(0, hero.Get("ARMOR")),
                    ScribesLost: PlayerHistory("BGDUO31_208pe"), Fodder: ShopCounters("BG35_150pe", 3),
                    ChestEntity: box?.Id ?? 0, ChestRemaining: ordered && !incomplete ? 0 : box?.Get("SCRIPT_DATA_NUM_1") ?? 0,
                    BeastBuff: ShopCounters("BG34_Giant_362pe", 2), ShotReady: cannons.Length == 1, Tentacle: tentacle,
                    ShopBuff: ShopCounters("BG_ShopBuff", 2), ElementalShopBuff: ShopCounters("BG_ShopBuff_Elemental", 2, "BG30_MagicItem_544pe"));
                // A controller can rotate to its partner during the same duos round.
                // Use the first opening, never the survivors of the previous exchange.
                var partnerSide = _duos && previous != null && !continuing && hero.Get("PLAYER_ID") > 0
                    ? _exchanges.SelectMany(f => f.Sides).FirstOrDefault(s => s.Controller == controller &&
                        s.Seat > 0 && s.Seat != hero.Get("PLAYER_ID") && !s.Continuing) : null;
                // A surviving first seat keeps its own reserve through the opposing swap.
                var reserve = _duos && (previous == null || (continuing && !prior.ReserveUsed)) && _reserve?.Seat == controller &&
                    _reserve.Teammate == hero.Get("PLAYER_ID") ? _reserve : null;
                var partner = reserve?.Board ?? partnerSide?.Minions ?? (continuing ? prior.Partner : null);
                bool reserveUsed = prior != null && (prior.ReserveUsed || !continuing);
                // Use entity identity, not the previous slot: deaths can shift the surviving row.
                int prefix = continuing && _lastSwing.TryGetValue(controller, out int last)
                    ? Array.FindIndex(cards, e => e.Id == last) + 1 : 0;
                counters = counters with { AttackedPrefix = prefix, ReserveUsed = reserveUsed, PartnerPending = reserve != null, PartnerFreeSlots = reserve?.Free,
                    GiftHistory = GiftHistory(cards.Concat(held.Where(e => e.Type == "MINION" && !copy))) };
                var tavern = !continuing && controller == _tavernSeat && hero.Get("PLAYER_ID") == _tavernSeat ? _tavern : null;
                var history = hero.Get("PLAYER_ID") == controller && _battlecries.TryGetValue(controller, out var played)
                    && IncludeStored(minions.Concat(hand).Concat(tavern ?? Array.Empty<CombatMinion>())
                        .Concat(partner ?? Array.Empty<CombatMinion>()).Append(shot)).Any(m => IsShudderling(m.Card))
                    ? played.ToArray() : null;
                frozen.AddRange(cards);
                sides.Add(new CombatSide(controller, hero.Get("PLAYER_ID"), copy,
                    health, tier, minions, effects, hero.Get("HERO_POWER"), hand.ToArray(), incomplete || !ordered, counters, ordered ? slots.ToArray() : Array.Empty<int>(),
                    Continuing: continuing, ReserveUsed: reserveUsed, Ghost: IsGhost(hero), Partner: partner, Waiting: reserve?.Waiting, BattlecryHistory: history, SleepingGod: SleepingGod(controller, minions),
                    LoadedShot: shot, BuddyId: PowerBuddy(effects, hero.Get("HERO_POWER")), PartnerBuddyId: reserve?.Buddy ?? partnerSide?.BuddyId ?? (continuing ? prior.PartnerBuddyId : 0),
                    Tavern: tavern, HeroCard: hero.Card));
            }
            if (sides.Count != 2 || sides[0].Seat == sides[1].Seat) return;
            if (!_duos && sides.Count(x => x.Copy) != 1) return;
            if (previous != null && (!_duos || sides.All(s => s.Continuing) || previous.Exchange >= 3)) return;
            if (previous != null && sides.Any(s => !s.Continuing && _exchanges.Any(f => f.Sides.Any(old => old.Controller == s.Controller && old.Seat == s.Seat)))) return;
            int? cap = _game.Tags.TryGetValue("BACON_COMBAT_DAMAGE_CAP_ENABLED", out int enabled)
                ? enabled == 0 ? 0 : _game.Get("BACON_COMBAT_DAMAGE_CAP") is > 0 and var n ? n : null : null;
            var linkedPlayers = _entities.Values.Where(e => e.Type == "PLAYER" && e.Get("BACON_DUO_TEAMMATE_PLAYER_ID") > 0)
                .Select(e => e.Controller).Distinct().Take(2).ToArray();
            var frame = new CombatOpening(_match, _turn / 2, at, _duos, cap, _game.Get("BACON_GLOBAL_ANOMALY_DBID"), sides.ToArray(),
                linkedPlayers.Length == 1 ? linkedPlayers[0] : 0, (previous?.Exchange ?? 0) + 1);
            if (previous == null) _exchanges.Clear();
            _shotSources = sources;
            _unrevealed.Clear();
            foreach (var entry in watch) _unrevealed.Add(entry.Key, entry.Value);
            if (previous != null) previous.Audit.ObserveRelay(previous, frame);
            RecordOpening(frame,frozen);
            _exchanges.Add(frame);
            Latest = frame;
            _captured?.Invoke(frame);
        }

        // Client text can have one or more opening bold tags; never classify a
        // minion just because its effect mentions another deity later in the text.
        private static bool IsDeity(string id, string text) =>
            id is "BGFYM_000" or "BGFYM_009" or "BGFYM_011" ||
            (text != null && text.Contains("神明", StringComparison.Ordinal) &&
             Regex.IsMatch(text, @"^\s*(?:<b>)*神明(?:</b>)*[（(]"));

        internal static IEnumerable<CombatMinion> IncludeStored(IEnumerable<CombatMinion> source)
        {
            foreach (var root in source)
                for (var m = root; m != null; m = m.Silenced ? null : m.StoredMinion)
                {
                    yield return m;
                    if (!m.Silenced && m.Crew != null) foreach (var pirate in m.Crew) yield return pirate;
                }
        }

        // Previous printings of Echoing Roar's battlecry targeted only dragons.
        private static bool DragonOnly(Card card) => card?.ExternalId == "BG31_300" &&
            card.Text?.Contains("友方的龙", StringComparison.Ordinal) == true;

        internal static CombatMinion PrintedMinion(Card card)
        {
            var flags = PrintedKeywords(card, false) ?? CombatKeyword.None;
            return new CombatMinion(card.ExternalId, card.Attack ?? 0, card.Health ?? 1, card.Tier ?? 1,
                flags, false, card.HasKeyword("Deathrattle"), false, CombatTribes.FromNames(card.Tribes),
                IsDeity(card.ExternalId, card.Text), card.Attack, card.Health, flags, card.HasKeyword("Rally"), GoldenAttack: card.GoldenAttack, GoldenHealth: card.GoldenHealth,
                Battlecry: PrintedBattlecry(card.ExternalId, card), Magnetic: card.HasKeyword("Magnetic"), ManaCost: card.Cost, DragonOnly: DragonOnly(card), Timewarped: card.Timewarped);
        }

        // The client card table can omit Resilient from its keyword list. Only parse
        // the printed keyword prefix, never text granting resilience to another card.
        private static readonly Regex PrintedResilient = new(@"^(?:(?:</?b>|[，。、,;；\s])|磁力|嘲讽|圣盾|风怒|复生|潜行|烈毒|剧毒)*坚韧(?=</b>|[，。、,;；\s]|$)", RegexOptions.Compiled);
        private static CombatKeyword? PrintedKeywords(Card card, bool golden)
        {
            if (card?.Keywords == null) return null;
            CombatKeyword result = CombatKeyword.None;
            foreach (var tag in card.Keywords)
                result |= tag switch
                {
                    "Taunt" => CombatKeyword.Taunt, "Divine Shield" => CombatKeyword.Shield,
                    "Windfury" => CombatKeyword.Windfury, "Reborn" => CombatKeyword.Reborn,
                    "Venomous" => CombatKeyword.Venomous, "Poisonous" => CombatKeyword.Poisonous,
                    "Stealth" => CombatKeyword.Stealth, "Resilient" => CombatKeyword.Resilient,
                    _ => CombatKeyword.None
                };
            var text = golden ? card.GoldenText ?? card.Text : card.Text;
            if (text != null && text.Contains("坚韧", StringComparison.Ordinal) && PrintedResilient.IsMatch(text)) result |= CombatKeyword.Resilient;
            return result;
        }

        private static CombatKeyword Keywords(Entity e)
        {
            var value = CombatKeyword.None;
            foreach (var (name, flag) in KeywordTags)
                if (e.Get(name) > 0) value |= flag;
            return value;
        }
        private static readonly (string, CombatKeyword)[] KeywordTags =
        {
            ("TAUNT", CombatKeyword.Taunt), ("DIVINE_SHIELD", CombatKeyword.Shield), ("WINDFURY", CombatKeyword.Windfury),
            ("MEGA_WINDFURY", CombatKeyword.MegaWindfury), ("REBORN", CombatKeyword.Reborn), ("VENOMOUS", CombatKeyword.Venomous),
            ("POISONOUS", CombatKeyword.Poisonous), ("STEALTH", CombatKeyword.Stealth), ("IMMUNE", CombatKeyword.Immune),
            ("KEYWORD_RESILIENT", CombatKeyword.Resilient), ("CANT_ATTACK", CombatKeyword.CantAttack)
        };
        private static int Number(string text) => int.TryParse(text, out int n) ? n : 0;
        private static string Canonical(string tag) => tag switch
        {
            "2878" or "BACON_ELEMENTAL_PLAY_COUNTER" => "ElementalsPlayed",
            "1844" or "BACON_BLOODGEMBUFFATKVALUE" or "BACON_BLOODGEMBUFF_ATK_VALUE" or "BACON_BLOODGEMBUFF_ATTACK_VALUE" => "GemAttack",
            "2827" or "BACON_BLOODGEMBUFFHEALTHVALUE" or "BACON_BLOODGEMBUFF_HEALTH_VALUE" => "GemHealth",
            "3989" or "TAVERN_SPELL_ATTACK_INCREASE" or "TAVERN_SPELL_ATK_INCREASE" => "SpellAttack",
            "3990" or "TAVERN_SPELL_HEALTH_INCREASE" => "SpellHealth",
            "2921" or "TAG_SCRIPT_DATA_NUM_6" => "SCRIPT_DATA_NUM_6",
            "2919" or "TAG_SCRIPT_DATA_NUM_4" => "SCRIPT_DATA_NUM_4",
            "2889" or "TAG_SCRIPT_DATA_NUM_3" => "SCRIPT_DATA_NUM_3",
            "3" or "TAG_SCRIPT_DATA_NUM_2" => "SCRIPT_DATA_NUM_2",
            "2" or "TAG_SCRIPT_DATA_NUM_1" => "SCRIPT_DATA_NUM_1", "40" => "ATTACHED",
            "313" => "CREATOR", "385" => "DISPLAYED_CREATOR",
            "2022" or "BACON_SHOP_SETUP" or "BATTLEGROUNDS_SETUP" => SoloSetup, "3533" => Setup,
            "4983" or "RESILIENT" => "KEYWORD_RESILIENT", "3048" => "BACON_COMBAT_PHASE_HERO",
            "2089" => "BACON_COMBAT_DAMAGE_CAP", "3403" => "BACON_COMBAT_DAMAGE_CAP_ENABLED",
            "1565" => "COPIED_FROM_ENTITY_ID", "1440" => "TECH_LEVEL", "2897" => "BACON_GLOBAL_ANOMALY_DBID",
            _ => tag
        };
    }
}
