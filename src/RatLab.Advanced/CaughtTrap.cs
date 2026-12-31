using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 一个原夹只扣住一具原身体。伤势、拆夹读条和实际眩晕仍由 TrapSnare 与原版管理。
[HarmonyPatch]
internal static class CaughtTrap
{
    internal const float Duration = 30f;
    private static readonly List<Hold> Holds = new();
    private static readonly System.Random Shuffle = new();
    private static uint _turn;
    private static Cast _prompt;
    private static BreakFree _view;

    private sealed class Hold
    {
        internal readonly Mousetrap Trap;
        internal readonly RatController Rat;
        internal readonly ulong Actor, Owner;
        private readonly ulong _trapId;
        private readonly double _confirmBy;
        internal bool Confirmed, Coated;
        internal double Until;
        internal uint Turn;
        internal int Index;
        internal readonly byte[] Directions = { 1, 2, 3, 4 };

        internal Hold(Mousetrap trap, RatController rat)
        {
            Trap = trap;
            Rat = rat;
            Actor = rat.NetworkObjectId;
            Owner = rat.OwnerClientId;
            _trapId = trap.NetworkObjectId;
            // 原版眩晕由鼠的拥有端回写。无回执时不能把以后的一次电击算作这次中夹。
            _confirmBy = rat.NetworkManager.ServerTime.Time + 2;
            rat.HeldByVar.OnValueChanged += PickedUp;
        }

        internal bool Valid(double now) =>
            (Confirmed || now < _confirmBy) && (Until == 0 || now < Until) &&
            Trap && Trap.IsSpawned && Trap.NetworkObjectId == _trapId && Trap.HasTriggeredVar.Value &&
            Trap.Pickup && !Trap.Pickup.HeldBy && Rat && Rat.IsSpawned && Rat.NetworkObjectId == Actor &&
            Rat.OwnerClientId == Owner && RatStatus.CurrentBody(Rat) && !Rat.IsHeldByChef && !Rat.EnteredObject &&
            Rat.RatStateVar.Value != RatController.RatState.Dead && !Projection.IsBody(Rat) && !Puppet.IsShell(Rat) &&
            !Sentry.Held(Rat);

        // 同一帧内先抓后放也应解除。不能等到下一次轮询再看厨师手里还有没有鼠。
        private void PickedUp(NetworkBehaviourReference before, NetworkBehaviourReference after)
        {
            if (after.TryGet(out ChefController chef) && chef)
                Release(this);
        }

        internal void Detach() => Rat.HeldByVar.OnValueChanged -= PickedUp;

        internal Cast Question => new()
        {
            Kind = EffectKind.SnarePrompt,
            Actor = Actor,
            Start = Until,
            X = Turn,
            Y = Directions[Index],
            Z = Index
        };

        internal void Ask()
        {
            _turn = _turn == SnareRequest.MaxTurn ? 1 : _turn + 1;
            Turn = _turn;
            Session.Emit(Question, Owner);
        }
    }

    private static Hold Find(RatController rat)
    {
        foreach (var hold in Holds)
            if (ReferenceEquals(hold.Rat, rat) && hold.Actor == rat.NetworkObjectId)
                return hold;
        return null;
    }

    internal static bool Held(RatController rat) => rat && rat.IsSpawned &&
        (rat.IsServer ? Find(rat)?.Confirmed == true : TrapView.Caught(rat));

    internal static bool Locked(Mousetrap trap)
    {
        if (!trap || !trap.IsSpawned)
            return false;
        if (trap.IsServer)
        {
            foreach (var hold in Holds)
                if (hold.Trap == trap)
                    return true;
            return false;
        }

        // 客机只用已同步的扣留和原夹口位置过滤候选。房主终审始终查本次命中的原夹。
        if (!LocalView.HasRoles || !trap.HasTriggeredVar.Value || !trap.CheckCollider)
            return false;
        var mouth = trap.CheckCollider.bounds;
        foreach (var rat in GameManager.instance.RatControllers)
            if (rat && rat.CharacterController && TrapView.Caught(rat) &&
                Vector3.Distance(mouth.center, rat.CharacterController.bounds.center) <=
                    mouth.extents.magnitude + rat.CharacterController.bounds.extents.magnitude + .1f)
                return true;
        return false;
    }

