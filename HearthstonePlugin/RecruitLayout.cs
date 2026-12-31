using System;
using HarmonyLib;
using UnityEngine;

namespace LuguanWang.BepInEx
{
    // Capture the native drop before its local zone change. Keep card positions
    // consistent with that drop before ZonePlay sorts and queues any movement.
    internal sealed class RecruitLayout : IDisposable
    {
        private static RecruitLayout _instance;
        private readonly Harmony _patches = new Harmony("com.luguanwang.client.recruit-layout");
        private readonly Action<string> _log;
        private readonly Func<float, bool> _canRun;
        private readonly int[] _expected = new int[7];
        private readonly Card[] _bySlot = new Card[7];
        private ZonePlay _zone;
        private GameState _game;
        private Card _played;
        private int _turn, _count;
        private float _expires;
        private bool _disabled;

        internal RecruitLayout(Action<string> log, Func<float, bool> canRun)
        {
            _log = log;
            _canRun = canRun;
        }

        internal bool Install()
        {
            try
            {
                var drop = AccessTools.DeclaredMethod(typeof(ZoneMgr), nameof(ZoneMgr.AddPredictedLocalZoneChange),
                    new[] { typeof(Card), typeof(Zone), typeof(int), typeof(int) });
                var layout = AccessTools.DeclaredMethod(typeof(ZonePlay), nameof(ZonePlay.UpdateLayout), Type.EmptyTypes);
                if (drop == null || layout == null) throw new MissingMethodException("Native drop or board layout method unavailable");
                _instance = this;
                _patches.Patch(drop, prefix: new HarmonyMethod(typeof(RecruitLayout), nameof(BeforeDrop)),
                    postfix: new HarmonyMethod(typeof(RecruitLayout), nameof(AfterDrop)));
                _patches.Patch(layout, prefix: new HarmonyMethod(typeof(RecruitLayout), nameof(BeforeLayout)));
                return true;
            }
            catch (Exception ex)
            {
                Disable(ex);
                Dispose();
                return false;
            }
        }

        internal void Reset()
        {
            _zone = null;
            _game = null;
            _played = null;
            _count = 0;
            Array.Clear(_bySlot, 0, _bySlot.Length);
        }

        public void Dispose()
        {
            Reset();
            if (_instance == this) _instance = null;
            try { _patches.UnpatchSelf(); }
            catch (Exception ex) { _log("Recruit layout: unpatch failed: " + ex.GetBaseException().Message); }
        }

        private void Disable(Exception ex)
        {
            Reset();
            _disabled = true;
            _log("Recruit layout disabled: " + ex.GetBaseException().Message);
        }

        private static void BeforeDrop(ZoneMgr __instance, Card __0, Zone __1, int __2, int __3, out bool __state)
        {
            __state = false;
            var guard = _instance;
            if (guard == null || guard._disabled) return;
            try { __state = guard.Capture(__instance, __0, __1 as ZonePlay, __2, __3); }
            catch (Exception ex) { guard.Disable(ex); }
        }

        private static void AfterDrop(Card __0, ZoneChangeList __result, bool __state)
        {
            var guard = _instance;
            if (__state && __result == null && guard != null && guard._played == __0) guard.Reset();
        }

        private static void BeforeLayout(ZonePlay __instance)
        {
            var guard = _instance;
            if (guard == null || guard._disabled || guard._count == 0 || guard._zone != __instance) return;
            try { guard.Prepare(__instance); }
            catch (Exception ex) { guard.Disable(ex); }
        }

        private Player LocalRecruitPlayer(ZoneMgr zones, ZonePlay zone, float now, out GameState state)
        {
            state = GameState.Get();
            var mgr = GameMgr.Get();
            if (!_canRun(now) || zone == null || zones == null || mgr == null || mgr.IsSpectator() ||
                !(state?.GetGameEntity() is TB_BaconShop shop) || !shop.IsShopPhase() ||
                state.IsGameOverNowOrPending() || !zones.ShouldIgnorePosChange()) return null;
            var reconnect = ReconnectMgr.Get();
            if (reconnect != null && (reconnect.IsReconnectingToGame() || reconnect.IsRestoringGameStateFromDatabase())) return null;
            var viewer = TeammateBoardViewer.Get();
            if (viewer != null && viewer.IsViewingOrTransitioningToTeammateView()) return null;
            var player = state.GetLocalSidePlayer();
            return player != null && player.IsLocalUser() && player.GetBattlefieldZone() == zone &&
                zone.GetControllerId() == player.GetPlayerId() ? player : null;
        }

