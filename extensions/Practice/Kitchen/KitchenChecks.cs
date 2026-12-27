using System.Collections;
using System.Linq;
using UnityEngine;
using RatLab.Advanced;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 后台窗口的 isVisible 可能为假。比较同一帧中有柜台和无柜台时的实际投影。
    private static bool CounterVisible(GameObject cabinet, string name)
    {
        if (!cabinet)
            return false;
        var visible = Snapshot(name, true);
        cabinet.SetActive(false);
        Color32[] empty;
        try
        { empty = Snapshot(null, true); }
        finally { cabinet.SetActive(true); }
        int changed = 0;
        for (int y = 180; y < 720; y += 3)
            for (int x = 400; x < 1200; x += 3)
            {
                int index = y * 1600 + x;
                var a = visible[index];
                var b = empty[index];
                if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 100)
                    changed++;
            }
        Room.Trace($"Cabinet {name} changed samples={changed}");
        return changed > 1500;
    }

    private static IEnumerator KitchenChecks()
    {
        var mouse = Exercises.Mice[0];
        bool Aiming(Interactable item) => item && mouse.PossibleInteractables.Contains(item) && item.CanBeInteractedBy(mouse);
        void AimReport(Interactable item)
        {
            var look = mouse.FirstPersonCameraPosition;
            Room.Trace($"Focus {item?.name} eye={look.position} direction={look.forward} target={item?.transform.position} choices=" +
                string.Join(",", mouse.PossibleInteractables.Select(o => o.GetType().Name)));
        }

        Room.Select(Course.PrepCounter);
        yield return Delay(.6f);
        for (int i = 0; i < 2; i++)
        {
            var cabinet = PrepCounter.Root;
            Check($"counter {i} geometry visible", CounterVisible(cabinet, "counter-chef-" + i));
            if (cabinet)
            {
                var bounds = cabinet.GetComponent<BoxCollider>().bounds;
                Check($"counter {i} floor level and collision", Mathf.Abs(bounds.min.y) < .01f &&
                    (bounds.size.z > bounds.size.x) == Exercises.AlternateCounter &&
                    cabinet.GetComponentsInChildren<Collider>().Length == 1);
            }
            Check($"counter {i} chef viewpoint", Exercises.Chef.IsControlled);
            Room.KitchenT();
            yield return Delay(.65f);
            Check($"counter {i} mouse viewpoint", mouse.IsControlled && !Exercises.Chef.IsControlled);
            Snapshot("counter-rat-" + i);
            Room.KitchenG();
            yield return Delay(.6f);
        }

        Room.Select(Course.TwinOvens);
        yield return Delay(.65f);
        var ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(oven => oven.transform.position.z).ToArray();
        Check("twin ovens begin with two real idle controls", ovens.Length == 2 && TwinOvens.Ready &&
            TwinOvens.Running == 0 && !TwinOvens.Won);
        if (ovens.Length == 2 && TwinOvens.Ready)
        {
            for (int i = 0; i < 2; i++)
            {
                var oven = ovens[i];
                AimReport(oven);
                Check($"oven {i} actual interaction selected", Aiming(oven));
                Snapshot("oven-" + i);
                if (Aiming(oven))
                    oven.StartInteract(mouse);
                yield return Delay(.4f);
                if (i == 0)
                {
                    Check("one running oven is not enough", TwinOvens.Running == 1 && !TwinOvens.Won);
                    oven.MicrowaveDoor.StartInteract(mouse);
                    yield return Delay(.45f);
                    Check("open door interrupts real timer", TwinOvens.Running == 0 && !TwinOvens.Won);
                    Room.Select(Course.TwinOvens);
                    yield return Delay(.85f);
                    if (Aiming(oven))
                        oven.StartInteract(mouse);
                    yield return Delay(.35f);
                    Room.KitchenT();
                    yield return Delay(.7f);
                }
            }
            Check("both original clocks must overlap", TwinOvens.Running == 2 && TwinOvens.Won);
            Snapshot("ovens-won");
            Room.Select(Course.TwinOvens);
            yield return Delay(.6f);
            Check("restart clears both clocks", !TwinOvens.Won && TwinOvens.Running == 0);
        }

        Room.Select(Course.Sprint);
        yield return Delay(.4f);
        Check("leaving kitchen removes the counter", !PrepCounter.Root && !GameObject.Find("RatLab · 双面备餐柜"));
        if (Room.HasArg("-ratlab-kitchen-check"))
        {
            Room.Select(Course.Layout);
            yield return Delay(.45f);
            yield return CheckStations();
            Room.Select(Course.Sprint);
        }
        Room.Trace($"CHECKS FINISHED failures={_failed}");
        Application.Quit();
    }
}
