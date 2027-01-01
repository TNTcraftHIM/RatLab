#if RATLAB_TRIALS
using System.Collections;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 单人房主发送时会同步执行接收分支。只数外层发送，不替厨师显示警报。
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
    private static class RamAlerts
    {
        private static int _depth;
        internal static int Count;
        internal static Vector3 Point;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && ContentTrial.Entry == Course.Rescue;

        [HarmonyPrefix]
        private static void Begin(Vector3 worldPos)
        {
            if (_depth++ == 0 && ContentTrial.Ram)
            {
                Count++;
                Point = worldPos;
            }
        }

        [HarmonyPostfix]
        private static void End() => _depth--;
    }

    private static IEnumerator CheckRamTrial()
    {
        var game = GameManager.instance;
        var door = Exercises.Door;
        var ram = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        bool Ready() => ContentTrial.Ram && !Room.ShowSkills && ram.IsControlled && !ram.IsStunnedOrDead() &&
            !door.IsOpenVar.Value && !door.IsTimingVar.Value && Exercises.Trapped == 2 && !RamTrial.CanSwitch;
        Check("Ram starts at the native lock with two trapped rats", Room.LegacyChecks && Room.Silent &&
            Isolation.LocalProfile && game.InTestModeVar.Value && Ready() && ram.PossibleInteractables.Contains(door));
        if (_failed != 0)
            yield break;

        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        void Keys(params Key[] keys) => InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
        bool Opening() => door.IsTimingVar.Value && door.InteractingPlayer == ram && ram.GetCurrentInteractable() == door;

        // 按住原版使用键，等真实门条经过提示点。脚本不改进度、不直接开门。
        IEnumerator ToCue()
        {
            Keys(Key.E);
            float until = Time.unscaledTime + door.InteractionTime;
            do
                yield return null;
            while (door.FillAmountVar.Value < TimingWindow.Trigger && Time.unscaledTime < until);
            // 房间和笼门各自跑 LateUpdate。等两者都看过四成的那一帧，再检查提示。
            yield return null;
            Check($"native lock {game.CageOpenTimeVar.Value:F2}s to {door.InteractionTime:F2}s shows the timing cue at " +
                $"{door.FillAmountVar.Value:P1}", Opening() && TimingCheckHud.Visible &&
                door.FillAmountVar.Value >= TimingWindow.Trigger && !door.IsOpenVar.Value);
        }

        try
        {
            int alerts = RamAlerts.Count;
            Keys(Key.E);
            yield return Delay(.25f);
            Keys(Key.E, Key.F);
            yield return null;
            yield return null;
            Check("early F keeps the native lock running", Opening() && door.FillAmountVar.Value is > 0 and < TimingWindow.Trigger &&
                !ram.IsStunnedOrDead() && !door.IsOpenVar.Value && RamAlerts.Count == alerts);
            Keys();
            yield return null;
            yield return null;
            Check("releasing E cancels the attempt", Ready());
            if (_failed != 0)
                yield break;

            yield return ToCue();
            if (_failed != 0)
                yield break;
            Snapshot("ram-choice");
            Keys(Key.E, Key.F);
            yield return null;
            Keys();
            yield return null;
            Check($"E and F clear the cue, open once, stun Ram outside ({ram.StunTimer:F2}s) and alert the cage", door.IsOpenVar.Value &&
                !door.IsTimingVar.Value && door.FillAmountVar.Value == 0 && !ram.IsInCage() &&
                ram.RatStateVar.Value == RatController.RatState.Stunned && TrapSnare.Remaining(ram) > 0 &&
                !TimingCheckHud.Visible && RamTrial.CanSwitch &&
                RamAlerts.Count == alerts + 1 && RamAlerts.Point == game.RatCage.transform.position);
            if (_failed != 0)
                yield break;
            yield return HubKey(Key.F);
            Check("a repeat cannot send a second alert", RamAlerts.Count == alerts + 1);

            // 沿用救援课的陪练出笼路线。切人不传送，自己走近并按 E 叫醒。
            float until = Time.time + ram.StunTimer;
            while (helper.IsInCage() && Time.time < until)
                yield return null;
            yield return HubKey(Key.T);
            Check("T hands control to the rat that walked out", helper.IsControlled && !helper.IsInCage() &&
                !ram.IsControlled && ram.RatStateVar.Value == RatController.RatState.Stunned);
            if (_failed != 0)
                yield break;
            var help = ram.GetComponentInChildren<RatReviveInteractable>();
            // 陪练刚出笼，松开前进后视点仍在追身体。保持准星跟着伤鼠，不改交互候选或距离。
            void Aim() => helper.FirstPersonCameraPosition.LookAt(ram.CharacterController.bounds.center);
            // 从门框旁斜着走到队友侧面。先拿原版叫醒读条的一半走位，留出完整的救醒时间。
            Keys(Key.W, Key.A);
            float sidestep = Time.time + help.InteractionTime * .5f;
            while (Time.time < sidestep)
            {
                Aim();
                yield return null;
            }
            Keys(Key.W);
            while (!helper.PossibleInteractables.Contains(help) && Time.time < until)
            {
                Aim();
                yield return null;
            }
            Keys();
            Aim();
            yield return null;
            Keys(Key.E);
            float sample = Time.time + .2f;
            do
            {
                Aim();
                yield return null;
            } while (Time.time < sample);
            Check("the rescued teammate starts a real wake-up", help.IsTimingVar.Value &&
                help.InteractingPlayer == helper && ram.StunTimer > help.InteractionTime);
            Snapshot("ram-wake");
            float finish = Time.time + help.InteractionTime;
            while (Time.time < finish && help.IsTimingVar.Value)
            {
                Aim();
                yield return null;
            }
            Keys();
            yield return null;
            Check($"the helper wakes Ram with {until - Time.time:F2}s left before natural recovery",
                !help.IsTimingVar.Value && Time.time < until && !ram.IsStunnedOrDead() && RamAlerts.Count == alerts + 1);
            Check("waking Ram leaves the actual wound untreated", TrapSnare.Remaining(ram) > 0 &&
                TrapSnare.CareProgress(ram) == 0 && help.InteractionTime == TrapSnare.TreatSeconds);

            Room.Retry();
            yield return Delay();
            Check("a retry restores the original operator and lock", Ready());
            if (_failed != 0)
                yield break;
            yield return ToCue();
            if (_failed != 0)
                yield break;
            // 趁指针尚未进入绿区按一次原版提示键，先触发真实的开锁警报。
            Keys(Key.E, Key.C);
            yield return null;
            yield return null;
            Check("a missed timing check alerts before the ram", RamAlerts.Count == alerts + 2 && Opening());
            Keys(Key.E, Key.F);
            yield return null;
            Keys();
            yield return null;
            Check("ramming after a miss does not repeat the alert", door.IsOpenVar.Value &&
                ram.RatStateVar.Value == RatController.RatState.Stunned && !TimingCheckHud.Visible &&
                RamAlerts.Count == alerts + 2);

            Room.Retry();
            yield return Delay();
            yield return HubKey(Key.E, door.InteractionTime + .2f);
            Check("E alone opens the cage without a stun", door.IsOpenVar.Value && !ram.IsStunnedOrDead() &&
                !RamTrial.CanSwitch);

            // 同一个进程还带着试验参数。换到普通救援课，站在同一扇门前再按一次。
            Room.Select(Course.Rescue);
            yield return Delay();
            yield return ToCue();
            Keys(Key.E, Key.F);
            yield return null;
            yield return null;
            Check("ordinary Rescue keeps its scout and cannot ram at the same progress", !ContentTrial.Active &&
                Room.ShowSkills && Exercises.CurrentJob == Job.Scout && Opening() && !door.IsOpenVar.Value &&
                !ram.IsStunnedOrDead() && !RamTrial.TryUse(ram) && !RamTrial.CanSwitch);
            Keys();
            yield return null;
        }
        finally
        {
            Keys();
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
#endif
