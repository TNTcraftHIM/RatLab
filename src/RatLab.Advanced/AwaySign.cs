using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>有人被带进小房间时，每端都在他原来的位置立一块暂离牌，写明去干什么、最晚几时回来。</summary>
internal static class AwaySign
{
    // 够守在旁边的人看见并走开。待试玩。
    private const double Warning = 2;
    private static readonly Dictionary<ulong, Sign> Signs = new();

    // 原版的烟是给鼠吃烟头用的，不放大就藏在牌子后面。放大到大致罩住整个人，待试玩。
    internal const float ChefSmoke = 6, RatSmoke = 1.5f;

    private sealed class Sign
    {
        internal AwayModel Model;
        internal Vector3 Home;
        internal double Until;
        internal float Seconds;
        internal bool Chef, Ring, Mine;
    }

    /// <summary>重复的状态只更新截止时刻。seconds 是整圈代表的时长，剩余更多时圈保持满格。</summary>
    internal static void Show(ulong actor, Vector3 home, float yaw, double until, float seconds, string icon, bool ring = true)
    {
        if (!Signs.TryGetValue(actor, out var sign))
        {
            // 身体可能晚于首份状态出现。决斗和放逐的下一份个人帧会再来一次。
            var player = GameManager.instance.AllPlayerControllers.Find(p => p && p.IsSpawned && p.NetworkObjectId == actor);
            if (!player)
                return;
            sign = new Sign
            {
                Home = home,
                Seconds = seconds,
                Chef = player is ChefController,
                Ring = ring,
                Mine = GameManager.instance.GetControlledPlayerController() == player
            };
            Signs.Add(actor, sign);
            try
            {
                sign.Model = new AwayModel(sign.Chef, home, yaw, icon);
            }
            catch (System.Exception error)
            {
                // 原版换了牌子或帽子时只少一块牌，不能连累后面的传送。
                Debug.LogException(error);
            }
            Puff(sign);
            Knock(home, ItemWeight.Medium);
        }
        sign.Until = until;
    }

    internal static void Receive(in Cast cast)
    {
        if (cast.Start == 0)
            Return(cast.Actor);
        else
            Show(cast.Actor, new Vector3(cast.X, cast.Y, cast.Z), cast.Yaw, cast.Start, Tuning.Current.GambleSeconds, "style.gambler");
    }

    internal static void Tick()
    {
        foreach (var sign in Signs.Values)
        {
            double left = sign.Until - GameManager.instance.NetworkManager.ServerTime.Time;
            sign.Model?.Draw(sign.Ring ? Mathf.Clamp((float)left / sign.Seconds, 0, 1) : null, left <= Warning);
        }
    }

    internal static void Return(ulong actor)
    {
        if (!Signs.TryGetValue(actor, out var sign))
            return;
        Signs.Remove(actor);
        sign.Model?.Remove();
        Puff(sign);
    }

    /// <summary>散场时直接收走，不表示有人回来。</summary>
    internal static void Reset()
    {
        foreach (var sign in Signs.Values)
            sign.Model?.Remove();
        Signs.Clear();
    }

    // 本人来去时，传送已经在原位出过烟。别的电脑上没有那次传送，由牌子补一团。
    private static void Puff(Sign sign)
    {
        if (!sign.Mine)
            WarpFx.At(sign.Home, sign.Chef ? ChefSmoke : RatSmoke);
    }

    // 原版物品落地的磕碰声，立牌和摇晃换脚各用一次。它没有塑料这一档，瓷器那声最短最脆。待试玩。
    internal static void Knock(Vector3 at, ItemWeight weight) =>
        Extensions.PlayOneShotWithParameters(FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/ObjectBonk"), at,
            ("Material", (float)ItemMaterial.Porcelain), ("Weight", (float)weight));
}
