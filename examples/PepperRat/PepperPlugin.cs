using System;
using BepInEx;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace Example;

/// <summary>
/// 胡椒鼠外部职业示例：演示仅引用 RatLab.API.dll 的鼠方主动职业，
/// 涵盖职业登记、缩放数值、准星高亮与就近选目标、禁抓和定向通知。
/// </summary>
[BepInPlugin(Id, "Pepper Rat", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class PepperPlugin : BaseUnityPlugin
{
    public const string Id = "example.pepperrat";
    private const string Version = "1.0.0";
    internal const byte CodeSneeze = 1;

    internal static readonly RoleNumber Range = new("range", initial: 40, min: 20, max: 80, step: 5, scale: 10);
    internal static readonly RoleNumber Block = new("block", initial: 20, min: 10, max: 50, step: 5, scale: 10);

    private IDisposable _role;

    private void Awake() => _role = Roles.Register(this,
        new RoleInfo("pepper", new TextTable(typeof(PepperPlugin), "pepper"))
        {
            Side = RoleSide.Rats,
            Duty = RoleDuty.Support,
            Cooldown = new RoleNumber("cooldown", initial: 45, min: 15, max: 120, step: 5),
            Numbers = new[] { Range, Block },
            Logic = () => new PepperLogic(),
            View = () => new PepperView(),
            Received = OnReceived
        });

    private void OnDestroy()
    {
        _role?.Dispose();
        _role = null;
    }

    private static void OnReceived(RoleSignal signal)
    {
        if (signal.Code == CodeSneeze)
            signal.Say("pepper.sneeze");
    }

    internal static bool IsChefInRange(ChefController chef, Vector3 origin, float range, Situation situation) =>
        chef && chef.IsSpawned && chef.CharacterController &&
        (situation & Situation.Away) == 0 &&
        Vector3.Distance(chef.CharacterController.transform.position, origin) <= range;
}

internal sealed class PepperLogic : RoleLogic
{
    protected override bool OnUse(in RoleUse use)
    {
        var rat = Rat;
        var game = GameManager.instance;
        if (!rat || !rat.CharacterController || !game || game.ChefControllers == null)
            return false;

        var origin = rat.CharacterController.transform.position;
        float range = Number(PepperPlugin.Range);
        var near = PickTarget(use.Target, game, origin, range);
        if (!near)
        {
            Say("pepper.nobody");
            return false;
        }

        Capture.GuardThisRound();
        Capture.BlockGrabs(near, Number(PepperPlugin.Block));
        SignalTo(near, PepperPlugin.CodeSneeze);
        Say("pepper.hit");
        return true;
    }

    private ChefController PickTarget(NetworkObject aimed, GameManager game, Vector3 origin, float range)
    {
        if (aimed && aimed.IsSpawned)
        {
            var chosen = aimed.GetComponent<ChefController>();
            if (chosen && PepperPlugin.IsChefInRange(chosen, origin, range, SituationOf(chosen)))
                return chosen;
        }

        ChefController near = null;
        float best = range;
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !PepperPlugin.IsChefInRange(chef, origin, range, SituationOf(chef)))
                continue;
            float distance = Vector3.Distance(chef.CharacterController.transform.position, origin);
            if (distance <= best)
                (near, best) = (chef, distance);
        }
        return near;
    }
}

internal sealed class PepperView : RoleView
{
    protected override NetworkObject Target()
    {
        var rat = Rat;
        if (!rat || !rat.CharacterController)
            return null;
        var origin = rat.CharacterController.transform.position;
        float range = Number(PepperPlugin.Range);
        return Nearest(60f, range, player =>
            player is ChefController chef &&
            PepperPlugin.IsChefInRange(chef, origin, range, SituationOf(chef)))?.NetworkObject;
    }

    protected override string Blocked()
    {
        var rat = Rat;
        var game = GameManager.instance;
        if (!rat || !rat.CharacterController || !game || game.ChefControllers == null)
            return "pepper.nobody";
        var origin = rat.CharacterController.transform.position;
        float range = Number(PepperPlugin.Range);
        foreach (var chef in game.ChefControllers)
            if (chef && PepperPlugin.IsChefInRange(chef, origin, range, SituationOf(chef)))
                return null;
        return "pepper.nobody";
    }
}
