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
        if (!cabinet || !cabinet.activeInHierarchy)
            return false;
        var camera = GameCamera.instance;
        var cam = camera.Cam;
        var viewport = cam.WorldToViewportPoint(cabinet.GetComponent<BoxCollider>().bounds.center);
        var visible = Snapshot(name, true);
        cabinet.SetActive(false);
        Color32[] empty;
        try
        { empty = Snapshot(name + "-empty", true); }
        finally { cabinet.SetActive(true); }
        int changed = 0, samples = 0, dark = 0, bright = 0;
        for (int y = 180; y < 720; y += 3)
            for (int x = 400; x < 1200; x += 3)
            {
                int index = y * 1600 + x;
                var a = visible[index];
                var b = empty[index];
                int light = (a.r + 2 * a.g + a.b) / 4;
                samples++;
                if (light < 18)
                    dark++;
                if (light > 243)
                    bright++;
                if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 100)
                    changed++;
            }
        Room.Trace($"Cabinet {name} changed samples={changed}/{samples} dark={dark} bright={bright} " +
            $"camera={cam.transform.position:F3} viewport={viewport:F3} mask={cam.cullingMask:X8} " +
            $"thunder={camera.ThunderT:F3} light={camera.HasThunderLight}");
        return changed > 1500 && !camera.HasThunderLight && camera.ThunderT <= 0;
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
            // 原版闪电会让两张图同时过曝。只在取样前等闪光结束，超时仍测同一柜台并判失败。
            var camera = GameCamera.instance;
            if (camera.HasThunderLight || camera.ThunderT > 0)
            {
                Room.Trace($"Cabinet {i} waiting out thunder t={camera.ThunderT:F3} light={camera.HasThunderLight}");
                Snapshot($"counter-chef-{i}-thunder");
                float until = Time.unscaledTime + Mathf.Max(1, camera.TotalThunderDuration + .25f);
                while ((camera.HasThunderLight || camera.ThunderT > 0) && Time.unscaledTime < until)
                    yield return null;
                if (!camera.HasThunderLight && camera.ThunderT <= 0)
                    yield return new WaitForSecondsRealtime(.18f);
            }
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
            // 在原版餐厅点清可用面粉袋。困难档若只有四袋，任务书也只能要求四袋。
            int clog = GameDifficultySettings.Current.ToiletClogAmount;
            int sacks = Enumerable.Range(0, TaskAmounts.Hardest + TaskAmounts.MoreSacks).Count(i => FlourTask.Sack(i));
            foreach (var (goal, expected, required) in new[]
            {
                (ServiceTask.Flour, TaskAmounts.Sacks(clog, sacks), FlourTask.Required),
                (ServiceTask.Napkins, TaskAmounts.Napkins(clog), NapkinTask.Required),
                (ServiceTask.Relight, TaskAmounts.Candles(clog), Relight.Required)
            })
            {
                string start = $"0/{expected}";
                Check($"kitchen card {goal} starts at {start} in both lists", expected > 0 && required == expected &&
                    PlanElement.GetGoalText(goal, preferShort: false, addLocation: false).Contains(start) &&
                    PlanElement.GetGoalText(goal, preferShort: true, addLocation: false).Contains(start));
            }
            yield return CheckStations();
            Room.Select(Course.Sprint);
        }
        Room.Trace($"CHECKS FINISHED failures={_failed}");
        Application.Quit();
    }
}
