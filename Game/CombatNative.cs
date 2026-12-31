using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LuguanWang.Game
{
    /// <summary>Interop boundary for the Rust simulation core. JSON crosses the ABI only
    /// once per forecast; all 10,000 iterations execute over compact Rust state.
    /// </summary>
    internal static class CombatNative
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeResult
        {
            public int Wins;
            public int Ties;
            public int Losses;
            public int OurDeaths;
            public int TheirDeaths;
            public int Unresolved;
            public long Milliseconds;
            public long DealtTotal;
            public int DealtMin, DealtMax;
            public long TakenTotal;
            public int TakenMin, TakenMax;
            public long GiftMinions, GiftCoins, GiftOther, GiftUnknown, GiftAttack, GiftHealth, ReserveAttack, ReserveHealth, GiftOverflow;
            public ulong MissingPools;
            public long IncompleteSamples, IncompleteWins;
            public int FirstSamples, FirstWins;
        }

        [DllImport("luguan_combat.dll", EntryPoint = "lw_schema_version", CallingConvention = CallingConvention.Cdecl)]
        private static extern uint SchemaVersion();

        [DllImport("luguan_combat.dll", EntryPoint = "lw_estimate", CallingConvention = CallingConvention.Cdecl)]
        private static extern int Estimate(byte[] data, nuint length, out NativeResult result);

        [DllImport("luguan_combat.dll", EntryPoint = "lw_card_supported", CallingConvention = CallingConvention.Cdecl,
            CharSet = CharSet.Ansi)]
        private static extern uint CardSupported([MarshalAs(UnmanagedType.LPUTF8Str)] string card);

        internal static readonly string[] PoolNames =
        {
            "亡语", "巨蟒亡语", "亡灵", "战吼", "磁力机械", "恶魔", "龙", "野兽", "元素", "机械",
            "海盗", "鱼人", "畸变怪", "一星", "三星", "五星", "六星", "七星", "酒馆", "星灵",
            "同费随从", "同星随从", "异虫", "英雄伙伴", "队友伙伴", "小型时空扭曲", "酒馆法术", "三费及以上酒馆法术", "黑暗之赐", "子弹上膛的随从", "未还原的自动施法效果",
            "沙德灵战吼历史缺失", "未还原的战吼效果", "变色龙复制的亡语", "奖励牌种", "任务目标与进度",
            "队友触发状态", "黑暗之赐战前计数", "酒馆快照", "接力前手牌或传递牌详情",
            "酒馆币入手前的队友手牌", "传递随从前的队友手牌", "宝石入手前的队友手牌", "法术入手前的队友手牌",
            "队友开战阵容", "兽人指挥的队伍加成"
        };
        internal const uint ExpectedSchema = 63;

        [DllImport("luguan_combat.dll", EntryPoint = "lw_construct_tier", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeConstructTier([MarshalAs(UnmanagedType.LPUTF8Str)] string body, int part);

        internal static int ConstructTier(string body, int part)
        {
            try { return SchemaVersion() == ExpectedSchema ? NativeConstructTier(body, part) : 0; }
            catch (DllNotFoundException) { return 0; }
            catch (EntryPointNotFoundException) { return 0; }
            catch (BadImageFormatException) { return 0; }
        }

        internal static uint RuleStatus(string card)
        {
            if (string.IsNullOrWhiteSpace(card)) return 0;
            try { return SchemaVersion() == ExpectedSchema ? CardSupported(card) : 0; }
            catch (DllNotFoundException) { return 0; }
            catch (EntryPointNotFoundException) { return 0; }
            catch (BadImageFormatException) { return 0; }
        }

        internal static bool TryEstimate(CombatSide ours, CombatSide theirs, int? cap, int iterations, int seed, out CombatEstimate result)
        {
            result = null;
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new Request(ours, theirs, cap, iterations, seed));
            var clock = Stopwatch.StartNew();
            try
            {
                // Reject a stale native library before writing the extended damage result.
                if (SchemaVersion() != ExpectedSchema) return false;
                int status = Estimate(payload, (nuint)payload.Length, out var native);
                if (status != 0) throw new InvalidOperationException("Rust combat engine returned status " + status);
                result = ConvertResult(native, clock);
                return true;
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            catch (BadImageFormatException) { return false; }
        }

        private static CombatEstimate ConvertResult(NativeResult native, Stopwatch clock) => new CombatEstimate(native.Wins, native.Ties, native.Losses, native.OurDeaths, native.TheirDeaths,
                    native.Unresolved, Math.Max(native.Milliseconds, clock.ElapsedMilliseconds),
                    new DamageRange(native.DealtTotal, native.DealtMin, native.DealtMax),
                    new DamageRange(native.TakenTotal, native.TakenMin, native.TakenMax),
                    new PartnerGifts(native.GiftMinions, native.GiftCoins, native.GiftOther, native.GiftUnknown, native.GiftAttack, native.GiftHealth, native.ReserveAttack, native.ReserveHealth, native.GiftOverflow), native.MissingPools, native.IncompleteSamples, native.IncompleteWins) { FirstSamples = native.FirstSamples, FirstWins = native.FirstWins };

        [DllImport("luguan_combat.dll", EntryPoint = "lw_lab", CallingConvention = CallingConvention.Cdecl)]
        private static extern int Lab(byte[] data, nuint length, out NativeResult result, [Out] byte[] buffer, nuint capacity);
        internal sealed record Trial(CombatSide Ours, CombatSide Theirs, int? Cap, int Iterations, int Seed,
            CombatSide OurReserve = null, CombatSide TheirReserve = null)
        {
            [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
            public object[][] Guide {get;init;}
            [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
            public int[][] Constructs {get;init;}
        }
        // Recruitment locks are not printed attack restrictions. Only remove one
        // when the same unit in the same slot demonstrably lost it on entry.
        internal static CombatSide BeforeRelay(CombatSide first,CombatSide next)
        {
            if(next==null || !first.Counters.PartnerPending || next.Seat!=first.Controller ||
                first.Seat==next.Seat || next.Controller!=first.Controller) return next;
            if(first.Partner is {} start && start.Select(m=>m.Card).SequenceEqual(next.Minions.Select(m=>m.Card))) {
                bool locked=start.All(m=>m.Keywords.HasFlag(CombatKeyword.CantAttack));
                var row=start.Select((m,i)=>locked && !next.Minions[i].Keywords.HasFlag(CombatKeyword.CantAttack)
                    ? m with {Keywords=m.Keywords & ~CombatKeyword.CantAttack}:m).ToArray();
                next=next with {Minions=row,Counters=next.Counters with {BeforeRelayBoard=true} };
            }
            if(first.Waiting is not {} hand) return next;
            return next with { Hand=hand.Cards,HandSlots=hand.Slots,HandIncomplete=hand.Incomplete,
                Counters=next.Counters with {BeforeRelayHand=true} };
        }
        internal static (CombatEstimate Odds, byte[] Trace) RunLab(Trial trial, bool trace = false)
        {
            if (SchemaVersion() != ExpectedSchema) throw new InvalidOperationException("模拟引擎版本不匹配");
            trial=trial with {Guide=trace?trial.Guide:null,OurReserve=BeforeRelay(trial.Ours,trial.OurReserve),TheirReserve=BeforeRelay(trial.Theirs,trial.TheirReserve)};
            var bytes = JsonSerializer.SerializeToUtf8Bytes(trial);
            var tape = trace ? new byte[4 * 1024 * 1024] : null;
            var clock = Stopwatch.StartNew();
            int n = Lab(bytes,(nuint)bytes.Length,out var result,tape,(nuint)(tape?.Length ?? 0));
            if (n < 0 || (trace && n == 0)) throw new InvalidOperationException($"模拟未完成（{n}）");
            return trace ? (null,tape[..n]) : (ConvertResult(result,clock),null);
        }
        private sealed record Request(CombatSide Ours, CombatSide Theirs, int? Cap, int Iterations, int Seed);
    }
}
