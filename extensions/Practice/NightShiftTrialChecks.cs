#if RATLAB_TRIALS
using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckNightShiftTrial()
    {
        var chef = Exercises.Chef;
        var mouse = Exercises.Mice[0];
        Check("night watch starts with the human chef in solo practice", Room.LegacyChecks && Room.Silent &&
            Isolation.LocalProfile && ContentTrial.NightShift && chef.IsControlled && !NightShiftTrial.Dark);
        if (_failed != 0)
            yield break;

        // 从普通抓鼠课记录原图。办公室和储藏室都先关灯，只让鼠点亮办公室，另外两路测试自动复电。
        Room.Select(Course.Capture);
        yield return Delay();
        var switches = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsSortMode.None);
        Check("stock restaurant has four live switches", switches.Length == 4 && switches.All(s => s.IsSpawned));
        if (_failed != 0)
            yield break;
        var office = switches.Single(s => s.name == "LightSwitch (1)");
        var store = switches.Single(s => s.name == "LightSwitch (2)");
        var copy = new TextTable(typeof(NightShiftTrial), "night-shift-trial");
        var original = switches.Select(s => (Control: s, On: s.LightOnVar.Value)).ToArray();
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        try
        {
            foreach (var control in switches)
                control.LightOnVar.Value = control != office && control != store;
            var stock = switches.Select(s => (Control: s, Home: s.transform.position, On: s.LightOnVar.Value)).ToArray();
            var hall = Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None)
                .Where(l => !l.transform.parent && switches.All(s => !s.LinkedLamps.Contains(l)))
                .Select(l => (Lamp: l, On: l.MyLight.enabled, Bulb: l.BulbRenderer.sharedMaterial)).ToArray();
            bool Normal(bool officeLit = false) =>
                stock.All(x => x.Control.LightOnVar.Value == (x.On || officeLit && x.Control == office)) &&
                hall.All(x => x.Lamp.MyLight.enabled == x.On && x.Lamp.BulbRenderer.sharedMaterial == x.Bulb);
            bool ChefLight() => GameObject.Find("RatLab · Night watch")?.GetComponent<Light>() is Light light &&
                light.isActiveAndEnabled;

            ContentTrial.Start();
            yield return Delay();
            Check("only the switch heights and approaches change on entry", ContentTrial.NightShift &&
                stock.All(x => x.Control.transform.position.y < x.Home.y) && Normal() && !ChefLight());
            yield return HubKey(Key.G);
            Check("before the blackout the rat is prompted to switch back to the chef",
                mouse.IsControlled && HubLabel("Goal") == copy["chef"] && HubLabel("Action") == copy["before"]);
            yield return HubKey(Key.G);
            yield return HubKey(Key.LeftShift);
            yield return Delay(.2f);
            Check("sprint cuts all four circuits and the unlinked hall lights", NightShiftTrial.Dark && ChefLight() &&
                switches.All(s => !s.LightOnVar.Value) && hall.Any(x => x.On) && hall.All(x => !x.Lamp.MyLight.enabled));
            Check("the chef's actual beam finds a rat", NightShiftTrial.Lit);
            Snapshot("night-watch-beam");
            yield return HubKey(Key.F);
            Check("switching off the flashlight loses the glow", !chef.FlashlightOnVar.Value && !NightShiftTrial.Lit);
            yield return HubKey(Key.F);
            Check("the beam can find the rat again", chef.FlashlightOnVar.Value && NightShiftTrial.Lit);
            yield return HubKey(Key.G);
            yield return Delay(.25f);
            Check("the floor-level office switch is in the rat's native interaction list",
                mouse.IsControlled && !ChefLight() && !NightShiftTrial.Lit && LayoutDrills.Selected(mouse, office));
            Room.Trace($"Night watch eye={mouse.FirstPersonCameraPosition.position:F3} " +
                $"aim={mouse.FirstPersonCameraPosition.forward:F3} switch={office.transform.position:F3} " +
                $"choices={string.Join(",", mouse.PossibleInteractables.Select(i => i.name))}");
            Snapshot("night-watch-switch");
            if (Room.HasArg("-ratlab-preview"))
            {
                // 原地回头看守夜人和办公室的退路。还原实际瞄准方向，再让原版重新选中开关。
                var eye = mouse.FirstPersonCameraPosition;
                var aim = eye.rotation;
                eye.LookAt(chef.CharacterController.bounds.center);
                yield return Delay(.25f);
                Snapshot("night-watch-room");
                eye.rotation = aim;
                yield return Delay(.25f);
            }
            yield return HubKey(Key.E);
            Check("the rat turns the light on, stuns the chef and ends this blackout",
                office.LightOnVar.Value && ChefStun.Active(chef) && !NightShiftTrial.Dark &&
                !store.LightOnVar.Value && !ChefLight() && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
            if (_failed != 0)
                yield break;

            Room.Retry();
            yield return Delay();
            Check("retry clears the stun and puts the chef back in control", chef.IsControlled &&
                !ChefStun.Active(chef) && Capture.BlockSecondsLeft(chef.OwnerClientId) == 0 && Normal());
            yield return HubKey(Key.LeftShift);
            var inside = chef.CharacterController.transform.position;
            var away = inside;
            away.x = -3f;
            Exercises.PlaceChef(away, Vector3.right, 0f);
            yield return HubKey(Key.G);
            yield return Delay(.25f);
            yield return HubKey(Key.E);
            Check("another room lights without stunning the chef", office.LightOnVar.Value &&
                NightShiftTrial.Dark && !ChefStun.Active(chef) && !store.LightOnVar.Value);
            Exercises.PlaceChef(inside, Vector3.right, 0f);
            yield return Delay(.25f);
            Check("entering an already-lit room does not invite a stun", !ChefStun.Active(chef) &&
                HubLabel("Goal") == copy["on"] &&
                HubLabel("Action") != copy["here"] && HubLabel("Action") != copy["wait"]);
            // 离开已亮的办公室，两人换到厨房。回大厅后不能说这里也有开关。
            Exercises.PlaceChef(away, Vector3.right, 0f);
            mouse.TeleportTo(new Vector3(-3f, .125f, -5.6f), Quaternion.identity);
            yield return Delay(.25f);
            Check("rat prompts follow the dark kitchen instead of the lit office",
                HubLabel("Goal") == copy.Prompt("switch", PracticeHud.UseKey) && HubLabel("Action") == copy["here"]);
            mouse.TeleportTo(new Vector3(8f, .125f, 0f), Quaternion.identity);
            yield return Delay(.25f);
            Check("the dining hall has no wall switch to use", HubLabel("Goal") == copy["find"]);
            yield return Delay(NightShiftTrial.Seconds);
            Check("timeout keeps the rat's light on and the untouched dark room off", !NightShiftTrial.Dark &&
                !ChefStun.Active(chef) && !ChefLight() && Normal(officeLit: true));

            Room.Retry();
            yield return Delay();
            yield return HubKey(Key.LeftShift);
            Check("the second retry starts another blackout", NightShiftTrial.Dark);
            mouse.GetComponentInChildren<RatPickupInteractable>().CompleteInstantInteraction(chef);
            yield return Delay(.2f);
            Check("a real hold restores the lights without dropping the rat", chef.HeldRat == mouse &&
                !NightShiftTrial.Dark && Normal() && !ChefLight());
            Room.Retry();
            yield return Delay();
            yield return HubKey(Key.LeftShift);
            Check("ready to leave mid-blackout", NightShiftTrial.Dark && ChefLight());
            Room.Select(Course.Capture);
            yield return Delay();
            Check("the plain capture lesson restores the switches, lamps and controls", !ContentTrial.Active &&
                !NightShiftTrial.Dark && !NightShiftTrial.Lit && !ChefLight() && Normal() &&
                stock.All(x => x.Control.transform.position == x.Home) && !NightShiftTrial.TryUse(chef));
        }
        finally
        {
            if (ContentTrial.Active)
                Room.Select(Course.Capture);
            foreach (var (control, on) in original)
                control.LightOnVar.Value = on;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
#endif
