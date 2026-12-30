using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal enum BowlPhase { None, Choosing, Lifting, Chasing }
internal enum BowlResult { None, Caught, Wrong, Timeout, Escaped, Cancelled }

// 单人练习使用原版身体、物权和语音。原桌面玩法的专项继续走联机版本的调用链。
[HarmonyPatch]
internal static class BowlRound
{
    internal static readonly bool Requested = !Room.HasArg("-ratlab-gamble-check");
    internal static bool Enabled => Requested && Room.GamblerLesson;
    internal static bool Active => Phase != BowlPhase.None;
    internal static BowlPhase Phase { get; private set; }
    internal static BowlResult Result { get; private set; }
    internal static double Until { get; private set; }
    internal static double ResultUntil { get; private set; }
    internal static int Answer { get; private set; }
    internal static int Choice { get; private set; }
    internal static ChefController Chef => Exercises.Chef;
    internal static RatController Rat => Exercises.Mice[0];
    private static (Vector3 Point, float Yaw, Quaternion Look, ChefMovementState Posture) _cook;
    private static (Vector3 Point, Quaternion Look, bool First) _mouse;
    private static double Now => Chef.NetworkManager.ServerTime.Time;

    [HarmonyPrepare]
    private static bool Prepare() => Requested;

    // 沿用 ChefSkills.Begin 的按键、冷却、空手检查和成功结算，不同时发起普通猜牌。
    [HarmonyPrefix, HarmonyPatch(typeof(Gamble), nameof(Gamble.Start))]
    private static bool Open(ChefController chef, ref bool __result)
    {
        if (!Enabled)
            return true;
        __result = Room.Ready && !Active && chef == Chef && chef.IsControlled && Gamble.CanUse(chef) &&
            RatStatus.CanLocate(Rat) && RatStatus.CanDropForMove(Rat) && Enter();
        return false;
    }

    private static bool Enter()
    {
        bool ready = false;
        try
        {
            if (!BowlStage.Ensure() || !BowlProps.Build() || !DuelGuard.Release(Rat))
                return false;
            var body = Chef.CharacterController.transform;
            _cook = (body.position, body.eulerAngles.y, Chef.CameraPositionTransform.localRotation, Chef.MovementStateVar.Value);
            _mouse = (Rat.CharacterController.transform.position, Rat.FirstPersonCameraPosition.rotation, Rat.InFirstPersonVar.Value);
            Result = BowlResult.None;
            ResultUntil = 0;
            Choice = 0;
            Answer = Random.Range(1, 4);
            Phase = BowlPhase.Choosing;
            Exercises.BowlChefView();
            Chef.MovementStateVar.Value = ChefMovementState.Default;
            DuelView.MoveChef(Chef, DuelView.Spawn(Chef, BowlStage.ChefSpawn), BowlStage.ChefYaw, Quaternion.Euler(14, 0, 0));
            DuelView.MoveRat(Rat, BowlProps.RatFoot(Answer), Quaternion.LookRotation(Vector3.back));
            Physics.SyncTransforms();
            if (!BowlProps.Enter(Rat, Answer))
                return false;
            // 原生显隐在鼠的下一次 Update 才刷新，先消掉入场首帧的破绽。
            Rat.AllVisuals.gameObject.SetActive(false);
            Until = Now + Tuning.Current.GambleSeconds;
            ready = true;
            return true;
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
            return false;
        }
        finally
        {
            if (!ready)
                Finish(BowlResult.Cancelled);
        }
    }