    internal static void Contact(Mousetrap trap, RatController rat, bool coated = false)
    {
#if RATLAB_PRACTICE
        if (RatLab.Practice.Room.Current != RatLab.Practice.Course.Traps || trap != RatLab.Practice.Exercises.PracticeTrap)
            return;
#endif
        if (!trap || !trap.IsServer || !trap.IsSpawned || !rat || !rat.IsSpawned || rat.IsStunnedOrDead() ||
            Locked(trap) || Find(rat) != null)
            return;
        Holds.Add(new Hold(trap, rat) { Coated = coated });
    }

    // 药跟着已确认的这次扣留走，只取一次。没有真被夹住的鼠拿不到。
    internal static bool TakeCoat(RatController rat)
    {
        if (Find(rat) is not { Confirmed: true, Coated: true } hold)
            return false;
        hold.Coated = false;
        return true;
    }

    internal static void Stunned(RatController rat, double now)
    {
        var hold = Find(rat);
        if (hold is { Confirmed: false } && rat.RatStateVar.Value == RatController.RatState.Stunned && hold.Valid(now))
            hold.Confirmed = true;
    }

    internal static void Awakened(RatController rat, double now)
    {
        var hold = Find(rat);
        if (hold is not { Confirmed: true, Until: 0 } || !hold.Valid(now))
            return;
        // 原生醒来的那次回调开始倒数。再次眩晕不重新抽题，也不延长原截止时间。
        hold.Until = now + Duration;
        for (int i = BreakFree.Count - 1; i > 0; i--)
        {
            int j = Shuffle.Next(i + 1);
            (hold.Directions[i], hold.Directions[j]) = (hold.Directions[j], hold.Directions[i]);
        }
        hold.Ask();
    }

    internal static float Remaining(RatController rat, double now) =>
        Find(rat) is { Until: > 0 } hold ? Mathf.Clamp((float)(hold.Until - now), 0, Duration) : 0;

    internal static void Tick(double now)
    {
        for (int i = Holds.Count - 1; i >= 0; i--)
            if (!Holds[i].Valid(now))
                Release(Holds[i]);
    }

    // 只有原生救援已读满时才保留这次读条，让原版决定是否还要叫醒目标。
    internal static void Free(RatController rat)
    {
        if (Find(rat) is { Confirmed: true } hold)
            Release(hold, completed: true);
    }

    private static void Release(Hold hold, bool completed = false)
    {
        if (!Holds.Remove(hold))
            return;
        hold.Detach();
        if (!hold.Confirmed)
            return;
        if (hold.Until > 0)
            Session.Emit(new Cast { Kind = EffectKind.SnarePrompt, Actor = hold.Actor, Start = hold.Until }, hold.Owner);
        if (hold.Rat && hold.Rat.IsSpawned && hold.Rat.NetworkObjectId == hold.Actor)
        {
            if (!completed)
                TrapSnare.CancelHelp(hold.Rat);
            TrapSnare.Changed(hold.Rat);
        }
    }

    internal static void Answer(ulong sender, ulong actor, uint turn, byte direction)
    {
        if (!Plugin.Active || !Plugin.TrapsEnabled || RatLab.API.Round.ControlledPlayer(sender) is not RatController rat ||
            !rat || !rat.IsServer || !rat.IsSpawned || rat.NetworkObjectId != actor || rat.OwnerClientId != sender ||
            rat.RatStateVar.Value != RatController.RatState.Normal || Find(rat) is not { Confirmed: true, Until: > 0 } hold ||
            hold.Turn != turn || !hold.Valid(rat.NetworkManager.ServerTime.Time) || hold.Directions[hold.Index] != direction)
            return;
        if (++hold.Index == BreakFree.Count)
            Release(hold);
        else
            hold.Ask();
    }

