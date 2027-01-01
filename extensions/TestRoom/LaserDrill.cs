using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 冲刺键走正式的枪手画面、选鼠、激光与房主复核。只有本地陪练没有第二个网络连接。
[HarmonyPatch]
internal static class LaserDrill
{
    internal static readonly PracticeEntry Entry = new("laser", () => TestCatalog.LaserTitle, () => Active, () =>
    {
        Room.StartTrial(ChefTrial.Duel);
        return Active;
    });

    internal static RatController Target { get; private set; }
    internal static bool Active => Room.Trial == ChefTrial.Duel && Target;
    internal static bool Aiming => Active && !DuelLab.Target && !Locked;
    internal static bool Locked { get; private set; }

    internal static void Start()
    {
        if (!Exercises.Chef.IsControlled)
            Exercises.SwitchSide();
        Target = Exercises.Mice[1];
        // 复用瞄准圈遮挡检查的开阔站位。选鼠、套圈和按键都走枪手本人的画面。
        RoomChecks.RingPlace(Target, RoomChecks.RingRat, RoomChecks.RingChef);
        Physics.SyncTransforms();
        Exercises.FaceChef(RoomChecks.RingChef, Target.CharacterController.bounds.center);
        DuelGun.Equip();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DuelAim), nameof(DuelAim.Eligible))]
    private static bool LocalTarget(RatController rat, bool tube, ref bool __result)
    {
        if (!Active)
            return true;
        __result = rat == Target && DuelLab.CanTarget(rat, tube);
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Duel), nameof(Duel.Begin))]
    private static void Lock(bool __result)
    {
        if (Active && __result)
            Locked = true;
    }

    // 正式规则已经等瞄准圈收紧、复核双方和手里的原枪。单人房不能同时控制两具身体，
    // 在发出第一份联机状态之前归还占用，把这一对交给原有试射场。
    [HarmonyPostfix, HarmonyPatch(typeof(Gunslinger), nameof(Gunslinger.Entered))]
    private static void Enter(Gunslinger __instance, RatController rat)
    {
        if (!Active || rat != Target)
            return;
        Locked = false;
        Duel.Cancel(__instance);
        Duel.Reset();
        DuelLab.Start(rat);
    }

    internal static void Tick()
    {
        if (DuelLab.Target)
            DuelLab.Tick();
        else
        {
            // 收圈期间目标失效时，正式规则已拒绝进场，允许下一次瞄准。
            if (!DuelMark.Lit)
                Locked = false;
            DuelGun.KeepEquipped();
        }
    }

    internal static void End()
    {
        Target = null;
        Locked = false;
        Duel.Reset();
        // 和正式换局一样，由 FieldEffects.Clear 收走枪上的瞄准器。
        LocalView.Receive(default);
    }
}
