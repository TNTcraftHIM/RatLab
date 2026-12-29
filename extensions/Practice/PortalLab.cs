using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 只观察本机练习鼠的原生移动。不接管输入，也不依赖渲染帧率来判断过门。
[HarmonyPatch(typeof(RatController), "FixedUpdate")]
internal static class PortalLab
{
    [HarmonyPrepare]
    private static bool Prepare() => Room.LegacyChecks && Room.EntryTrial == ChefTrial.Portals;

    private static RatController _rat;
    private static PickUpInteractable _cheese;
    private static float _blockedUntil;

    internal static int Count { get; private set; }
    internal static int Side { get; private set; }
    internal static bool Active => _rat && Local;
    internal static Vector3 Gate(int side) => PortalMouth.Pair[side].Plane;
    internal static Vector3 Forward(int side) => PortalMouth.Pair[side].Forward;

    internal static string Goal => !Active ? Room.Lessons["portal.missing"] :
        Count == 0 ? Room.Lessons["portal.start"] :
        Room.Lessons.Format("portal.crossed", Count, Room.Lessons[Side == 0 ? "portal.office" : "portal.fireplace"]);
    internal static string Hint => !Active ? Room.Lessons["retry"] :
        Room.Lessons[Time.time < _blockedUntil ? "portal.blocked" : "portal.hint"];
    internal static string Controls => Room.Lessons["portal.controls"];

    private static bool Local => Room.Trial == ChefTrial.Portals && Round.Active &&
        GameManager.instance.CurrentLevel.Id == LevelId.Restaurant;

    private static bool Ready => Active && _rat == Exercises.Mice[0] && _rat.IsSpawned && _rat.IsControlled &&
        _rat.CharacterController.enabled && _rat.CanControlCharacter() && _rat.InFirstPerson() &&
        !_rat.IsEmoting && RatStatus.CanLocate(_rat) && !_rat.GetCurrentDeathZone();

    internal static void Start()
    {
        End();
        if (!Local)
            return;
        _rat = Exercises.Mice[0];
        if (!Ready || !PortalMouth.Ready() || !Place(0))
        {
            End();
            return;
        }
        PortalTrim.Show(Exercises.Chef.FlashlightLightOff);
    }

    internal static void End()
    {
        _rat = null;
        Count = Side = 0;
        _blockedUntil = 0;
        PortalTrim.Clear();
        ClearCheese();
    }

    internal static void Tick()
    {
        if (_rat && (!Local || !_rat.IsSpawned || _rat != Exercises.Mice[0]))
            End();
    }

    internal static void Assist(Key key)
    {
        if (key == Key.T)
            Focus();
        else if (key == Key.G)
            Cheese();
    }

    internal static void Focus()
    {
        if (Ready && !Place(1 - Side))
            _blockedUntil = Time.time + 1.5f;
    }

    private static bool Place(int side)
    {
        var facing = Quaternion.LookRotation(Forward(side));
        var turn = facing * Quaternion.Inverse(_rat.FirstPersonCameraPosition.rotation);
        if (!PortalMouth.Landing(_rat, Gate(side) - Forward(side) * .48f, turn, out var start))
            return false;
        _rat.TeleportTo(start, facing);
        Physics.SyncTransforms();
        Side = side;
        _blockedUntil = 0;
        return true;
    }

    internal static void Cheese()
    {
        if (!Ready || _rat.HeldObject)
            return;
        ClearCheese();
        var prefab = PrefabManager.instance.CheeseTrianglePrefab;
        if (!prefab || !prefab.HoldableByRat)
        {
            Room.Toast(Room.Lessons["mole.no-cheese"]);
            return;
        }
        _cheese = Object.Instantiate(prefab, _rat.GetItemPosition(), Quaternion.identity);
        _cheese.NetworkObject.Spawn(destroyWithScene: true);
        _cheese.StartInteract(_rat);
    }

    private static void ClearCheese()
    {
        if (_cheese && _cheese.IsSpawned)
        {
            if (_cheese.HeldBy)
                _cheese.Drop(_cheese.HeldBy);
            _cheese.NetworkObject.Despawn();
        }
        else if (_cheese)
            Object.Destroy(_cheese.gameObject);
        _cheese = null;
    }

    [HarmonyPrefix]
    private static void Before(RatController __instance, out Vector3? __state) =>
        __state = __instance == _rat && _rat && _rat.IsControlled ? _rat.CharacterController.transform.position : null;

    [HarmonyPostfix]
    private static void After(RatController __instance, Vector3? __state, ref Vector3 ___smoothVelo, ref Vector3 ___smoothVelo2)
    {
        if (!__state.HasValue || __instance != _rat)
            return;
        var after = _rat.CharacterController.transform.position;
        for (int i = 0; i < 2; ++i)
        {
            if (!PortalMouth.Pair[i].Crossed(__state.Value, after, out var offset))
                continue;
            if (!Ready || !_rat.IsGroundedVar.Value)
                return;
            var exit = PortalMouth.Pair[1 - i];
            var turn = Quaternion.LookRotation(-exit.Forward) * Quaternion.Inverse(Quaternion.LookRotation(Forward(i)));
            if (!PortalMouth.Landing(_rat, exit.Exit(offset), turn, out var target))
            {
                _blockedUntil = Time.time + 1.5f;
                return;
            }

            // 原版会同步眼睛、镜头、模型和持物，但会把 Velocity 清零。沿新门框旋转这一步的惯性。
            var velocity = turn * _rat.Velocity;
            _rat.TeleportTo(target, turn * _rat.FirstPersonCameraPosition.rotation);
            _rat.Velocity = velocity;
            _rat.SyncedVelocity.Value = turn * _rat.SyncedVelocity.Value;
            ___smoothVelo = turn * ___smoothVelo;
            ___smoothVelo2 = turn * ___smoothVelo2;
            Physics.SyncTransforms();
            Count++;
            Side = 1 - i;
            _blockedUntil = 0;
            return;
        }
    }
}
