using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal static class RatStatus
{
    public const ulong Parked = 999; // 原版交出身体控制权后的标记
    public const float Reach = .75f;
    private static RaycastHit[] _pathHits = new RaycastHit[16];

    // 房主按玩家当前控制的身体排除断线、换身后尚未销毁的旧鼠。
    // 练习陪练共用网络所有者。临时关闭测试标志时由练习房的席位适配器解析。
    internal static bool CurrentBody(RatController rat, bool includeProjection = false)
    {
        if (!rat || !rat.IsSpawned || !GameManager.instance)
            return false;
        if (GameManager.instance.InTestModeVar.Value)
            return true;
        if (includeProjection && rat == Projection.Body)
            return rat.NetworkManager.ConnectedClients.ContainsKey(rat.OwnerClientId);
        return Round.ControlledPlayer(Plugin.Seat(rat)) == rat;
    }

    // 原版交付有时只销毁物品，手中引用仍留着旧编号。按 HeldObject 解析到的实物核对。
    internal static bool CanDropForMove(RatController rat, bool preview = false)
    {
        var item = rat.HeldObject;
        return (rat.IsServer || preview) && (!item || (item.IsSpawned && item.IsServer == rat.IsServer &&
            item.HeldBy == rat && item.OwnerClientId == rat.OwnerClientId));
    }

    // 两边都通过才松口。房主的原版 Drop 同步解绑、消除速度并收回物权。
    internal static bool DropForMove(RatController rat, RatController other = null)
    {
        if (!CanDropForMove(rat) || (other && !CanDropForMove(other)))
            return false;
        return Drop(rat) && (!other || Drop(other));

        static bool Drop(RatController holder)
        {
            var item = holder.HeldObject;
            if (!item)
                return true;
            // 披身物品只接受由傀儡师发起的放下。先归还外观和碰撞，再核实原物已松开。
            if (Puppet.IsPropActor(holder))
                return Puppet.Uncover() && item && item.IsSpawned && !holder.HeldObject && !item.HeldBy &&
                    item.OwnerClientId == NetworkManager.ServerClientId;
            item.Drop(holder);
            if (holder.HeldObject || item.HeldBy || item.OwnerClientId != NetworkManager.ServerClientId)
                return false;
            // 魔术师能在进食中换位。原版读满时不会再核对食物是否还在嘴里。
            if (item.TryGetComponent<RatEatable>(out var food) && food.IsTimingVar.Value && food.InteractingPlayer == holder)
                food.StopInteract(holder);
            return true;
        }
    }

    // 交互候选只在各自本机更新。房主从机关上核对谁正在长按读条。
    internal static bool Interacting(PlayerController actor, IReadOnlyList<Interactable> actions = null)
    {
        actions ??= Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            if (action.IsTimingVar.Value && action.InteractionType == InteractionType.Status_RequireInteraction &&
                action.InteractingPlayer == actor)
                return true;
        }
        return false;
    }

    // 原版读条在房主端走，人离开了也会读完。带走正在读条的鼠前先停掉它。
    internal static void StopInteracting(PlayerController actor)
    {
        foreach (var action in Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None))
            if (action.IsTimingVar.Value && action.InteractingPlayer == actor)
                action.StopInteract(actor);
    }

    internal static bool ClearPath(PlayerController source, RatController body)
    {
        // 跳过玩家时仍要核对后面的墙。
        var start = source.CharacterController.transform.position;
        var path = body.CharacterController.transform.position - start;
        int count = HitQuery.Cast(start, path, ref _pathHits, path.magnitude,
            body.VisibilityCheckMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = _pathHits[i].collider;
            if (!hit.GetComponentInParent<PlayerController>() &&
                !(hit.GetComponentInParent<TrapRatInteractable>() && body.IsInCage()))
                return false;
        }
        return true;
    }

    // 穿管只认当前碰撞。原版的渐显进度只在拥有端更新，其他玩家看不到。
    // 挑战者仍是餐厅里的活鼠。只在技能、治疗和定位时排除，胜负判定继续查 CurrentBody。
    // 放逐者的圈够得到刚钻进洞口的鼠，其余技能照旧不算穿管中的鼠。
    private static bool OnFoot(RatController rat, bool tube = false) =>
        !Duel.Contains(rat) && !Gamble.Contains(rat) && !rat.IsHeldByChef && (tube || !rat.GetCurrentTeleport());

    // 登记过的职业用这几项判断能不能放、要不要收招。鼠夹和守望者扣人写在这边，补进 Round.SituationOf。
    internal static Situation Situations(PlayerController player) =>
        player is RatController rat && Restrained(rat) ? Situation.Trapped : Situation.None;

    internal static bool Stunned(PlayerController player) => player is RatController rat ? rat.IsStunnedOrDead() :
        player is ChefController chef && Duel.Stunned(chef);

    // 主动离体的幽灵不算死。
    internal static bool Dead(PlayerController player) => player is RatController rat
        ? rat.RatStateVar.Value == RatController.RatState.Dead : player is GhostController && player != Projection.Spirit;

    internal static bool Restrained(RatController rat) => Sentry.Held(rat) || CaughtTrap.Held(rat);

    // 夹在机关中的队友仍能被救。机器厨师手中的鼠须等释放后再处理。
    internal static bool Helpable(RatController rat, bool tube = false) =>
        !rat.EnteredObject && !Sentry.Held(rat) && OnFoot(rat, tube);

    public static bool Free(RatController rat, bool tube = false) => !CaughtTrap.Held(rat) && Helpable(rat, tube);

    // 只有欺诈师可以在碗下发动。原版进碗会同时登记双方并把碗交给鼠的拥有者。
    internal static bool CanDecoy(RatController rat) => DecoySource(rat, out _);

    internal static bool DecoySource(RatController rat, out RatEnterable bowl)
    {
        var cover = rat.EnteredObject;
        bowl = cover as RatEnterable;
        return !Restrained(rat) && OnFoot(rat) && (!cover || (bowl && bowl.IsSpawned && bowl.isActiveAndEnabled &&
            bowl.NetworkManager == rat.NetworkManager && bowl.OwnerClientId == rat.OwnerClientId &&
            bowl.EnteredBy == rat && bowl.CanBeInteractedBy(rat)));
    }

    // 原版 IsInCage 已排除被抱住的鼠，格斗者在厨师手上仍能挣脱。
    public static bool CageBlocks(RatController rat, Job job) =>
        !SkillRules.CanUseInCage(job) && rat.IsInCage();

    public static bool CanLocate(RatController rat, bool tube = false) =>
        rat && rat.IsSpawned && !Puppet.IsShell(rat) && !rat.IsStunnedOrDead() && Free(rat, tube) && !rat.IsInCage();
}
