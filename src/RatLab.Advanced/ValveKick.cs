using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 两种原版请求都只翻转开关。在房主的接收端核对操作者，等原版确实关阀才回退。
[HarmonyPatch]
internal static class ValveKick
{
    private static uint Closing(Interactable tap, GameGoal goal, Vector3 point, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (!tap.IsServer || !tap.IsSpawned || !TaskKick.CanKick(goal) ||
            Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) is not ChefController chef ||
            chef.IsBotVar.Value || !ServiceGoals.InReach(chef, point))
            return 0;

        int position = reader.Position;
        try
        {
            return ServiceGoals.ReadAndMatchActor(reader, chef) ? Session.Epoch : 0;
        }
        finally
        {
            reader.Seek(position);
        }
    }

    // 开关回调可能同步换局。累计量已到目标时，保留尚未结算的完成结果。
    private static float Loss(uint epoch, GameGoal goal, float current, float limit) =>
        epoch == Session.Epoch && current < limit && TaskKick.CanKick(goal)
            ? TaskKickRules.Loss(current, TaskKick.Count(goal)) : 0f;

    [HarmonyPrefix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static void BeforeWater(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams,
        out (uint Epoch, SinkOverflow Sink) __state)
    {
        var tap = (OpenFaucetInteractable)target;
        var sink = tap.GetComponentInParent<SinkOverflow>();
        __state = sink && sink.IsOpenVar.Value && tap.GetComponent<Collider>() is { } hit
            ? (Closing(tap, sink.GameGoal, hit.bounds.center, reader, rpcParams), sink) : default;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(OpenFaucetInteractable), "__rpc_handler_1907421309")]
    private static void AfterWater((uint Epoch, SinkOverflow Sink) __state)
    {
        var (epoch, sink) = __state;
        if (epoch == 0 || !sink || !sink.IsSpawned || sink.IsOpenVar.Value || sink.IsOverflownVar.Value)
            return;
        float current = sink.FillAmountVar.Value;
        float loss = Loss(epoch, sink.GameGoal, current, 1f);
        if (loss <= 0f)
            return;
        sink.FillAmountVar.Value = current - loss;
        if (epoch == Session.Epoch && sink && sink.FillAmountVar.Value < current)
            TaskKick.Record(sink.GameGoal);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapInteractable), "__rpc_handler_3004362759")]
    private static void BeforeBeer(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams, out uint __state)
    {
        var tap = (BeerTapInteractable)target;
        __state = tap.IsOpenVar.Value ? Closing(tap, GameGoal.EmptyBeerTaps, tap.transform.position, reader, rpcParams) : 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BeerTapInteractable), "__rpc_handler_3004362759")]
    private static void AfterBeer(NetworkBehaviour target, uint __state)
    {
        var tap = (BeerTapInteractable)target;
        if (__state == 0 || !tap || !tap.IsSpawned || tap.IsOpenVar.Value)
            return;
        var bar = tap.GetComponentInParent<BeerTapGoal>();
        if (!bar || !bar.IsSpawned || bar.IsCompleted)
            return;
        // 三个把手共用原版酒桶的累计秒数和同一个任务的回退次数。
        float loss = Loss(__state, bar.GameGoal, bar.TimeOpenAmount, GameDifficultySettings.Current.BeerTapOpenTime);
        if (loss <= 0f)
            return;
        bar.TimeOpenAmount -= loss;
        TaskKick.Record(bar.GameGoal);
    }
}
