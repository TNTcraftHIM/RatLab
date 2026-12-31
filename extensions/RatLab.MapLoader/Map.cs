using System;
using BepInEx;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.MapLoader;

/// <summary>房主普通对抗的地图观察入口。只在 Unity 主线程使用。</summary>
[BepInPlugin(Id, "Rat Lab Map API", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
[HarmonyPatch]
public sealed class Map : BaseUnityPlugin
{
    public const string Id = "ratlab.maploader";
    public const string Version = Panel.Version;

    private static GameManager _game;
    private static Scene _scene;
    private static NetworkList<int> _goals;
    private static NetworkVariable<int> _rating;
    private static NetworkVariable<Location> _cage;
    private static MapSnapshot _current;
    private static bool _dirty, _requested;
    private static float _nextScan;

    /// <summary>场景尚未就绪、对局无效或在客机上时返回 null。</summary>
    public static MapSnapshot Current => _current?.RoundId == Round.Id && Observing ? _current : null;

    /// <summary>首次就绪及内容改变时发布新快照。已有快照失效时发布一次 null。</summary>
    public static event Action<MapSnapshot> Changed;

    /// <summary>合并手动刷新请求，适用于其他插件移动或增减机关后。未就绪时返回 false。</summary>
    public static bool RequestRefresh()
    {
        if (Current == null)
            return false;

        _requested = true;
        return true;
    }

    private static bool Observing => _goals != null && Round.Active &&
        ReferenceEquals(_game, GameManager.instance) && _scene == SceneManager.GetActiveScene();

    private void Awake() => PluginPatches.Install(this, Id, Register, Unregister);

    private static void Register()
    {
        Round.Started += Begin;
        Round.Ended += End;
    }

    private static void Unregister()
    {
        Round.Started -= Begin;
        Round.Ended -= End;
    }

    private void OnDestroy()
    {
        Unregister();
        Harmony.UnpatchID(Id);
        End();
        Changed = null;
    }

    // 更早的 Ended 回调可能同步重开，跳过我们的退订。即使复用同一场景也要重新绑定。
    private static void Begin(GameManager game) => Reset(game);
    private static void End() => Reset(null);

    // InitializeWorld 的后缀只标记本局。随后房主执行 InitGoals、InitLevel，才设置鼠笼并应用主题。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void Ready(GameManager __instance)
    {
        if (!ReferenceEquals(_game, __instance) || !Round.Active || _goals != null)
            return;

        _scene = SceneManager.GetActiveScene();
        _goals = __instance.ChosenGoals;
        _rating = __instance.RestaurantRatingVar;
        _cage = __instance.RatCage ? __instance.RatCage.LocationVar : null;
        _goals.OnListChanged += GoalsChanged;
        _rating.OnValueChanged += RatingChanged;
        if (_cage != null)
            _cage.OnValueChanged += CageChanged;
        _dirty = true;
    }

    private static void GoalsChanged(NetworkListEvent<int> change) => _dirty = true;
    private static void RatingChanged(int before, int after) => _dirty = true;
    private static void CageChanged(Location before, Location after) => _dirty = true;

    private void LateUpdate()
    {
        if (_goals == null)
            return;
        if (!Observing)
        {
            End();
            return;
        }

        // 原版先扣星再登记完成，同帧可能完成两项。等结算结束后再合并读取。
        if (!_dirty && (!_requested || Time.unscaledTime < _nextScan))
            return;

        _dirty = _requested = false;
        _nextScan = Time.unscaledTime + 1f;
        var next = new MapSnapshot(_game, _scene, Round.Id);
        if (!next.SameAs(_current))
            Publish(next);
    }

    private static void Reset(GameManager game)
    {
        if (_goals != null)
        {
            _goals.OnListChanged -= GoalsChanged;
            _rating.OnValueChanged -= RatingChanged;
            if (_cage != null)
                _cage.OnValueChanged -= CageChanged;
        }
        _game = game;
        _goals = null;
        _rating = null;
        _cage = null;
        _scene = default;
        _dirty = _requested = false;
        // 清空通知也可能触发下一局，返回后不能再写入旧状态。
        if (_current != null)
            Publish(null);
    }

    private static void Publish(MapSnapshot next)
    {
        _current = next;
        var handlers = Changed;
        if (handlers == null)
            return;
        foreach (Action<MapSnapshot> handler in handlers.GetInvocationList())
        {
            // 前一个订阅者可能已重开或返厅，不能继续分发失效的快照。
            if (!ReferenceEquals(next, Current))
                break;
            try
            {
                handler(next);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }
    }
}
