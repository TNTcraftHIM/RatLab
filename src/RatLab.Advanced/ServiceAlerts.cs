using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Collections;
using UnityEngine;

namespace RatLab.Advanced;

// 只发原生机关坐标。相同 ID 的原版警报只会续时，不会改位置，所以每处各用一个 ID。
[HarmonyPatch]
internal static class ServiceAlerts
{
    internal const string Kitchen = "ratlab.oven.kitchen", Storage = "ratlab.oven.storage";
    internal const string Male = "ratlab.toilet.male", Female = "ratlab.toilet.female";
    internal const string East = "ratlab.door.east", North = "ratlab.door.north", West = "ratlab.door.west";

    internal const string Small = "ratlab.candle.small", Long = "ratlab.candle.long";
    internal const string Relight = "ratlab.candle.relight";

    private static readonly TextTable Copy = new(typeof(ServiceAlerts), "service-alerts");
    private static readonly Dictionary<GameGoal, (string Station, Vector3 Point)> PendingCompletion = new();
    private static readonly Dictionary<string, float> QuietUntil = new();
    private static (GameGoal Goal, string Station, Vector3 Point, float Expires, int Before) _notice;
    private static float _nextNotice;

    internal static void Report(GameGoal goal, string station, Vector3 point, bool complete)
    {
        if (!Round.Active || GoalLock.Until > 0 || !ServiceTask.Revealed(goal))
            return;
        // 门在留缝时立即报警，给厨师留出打断时间，锁定后不补报旧位置。
        // 双炉、双厕和两桌吹烛的最后一步随原版结算报警。
        if (complete)
            PendingCompletion[goal] = (station, point);
        else
            Alert(station, point);
    }

    internal static void Settled(GameGoal goal)
    {
        if (!PendingCompletion.TryGetValue(goal, out var last))
            return;
        PendingCompletion.Remove(goal);
        Alert(last.Station, last.Point);
    }

    private static void Alert(string station, Vector3 point)
    {
        float now = Time.unscaledTime;
        if (QuietUntil.TryGetValue(station, out float until) && now < until)
            return;
        QuietUntil[station] = now + 3f;
        GameManager.instance.ShowAlertWithIdClientRpc(point, new FixedString64Bytes(station));
    }

    private static GameGoal? GoalFor(string station) => station switch
    {
        Kitchen or Storage => ServiceTask.Ovens,
        Male or Female => ServiceTask.Toilets,
        Small or Long => ServiceTask.Candles,
        Relight => ServiceTask.Relight,
        East or North or West => ServiceTask.Doors,
        _ => null
    };

    // 最后一次警报随结算到达，此时任务已从揭晓栏移走。只认本局已公开的机关。
    internal static string Source(string station, Vector3 point)
    {
        if (GoalFor(station) is not GameGoal goal || !LocalView.InMatch || !ServiceTask.IsCustom(goal) ||
            (!ServiceTask.Revealed(goal) && !GameManager.instance.GoalCompleted(goal)))
            return null;
        if (station == Storage && (Seating.AnnexOven(Restaurant.Layout) || !StorageAt(point)))
            return "ratlab.oven";
        return station == Relight ? Long : station;
    }

    private static bool StorageAt(Vector3 point)
    {
        if (Round.Active)
            return true;
        var ovens = OvenPair.Find();
        return OvenPair.Ready(ovens) && (ovens[1].transform.position - point).sqrMagnitude <= .0001f;
    }

    // 原版 RPC 自行决定谁能听到警报、看到方向。双方文字等本局进度确认后再显示，
    // 不从快照猜测谁刚操作过，也不在晚加入时重放此前的提示。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertWithIdClientRpc))]
    private static void Heard(GameManager __instance, Vector3 worldPos, FixedString64Bytes id)
    {
        if (__instance != GameManager.instance || (!Round.Active && !LocalView.InMatch) ||
            Time.unscaledTime < _nextNotice)
            return;
        string station = id.ToString();
        // 第二支吹灭时只提醒厨师。鼠队看任务栏切到打火机，不额外弹字。
        if (GoalFor(station) is not GameGoal goal ||
            station == Relight && __instance.GetControlledPlayerController() is not ChefController)
            return;
        if (ServiceTask.Revealed(goal))
            _notice = (goal, station, worldPos, Time.unscaledTime + 1.6f, ServiceTask.Status(goal));
    }

    internal static void Notify()
    {
        if (_notice.Station == null)
            return;
        float now = Time.unscaledTime;
        int status = ServiceTask.Status(_notice.Goal);
        if (now >= _notice.Expires || !ServiceTask.Revealed(_notice.Goal) ||
            (_notice.Goal == ServiceTask.Toilets && status == TaskProgress.ToiletsDone))
        {
            _notice = default;
            return;
        }
        // 每侧能连续收纸。只有报警这一侧的计数增加，才显示新的双侧进度。
        bool active = _notice.Station switch
        {
            Small => status == 1,
            Long => status == 2,
            Relight => status == 2,
            Kitchen => status == (int)OvenProgress.Kitchen,
            Storage => status == (int)OvenProgress.Storage,
            Male => TaskProgress.Male(status) > TaskProgress.Male(_notice.Before),
            Female => TaskProgress.Female(status) > TaskProgress.Female(_notice.Before),
            _ => status is 1 or >= 11 and <= TaskProgress.DoorMax
        };
        if (!active)
            return;
        // 客机先读进度、后应用同一帧的摆位。库房炉还没搬到报警点时，等下帧再取房名。
        if (_notice.Station == Storage && !StorageAt(_notice.Point))
            return;
        Panel.Notify(_notice.Station switch
        {
            Male or Female => Copy.Format(_notice.Station, TaskProgress.Male(status), TaskProgress.Female(status), TaskProgress.PerToilet),
            Storage when RestaurantMap.RoomName(Location.StorageRoom, oven: true) is string name => Copy.Format("ratlab.oven.storage.room", name),
            _ => Copy[_notice.Station]
        });
        _notice = default;
        _nextNotice = now + 4f;
    }

    internal static void Reset()
    {
        PendingCompletion.Clear();
        QuietUntil.Clear();
        _notice = default;
        _nextNotice = 0;
    }
}
