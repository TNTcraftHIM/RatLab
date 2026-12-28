using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// The fixture supplies real test items to ToiletPair. Unity prefab generation and
// replacement of lost papers are deliberately unavailable in this static scene.
internal static class ToiletSupply
{
    internal static bool CanSupply(int nearby) => nearby >= 8;
    internal static bool Ensure(int needed) => needed <= 0;
    internal static bool Recover(int remaining, int live, Dictionary<ulong, PickUpInteractable> paper) => false;
    internal static void ReturnLost(PickUpInteractable item) { }
    internal static void Reset() { }
}

// Only the boundaries are simulated. Cooldowns and actor checks run in the real Jobs code.
internal static class ScoutVision
{
    public static void Show() => UiProbe.ScoutVision = true;
    public static void Hide() => UiProbe.ScoutVision = false;
}

// Capture the view request. Renderer, flashlight and scene visibility need the real game.
internal static class CloakVisual
{
    public static void Apply(Frame frame)
    {
        UiProbe.CloakPhase = (int)frame.Cloak;
        UiProbe.CloakActor = frame.CloakActor;
    }

    public static void Reset()
    {
        UiProbe.CloakPhase = 0;
        UiProbe.CloakActor = 0;
    }
}

internal static class Restaurant
{
    public static int Layout { get; private set; }
    public static int Draw(bool goals, bool ritual, FixedSites keep = FixedSites.None) =>
        Seating.Draw(goals, ritual, Layout, count => Random.Range(0, count), keep: keep);
    public static void Apply(int layout) => Layout = layout;
    public static void PlaceRing() { }
}

// The renderer returns whether the owner is following visible tracks.
internal static class TrailView
{
    public static bool Tick(ChefController chef, bool active, float seconds)
    {
        UiProbe.TrailSeconds = active ? seconds : 0;
        return active && UiProbe.Following;
    }
    public static void Reset() => UiProbe.TrailSeconds = 0;
}

// Keep attachment identities for the real interaction patches, leaving meshes and audio to Unity.
internal static class TrapView
{
    private static readonly HashSet<ulong> Actors = new();
    public static void Clear() => Actors.Clear();
    public static bool Attached(RatController rat) => rat && LocalView.InMatch && Actors.Contains(rat.NetworkObjectId);
    public static void Apply(Cast cast)
    {
        if (cast.Yaw > 0)
            Actors.Add(cast.Actor);
        if (cast.Yaw == 0)
            Actors.Remove(cast.Actor);
    }
    public static void Draw(Frame frame)
    {
        if (frame.TrapMeters < 0)
            Clear();
    }
}

// NativeHud.Echo sets these once. The native icon can outlive its deadline while fading.
internal sealed class AlertMessageElement : MonoBehaviour
{
    public Vector3 WorldPos;
    public float MaxTime;
}

// Drive the real host broadcast. The test replaces only the scene lookup and drawing.
internal static class FieldEffects
{
    private static Transform _decoy;
    private static ulong _actor;
    private static double _expires;

