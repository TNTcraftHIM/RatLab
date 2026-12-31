using HarmonyLib;
using RatLab.API;
using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static partial class ServicePour
{
    private static readonly TextTable Copy = new(typeof(ServicePour), "pour");

    private sealed partial class Station
    {
        internal RatController Opener;
    }

    private static int Index(Interactable target)
    {
        for (int i = 0; i < _stations.Length; i++)
        {
            var station = _stations[i];
            if ((target == station.Tap || target == station.Stream) && station.Current)
                return i;
        }
        return -1;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapInteractable), nameof(BeerTapInteractable.CanBeInteractedBy))]
    private static bool Offer(BeerTapInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!Selected)
            return true;
        __result = Visible && Index(__instance) >= 0 &&
            (__instance.IsOpenVar.Value ? po is RatController or ChefController :
                po is RatController && ServiceTask.Status(Goal) < MeteredPour.OverflowCode);
        return false;
    }

    // 原生开关 RPC 还会无条件重写放空酒桶的完成者。只在本卡独占把手时复用原开关、警报和音效。
    [HarmonyPrefix, HarmonyPatch(typeof(BeerTapInteractable), "__rpc_handler_3004362759")]
    private static bool Toggle(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (!Selected)
            return true;
        if (!Plugin.Active || _writing || _cup == null || _cup.Done || target is not BeerTapInteractable tap ||
            !tap.IsServer || GoalLock.Until > 0 || !Visible)
            return false;
        int index = Index(tap);
        var actor = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        bool open = !tap.IsOpenVar.Value;
        if (index < 0 || (open && actor is not RatController) || !ServiceGoals.InReach(actor, tap.transform.position) ||
            !ServiceGoals.ReadAndMatchActor(reader, actor))
            return false;
        long now = Now;
        if (!Advance(now) || _cup.Locked || (open && (_rearm || _cup.Overflow)))
            return false;
        _writing = true;
        try
        {
            tap.IsOpenVar.Value = open;
            if (tap.IsOpenVar.Value != open)
                return false;
            var rat = actor as RatController;
            if (_rearm)
                Advance(now);
            else if (_cup.ConfirmTap(now, index, open, rat?.NetworkObjectId))
            {
                if (open)
                    _stations[index].Opener = rat;
                else if (_cup.Done)
                    _last = rat ? rat : _stations[index].Opener;
            }
            if (open)
                GameManager.instance.ShowAlertWithIdClientRpc(tap.transform.position, new FixedString64Bytes("beer_tap"));
            tap.PlaySoundClientRpc(open);
        }
        finally
        {
            _writing = false;
        }
        return false;
    }

    // 一次原生接收对应一次醉意变化。关阀、锁定或酒洼不影响原版喝酒，只是不从杯里扣量。
    [HarmonyPrefix, HarmonyPatch(typeof(AlcoholInteractable), "__rpc_handler_1264822390")]
    private static bool BeforeSip(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams,
        out (RatController Rat, int Index, float Before) __state)
    {
        __state = default;
        if (_cup == null || _cup.Done || !Plugin.Active || _writing || !target.IsServer ||
            target is not AlcoholInteractable stream || GoalLock.Until > 0 || !Visible)
            return true;
        int index = Index(stream);
        if (index < 0 || !_stations[index].Tap.IsOpenVar.Value)
            return true;
        var rat = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) as RatController;
        int position = reader.Position;
        if (!rat || !ServiceGoals.InReach(rat, stream.transform.position) || !ServiceGoals.ReadAndMatchActor(reader, rat))
            return false;
        reader.Seek(position);
        __state = (rat, index, rat.DrunkAmountVar.Value);
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), "__rpc_handler_1264822390")]
    private static void AfterSip((RatController Rat, int Index, float Before) __state)
    {
        var (rat, index, before) = __state;
        if (!rat || !Plugin.Active || _cup == null || GoalLock.Until > 0)
            return;
        long now = Now;
        if (Advance(now) && !_rearm)
            _cup.ConfirmSip(now, index, before, rat.DrunkAmountVar.Value);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BeerTapInteractable), nameof(BeerTapInteractable.GetText))]
    private static void TapHint(BeerTapInteractable __instance, PlayerController po, ref string __result)
    {
        if (!Visible || Index(__instance) < 0)
            return;
        int marks = ServiceTask.Status(Goal);
        if (marks == MeteredPour.Complete)
            return;
        string key = !__instance.IsOpenVar.Value ? "open" :
            marks < MeteredPour.MinMarks ? "close" :
            marks <= MeteredPour.MaxMarks ? po is ChefController ? "help" : "serve" :
            po is ChefController ? "waste" : marks == MeteredPour.OverflowCode ? "retry" :
            po is RatController rat && rat.DrunkAmountVar.Value >= 1 ? "reset" : "save";
        __result = Copy.Format(key, marks, MeteredPour.MinMarks, MeteredPour.MaxMarks);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(AlcoholInteractable), nameof(AlcoholInteractable.GetText))]
    private static void SipHint(AlcoholInteractable __instance, PlayerController po, ref string __result)
    {
        if (po is not RatController rat || !Visible || GoalLock.Remaining > 0)
            return;
        int index = Index(__instance);
        if (index < 0 || !_stations[index].Tap.IsOpenVar.Value)
            return;
        int marks = ServiceTask.Status(Goal);
        if (marks is >= MeteredPour.MinMarks and <= MeteredPour.MaxMarks)
            __result = Copy.Format("aim", marks);
        else if (marks > MeteredPour.MaxMarks && marks < MeteredPour.OverflowCode)
            __result = Copy.Format(rat.DrunkAmountVar.Value >= 1 ? "full" : "drink", marks, MeteredPour.SipMarks);
    }
}
