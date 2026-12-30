using System;
using System.Collections;
using System.Diagnostics;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只观察随机牌专项中塔罗师替另一对鼠抽到的恋人。测量区间内不刷新画布或取名。
    [HarmonyPatch]
    private static class TarotPerf
    {
        internal static readonly bool Enabled = Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-tarot-check") &&
            Room.HasArg("-ratlab-tarot-perf");

        [HarmonyPrepare]
        private static bool Prepare() => Enabled;

        private enum Stage { Skip, Ready, Draw, Face, Cooldown }
        private struct Bucket
        {
            internal int Count, Aims;
            private long _late, _peak, _gap, _longest, _bytes;

            internal void Add(long late, long gap, long bytes, int aims)
            {
                Count++;
                Aims += aims;
                _late += late;
                _peak = Math.Max(_peak, late);
                _gap += gap;
                _longest = Math.Max(_longest, gap);
                _bytes += bytes;
            }

            internal readonly void Report(Stage stage)
            {
                if (Count == 0)
                    return;
                double ms = 1000d / Stopwatch.Frequency;
                string bytes = _allocated == null ? "NA" : FormattableString.Invariant($"{(double)_bytes / Count:F1}");
                Room.Trace($"[TarotPerf] Lovers stage={stage} n={Count} allyAims={Aims} " +
                    FormattableString.Invariant($"lateAvgMs={_late * ms / Count:F4} lateMaxMs={_peak * ms:F4} ") +
                    FormattableString.Invariant($"gapAvgMs={_gap * ms / Count:F3} gapMaxMs={_longest * ms:F3} lateAllocAvgB={bytes}"));
            }
        }

        private static Bucket[] _bins;
        private static Func<long> _allocated;
        private static Stage _previous;
        private static int _frame, _received, _aims;
        private static long _start, _late, _bytes;
        private static float _warm;
        private static bool _ready, _show;
        private static Transform _panel;

        // 部分 Mono 版本即使有此 API 也不计数。先用空读和已知分配校准，不可用时表中写 NA。
        private static Func<long> Counter()
        {
            try
            {
                var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
                if (method == null)
                    return null;
                var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
                long start = read();
                if (read() != start)
                    return null;
                GC.KeepAlive(new byte[4096]);
                return read() - start is >= 4096 and < 4608 ? read : null;
            }
            catch (NotSupportedException) { return null; }
            catch (NotImplementedException) { return null; }
        }

        internal static IEnumerator Ready()
        {
            _allocated = Counter();
            _previous = Stage.Skip;
            _show = false;
            _ready = true;
            _warm = Time.unscaledTime + .25f;
            _bins = new Bucket[5];
            yield return new WaitForSecondsRealtime(1.75f);
            _ready = false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Room), "LateUpdate")]
        private static void Begin()
        {
            if (_bins == null)
                return;
            // 记本次入口到下一次入口的间隔，把包含抽牌的那一帧归给它自己。只收连续帧。
            long now = Stopwatch.GetTimestamp();
            if (_previous != Stage.Skip && Time.frameCount == _frame + 1)
                _bins[(int)_previous].Add(_late, now - _start, _bytes, _aims);
            _previous = Stage.Skip;
            _frame = Time.frameCount;
            _received = TarotProbe.Results;
            _aims = 0;
            _bytes = _allocated?.Invoke() ?? 0;
            _start = Stopwatch.GetTimestamp();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Tarot), nameof(Tarot.Aim))]
        private static void Aimed(RatController __result)
        {
            if (_bins != null && _frame == Time.frameCount && __result == Exercises.Mice[1])
                _aims++;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Room), "LateUpdate")]
        private static void End()
        {
            if (_bins == null)
                return;
            _late = Stopwatch.GetTimestamp() - _start;
            _bytes = (_allocated?.Invoke() ?? 0) - _bytes;
            var caster = Exercises.Mice[0];
            if (!LocalView.TryGetState(caster, out var state) || state.Job != Job.Tarot || Time.unscaledTime < _warm)
                return;
            if (_ready && state.Wait == 0)
                _previous = Stage.Ready;
            if (TarotProbe.Result.Card != TarotCard.Lovers || TarotProbe.Results != 1 || state.Wait <= 0)
                return;
            if (_received == 0)
            {
                _panel = TarotPanel;
                _previous = Stage.Draw;
                return;
            }
            // 常规检查先强刷画布、取图、重复按 F。等它结束后只取牌面稳定和退场后的空白段。
            double left = TarotProbe.Result.Until - caster.NetworkManager.ServerTime.Time;
            bool visible = _panel && _panel.gameObject.activeInHierarchy;
            if (_show && left is > .4 and <= 2 && visible)
                _previous = Stage.Face;
            if (left is < -.4 and >= -2 && !visible)
                _previous = Stage.Cooldown;
        }

        internal static IEnumerator Finish(TarotResult result)
        {
            _show = true;
            var game = GameManager.instance;
            double remaining = result.Until - game.NetworkManager.ServerTime.Time;
            yield return new WaitForSecondsRealtime((float)Math.Max(0, remaining) + 2.2f);
            var bins = _bins;
            _bins = null;
            _panel = null;
            Room.Trace($"[TarotPerf] practice Room.LateUpdate to next entry cap={Application.targetFrameRate} " +
                $"vsync={QualitySettings.vSyncCount} screen={Screen.width}x{Screen.height} focused={Application.isFocused}");
            for (int i = 1; i < bins.Length; i++)
                bins[i].Report((Stage)i);
            Check("one unpaired reader's Lovers draw between live aim, visible face and blank cooldown samples",
                result.Valid && result.Card == TarotCard.Lovers && result.Reveal == result.Card &&
                result.Caster == Exercises.Mice[0].NetworkObjectId &&
                result.Target == Exercises.Mice[1].NetworkObjectId && result.Partner != result.Caster &&
                result.Partner != result.Target && result.ShareDelta != 0 && bins[(int)Stage.Ready].Aims > 0 &&
                bins[(int)Stage.Draw].Count == 1 && bins[(int)Stage.Face].Count > 0 && bins[(int)Stage.Cooldown].Count > 0);
        }
    }
}