    static FieldEffects()
    {
        TaskScene.Eligible = () => (ServiceGoals.CanCook(), ServiceGoals.CanClog(), ServiceGoals.CanUseDoors());
        TaskScene.PracticeToilets = () => ToiletPair.Find(requireNearby: true)?.Status ?? 0;
        TaskScene.Nearest = ServiceTask.FindNearest;
        UiProbe.Hidden = Stealth.Hidden;
        UiProbe.NotifySwap = (actor, recipient) =>
            Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = actor }, recipient);
        // Only skill drills pin a lineup. Round and network checks use the actual draw.
        UiProbe.AssignDrill = (jobs, styles) =>
        {
            var game = GameManager.instance;
            var rats = new Dictionary<ulong, Job>();
            var chefs = new Dictionary<ulong, ChefStyle>();
            for (int i = 0; i < game.RatControllers.Count; i++)
                rats.Add(game.RatControllers[i].OwnerClientId, (Job)jobs[i]);
            for (int i = 0; i < game.ChefControllers.Count; i++)
                chefs.Add(game.ChefControllers[i].OwnerClientId, (ChefStyle)styles[i]);
            Jobs.Start(rats, chefs, Restaurant.Layout);
        };
    }
    public static void Clear()
    {
        Stealth.ClearView();
        ChefMovement.ClearReports();
        Recall.Reset();
        Bowling.Reset();
        StrongRush.Reset();
        Tug.Reset();
        Sentry.Reset();
        Hunt.ClearView();
        TrapView.Clear();
        _decoy = null;
    }
    public static Transform DecoyFor(ulong actor) =>
        actor == _actor && (Time.time < _expires || Recall.Pending(actor)) ? _decoy : null;
    internal static Transform ChefDouble => DecoyFor(_actor);
    public static float ScarecrowLeft(ulong actor, double now) =>
        DecoyFor(actor) ? Mathf.Max(0, (float)(_expires - now)) : 0;
    public static void RemoveDecoy(ulong actor)
    {
        if (actor == _actor)
        {
            Sentry.Reset();
            _decoy = null;
        }
    }
    public static bool SafeReturn(ChefController chef, Vector3 point) => !Physics.Wall;
    public static void Scarecrow(ChefController chef)
    {
        var forward = chef.CharacterController.transform.forward;
        Emit(chef, EffectKind.Scarecrow, (float)(System.Math.Atan2(forward.x, forward.z) * 180 / System.Math.PI));
    }
    public static bool TryDecoy(RatController rat, float? yaw = null)
    {
        if (!UiProbe.AllowSceneEffect || !rat.IsGroundedOrClimbing)
            return false;
        Emit(rat, EffectKind.Rat, yaw ?? rat.FirstPersonCameraPosition.eulerAngles.y);
        return true;
    }

    internal static void Emit(PlayerController owner, EffectKind kind, float yaw = 0)
    {
        // Flat floor with room for the decoy on the right side of the mirror.
        var point = owner.CharacterController.transform.position;
        double radians = yaw * System.Math.PI / 180;
        float offset = kind == EffectKind.Rat ? MirrorMotion.Spacing / 2 : 0;
        Session.Emit(new Cast
        {
            Actor = owner.NetworkObjectId,
            Kind = kind,
            Start = Time.time,
            X = point.x + offset * (float)System.Math.Cos(radians),
            Y = point.y,
            Z = point.z - offset * (float)System.Math.Sin(radians),
            Yaw = yaw
        });
    }

    public static void Play(Cast cast)
    {
        if (cast.Kind == EffectKind.ChefChoice)
        {
            ChefChoice.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.ShepherdSwap)
        {
            ShepherdSwap.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.MoleMark)
        {
            NativeHud.MoleMark(cast);
            return;
        }
        UiProbe.LastActor = cast.Actor;
        if (cast.Kind == EffectKind.Rush)
        {
            if (cast.Yaw == RushRules.Pull)
                Tug.Apply(cast);
            else
                StrongRush.Apply(cast);
        }
        // Count network delivery only. ContractCheck checks the owner gate on the actual HUD call.
        if (cast.Kind == EffectKind.Alert)
            UiProbe.SentrySignals++;
        if (cast.Kind == EffectKind.Trap)
            TrapView.Apply(cast);
        if (cast.Kind == EffectKind.Breath)
            Stealth.Apply(cast.Actor, cast.Start);
        if (cast.Kind == EffectKind.Echo)
        {
            ChefMovement.Report(new AlertMessageElement
            {
                WorldPos = new Vector3(cast.X, cast.Y, cast.Z),
                MaxTime = Listen.MarkerSeconds
            }, cast);
            UiProbe.Echoes++;
            UiProbe.EchoActor = cast.Actor;
            UiProbe.EchoX = cast.X;
            UiProbe.EchoUntil = cast.Start;
        }
        if (cast.Kind == EffectKind.Rat)
        {
            UiProbe.Reflect = new MirrorMotion(cast.X, cast.Z, cast.Yaw).Reflect;
            UiProbe.Decoys++;
        }
        if (cast.Kind == EffectKind.Scarecrow)
        {
            _actor = cast.Actor;
            _expires = cast.Start + Balance.ScarecrowSeconds;
            _decoy = new Transform { position = new Vector3(cast.X, cast.Y, cast.Z), rotation = Quaternion.Euler(0, cast.Yaw, 0) };
            var chef = GameManager.instance.ChefControllers.Find(candidate => candidate.NetworkObjectId == cast.Actor);
            Sentry.Watch(chef, _decoy, cast.Start);
            UiProbe.Doubles++;
        }
        if (cast.Kind is EffectKind.RecallStart or EffectKind.RecallLand or EffectKind.RecallBlocked)
            Recall.Apply(cast);
        if (cast.Kind == EffectKind.Swapped)
            UiProbe.SwapNotices++;
    }
}

