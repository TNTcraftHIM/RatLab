using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckSabotage(bool retry)
    {
        // 等原版厨师的镜头和交互候选都更新，检查开场时选中的实物。
        yield return new WaitForSecondsRealtime(.4f);
        var chef = Exercises.Chef;
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        int before = GameDifficultySettings.Current.BellRingAmount / 2;
        Require(SabotageDrill.Active && Round.ControlledPlayer(chef.OwnerClientId) == chef && KickAction.Eligible(chef) &&
            bell && CounterKick.Aim(chef) == bell && CounterKick.CanKick(bell) && bell.RingTimesVar.Value == before &&
            TaskKick.Count(GameGoal.RingBell) == 0, $"sabotage ready on the service bell, retry={retry}");

        var use = InputController.instance.PlayerInput.actions["Interact_Use"];
        var key = use.controls.OfType<KeyControl>().First(control => control.device == Keyboard.current);
        // 走绑定的使用键和每帧提示。短按应取消，长按超过两次读条也只能退一次。
        foreach (bool cancel in new[] { true, false })
        {
            try
            {
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key.keyCode));
                yield return new WaitForSecondsRealtime(.25f);
                Require(use.IsPressed() && TaskKick.Count(GameGoal.RingBell) == 0 && bell.RingTimesVar.Value == before,
                    "sabotage waits for the hold to finish");
                if (!cancel)
                    yield return new WaitForSecondsRealtime(2 * KickAction.Duration);
            }
            finally
            {
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            }
            yield return null;
            int after = cancel ? before : before - before / 2;
            Require(!use.IsPressed() && bell.RingTimesVar.Value == after && TaskKick.Count(GameGoal.RingBell) == (cancel ? 0 : 1),
                $"sabotage service bell {before}->{after}, cancel={cancel}, retry={retry}");
        }
    }
}