    // 保留原生准星、距离、按键和物权变化。揭开和抓鼠必须分别有一次真实的交互按下。
    [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
    private static void Candidates(PlayerController __instance)
    {
        if (!Active || (__instance != Chef && __instance != Rat))
            return;
        var actions = __instance.PossibleInteractables;
        if (__instance != Chef || !Chef.IsControlled || Chef.IsHoldingItem || Now >= Until)
        {
            actions.Clear();
            return;
        }
        for (int i = actions.Count - 1; i >= 0; i--)
        {
            var action = actions[i];
            if (Phase == BowlPhase.Choosing && action is PickUpInteractable item &&
                (item == BowlProps.Item(1) || item == BowlProps.Item(2) || item == BowlProps.Item(3)))
                continue;
            if (Phase == BowlPhase.Chasing && action is RatPickupInteractable pickup && pickup.Rat == Rat)
                continue;
            actions.RemoveAt(i);
        }
    }

    // 原版 LateUpdate 仍在遍历交互列表。下一次 Update 核实持有结果后再放碗或拆场。
    internal static void Tick()
    {
        if (!Active)
            return;
        if (!Enabled || !Chef || !Chef.IsSpawned || !Rat || !Rat.IsSpawned || Rat.IsStunnedOrDead() ||
            !BowlStage.Contains(Chef.CharacterController.transform.position) ||
            !BowlStage.Contains(Rat.CharacterController.transform.position))
        {
            Finish(BowlResult.Cancelled);
            return;
        }
        double now = Now;
        switch (Phase)
        {
            case BowlPhase.Choosing:
                Choice = BowlProps.HeldBy(Chef);
                if (Choice != 0)
                {
                    if (Choice == Answer ? !BowlProps.Revealed(Chef, Rat, Choice) : !Covered())
                    {
                        Finish(BowlResult.Cancelled);
                        break;
                    }
                    Phase = BowlPhase.Lifting;
                    Until = now + .15;
                }
                else if (!Covered())
                    Finish(BowlResult.Cancelled);
                else if (now >= Until)
                    Finish(BowlResult.Timeout);
                break;
            case BowlPhase.Lifting:
                if (now < Until)
                    break;
                if (BowlProps.HeldBy(Chef) != Choice || !BowlProps.Drop(Chef))
                    Finish(BowlResult.Cancelled);
                else if (Choice != Answer)
                    Finish(BowlResult.Wrong);
                else
                {
                    Phase = BowlPhase.Chasing;
                    Until = now + 1.4;
                }
                break;
            case BowlPhase.Chasing:
                if (Chef.HeldRat == Rat && Rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == Chef)
                    Finish(BowlResult.Caught);
                else if (now >= Until)
                    Finish(BowlResult.Escaped);
                break;
        }
    }

    private static bool Covered() => BowlProps.At(Answer) && Rat.EnteredObject == BowlProps.At(Answer) &&
        BowlProps.At(Answer).EnteredBy == Rat;

    private static void Finish(BowlResult result)
    {
        bool restore = Active && Round.Active;
        Phase = BowlPhase.None;
        Until = 0;
        Result = result;
        ResultUntil = restore && Chef ? Now + 1.25 : 0;
        try
        {
            if (restore && Rat && Rat.IsSpawned)
                BowlProps.Leave(Rat);
            BowlProps.Clear();
            if (!restore || !Chef || !Chef.IsSpawned || !Rat || !Rat.IsSpawned)
                return;
            Exercises.BowlChefView();
            Chef.MovementStateVar.Value = _cook.Posture;
            DuelView.MoveChef(Chef, _cook.Point, _cook.Yaw, _cook.Look);
            // 抓到的鼠只随原生手部锚点回去，不能先把它发回旧鼠位。
            if (!Rat.IsHeldByChef)
            {
                Rat.AllVisuals.gameObject.SetActive(true);
                Rat.InFirstPersonVar.Value = _mouse.First;
                DuelView.MoveRat(Rat, _mouse.Point, _mouse.Look);
            }
            Physics.SyncTransforms();
            Room.Refresh();
        }
        finally
        {
            BowlStage.Clear();
        }
    }

    internal static void Reset()
    {
        if (Active)
            Finish(BowlResult.Cancelled);
        Result = BowlResult.None;
        ResultUntil = 0;
        Answer = Choice = 0;
    }
}
