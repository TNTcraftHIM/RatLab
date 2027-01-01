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
        // 复用激光遮挡检查中验证过的无掩体站位。转身后就由玩家自己瞄准。
        RoomChecks.LaserPlace(Target, RoomChecks.LaserRat, RoomChecks.LaserChef);
        Physics.SyncTransforms();
        Exercises.FaceChef(RoomChecks.LaserChef, Target.CharacterController.bounds.center);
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

    // 正式规则已经等完光束、复核双方和手里的原枪。单人房不能同时控制两具身体，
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
            // 激光亮起后目标失效时，正式规则已拒绝进场，允许下一次瞄准。
            if (!DuelBeam.Lit)
                Locked = false;
            DuelGun.KeepEquipped();
        }
    }

    internal static void End()
    {
        Target = null;
        Locked = false;
        DuelBeam.Clear();
        Duel.Reset();
        LocalView.Receive(default);
    }
}
