using System;
using System.Collections.Generic;

namespace RatLab.API;

public static partial class Round
{
    private static readonly List<Occupation> Occupations = new();
    // 客机没有上面的名单，只记房主发来的身体编号。
    private static readonly HashSet<ulong> AwayBodies = new();

    /// <summary>
    /// 房主把一具身体标记成「此刻不归他管」，比如老鼠上了车。在释放返回的句柄之前，它放不了技能，别的职业也选不中它。
    /// 几处同时占着时，全部释放才算还回去。忘了释放的在对局结束时一起清掉。不在对抗局里或不是房主时什么都不做。
    /// </summary>
    public static IDisposable Occupy(PlayerController player) => Occupy(player is null
        ? throw new ArgumentNullException(nameof(player)) : player, null);

    /// <summary>
    /// 这具身体此刻的情形。房主和客机都能查，已经不在场的返回 <see cref="Situation.None"/>。
    /// 只查自己要的那几位，以后会加新的情形。
    /// </summary>
    public static Situation SituationOf(PlayerController player)
    {
        if (!player || !player.IsSpawned)
            return Situation.None;
        var result = IsAway(player) ? Situation.Away : Situation.None;
        if (player.GetCurrentInteractable())
            result |= Situation.Busy;
        switch (player)
        {
            case RatController rat:
                if (rat.IsHeldByChef)
                    result |= Situation.Held;
                if (rat.IsInCage())
                    result |= Situation.Caged;
                if (rat.GetCurrentTeleport())
                    result |= Situation.Tunnel;
                if (rat.EnteredObject)
                    result |= Situation.Covered;
                if (rat.HeldObject)
                    result |= Situation.Carrying;
                if (!rat.IsGroundedOrClimbing)
                    result |= Situation.Airborne;
                break;
            case ChefController chef:
                if (chef.IsHoldingItem)
                    result |= Situation.Carrying;
                break;
            case GhostController:
                result |= Situation.Ghost;
                break;
        }
        return result | (MoreSituations?.Invoke(player) ?? Situation.None);
    }

    // 鼠夹和守望者扣人写在 RatLab.Advanced 里，由它在启动时补上 Trapped。
    internal static Func<PlayerController, Situation> MoreSituations { get; set; }

    // 房主这边有身体被拉走或还回时通知，由联机那边转告客机。
    internal static event Action<PlayerController, bool> AwayChanged;

    // 拉人的职业自己不算「被别人拉走」，所以要记下是谁拉的。
    internal static IDisposable Occupy(PlayerController player, object owner)
    {
        if (!Active || !player)
            return Occupation.Nothing;
        bool first = !IsAway(player);
        var occupation = new Occupation(player, owner);
        Occupations.Add(occupation);
        if (first)
            AwayChanged?.Invoke(player, true);
        return occupation;
    }

    internal static bool OccupiedByOther(PlayerController player, object owner) =>
        HasOccupation(player, owner, includeOwn: false);

    // 客机收到房主的通知。
    internal static void ReceiveAway(ulong body, bool away)
    {
        if (away)
            AwayBodies.Add(body);
        else
            AwayBodies.Remove(body);
    }

    // 客机没有房主的 Round.Ended。离局时即使没收到归还消息，也不能让下局同号身体继承占用。
    internal static void ClearReceivedAway() => AwayBodies.Clear();

    private static bool IsAway(PlayerController player) => AwayBodies.Contains(player.NetworkObjectId) ||
        HasOccupation(player, null, includeOwn: true);

    // 房主每帧对每个职业都查这两项。直接遍历，空表也不必为捕获身体和占用者分配委托。
    private static bool HasOccupation(PlayerController player, object owner, bool includeOwn)
    {
        foreach (var item in Occupations)
            if (item.Player == player && (includeOwn || item.Owner != owner))
                return true;
        return false;
    }

    static partial void ClearOccupied() => Occupations.Clear();

    private sealed class Occupation : IDisposable
    {
        internal static readonly Occupation Nothing = new(null, null);
        internal readonly PlayerController Player;
        internal readonly object Owner;

        internal Occupation(PlayerController player, object owner)
        {
            Player = player;
            Owner = owner;
        }

        public void Dispose()
        {
            // 对局结束时名单已经清空，迟到的释放不影响下一局。
            if (Occupations.Remove(this) && Player && !IsAway(Player))
                AwayChanged?.Invoke(Player, false);
        }
    }
}
