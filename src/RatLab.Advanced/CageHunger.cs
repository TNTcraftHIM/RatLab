using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主按玩家累计本条命的送笼次数。只有本次实际送进笼里的身体加速消耗。</summary>
[HarmonyPatch]
internal static class CageHunger
{
    private sealed class Stay
    {
        public byte Rate;
        public bool Counted;
        public RatController Body;
        public double ArriveBy;
    }

    private static readonly Dictionary<ulong, Stay> Stays = new();
    private static bool _enabled;

    internal static void Reset(bool enabled = false)
    {
        Stays.Clear();
        _enabled = enabled;
    }

    // 只在死后复活成功时清掉本人档位和待确认的送笼。活着离体换身仍沿用原次数。
    internal static void Revived(ulong seat) => Stays.Remove(seat);

    private static bool Eligible(RatController rat) =>
        RatStatus.CurrentBody(rat, includeProjection: true) && rat.RatStateVar.Value != RatController.RatState.Dead;

    internal static byte Multiplier(ulong id) =>
        Stays.TryGetValue(id, out var stay) && stay.ArriveBy == 0 && Eligible(stay.Body) && stay.Body.IsInCage()
            ? stay.Rate : (byte)0;

    // 等 API 的 Capture 验完双向持有关系。原版另发的关门、计分和提示都不能证明送笼成功。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.DropRatAndTeleportServerRpc))]
    private static void Before(RatPickupInteractable __instance, NetworkBehaviourReference chef, Vector3 pos,
        bool __runOriginal, out (int Round, RatController Rat, ChefController Chef, bool Counted) __state)
    {
        __state = default;
        if (!_enabled || !__runOriginal || !__instance.IsServer || !__instance.IsSpawned || !Plugin.Active ||
            !chef.TryGet(out ChefController cook) || !cook || cook.IsBotVar.Value || cook.HeldRat != __instance.Rat ||
            Round.ControlledPlayer(Plugin.Seat(cook)) != cook || !Eligible(__instance.Rat) ||
            !__instance.Rat.HeldByVar.Value.Equals(chef))
            return;

        var cage = GameManager.instance.RatCage;
        if (cage && cage.RatTargetTransform && (pos - cage.RatTargetTransform.position).sqrMagnitude <= .01f)
        {
            // 原生送笼也会调用 Moving。只把这次抓放前同一只鼠的计次结果带过传送。
            var rat = __instance.Rat;
            bool counted = Stays.TryGetValue(Plugin.Seat(rat), out var stay) && stay.Body == rat && stay.Counted;
            __state = (Round.Id, rat, cook, counted);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.DropRatAndTeleportServerRpc))]
    private static void After((int Round, RatController Rat, ChefController Chef, bool Counted) __state)
    {
        var (round, rat, chef, counted) = __state;
        if (!rat || !_enabled || !Plugin.Active || Round.Id != round || !chef ||
            Round.ControlledPlayer(Plugin.Seat(chef)) != chef || chef.HeldRat || !Eligible(rat) || rat.IsHeldByChef)
            return;

        // 房主自己的 RPC 会嵌套执行。这里只登记一次，等远端拥有者的位置同步回来后再升档。
        ulong id = Plugin.Seat(rat);
        if (!Stays.TryGetValue(id, out var stay))
            Stays[id] = stay = new Stay();
        if (stay.Body == rat)
            return;
        stay.Body = rat;
        stay.Counted = counted;
        // 已确认过的同一次关押无需再次等待落地。抱起或回笼时的旧坐标不能让它过期。
        stay.ArriveBy = counted ? 0 : rat.NetworkManager.ServerTime.Time + 2;
    }

    // 送笼内的传送先于 After。此后魔术师再用同一 RPC 换位，立即作废旧的等待或关押。
    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.MoveToCageClientRpc))]
    private static void Moving(RatController __instance)
    {
        if (_enabled && __instance.IsServer && Stays.TryGetValue(Plugin.Seat(__instance), out var stay) &&
            stay.Body == __instance)
            stay.Body = null;
    }

    // 原版 Update 已排除客机和死鼠，测试模式的用量为零。仅待落地和在押的身体需要查笼位。
    private static float Spend(float amount, RatController rat)
    {
        if (!_enabled || Stays.Count == 0 || !Stays.TryGetValue(Plugin.Seat(rat), out var stay) || stay.Body != rat)
            return amount;

        if (!Plugin.Active || !rat.IsSpawned ||
            (rat.ControllingClientIdVar.Value != rat.OwnerClientId && rat != Projection.Body) ||
            !rat.NetworkManager.ConnectedClients.ContainsKey(rat.OwnerClientId))
            stay.Body = null;
        else if (rat.IsHeldByChef)
        {
            // 抱起期间暂用普通消耗。原版会把鼠身挪到厨师手上，不能据此算作逃出。
            if (!stay.Counted)
                stay.Body = null;
            stay.ArriveBy = 0;
        }
        else if (stay.ArriveBy != 0 && rat.NetworkManager.ServerTime.Time > stay.ArriveBy)
            stay.Body = null;
        else if (rat.IsInCage())
        {
            stay.ArriveBy = 0;
            if (!stay.Counted)
            {
                stay.Counted = true;
                if (stay.Rate < 6)
                    stay.Rate += 2;
            }
            return amount * stay.Rate;
        }
        else if (stay.Counted && GameManager.instance.RatCage.CageDoorInteractable.IsOpenVar.Value)
        {
            // 原地松手后，旧手位可能在关着的门外。只有门开、已松手且离笼才结束关押。
            stay.Body = null;
        }
        return amount;
    }

    // 只放大 HungerAmountVar.Value -= rate * Time.deltaTime 的减数。
    // 保留原版房间时长、同步写入、归零下限和拥有端空腹计时。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static IEnumerable<CodeInstruction> NaturalDrain(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var hunger = AccessTools.Field(typeof(RatController), nameof(RatController.HungerAmountVar));
        var value = hunger?.FieldType.GetProperty("Value");
        var read = value?.GetMethod;
        var write = value?.SetMethod;
        int matches = 0, subtract = 0;
        for (int i = 0; read != null && write != null && i + 7 < code.Count; i++)
        {
            if (code[i].LoadsField(hunger) && code[i + 1].opcode == OpCodes.Dup && code[i + 2].Calls(read) &&
                code[i + 4].operand is MemberInfo time && time.DeclaringType == typeof(Time) &&
                time.Name is "get_deltaTime" or nameof(Time.deltaTime) && code[i + 5].opcode == OpCodes.Mul &&
                code[i + 6].opcode == OpCodes.Sub && code[i + 7].Calls(write))
            {
                matches++;
                subtract = i + 6;
            }
        }
        if (matches == 1)
        {
            code.Insert(subtract, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(subtract + 1, CodeInstruction.Call(typeof(CageHunger), nameof(Spend)));
        }
        else
            Debug.LogWarning("[RatLab] Rat hunger calculation changed. Keeping original drain.");
        return code;
    }
}