    // 题面只发给本鼠。共有的受伤状态不会携带题号或答案。
    internal static void Prompt(in Cast cast)
    {
        if (cast.X == 0)
        {
            if (_prompt.Actor == cast.Actor && _prompt.Start == cast.Start)
                ClearView();
            return;
        }
        if (!GameManager.instance || GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            !rat || !rat.IsSpawned || !rat.IsOwner || rat.NetworkObjectId != cast.Actor ||
            cast.Start <= rat.NetworkManager.ServerTime.Time || (_prompt.Actor == cast.Actor &&
                (_prompt.Start > cast.Start || (_prompt.Start == cast.Start && _prompt.Z > cast.Z))))
            return;
        if (_prompt.Actor != cast.Actor || _prompt.Start != cast.Start)
            ClearView();
        _prompt = cast;
    }

    internal static void HandleInput(bool playing)
    {
        if (!playing || !GameManager.instance ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            !rat || !rat.IsSpawned || !rat.IsControlled || !rat.IsOwner || !Held(rat) ||
            rat.IsStunnedOrDead() || rat.IsHeldByChef || !rat.CanControlCharacter())
        {
            Hide();
            return;
        }
        double now = rat.NetworkManager.ServerTime.Time;
#if RATLAB_PRACTICE
        // 练习房共用一个连接，出题时可能正在看厨师或救援者，切回后接着同一题。
        if (Find(rat) is { Until: > 0 } hold)
            _prompt = hold.Question;
#endif
        var prompt = _prompt;
        if (prompt.Actor != rat.NetworkObjectId || prompt.Start <= now || prompt.X == 0)
        {
            Hide();
            return;
        }
        _view ??= new BreakFree();
        int pressed = _view.Tick(true, (float)(prompt.Start - now), (int)prompt.Z, (int)prompt.Y - 1);
        if (pressed is >= 0 and < BreakFree.Count)
            Session.RequestSnare(prompt.Actor, (uint)prompt.X, (byte)(pressed + 1));
    }

    internal static void Hide() => _view?.Hide();

    private static void ClearView()
    {
        _prompt = default;
        _view?.Clear();
        _view = null;
    }

    internal static void Reset()
    {
        foreach (var hold in Holds)
            hold.Detach();
        Holds.Clear();
        _turn = 0;
        ClearView();
    }

    internal static void Clear()
    {
#if RATLAB_PRACTICE
        Reset();
#else
        ClearView();
#endif
    }

#if RATLAB_PRACTICE
    internal const float HelpSeconds = TrapSnare.HelpSeconds, TreatSeconds = TrapSnare.TreatSeconds;
    private static Hold Current => Holds.Count == 0 || !Holds[0].Confirmed ? null : Holds[0];
    internal static RatController Target => Current?.Rat;
    internal static bool Awake => Current?.Until > 0;
    internal static int Progress => Current?.Index ?? 0;
    internal static float SecondsLeft => Target ? Remaining(Target, Target.NetworkManager.ServerTime.Time) : 0;
#endif

    // 捡起原夹会立即触发原生复位。除了本机提示，还须拦住旧候选发来的拾取请求。
    private static bool CanPickUp(PickUpInteractable item) =>
        !item.TryGetComponent<Mousetrap>(out var trap) || trap.Pickup != item || !Locked(trap);

    [HarmonyPostfix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CanBeInteractedBy))]
    private static void OfferPickup(PickUpInteractable __instance, ref bool __result)
    {
        if (__result && !CanPickUp(__instance))
            __result = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CompleteInstantInteraction))]
    private static bool Pickup(PickUpInteractable __instance) => CanPickUp(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickupServer(PickUpInteractable __instance) => CanPickUp(__instance);
}
