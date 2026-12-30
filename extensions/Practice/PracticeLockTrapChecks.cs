using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckHubLockTrap()
    {
        int stock = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).Length;
        yield return HubSelect("lock-trap");
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var door = Exercises.Door;

        IEnumerator Place()
        {
            var state = new MouseState { position = Mouse.current.position.ReadValue() };
            InputSystem.QueueStateEvent(Mouse.current, state.WithButton(MouseButton.Right));
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current, state.WithButton(MouseButton.Right, false));
            yield return Delay(.2f);
        }

        // 夹子会在同帧清空读条。记录原门最后一步递增，确认触发时刚跨过四分之一。
        float previous = 0, peak = 0;
        int stuns = 0;
        void Read(float before, float after)
        {
            if (after > before)
                (previous, peak) = (before, after);
        }
        void Stun(RatController.RatState before, RatController.RatState after)
        {
            if (after == RatController.RatState.Stunned)
                stuns++;
        }
        door.FillAmountVar.OnValueChanged += Read;
        rat.RatStateVar.OnValueChanged += Stun;
        try
        {
            foreach (bool disarm in new[] { true, false })
            {
                if (!disarm)
                    yield return HubKey(Key.R);
                yield return Delay(.4f);
                var trap = Exercises.PracticeTrap;
                var preview = GameObject.Find(PreviewRoot);
                Check("chef starts with a fresh trap and three prisoners", TourReady(PracticeCatalog.Current) && preview &&
                    trap && trap.IsSpawned && !trap.HasTriggeredVar.Value && !door.IsOpenVar.Value && Exercises.Trapped == 3);
                if (!trap || !preview)
                    yield break;
                var target = preview.transform.position;
                if (disarm)
                    HubSnapshot("lock-trap-aim");
                yield return Place();
                Check("place mounts the held trap at the preview", LockTrap.Armed && !chef.IsHoldingItem &&
                    !trap.Pickup.HeldBy && Near(target, trap.transform.position) && !GameObject.Find(PreviewRoot));
                yield return HubKey(Key.T);
                yield return Delay(.35f);
                Check("T offers the rat both disarm and unlock", rat.IsControlled &&
                    rat.PossibleInteractables.Contains(trap.Placeable) && rat.PossibleInteractables.Contains(door));
                peak = 0;
                if (disarm)
                {
                    HubSnapshot("lock-trap-rat");
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.E));
                    yield return Delay(.25f);
                    Check("disarming while unlocking explains the required release and role switch",
                        door.IsTimingVar.Value && HubLabel("Goal") == Room.Lessons.Prompt("locktrap.cancel",
                            PracticeHud.UseKey, PracticeHud.PlaceKey) &&
                        HubLabel("Controls").Contains(PracticeHud.Copy["controls.locktrap-stop"]));
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    yield return Delay(.18f);
                    Check("releasing early leaves the trap armed", peak is > 0 and < .25f &&
                        !door.IsTimingVar.Value && LockTrap.Armed && stuns == 0 &&
                        HubLabel("Goal") == Room.Lessons.Prompt("locktrap.remove", PracticeHud.PlaceKey) &&
                        HubLabel("Controls").Contains(PracticeHud.Copy["controls.locktrap-chef"]));
                    yield return Place();
                    Check("disarming leaves the rat unharmed and the door closed", stuns == 0 &&
                        !rat.IsStunnedOrDead() && !door.IsOpenVar.Value && trap.HasTriggeredVar.Value && !LockTrap.Armed);
                }
                else
                {
                    yield return HubKey(Key.E, 1.5f);
                    Check($"one stun interrupts unlocking at 25% ({previous:F3} to {peak:F3})",
                        previous < .25f && peak >= .25f && stuns == 1 && rat.IsStunnedOrDead() &&
                        trap.HasTriggeredVar.Value && !LockTrap.Armed && !door.IsOpenVar.Value &&
                        !door.IsTimingVar.Value && door.FillAmountVar.Value == 0 && Exercises.Trapped == 3);
                    HubSnapshot("lock-trap-hit");
                    yield return Delay(rat.StunTimer + .5f);
                }
                yield return HubKey(Key.E, door.InteractionTime + .3f);
                float deadline = Time.time + 3.5f;
                while (Exercises.Trapped > 0 && Time.time < deadline)
                    yield return null;
                Check("the same door releases all rats without another stun", Exercises.Door == door &&
                    door.IsOpenVar.Value && Exercises.Trapped == 0 && stuns == (disarm ? 0 : 1));
            }
        }
        finally
        {
            door.FillAmountVar.OnValueChanged -= Read;
            rat.RatStateVar.OnValueChanged -= Stun;
        }
        yield return HubSelect("sprint");
        Check("leaving restores the traps and resets the door", !Exercises.PracticeTrap &&
            Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).Length == stock &&
            !door.IsOpenVar.Value && !door.IsTimingVar.Value && door.FillAmountVar.Value == 0);
    }
}
