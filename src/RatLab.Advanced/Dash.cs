using HarmonyLib;
using RatLab.API;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class Dash
{
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static GameObject _warning;
    private static ChefController _owner;
    private static double _start;
    private static Vector3 _direction;
    private static float _left;

    public static bool Begin(ChefController chef)
    {
        var body = chef.CharacterController;
        if (!body || !body.enabled)
            return false;
        var foot = body.bounds.center;
        foot.y = body.bounds.min.y;
        if (!Physics.Raycast(foot + Vector3.up * .12f, Vector3.down, out var floor, .32f, Walls,
            QueryTriggerInteraction.Ignore) || floor.normal.y < .65f)
            return false;

        Capture.BlockGrabs(chef, DashRules.Duration);
        Session.Emit(new Cast
        {
            Kind = EffectKind.Dash,
            Actor = chef.NetworkObjectId,
            Start = chef.NetworkManager.ServerTime.Time,
            X = floor.point.x,
            Y = floor.point.y,
            Z = floor.point.z,
            Yaw = body.transform.eulerAngles.y
        });
        return true;
    }

    public static void Apply(Cast cast)
    {
        var chef = Stealth.CurrentChef(GameManager.instance);
        if (!chef || chef.NetworkObjectId != cast.Actor)
            return;
        float age = (float)(chef.NetworkManager.ServerTime.Time - cast.Start);
        if (age >= DashRules.Duration)
            return;

        Reset();
        _direction = Quaternion.Euler(0, cast.Yaw, 0) * Vector3.forward;
        if (age < DashRules.Windup)
            Warn(new Vector3(cast.X, cast.Y, cast.Z), DashRules.Windup - age);
        if (!chef.IsOwner || !chef.IsControlled)
            return;
        _owner = chef;
        _start = cast.Start;
        _left = DashRules.Distance;
    }

    private static void Warn(Vector3 floor, float seconds)
    {
        var origin = floor + Vector3.up * .04f;
        float length = Physics.Raycast(origin, _direction, out var hit, DashRules.Distance, Walls,
            QueryTriggerInteraction.Ignore) ? hit.distance : DashRules.Distance;
        _warning = new GameObject("RatLab · 飞扑");
        var line = _warning.AddComponent<LineRenderer>();
        line.sharedMaterial = Graphic.defaultGraphicMaterial;
        line.startColor = new Color32(255, 86, 25, 255);
        line.endColor = new Color32(255, 221, 71, 255);
        line.startWidth = .18f;
        line.endWidth = .04f;
        line.positionCount = 2;
        line.SetPosition(0, origin);
        line.SetPosition(1, origin + _direction * length);
        Object.Destroy(_warning, seconds);
    }

    public static void Reset()
    {
        _owner = null;
        if (_warning)
            Object.Destroy(_warning);
        _warning = null;
    }

    private static float Age(ChefController chef) =>
        chef.IsSpawned && chef.IsOwner && chef.IsControlled
            ? (float)(chef.NetworkManager.ServerTime.Time - _start) : DashRules.Duration;

    // 房主由 Capture 校验。客机也不发途中按下的抓取，避免请求在停下后才到。
    [HarmonyPrefix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.CanBeInteractedBy))]
    private static bool CanGrab(PlayerController po) =>
        !_owner || po != _owner || Age(_owner) >= DashRules.Duration || _owner.HeldRat;

    [HarmonyPrefix, HarmonyPatch(typeof(ChefController), "FixedUpdate")]
    private static void Before(ChefController __instance, out (float Walk, float Crouch, bool Dashing)? __state)
    {
        __state = null;
        var chef = __instance;
        if (!chef.IsOwner || !chef.IsSpawned)
            return;
        if (!_owner || chef != _owner)
        {
            int boost = LocalView.CarryBoost(chef);
            if (boost > 0)
            {
                __state = (chef.Acceleration, chef.CrouchAcceleration, false);
                chef.Acceleration *= 1f + boost * .01f;
                chef.CrouchAcceleration *= 1f + boost * .01f;
            }
            return;
        }
        float age = Age(chef);
        if (age >= DashRules.Duration)
        {
            Reset();
            return;
        }
        if (_left <= 0 || !chef.CanControlCharacter() || chef.IsHoldingItem ||
            !chef.CharacterController.isGrounded || chef.Drag <= 0)
        {
            _left = 0;
            return;
        }

        // 原版先叠加输入、乘 Drag，再把 Velocity 当作本步位移传给 Move。
        __state = (chef.Acceleration, chef.CrouchAcceleration, true);
        chef.Acceleration = chef.CrouchAcceleration = 0f;
        float step = DashRules.Step(age, Time.fixedDeltaTime, _left);
        _left -= step;
        chef.Velocity.x = _direction.x * step / chef.Drag;
        chef.Velocity.z = _direction.z * step / chef.Drag;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ChefController), "FixedUpdate")]
    private static void After(ChefController __instance, (float Walk, float Crouch, bool Dashing)? __state)
    {
        if (!__state.HasValue)
            return;
        var chef = __instance;
        (chef.Acceleration, chef.CrouchAcceleration, bool dashing) = __state.Value;
        if (!dashing)
            return;
        chef.Velocity.x = chef.Velocity.z = 0f;
        if (_left < DashRules.Distance && (chef.CharacterController.collisionFlags & CollisionFlags.Sides) != 0)
            _left = 0;
    }
}
