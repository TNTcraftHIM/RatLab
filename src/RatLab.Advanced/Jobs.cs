using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>所有资源与触发判定在房主端。收到的客户端数据里没有消耗次数或自报加速。</summary>
internal static class Jobs
{
    private static readonly Dictionary<Job, Budget> Budgets = new();
    private static ulong _boostActor;
    private static double _boostEnd;
    private static int _guards;
    private static float _scanEnd;

    public static void Start(int cooks)
    {
        Budgets[Job.Trickster] = Budget.Tricks(cooks);
        Budgets[Job.Fighter] = Budget.Escapes(cooks);
        Budgets[Job.Scout] = Budget.Scans();
        _boostEnd = _scanEnd = 0;
    }

    public static bool Use(RatController rat)
    {
        ulong id = rat.OwnerClientId;
        var job = Session.Members.Choice(id);
        if (!Budgets.TryGetValue(job, out var budget) || rat.ControllingClientIdVar.Value != id)
            return false;

        return budget.TryUse(id, Time.time, () => job switch
        {
            Job.Fighter => Escape(rat),
            Job.Trickster => Trick(rat),
            Job.Scout => Scan(rat),
            _ => false
        });
    }

    private static bool Escape(RatController rat)
    {
        var cage = GameManager.instance.RatCage;
        if (!rat.IsHeldByChef || !cage)
            return false;
        float distance = Vector3.Distance(rat.CharacterController.transform.position, cage.transform.position);
        return Balance.CanEscape(distance) &&
            Capture.TryEscape(rat, Balance.GrabLockSeconds, Balance.ProtectionSeconds);
    }

    private static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.IsInCage() && !rat.GetCurrentTeleport();

    private static bool Trick(RatController rat)
    {
        if (!rat.IsSprinting || rat.SprintAmountVar.Value <= 0f || rat.HeldObject || !Free(rat))
            return false;

        _boostActor = rat.NetworkObjectId;
        _boostEnd = rat.NetworkManager.ServerTime.Time + Balance.BoostSeconds;

        // 候选位置来自原版地图。没有安全落点时只强化冲刺，不透露队友位置。
        var game = GameManager.instance;
        var points = new List<Vector3>();
        foreach (var spawn in Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None))
        {
            var point = spawn.transform.position;
            if (Vector3.Distance(point, rat.CharacterController.transform.position) < 4f)
                continue;
            if (game.RatControllers.Exists(other => other && other.IsSpawned
                && other.RatStateVar.Value != RatController.RatState.Dead
                && Vector3.Distance(point, other.CharacterController.transform.position) < 2f))
                continue;
            points.Add(point);
        }
        if (points.Count > 0)
            game.ShowAlertClientRpc(points[Random.Range(0, points.Count)]);
        return true;
    }

    private static bool Scan(RatController rat)
    {
        var game = GameManager.instance;
        var cage = game.RatCage;
        if (!Free(rat) || !cage || !Balance.CanScan(cage.GetRatReport().CaughtCount))
            return false;

        _guards = game.ChefControllers.FindAll(c => c && c.IsSpawned &&
            Vector3.Distance(c.CharacterController.transform.position, cage.transform.position) <= Balance.ScanRadius).Count;
        _scanEnd = Time.time + Balance.ScanSeconds;
        return true;
    }

    public static Frame State(PlayerController player)
    {
        ulong id = player.OwnerClientId;
        var result = new Frame { Phase = Phase.Match, Actor = player.NetworkObjectId, Guards = -1 };
        if (player is ChefController)
        {
            result.Job = Job.Chef;
            result.GripLock = Capture.BlockSecondsLeft(id);
            result.Rewind = ComputerCounter.Progress;
        }
        else if (player is RatController)
        {
            result.Job = Session.Members.Choice(id);
            var budget = Budgets[result.Job];
            result.Charges = budget.Left;
            result.Wait = budget.Wait(id, Time.time);
            if (player.NetworkObjectId == _boostActor)
                result.BoostUntil = _boostEnd;
            if (_scanEnd > Time.time && GameManager.instance.RatCage)
            {
                result.Guards = _guards;
                result.CageLocation = (int)GameManager.instance.RatCage.LocationVar.Value;
            }
        }
        else
            result.Job = Job.Ghost;
        return result;
    }
}
