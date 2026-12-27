using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>仅房主采集同步姿态。屏息绑定厨师的网络对象，退出或换对象立即失效。</summary>
internal static class Stealth
{
    private static readonly List<Breath.Chef> Chefs = new();
    private static Breath _clock = new();

    public static void Reset()
    {
        Chefs.Clear();
        _clock = new Breath();
    }

    public static bool Tick()
    {
        var game = GameManager.instance;
        if (!game || !game.IsHost)
            return false;

        Chefs.Clear();
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || !chef.CharacterController)
                continue;
            var pose = chef.MovementStateVar.Value;
            Chefs.Add(new Breath.Chef(chef.NetworkObjectId, pose == ChefMovementState.Prone,
                !chef.IsHoldingItem && !FieldEffects.DecoyFor(chef.NetworkObjectId), Listening.CageDistance(chef)));
        }
        return _clock.Tick(game.NetworkManager.ServerTime.Time, Chefs);
    }

    public static void Break() => _clock.Break(GameManager.instance.NetworkManager.ServerTime.Time);

    public static void Write(ref Frame state)
    {
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        state.HiddenActor = _clock.HiddenActor ?? 0;
        state.HiddenUntil = _clock.HiddenUntil;
        if (state.Job != Job.Chef)
            return;
        state.BreathWait = _clock.Remaining(now);
        state.BreathCharge = _clock.Charge(state.Actor, now);
    }
}
