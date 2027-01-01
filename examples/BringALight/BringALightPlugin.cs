using System;
using System.Collections.Generic;
using BepInEx;
using RatLab.API;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Example;

[BepInPlugin(Id, "Bring a Light Home", "1.0.0")]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class BringALightPlugin : BaseUnityPlugin
{
    public const string Id = "example.bringalight";
    private IDisposable _registration;
    private readonly List<PickUpInteractable> _lighters = new();
    private float _nextScan;

    // 每台电脑都登记，房主在抽签时才检查这一局的实物。
    private void Awake()
    {
        var words = new TextTable(typeof(BringALightPlugin), "bringlight");
        _registration = Tasks.Register(this, new TaskInfo("bring-light", words)
        {
            Logic = () => new BringALight(),
            CanOffer = BringALight.CanOffer,
            Location = Location.Multiple,
            Nearest = Nearest
        });
        SceneManager.sceneUnloaded += ClearLighters;
    }

    // 侦察每帧都可能询问。各端只在需要时查场景，间隔至少一秒。
    private Component Nearest(Vector3 origin)
    {
        var game = GameManager.instance;
        if (!game || game.CurrentLevel.Id != LevelId.Restaurant)
            return null;
        if (Time.unscaledTime >= _nextScan)
        {
            _lighters.Clear();
            _lighters.AddRange(BringALight.FindLighters());
            _nextScan = Time.unscaledTime + 1f;
        }

        // 物件随时可能被叼走、放下或移位，缓存里不保存可用状态和坐标。
        PickUpInteractable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var item in _lighters)
        {
            if (!BringALight.Available(game, item))
                continue;
            float distance = (item.transform.position - origin).sqrMagnitude;
            if (distance < best)
            {
                nearest = item;
                best = distance;
            }
        }
        return nearest;
    }

    private void ClearLighters(Scene scene)
    {
        _lighters.Clear();
        _nextScan = 0;
    }

    private void OnDestroy()
    {
        SceneManager.sceneUnloaded -= ClearLighters;
        _registration?.Dispose();
        ClearLighters(default);
    }
}

internal sealed class BringALight : TaskLogic
{
    // 只认任务揭晓后在窝外见过的这只鼠和这个打火机。每局由 Logic 创建新实例。
    private readonly Dictionary<RatController, PickUpInteractable> _carriers = new();

    private static bool Lighter(PickUpInteractable item) =>
        item && item.IsSpawned && item.HoldableByRat && item.ItemId == "lighter";

    internal static IEnumerable<PickUpInteractable> FindLighters()
    {
        foreach (var item in UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
            if (Lighter(item))
                yield return item;
    }

    internal static bool Available(GameManager game, PickUpInteractable item) =>
        Lighter(item) && item.isActiveAndEnabled && item.NetworkManager == game.NetworkManager && !item.HeldBy;

    internal static bool CanOffer(GameManager game)
    {
        if (game.CurrentLevel.Id != LevelId.Restaurant)
            return false;
        foreach (var item in FindLighters())
            if (Available(game, item))
                return true;
        return false;
    }

    public override bool TryComplete(GameManager game, out PlayerController completedBy)
    {
        completedBy = null;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !rat.IsSpawned)
                continue;
            var item = rat.HeldObject;
            if (!Lighter(item) || item.HeldBy != rat || item.OwnerClientId != rat.OwnerClientId ||
                item.NetworkManager != game.NetworkManager || Round.ControlledPlayer(rat.OwnerClientId) != rat)
            {
                _carriers.Remove(rat);
                continue;
            }

            // 进管时保留交付资格，出管后再查鼠身是否真的进了窝。
            const Situation blocked = Situation.Tunnel | Situation.Held | Situation.Away |
                Situation.Caged | Situation.Covered | Situation.Trapped;
            if (!rat.CharacterController || !rat.CharacterController.enabled || rat.IsStunnedOrDead() ||
                (Round.SituationOf(rat) & blocked) != 0)
                continue;

            var location = rat.GetRatLocation();
            if (location == RatLocation.InRestaurant)
                _carriers[rat] = item;
            else if (location == RatLocation.InNest && _carriers.TryGetValue(rat, out var carried) && carried == item)
            {
                completedBy = rat;
                return true;
            }
        }
        return false;
    }

    public override void Dispose() => _carriers.Clear();
}
