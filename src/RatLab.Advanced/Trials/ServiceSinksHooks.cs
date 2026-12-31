using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static partial class ServiceSinks
{
    private static Station Find(OpenFaucetInteractable tap) =>
        tap == _kitchen.Tap ? _kitchen : tap == _restroom.Tap ? _restroom : null;

    // 只绕开原生单侧累计。水面、出水动画和循环音效都在同一个 Update 中，仍要在房主端播放。
    [HarmonyTranspiler, HarmonyPatch(typeof(SinkOverflow), nameof(SinkOverflow.Update))]
    private static IEnumerable<CodeInstruction> Fill(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.PropertyGetter(typeof(NetworkBehaviour), nameof(NetworkBehaviour.IsOwner)),
            AccessTools.Method(typeof(ServiceSinks), nameof(StockFill)));

    private static bool StockFill(NetworkBehaviour sink) =>
        sink.IsOwner && (_hold == null || sink != _kitchen.Sink && sink != _restroom.Sink);

    // 原版水槽一旦满了便允许任意角色开关。两边放水始终只允许鼠开，厨师能关。
    [HarmonyPrefix, HarmonyPatch(typeof(OpenFaucetInteractable), nameof(OpenFaucetInteractable.CanBeInteractedBy))]
    private static bool Offer(OpenFaucetInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!Selected)
            return true;
        __result = Visible && Find(__instance) is Station station &&
            (po is RatController || po is ChefController && station.Open);
        return false;
    }

    // 先核对真实发送者和手柄，再让原版执行一次。关阀前先结算已经走满的时间。
    [HarmonyPrefix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static bool BeforeToggle(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams,
        out (Station Station, PlayerController Actor, bool Open) __state)
    {
        __state = default;
        if (!Selected)
            return true;
        if (!Plugin.Active || _hold == null || !target.IsServer || GoalLock.Until > 0 || !Visible ||
            target is not OpenFaucetInteractable tap || Find(tap) is not Station station)
            return false;
        var actor = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        int position = reader.Position;
        if ((!station.Open && actor is not RatController) || !ServiceGoals.InReach(actor, station.Hit.bounds.center) ||
            !ServiceGoals.ReadAndMatchActor(reader, actor))
            return false;
        _hold.Observe(Now, BothOpen);
        if (_hold.Done)
            return false;
        reader.Seek(position);
        __state = (station, actor, station.Open);
        return true;
    }

    // 同一帧关了又开也须更新完成者，不能只在下一帧轮询两个开关。
    [HarmonyPostfix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static void AfterToggle((Station Station, PlayerController Actor, bool Open) __state)
    {
        var (station, actor, before) = __state;
        if (station == null || _hold == null || !station.Current || station.Open == before)
            return;
        bool both = BothOpen;
        _last = both ? actor as RatController : null;
        _hold.Observe(Now, both, _last);
    }
}
