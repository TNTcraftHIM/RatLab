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

    // 等正式入场的 finally 处理完枪和场地再交接。单人房的两具身体共用一个连接，
    // 在首份个人帧前归还占用，换到陪练的靶道，再用原枪判定射击。
    [HarmonyPostfix, HarmonyPatch(typeof(Duel), "Enter")]
    private static void Enter(bool __result, Gunslinger ____role, RatController ____rat)
    {
        if (!__result || !Active || ____rat != Target)
            return;
        Locked = false;
        Duel.Cancel(____role);
        Duel.Reset();
        if (DuelGun.BeginRange())
            DuelLab.Start(____rat);
    }

    // 本机陪练共用一条连接。命中停留交给正式的控制与移动补丁同时停住双方。
    [HarmonyPostfix, HarmonyPatch(typeof(Movement), nameof(Movement.Paused))]
    private static void Pause(PlayerController player, ref bool __result)
    {
        if (Active && DuelLab.HitPause && (player == Exercises.Chef || player == Target))
            __result = true;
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