// Replace prefab and scene operations only. Actual timing and cooldowns stay in Jobs.
internal static class Projection
{
    public static RatController Body { get; private set; }
    public static GhostController Spirit { get; private set; }
    public static bool Active => Body;
    public static ulong Owner => Body ? Body.OwnerClientId : 0;
    public static float Distance => Active ? Vector3.Distance(Body.CharacterController.transform.position,
        Spirit.CharacterController.transform.position) : float.PositiveInfinity;
    public static bool CanReturn => Active && !Body.IsHeldByChef && Distance <= .75f;
    internal static bool IsBody(RatController rat) => Body == rat;
    public static bool Borrowed(GhostController ghost) => Active && Spirit == ghost;

    public static bool TryLeave(RatController rat)
    {
        UiProbe.Projections++;
        if (Active || !UiProbe.AllowSceneEffect)
            return false;
        Body = rat;
        Body.ControllingClientIdVar.Value = 999;
        Spirit = new GhostController
        {
            OwnerClientId = Owner,
            NetworkObjectId = Body.NetworkObjectId + 5000,
            ControllingClientIdVar = new(Owner),
            IsOwner = Body.IsOwner
        };
        Spirit.CharacterController.transform.position = Body.CharacterController.transform.position;
        GameManager.instance.Ghosts.Add(Spirit);
        return true;
    }

    public static bool TryReturn(ulong id)
    {
        if (!CanReturn || Owner != id)
            return false;
        End(false);
        return true;
    }

    public static void End(bool lethal)
    {
        if (!Active)
            return;
        if (lethal)
            Body.RatStateVar.Value = RatController.RatState.Dead;
        else
        {
            GameManager.instance.Ghosts.Remove(Spirit);
            Body.ControllingClientIdVar.Value = Owner;
        }
        Body = null;
        Spirit = null;
    }
}

// Keep the local hold/release boundary and targeted launch. Flight, aiming geometry,
// contact and bottle physics require the scene.
internal static class Bowling
{
    private static ChefController _chef;
    private static RatController _rat;
    private static PickUpInteractable _item;
    public static bool Aiming => _chef;

    public static void InterruptSwap(RatController first, RatController second) { }
    public static bool Ready(ChefController chef)
    {
        if (!chef || !chef.IsSpawned)
            return false;
        if (chef.HeldRat is RatController rat)
            return !chef.HeldObject && rat.IsSpawned && rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef;
        var item = chef.HeldObject;
        if (!item || !item.IsSpawned || !item.HoldableByChef || item.HeldBy != chef ||
            item.OwnerClientId != chef.OwnerClientId)
            return false;
        if (item is RatPoison poison)
            return poison.UsesLeftVar.Value > 0;
        if (item.TryGetComponent<GunInteractable>(out var gun))
            return gun.IsSpawned;
        return item.TryGetComponent<RatEatable>(out var meal) && meal.IsSpawned && meal.FoodAmount > 0;
    }

    public static bool Begin(ChefController chef)
    {
        if (!UiProbe.AllowSceneEffect || !Ready(chef) || !chef.IsServer || RatStatus.Interacting(chef))
            return false;
        if (chef.HeldObject)
        {
            var item = chef.HeldObject;
            // The native Drop wrapper forwards to this RPC, including the return of ownership.
            item.DropServerRpc(new(chef));
            return !chef.HeldObject && !item.HeldBy;
        }
        var rat = chef.HeldRat;
        rat.pickup.DropRatServerRpc(new(rat), new(chef));
        if (rat.IsHeldByChef || chef.HeldRat)
            return false;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Bowling,
            Actor = rat.NetworkObjectId,
            Start = Time.time,
            Z = BowlingRules.Speed,
            Yaw = 1
        }, rat.OwnerClientId);
        return true;
    }

    public static bool PollAim(ChefController chef, bool ready)
    {
        var input = InputController.instance;
        bool started = input.GetSprintStarted();
        bool released = input.GetSprintEnded();
        if (!started && !Aiming)
            return false;
        if (!ready || !Ready(chef) || !UiProbe.AllowSceneEffect ||
            (Aiming && (_chef != chef || _rat != chef.HeldRat || _item != chef.HeldObject)))
        {
            CancelAim();
            if (started)
                NativeHud.Denied();
            return false;
        }
        if (released || !input.GetSprint())
        {
            CancelAim();
            return released;
        }
        _chef = chef;
        _rat = chef.HeldRat;
        _item = chef.HeldObject;
        return false;
    }

    public static void CancelAim()
    {
        _chef = null;
        _rat = null;
        _item = null;
    }

    public static bool Tick() => false;
    public static bool Move(RatController rat) => false;
    public static void Reset() => CancelAim();
}

// Camera and controls still run through PuppetView. Rendering needs the Unity scene.
internal static class PuppetLook
{
    public static void Tick() { }
    public static void Reset() { }
}