        private bool Capture(ZoneMgr zones, Card played, ZonePlay zone, int dropSlot, int predictedSlot)
        {
            // A new drop, including a manual board reorder, ends the prior guard.
            Reset();
            float now = Time.realtimeSinceStartup;
            var player = LocalRecruitPlayer(zones, zone, now, out var state);
            var entity = played?.GetEntity();
            if (player == null || !(played?.GetZone() is ZoneHand hand) ||
                hand.GetControllerId() != player.GetPlayerId() || entity == null || !entity.IsMinion() ||
                entity.GetControllerId() != player.GetPlayerId() || entity.HasQueuedControllerTagChange() ||
                played.IsMagneticTarget() || entity.HasTag(GAME_TAG.MAGNETIC)) return false;
            var cards = zone.GetCards();
            int n = cards.Count;
            // If the game predicts a different slot or adds/removes another piece,
            // leave the whole operation to the native client.
            if (n < 1 || n >= _expected.Length || dropSlot < 1 || dropSlot > n + 1 || dropSlot != predictedSlot) return false;
            int added = entity.GetEntityId();
            if (added <= 0) return false;
            int seen = 0;
            for (int i = 0; i < n; i++)
            {
                Card card = cards[i];
                int id = CardId(card, zone, player.GetPlayerId());
                if (id <= 0 || id == added || card.IsBeingDragged) return false;
                int slot = card.GetZonePosition();
                if (slot < 1 || slot > n || (seen & (1 << slot)) != 0) return false;
                seen |= 1 << slot;
                _expected[slot < dropSlot ? slot - 1 : slot] = id;
            }
            _expected[dropSlot - 1] = added;
            _game = state;
            _zone = zone;
            _played = played;
            _turn = state.GetTurn();
            _count = n + 1;
            _expires = now + 1.25f;
            return true;
        }

        private void Prepare(ZonePlay zone)
        {
            float now = Time.realtimeSinceStartup;
            var zones = ZoneMgr.Get();
            var player = LocalRecruitPlayer(zones, zone, now, out var state);
            var input = InputManager.Get();
            if (player == null || state != _game || state.GetTurn() != _turn || now > _expires || input == null)
            { Reset(); return; }
            var held = input.GetHeldCard();
            if (held != null && held != _played) { Reset(); return; }
            if (zone.IsBlockingLayout()) return;
            var cards = zone.GetCards();
            if (cards.Count == _count - 1 && _played.GetZone() is ZoneHand) return;
            if (cards.Count != _count) { Reset(); return; }

            int seen = 0, authoritativeSlots = 0;
            bool changed = false, authoritativeOrderMatches = true, confirmed = true;
            for (int i = 0; i < _count; i++)
            {
                Card card = cards[i];
                var entity = card?.GetEntity();
                int id = CardId(card, zone, player.GetPlayerId());
                int target = id > 0 ? Array.IndexOf(_expected, id, 0, _count) : -1;
                if (target < 0 || (seen & (1 << target)) != 0 || (card.IsBeingDragged && card != _played))
                { Reset(); return; }
                seen |= 1 << target;
                _bySlot[target] = card;
                changed |= card.GetZonePosition() != target + 1;
                int real = entity.GetRealTimeZonePosition();
                if (entity.GetZone() != zone.m_ServerTag ||
                    entity.GetRealTimeZone() != zone.m_ServerTag || entity.GetZonePosition() != real ||
                    real < 1 || real > _count || (authoritativeSlots & (1 << real)) != 0)
                    confirmed = false;
                else
                {
                    authoritativeSlots |= 1 << real;
                    authoritativeOrderMatches &= real == target + 1;
                }
            }
            if (confirmed && !authoritativeOrderMatches)
            {
                // A complete authoritative order takes precedence, even inside
                // the short window. Do not conceal a real server-side reorder.
                Reset();
                return;
            }
            if (!changed) return;

            // Card.SetZonePosition writes the client card's layout slot only.
            // The original UpdateLayout still sorts and runs its usual callbacks.
            for (int i = 0; i < _count; i++)
                if (_bySlot[i].GetZonePosition() != i + 1) _bySlot[i].SetZonePosition(i + 1);
            _log($"Recruit layout: prevented conflicting layout before animation (turn={_turn}, cards={_count})");
        }

        private static int CardId(Card card, ZonePlay zone, int playerId)
        {
            if (card == null || card.GetZone() != zone || card.IsDoNotSort() || card.IsMagneticTarget() ||
                card.m_minionWasMovedFromSrcToDst != null) return 0;
            var entity = card.GetEntity();
            return entity != null && entity.IsMinion() && entity.GetControllerId() == playerId &&
                !entity.HasQueuedControllerTagChange() ? entity.GetEntityId() : 0;
        }
    }
}
