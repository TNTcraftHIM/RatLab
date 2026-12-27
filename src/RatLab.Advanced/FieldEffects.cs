using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主决定两种替身的落点，所有参与者用同一服务器起始时间在本地表现。</summary>
internal sealed class FieldEffects : MonoBehaviour
{
    private static GameObject _root;
    private static FieldEffects _chef;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private Cast _cast;
    private ChefController _cook;
    private float _travelled;

    internal static Transform ChefDouble => _chef ? _chef.transform : null;
    internal static Transform DecoyFor(ulong actor) => _chef && _chef._cast.Actor == actor ? _chef.transform : null;
    internal static float ScarecrowLeft(ulong actor, double now) =>
        DecoyFor(actor) ? Mathf.Max(0, (float)(_chef._cast.Start + Balance.ScarecrowSeconds - now)) : 0;

    internal static void Clear()
    {
        _chef = null;
        if (!_root)
            return;
        _root.SetActive(false);
        Destroy(_root);
        _root = null;
    }

    private static void Send(PlayerController player, EffectKind kind, Vector3 point, Vector3 forward)
    {
        Session.Emit(new Cast
        {
            Kind = kind,
            Actor = player.NetworkObjectId,
            Start = player.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
        });
    }

    private static Vector3 Heading(RatController rat)
    {
        var move = Vector3.ProjectOnPlane(rat.SyncedVelocity.Value, Vector3.up);
        return move.sqrMagnitude > .04f ? move.normalized : Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
    }

    private static bool Floor(Vector3 origin, out RaycastHit hit) =>
        Physics.Raycast(origin + Vector3.up * .07f, Vector3.down, out hit, .32f, Walls,
            QueryTriggerInteraction.Ignore) && hit.normal.y > .65f;

    internal static bool TryDecoy(RatController rat)
    {
        if (!Floor(rat.CharacterController.transform.position, out var floor))
            return false;
        var direction = Heading(rat);
        if (Physics.SphereCast(floor.point + Vector3.up * .105f, .07f, direction, out _, .23f, Walls, QueryTriggerInteraction.Ignore))
            return false;
        Send(rat, EffectKind.Rat, floor.point, direction);
        return true;
    }

    internal static void Scarecrow(ChefController chef) =>
        Send(chef, EffectKind.Scarecrow, chef.CharacterController.transform.position, chef.CharacterController.transform.forward);

    public static void Play(Cast cast)
    {
        if (cast.Kind == EffectKind.NoSwap)
        {
            NativeHud.Say("没人能换  ·  未扣饱食度");
            return;
        }
        var game = GameManager.instance;
        var actor = game.AllPlayerControllers.Find(p => p && p.IsSpawned && p.NetworkObjectId == cast.Actor);
        if (cast.Kind == EffectKind.ThunderDrop)
        {
            NativeHud.Say(actor && actor.IsControlled ? "雷击脱手！快捡回来" : "雷击命中，厨师松手了！");
            return;
        }
        if (cast.Kind is EffectKind.Swapped or EffectKind.Swapping)
        {
            string other = SwapRules.DisplayName(actor ? actor.UserNameVar.Value.ToString() : null);
            bool spirit = game.GetControlledPlayerController() is GhostController;
            NativeHud.Say(cast.Kind == EffectKind.Swapping ? $"和 {other} 换位  ·  饱食度 -15%" :
                spirit ? $"{other} 换走了你的身体！" : $"{other} 和你换了位置！", 2f);
            return;
        }
        if (!actor)
            return;
        if (!_root)
            _root = new GameObject("RatLab · 场景技能");
        var effect = new GameObject("RatLab " + cast.Kind).AddComponent<FieldEffects>();
        var anchor = effect.transform;
        anchor.SetParent(_root.transform, false);
        anchor.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z), Quaternion.Euler(0, cast.Yaw, 0));
        effect._cast = cast;
        if (cast.Kind == EffectKind.Rat)
            StandIn.Dress(anchor, ((RatController)actor).RatAnimation.Animator, true);
        else
        {
            effect._cook = (ChefController)actor;
            _chef = effect;
            var body = new GameObject("替身").transform;
            body.SetParent(anchor, false);
            body.localPosition = effect._cook.Animator.transform.localPosition;
            StandIn.Dress(body, effect._cook.Animator, false);
        }
    }

    private void Update()
    {
        var game = GameManager.instance;
        if (!game || game.CurrentGameState.Value != GameState.InGame)
        {
            Clear();
            return;
        }
        float elapsed = Mathf.Max(0f, (float)(game.NetworkManager.ServerTime.Time - _cast.Start));
        bool keep = _cast.Kind switch
        {
            EffectKind.Rat => elapsed < Balance.DecoySeconds && Run(elapsed),
            _ => elapsed < Balance.ScarecrowSeconds && _cook && _cook.IsSpawned &&
                !_cook.IsHoldingItem && Listening.CageDistance(_cook) > Listen.SafeRadius
        };
        if (!keep)
            Destroy(gameObject);
    }

    private bool Run(float time)
    {
        float distance = time * Balance.DecoySpeed - _travelled;
        if (distance <= 0)
            return true;
        Vector3 start = transform.position + Vector3.up * .11f;
        if (Physics.SphereCast(start, .075f, transform.forward, out _, distance + .115f, Walls, QueryTriggerInteraction.Ignore)
            || !Floor(start + transform.forward * distance, out var next))
            return false;
        transform.position = next.point;
        _travelled += distance;
        return true;
    }
}
