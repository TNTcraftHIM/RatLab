using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Collections;
using UnityEngine;
using RelightTask = RatLab.Advanced.Relight;

namespace RatLab.Advanced;

// 只发原生机关坐标。相同 ID 的原版警报只会续时，不会改位置，所以每处各用一个 ID。
[HarmonyPatch]
internal static class ServiceAlerts
{
    internal const string Kitchen = "ratlab.oven.kitchen", Storage = "ratlab.oven.storage";
    internal const string Male = "ratlab.toilet.male", Female = "ratlab.toilet.female";
#if RATLAB_TRIALS
    internal const string East = "ratlab.door.east", North = "ratlab.door.north", West = "ratlab.door.west";
    internal const string Small = "ratlab.candle.small", Long = "ratlab.candle.long";
#endif
    internal const string Relight = "ratlab.candle.relight";
    internal const string Paper = "ratlab.paper.dispenser";
    internal const string Flour = "ratlab.flour", Napkins = "ratlab.napkins";

    private static readonly TextTable Copy = new(typeof(ServiceAlerts), "service-alerts");
    private static readonly Dictionary<GameGoal, (string Station, Vector3 Point)> PendingCompletion = new();
    private static readonly Dictionary<(string Station, Vector3 Point), float> QuietUntil = new();
    private static (GameGoal Goal, string Station, Vector3 Point, float Expires, int Before) _notice;
    private static float _nextNotice;

    internal static void Report(GameGoal goal, string station, Vector3 point, bool complete)
    {
        if (!Round.Active || GoalLock.Until > 0 || !ServiceTask.Revealed(goal))
            return;
        // 最后一步随原版结算报警，避免未扣星就提前提示完成。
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
        // 抽纸跟原版服务铃一样次次都报。同一个叹号还在时，原版只重新计时，不会叠。
        // 下一袋或下一团可能在别处，同一支桌烛上接连烧纸仍只报一次。
        var key = (station, station is Flour or Napkins ? point : default);
        if (station != Paper && QuietUntil.TryGetValue(key, out float until) && now < until)
            return;
        QuietUntil[key] = now + 3f;
        if (station == Flour)
            station += "." + FlourTask.Count(FlourTask.Status);
        else if (station == Napkins)
            station += "." + NapkinTask.Status;
        GameManager.instance.ShowAlertWithIdClientRpc(point, new FixedString64Bytes(station));
    }

    private static GameGoal? GoalFor(string station) => station switch
    {
        Kitchen or Storage => ServiceTask.Ovens,
        Male or Female => ServiceTask.Toilets,
        Relight => ServiceTask.Relight,
        Paper => ServiceTask.Paper,
        Flour => ServiceTask.Flour,
        Napkins => ServiceTask.Napkins,
#if RATLAB_TRIALS
        Small or Long => ServiceTask.Candles,
        East or North or West => ServiceTask.Doors,
#endif
        _ => null
    };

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
        // 原版警报和本局进度可能先后到达。按警报中的次数等对应进度，不能再把已收到的进度当作上一步。
        int step = 0;
        if (station.Length > 2 && station[^2] == '.' && station[^1] is >= '1' and <= '9')
        {
            step = station[^1] - '0';
            station = station.Substring(0, station.Length - 2);
            if (station is not (Flour or Napkins))
                return;
        }
        // 吹够时只提醒厨师。鼠队看任务栏切到打火机，不额外弹字。
        // 抽纸连着报二十次，跟原版服务铃一样只留叹号，不弹字。
        if (GoalFor(station) is not GameGoal goal || station == Paper || (step == 0 && station is Flour or Napkins) ||
            station == Relight && __instance.GetControlledPlayerController() is not ChefController)
            return;
        if (ServiceTask.Revealed(goal))
            _notice = (goal, station, worldPos, Time.unscaledTime + 1.6f, step == 0 ? ServiceTask.Status(goal) : step - 1);
    }

    internal static void Notify()
    {
        if (_notice.Station == null)
            return;
        float now = Time.unscaledTime;
        int status = ServiceTask.Status(_notice.Goal);
        if (_notice.Goal == ServiceTask.Flour)
            status = FlourTask.Count(status);
        if (now >= _notice.Expires || !ServiceTask.Revealed(_notice.Goal) ||
            (_notice.Goal == ServiceTask.Toilets && status == TaskProgress.ToiletsDone))
        {
            _notice = default;
            return;
        }
        // 每侧能连续收纸。只有报警这一侧的计数增加，才显示新的双侧进度。
        bool active = _notice.Station switch
        {
#if RATLAB_TRIALS
            Small => status == 1,
            Long => status == 2,
            East or North or West => status is 1 or >= 11 and <= TaskProgress.DoorMax,
#endif
            Relight => status == RelightTask.Required,
            Kitchen => status == (int)OvenProgress.Kitchen,
            Storage => status == (int)OvenProgress.Storage,
            Male => TaskProgress.Male(status) > TaskProgress.Male(_notice.Before),
            Female => TaskProgress.Female(status) > TaskProgress.Female(_notice.Before),
            Flour => status == _notice.Before + 1 && status < FlourTask.Required,
            Napkins => status == _notice.Before + 1 && status < NapkinTask.Required,
            _ => false
        };
        if (!active)
            return;
        // 客机先读进度、后应用同一帧的摆位。库房炉还没搬到报警点时，等下帧再取房名。
        if (_notice.Station == Storage && !StorageAt(_notice.Point))
            return;
        Panel.Notify(_notice.Station switch
        {
            Male or Female => Copy.Format(_notice.Station, TaskProgress.Male(status), TaskProgress.Female(status), TaskProgress.PerToilet),
            Relight => Copy.Format(Relight, status),
            Flour => Copy.Format(Flour, status, FlourTask.Required),
            Napkins => Copy.Format(Napkins, status, NapkinTask.Required),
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
