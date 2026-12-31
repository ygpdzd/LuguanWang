using System;
using System.Linq;

namespace LuguanWang.Game
{
    // Snapshot for the manual HUD control. No game objects or mutable player lists
    // cross threads, and the recorder's grace period cannot make a stale match usable.
    internal sealed record MatchSample(long At, int Client, int Scene, int Game, int Seat, int Turn, int LogTurn, string Blocked)
    {
        internal static MatchSample Capture(MatchState state, int client, int game, int logTurn, long now)
        {
            var me = state?.Players.FirstOrDefault(p => p.Local && p.PlayerId == state.LocalPlayerId);
            string reason = state switch
            {
                not { Live: true } => "等待对局",
                { Settlement: not null } or { GameStateTag: 3 } or { StepTag: 14 or 15 } => "对局已结束",
                { PlayStateTag: 3 or 5 or 8 } => "已淘汰",
                { PlayStateTag: 2 or 4 or 6 } => "对局已结束",
                _ when me?.Dead == true => "已淘汰",
                _ when client <= 0 || state.LocalPlayerId <= 0 || me == null || state.Turn <= 0 ||
                    state.PlayStateTag != 1 || state.GameStateTag != 2 => "等待对局",
                _ => null
            };
            return new(now, client, state?.SceneVersion ?? 0, game, state?.LocalPlayerId ?? 0, state?.Turn ?? 0, logTurn, reason);
        }

        internal bool Fresh(long now) => now >= At && now - At <= 2500;
        internal bool SameScene(MatchSample other) => other != null && Client == other.Client &&
            Scene == other.Scene && Game == other.Game && Seat == other.Seat;
    }

    // Driven by the UI clock. A timeout only changes the message; it never queues
    // another action or turns an unverified reconnect into a successful one.
    internal sealed class ReconnectGuard
    {
        internal const string Ready = "一键拔线";
        private MatchSample _request;
        private long _clicked, _sent, _feedbackUntil;
        private string _feedback;
        private MatchSample _firstStable;

        // Bound the pause even if the client never delivers a fresh scene.
        internal bool Recovering(long now) => _sent != 0 && now - _sent < 20000;

        internal string Label(MatchSample sample, long now)
        {
            if (_request != null)
            {
                if (_sent == 0) return "检查对局…";
                if (sample != null && sample.At > _sent && sample.Fresh(now) &&
                    (sample.Blocked is "已淘汰" or "对局已结束" || sample.Client > 0 && sample.Client != _request.Client))
                    Clear();
                else
                {
                    bool restored = sample != null && sample.At > _sent && sample.Fresh(now) &&
                        sample.Blocked == null && (sample.Game != _request.Game || sample.Scene != _request.Scene);
                    if (!restored) _firstStable = null;
                    else if (!sample.SameScene(_firstStable)) _firstStable = sample;
                    else if (sample.At - _firstStable.At >= 3000 && now - _sent >= 6000)
                    {
                        Clear();
                        Feedback("已恢复对局", now);
                    }
                    if (_request != null) return now - _sent >= 20000 ? "重连未恢复" : "等待重连…";
                }
            }
            if (sample == null || !sample.Fresh(now)) return "等待对局";
            return sample.Blocked ?? (now < _feedbackUntil ? _feedback : Ready);
        }

        internal bool Begin(MatchSample sample, long now)
        {
            if (Label(sample, now) != Ready) return false;
            _request = sample;
            _clicked = now;
            return true;
        }

        internal bool Confirm(MatchSample sample, long now)
        {
            if (_request == null || _sent != 0) return false;
            if (_request.SameScene(sample) && sample.Turn == _request.Turn && sample.LogTurn == _request.LogTurn &&
                sample.At > _clicked &&
                now - _clicked <= 2500 && sample.Fresh(now) && sample.Blocked == null)
            {
                _sent = now;
                return true;
            }
            Clear();
            Feedback("状态变化，已取消", now);
            return false;
        }

        internal void CancelPending()
        {
            if (_sent == 0) Clear();
        }

        internal void Failed(long now)
        {
            Clear();
            Feedback("拔线失败", now);
        }

        private void Clear()
        {
            _request = _firstStable = null;
            _sent = 0;
        }

        private void Feedback(string message, long now)
        {
            _feedback = message;
            _feedbackUntil = now + 2000;
        }
    }
}
