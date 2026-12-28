using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 只在独立单机课启用。原目标仍自行累计、认定完成和记录最后开酒头的人。
[HarmonyPatch]
internal static class LastCallLesson
{
    internal const GameGoal Goal = GameGoal.EmptyBeerTaps;
    internal static BeerTapGoal Beer { get; private set; }
    internal static BeerTapInteractable Tap { get; private set; }
    internal static AlcoholInteractable Stream { get; private set; }
    private static int _shown, _creditedFrame;
    private static RatController Rat => Exercises.Mice[0];
    private static bool Zh => TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)";
    private static bool Local => Room.LocalLesson(TaskLesson.LastCall);
    internal static bool Active => Local && Beer && Beer.IsSpawned && Beer.IsServer && Beer.isActiveAndEnabled &&
        !GameManager.instance.InTestModeVar.Value;
    internal static float Limit => GameDifficultySettings.Current.BeerTapOpenTime;
    private static bool Late => Beer.TimeOpenAmount >= .8f * Limit;
    private static int Percent => Beer.IsCompleted ? 100 : Mathf.Clamp(Mathf.FloorToInt(Beer.TimeOpenAmount * 100f / Limit), 0, 99);
    internal static string DrinkHint => Zh ? "喝一口加快进度（会醉）" : "Drink to speed up the pour";
    internal static string FullHint => Zh ? "已经喝醉，再喝也不会加速" : "Fully drunk. No extra progress";

    [HarmonyPrepare]
    private static bool Prepare() => Room.Lesson == TaskLesson.LastCall;

    internal static void Restart()
    {
        if (!Begin())
            Room.Toast(Zh ? "没有找到可用的酒头。按 R 重试" : "No usable taps. Press R to retry.");
    }

    internal static bool Begin()
    {
        if (!Local)
            return false;
        Room.Select(Course.Sprint);
        Beer = null;
        Tap = null;
        Stream = null;
        var beer = Object.FindAnyObjectByType<BeerTapGoal>();
        if (!beer || !beer.IsSpawned || !beer.IsServer || !beer.isActiveAndEnabled || !(Limit > 0))
            return false;
        var taps = beer.GetComponentsInChildren<BeerTapInteractable>().OrderBy(t => t.transform.position.z).ToArray();
        if (taps.Length != 3 || taps.Any(t => !t.IsSpawned || !t.isActiveAndEnabled ||
            !t.GetComponentInChildren<AlcoholInteractable>()))
            return false;

        Beer = beer;
        Tap = taps[1];
        Stream = Tap.GetComponentInChildren<AlcoholInteractable>();
        foreach (var tap in taps)
            if (tap.IsOpenVar.Value)
                tap.StartInteract(Exercises.Chef);
        Beer.TimeOpenAmount = 0;
        Beer.CompletedBy = null;
        Beer.IsCompletedVar.Value = false;
        _shown = _creditedFrame = -1;
        RoomChecks.StartGoals(Goal);
        if (!PlaceAtBar())
            return false;
        NativeHud.Say(Zh ? "放到 80% 后，喝酒能加快进度    T 对准    V 换边    R 重练" :
            "At 80%, drink to speed up the pour.    T aim    V switch    R retry", 6);
        return true;
    }

    internal static void Input(InputController input)
    {
        if (input.GetKeyDown(Key.R))
            Restart();
        else if (Active && input.GetKeyDown(Key.V))
            SwitchSide();
        else if (Active && input.GetKeyDown(Key.T))
            Focus();
    }

    internal static void SwitchSide()
    {
        if (!Active || Exercises.Chef.HeldRat || Rat.IsHeldByChef || Rat.IsStunnedOrDead() || Rat.EnteredObject)
            return;
        // 原版优先抓准星前的鼠。换厨师前让鼠站到同一块接酒盘的侧边，保留真实抓取碰撞。
        if (Rat.IsControlled && Stream && RatStatus.CanLocate(Rat) && !Rat.HeldObject)
            Stand(.43f);
        Exercises.SwitchSide();
        Focus();
        NativeHud.Say(Exercises.Chef.IsControlled
            ? Zh ? "对准开着的酒头关酒    V 切回老鼠" : "Close an open tap. V returns to the rat."
            : Zh ? "T 对准中间酒头或酒流    V 切换厨师    R 重练" : "T aim    V switch to chef    R retry", 3);
    }

    // 只调整练习者的站位与朝向。原版仍以射线、碰撞体和当前交互键决定可用动作。
    internal static void Focus()
    {
        if (!Active || !Tap || !Stream)
            return;
        if (Exercises.Chef.IsControlled)
        {
            Exercises.FaceBar(Nozzle);
            return;
        }
        if (!Rat.IsControlled || !RatStatus.CanLocate(Rat) || Rat.HeldObject)
            return;
        PlaceAtBar();
    }

    private static Vector3 Nozzle => Stream.transform.position + Vector3.up * .184f;

    private static bool PlaceAtBar()
    {
        if (!Rat.IsControlled || Rat.IsHeldByChef || Rat.IsStunnedOrDead() || Rat.EnteredObject || !Stand(0))
            return false;
        Vector3 target = Tap.IsOpenVar.Value ? Stream.transform.position : Nozzle;
        var eye = Rat.FirstPersonCameraPosition;
        eye.rotation = Quaternion.LookRotation(target - eye.position);
        GameCamera.instance.HardsetPosition();
        return true;
    }

    private static bool Stand(float offset)
    {
        Vector3 point = Stream.transform.position + Vector3.left * .19f + Vector3.back * offset;
        var hits = Physics.RaycastAll(point + Vector3.up * .5f, Vector3.down, .85f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore);
        // 重开时旋转中的把手可能在托盘上方。只认真实的接酒盘。
        var floor = hits.FirstOrDefault(h => h.collider.name == "beer_holes" &&
            h.normal.y > .85f && Mathf.Abs(h.point.y - 1.441f) <= .06f);
        if (!floor.collider)
        {
            Room.Trace($"LAST CALL no tray at {point:F3}: {string.Join(",", hits.Select(h => h.collider.name))}");
            return false;
        }
        Rat.TeleportTo(floor.point + Vector3.up * .125f, Quaternion.LookRotation(Vector3.right));
        Physics.SyncTransforms();
        return true;
    }

    private static BeerTapInteractable Source(AlcoholInteractable stream)
    {
        if (!Active || !stream || !stream.isActiveAndEnabled || !stream.IsSpawned ||
            stream.GetComponentInParent<BeerTapGoal>() != Beer)
            return null;
        var tap = stream.GetComponentInParent<BeerTapInteractable>();
        return tap && tap.isActiveAndEnabled && tap.IsSpawned ? tap : null;
    }

    internal static bool Open(AlcoholInteractable stream) =>
        Source(stream) is { } tap && tap.IsOpenVar.Value && !Beer.IsCompleted &&
        ServiceTask.Revealed(Goal) && GoalLock.Until == 0;

    // 单机房主调用一次原生瞬时交互，DrinkServerRpc 在返回前已执行。
    // 不在 RPC 的发送和接收两条路径分别记数，不根据已跨帧衰减的醉意猜测喝了几口。
    [HarmonyPrefix, HarmonyPatch(typeof(AlcoholInteractable), nameof(AlcoholInteractable.CompleteInstantInteraction))]
    private static void Before(AlcoholInteractable __instance, PlayerController po, out float __state)
    {
        __state = -1;
        if (_creditedFrame == Time.frameCount || !Open(__instance) || !Late || po != Rat ||
            !Rat.CanControlCharacter() || !RatStatus.CanLocate(Rat) || !Rat.PossibleInteractables.Contains(__instance))
            return;
        __state = Rat.DrunkAmountVar.Value;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), nameof(AlcoholInteractable.CompleteInstantInteraction))]
    private static void After(AlcoholInteractable __instance, PlayerController po, float __state)
    {
        if (__state < 0 || _creditedFrame == Time.frameCount || !Open(__instance) || po != Rat || !Rat.IsControlled)
            return;
        float amount = Bonus(Beer.TimeOpenAmount, Limit, __state, Rat.DrunkAmountVar.Value);
        if (!(amount > 0))
            return;
        _creditedFrame = Time.frameCount;
        Beer.TimeOpenAmount = Mathf.Min(Limit, Beer.TimeOpenAmount + amount);
        NativeHud.Say(Zh ? $"喝下尾酒，进度 +{amount / Limit:P1}" : $"Last pour +{amount / Limit:P1}", 1);
    }

    internal static float Bonus(float progress, float limit, float before, float after)
    {
        if (!(limit > 0 && progress >= .8f * limit && progress < limit))
            return 0;
        float gain = Mathf.Clamp01(after) - Mathf.Clamp01(before);
        return gain > 0 ? Mathf.Min(limit - progress, Mathf.Min(2, 10 * gain)) : 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), nameof(AlcoholInteractable.GetText))]
    private static void Label(AlcoholInteractable __instance, PlayerController po, ref string __result)
    {
        if (!Open(__instance) || po != Rat)
            return;
        __result = Rat.DrunkAmountVar.Value >= 1f ? FullHint : Late ? DrinkHint :
            Zh ? "喝酒（不到 80% 只会醉）" : "Drink (no boost before 80%)";
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void Caption(GameGoal goal, bool preferShort, ref string __result)
    {
        if (goal != Goal || !Active || Beer.IsCompleted || !ServiceTask.Revealed(Goal))
            return;
        string action = Late ? Zh ? "对准酒流喝尾酒" : "Drink from the stream"
            : Zh ? "放到 80% 再喝" : "Drink at 80%";
        __result = Zh ? $"• 放空啤酒 {Percent}% · {action}" : $"• Drain the keg {Percent}% · {action}";
        if (!preferShort)
            __result += Zh ? "\n醉满无加成，厨师能关酒头" : "\nNo boost at full drunkenness. The chef can close taps.";
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void Refresh(PlanElement __instance, ref bool ___textCreated)
    {
        if (__instance.MyGoal != Goal || !Active || _shown == Percent)
            return;
        if (_shown is >= 0 and < 80 && Late && !Beer.IsCompleted && Rat.IsControlled && ServiceTask.Revealed(Goal))
            NativeHud.Say(Zh ? "已经放到 80%，对准酒流喝一口    T 对准" : "80% drained. Aim at the stream to drink.    T aim", 2);
        _shown = Percent;
        ___textCreated = false;
        GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();
    }
}

internal static partial class Exercises
{
    internal static void FaceBar(Vector3 nozzle) => FaceChef(Floor(nozzle + Vector3.left * 1.05f), nozzle);
}
