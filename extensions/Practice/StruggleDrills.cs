using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static Job StruggleJob { get; private set; } = Job.Fighter;

    private static void PrepareStruggle()
    {
        // 厨师在两侧都能挪步的空地站定。抓持、按键计次与偏转均走原来的动作。
        var at = Floor(_center + Vector3.left * .73f + Vector3.back * .66f);
        var target = Floor(at + Vector3.left * 1.82f);
        Chef.ControllingClientIdVar.Value = VesselSeat;
        FaceRat(Rat, target, at + Vector3.up * .34f);
        FaceChef(at, target);
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(at + Vector3.forward * 1.1f + Vector3.right * ((i - 1) * .65f)), at);
        Physics.SyncTransforms();
        Hold(Rat);
    }

    internal static void StruggleG()
    {
        if (Room.Current != Course.Struggle || !Round.Active)
            return;
        StruggleJob = StruggleJob == Job.Fighter ? Job.None : Job.Fighter;
        Room.Select(Course.Struggle);
    }

    internal static void StruggleY()
    {
        if (!Round.Active || Room.Current is not (Course.Struggle or Course.Escort))
            return;
        if (Chef.HeldRat == Rat)
            Rat.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(Rat), new(Chef));
        else if (Rat.HeldObject)
            Room.Toast("先放下手里的东西");
        else if (Capture.BlockSecondsLeft(Chef.OwnerClientId) > 0)
            Room.Toast("刚刚挣脱，稍后再按 Y");
        else if (!Chef.IsHoldingItem && RatStatus.CanLocate(Rat))
            Hold(Rat);
    }

    internal static (string Goal, string Hint) StruggleLesson(string taunt)
    {
        bool fighter = StruggleJob == Job.Fighter;
        string mode = fighter ? "G 换普通鼠" : "G 换格斗家";
        if (!Rat.IsHeldByChef)
            return (fighter && Jobs.State(Rat).BoostUntil > Rat.NetworkManager.ServerTime.Time
                ? "已脱身，趁爆发冲出去" : "按 Y 让厨师抱起你", mode + "    R 重练");
        string hint = mode + "    Y 让厨师放手";
        if (!fighter)
            return ($"普通鼠 · 连按 {taunt}，每两下拉偏一次", hint);
        var state = Jobs.State(Rat);
        if (state.Wait > 0 || state.EscapeLock > 0)
            return ($"挣脱冷却中，仍可连按 {taunt} 拉扯", hint);
        return ($"格斗家 · 连按 {taunt} {Struggle.Required} 次挣脱", hint);
    }
}
