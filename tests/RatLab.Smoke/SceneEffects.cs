using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// Record the signal received by each local observer. Eye materials require Unity.
internal static class MoleEyes
{
    internal const byte Report = 1;
    internal static void Receive(RatLab.API.RoleSignal signal) =>
        UiProbe.MoleEyes.Add((signal.OwnerId, signal.Read<double>()));
    internal static void Tick() { }
    internal static void Reset() => UiProbe.MoleEyes.Clear();
}

// Record the cut mask delivered to the flour effect. Materials and particles require Unity.
internal static class FlourDust
{
    internal static void Receive(int status) => UiProbe.FlourStatus = status;
    internal static void Reset() => UiProbe.FlourStatus = 0;
}

// SelfCare drives the real interaction and status bar. Ignore only the extra hint row.
internal static class CareHint
{
    internal static readonly RatLab.API.TextTable Copy = new(typeof(CareHint), "traps");
    internal static void Tick(bool playing) { }
    internal static void Reset() { }
}

// Exercise the real cage input and progress bar. The spare prompt row needs a Unity canvas.
internal sealed class SpareActionRow
{
    internal void Show(GameScreen screen, string key, string action) { }
    internal void Release() { }
}

internal sealed class BreakFree
{
    internal const int Count = 4;
    internal void Hide() => UiProbe.BreakDirection = -1;
    internal void Clear() => UiProbe.BreakIndex = UiProbe.BreakDirection = -1;
    internal int Tick(bool playing, float secondsLeft, int index, int direction)
    {
        UiProbe.BreakIndex = index;
        UiProbe.BreakDirection = direction;
        int input = UiProbe.BreakInput;
        UiProbe.BreakInput = -1;
        return playing && secondsLeft > 0 ? input : -1;
    }
}

internal sealed class TimingCheck
{
    internal static bool Ready => GameCanvas.instance.CurrentScreen is GameScreen;
    internal bool Done { get; private set; }
    internal int Elapsed { get; private set; }
    internal void Pause() { }
    internal void Reset() { Done = false; Elapsed = 0; }
    internal bool? Step(RatController rat, float elapsedSeconds, float durationSeconds, bool guaranteed,
        bool healing, float? activeSeconds = null, float? startSeconds = null)
    {
        if (Done || elapsedSeconds < TimingWindow.Trigger * durationSeconds)
            return null;
        UiProbe.TimingCalls++;
        Elapsed = (int)((activeSeconds ?? elapsedSeconds) * 1000);
        var result = UiProbe.TimingResult;
        UiProbe.TimingResult = null;
        Done = result.HasValue;
        return result;
    }
}

internal static class TimingCheckHud
{
    internal static void Tick() { }
    internal static void Hide() { }
}

// The sight is drawn and heard only on the shooter's machine. Count the presses that catch a rat, never a second one for the host's check.
internal static class DuelMark
{
    internal const float PuffSize = 2f;
    internal static bool Lit => false;
    internal static void Fire(ChefController chef, UnityEngine.Vector3 end, RatController rat) => UiProbe.MarkHits += rat ? 1 : 0;
    internal static void Preview(ChefController chef) => UiProbe.SightOn = chef;
    internal static void Clear() { }
}

// The real receiver selects the rat and checks the deadline. Record its sound and optional flash request.
internal static class DuelWarningFlash
{
    internal static void Play(RatController rat, double until, bool flash) =>
        UiProbe.DuelWarnings.Add((rat.NetworkObjectId, until, flash));
    internal static void Clear() { }
}

// Observe each delivered result after the actual host draw and network dispatch.
internal static class TarotHud
{
    internal static void Show(TarotResult result)
    {
        UiProbe.TarotShows++;
        UiProbe.Tarot = (result.Caster, result.Target, (byte)result.Card, (byte)result.Reveal, result.Until,
            result.Partner, result.ShareDelta);
    }
    internal static void Reset() => UiProbe.Tarot = null;
    internal static void Tick() { }
}

// Preserve the stage coordinates for DuelView's real owner movement. Omit the room mesh and HUD.
internal static class BowlStage
{
    internal static readonly Vector3 Center = new(128, 1, 112);
    internal static GameObject Root { get; private set; }
    internal static Vector3 ChefSpawn => Center - Vector3.forward * 3.35f;
    internal const float ChefYaw = 0;
    internal static Vector3 Point(int slot) => Center + new Vector3((slot - 2) * 1.16f, 1.05f, .5f);
    internal static bool Contains(Vector3 point) => Root && InBounds(point);
    internal static bool InBounds(Vector3 point)
    {
        var local = point - Center;
        return Mathf.Abs(local.x) <= 4 && Mathf.Abs(local.z) <= 5 && local.y is >= -.10f and <= 4.4f;
    }
    internal static bool Ensure() => Root ??= new GameObject();
    internal static void Clear() => Root = null;
}

internal static class BowlHud
{
    internal static bool Visible { get; private set; }
    internal static void Draw(in GambleNotice state)
    {
        Visible = state.Result is GambleResult.Preparing or GambleResult.Pending or GambleResult.Lifting or GambleResult.Chasing;
        UiProbe.BowlAnswer = state.Bowl;
    }
    internal static void Hide()
    {
        Visible = false;
        UiProbe.BowlAnswer = 0;
    }
    internal static void Reset() => Hide();
}

// Supply only spawned objects and their geometry. BowlProps keeps its real authority and RPC hooks.
internal static partial class BowlProps
{
    private static ulong _nextId = 4800;
    internal static bool Build(ChefController chef, RatController rat)
    {
        Clear();
        _chef = chef;
        _rat = rat;
        for (int i = 0; i < Slots.Length; i++)
        {
            var bowl = RatEnterable.Spawn(++_nextId, BowlStage.Point(i + 1));
            Slots[i] = (bowl, bowl.Pickup);
        }
        return true;
    }

    internal static bool Sync(ulong first, ulong second, ulong third)
    {
        var spawns = GameManager.instance.NetworkManager.SpawnManager.SpawnedObjects;
        for (int i = 0; i < Slots.Length; i++)
        {
            ulong id = i == 0 ? first : i == 1 ? second : third;
            if (!spawns.TryGetValue(id, out var obj) || obj.Child is not RatEnterable bowl || !bowl.IsSpawned)
                return false;
            Slots[i] = (bowl, bowl.Pickup);
        }
        return true;
    }
    internal static Vector3 RatFoot(RatController rat, int slot) => DuelView.Spawn(rat, BowlStage.Point(slot));
    private static void Align(RatController rat, int slot) =>
        At(slot).HoldOffset = At(slot).transform.position - RatFoot(rat, slot);
    private static bool InReach(ChefController chef, PickUpInteractable item) =>
        CloakGuard.InReach(chef, item.transform.position, .25f);
    private static void Despawn(RatEnterable bowl)
    {
        if (!bowl.IsServer)
            return;
        bowl.NetworkManager.SpawnManager.SpawnedObjects.Remove(bowl.NetworkObjectId);
        bowl.Pickup.IsSpawned = bowl.IsSpawned = false;
    }
}

// Preserve the real stage's spawn points, bounds and lifetime. Only the mesh and renderer calls are replaced.
internal static class DuelStageRoom
{
    internal static void Build(Transform root) => UiProbe.DuelRoom = root;
}

// AwaySign keeps who is away, the deadline and the smoke. Only the cloned meshes and the badge are replaced.
internal sealed class AwayModel
{
    private readonly UiProbe.AwayMark _mark;
    internal AwayModel(bool chef, Vector3 at, float yaw, string icon) =>
        UiProbe.AwaySigns.Add(_mark = new UiProbe.AwayMark { Chef = chef, At = at, Yaw = yaw, Icon = icon });
    internal void Draw(float ring, bool soon) => (_mark.Ring, _mark.Soon) = (ring, soon);
    internal void Remove() => UiProbe.AwaySigns.Remove(_mark);
}

// Keep the real challenge clocks, stage controls and return path. Replace only scene assets and device input.
internal static class BanishCourse
{
    internal static void Build(RopeRound game)
    {
        UiProbe.ExileRoom = true;
        UiProbe.ExileGap = game?.Gap == true;
    }
    internal static void Draw(RopeRound game) { }
    internal static void Clear() => UiProbe.ExileRoom = UiProbe.ExileGap = false;
}

internal static class AimFx
{
    // Record the effect sent to this player, without simulating the mesh or choosing a target.
    private static (ChefController Owner, double Until, Bounds Body) _gamble;
    internal static void Play(Cast cast)
    {
        var ring = (cast.Actor, cast.Start, new Vector3(cast.X, cast.Y, cast.Z), cast.Yaw);
        if (cast.Kind == EffectKind.GambleRing)
        {
            UiProbe.GambleRings.Add(ring);
            if (cast.Yaw == ExileRingSignal.Lit)
            {
                var chef = GameManager.instance.ChefControllers.Find(c => c.NetworkObjectId == cast.Actor);
                _gamble = (chef, cast.Start, chef ? chef.CharacterController.bounds : default);
                UiProbe.Hunted = GambleThreatens;
            }
            else if (_gamble.Owner && _gamble.Owner.NetworkObjectId == cast.Actor)
                Clear();
        }
        else
            UiProbe.ExileRings.Add(ring);
    }
    internal static bool GambleLit(ChefController chef) => chef && chef.IsSpawned && _gamble.Owner == chef &&
        AimRules.RingLit(_gamble.Until, chef.NetworkManager.ServerTime.Time);
    // The same question the host asks when it draws, with the chef's body at the ring's center.
    internal static bool GambleThreatens(RatController rat) => GambleLit(_gamble.Owner) &&
        Gamble.CanDraw(rat, _gamble.Body, (int)Gambler.RingRadius) && !rat.GetCurrentInteractable();
    internal static void Clear() => _gamble = default;
    internal static void Preview(ChefController chef, bool gamble = false)
    {
        if (gamble)
            UiProbe.BigRingAimed = chef;
        else
            UiProbe.RingAimed = chef;
    }
}

// The table is a copy of the native rat table. Keep only which rat row moved into it.
internal static class MoleBoard
{
    internal static void Show(ScoreScreen screen, int below)
    {
        if (UiProbe.MoleBoard != null)
            throw new System.InvalidOperationException("The previous Mole table is still on the results screen.");
        UiProbe.MoleBoard = below;
    }
    internal static void Clear() => UiProbe.MoleBoard = null;
}

internal static class ExileHud
{
    internal static void Draw() { }
    internal static void Clear() { }
}

internal static class OrdersInput
{
    internal static readonly string[] Labels = { "W", "S", "A", "D" };
    internal static void Bind(InputController input) { }
    internal static (int Pressed, bool Held) ReadMove(InputController input) =>
        (UiProbe.OrderDirection, UiProbe.OrderDirection != -1);
}

// Only the boundaries are simulated. Cooldowns and actor checks run in the real Jobs code.
internal static class ScoutVision
{
    public static bool Show(RatController quarry = null, GhostController spirit = null, bool? inCage = null) =>
        UiProbe.ScoutVision = true;
    public static void Hide()
    {
        Projection.ForgetClientBody();
        UiProbe.ScoutVision = false;
    }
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

// The chef supplies the material in every view. Unity owns the actual renderer materials.
internal static class WispVisual
{
    internal static void Apply(in Frame state)
    {
        if (state.WispActorPlusOne == 0)
        {
            Reset();
            return;
        }
        var rat = Wisp.Target(state);
        UiProbe.WispRat = rat;
        UiProbe.WispChef = rat ? Stealth.CurrentChef(GameManager.instance) : null;
        UiProbe.WispOpacity = rat ? Wisp.Opacity(rat) : 1f;
    }

    internal static void Reset()
    {
        Wisp.Reset();
        UiProbe.WispRat = null;
        UiProbe.WispChef = null;
        UiProbe.WispOpacity = 1f;
        UiProbe.WispResets++;
    }
}

// The actual station table and both text hooks live in Restaurant.Hints.cs. Only scene placement is simulated.
internal static partial class Restaurant
{
    static Restaurant() => UiProbe.Opening = () =>
        (Session.Epoch, Session.Roles, (ushort)Session.Features, Layout, Plugin.GoalLockSeconds, Plugin.TrapsEnabled);

    public static int Layout { get; private set; }
    public static int Draw(bool goals, bool ritual, FixedSites keep = FixedSites.None) =>
        Seating.Draw(goals, ritual, Layout, count => Random.Range(0, count), keep: keep,
            annexOven: TaskScene.AnnexOvenRoomName != null);
    public static void Apply(int layout)
    {
        Layout = TaskScene.AnnexOvenRoomName != null ? layout : Seating.SetOven(layout, false);
        var hook = UiProbe.NextLayout;
        UiProbe.NextLayout = null;
        hook?.Invoke(Layout);
    }
    public static void PlaceRing() { }
}

// Supply the active map's optional room names. The formatting and reveal rules run in Advanced.
internal static class RestaurantMap
{
    internal static RatLab.API.IRestaurantLayout Current =>
        BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("ratlab.rooms", out var info) &&
        info?.Instance is RatLab.API.IRestaurantLayout map && info.Instance && info.Instance.isActiveAndEnabled && map.Active
            ? map : null;

    // Without a supplied map name, the production adapter falls back to the original room.
    internal static string AlternateStation(GameGoal goal, Location room, out Vector3 point)
    {
        point = default;
        return TaskScene.Alternate?.Invoke(goal, room);
    }

    internal static string RoomName(Location room, bool oven = false) =>
        oven && Seating.AnnexOven(Restaurant.Layout) ? TaskScene.AnnexOvenRoomName : TaskScene.RoomName?.Invoke(room);
}

// Record what the actual dial binding sends to the paper. Materials and glyphs need Unity.
internal static class PhoneClue
{
    internal static bool ShowNumber(PhoneInteractable phone, string number)
    {
        TaskScene.PhoneShows++;
        if (!TaskScene.PhonePaperReady)
            return false;
        TaskScene.PhoneLabel = (phone, number);
        return true;
    }

    internal static void ClearNumber() => TaskScene.PhoneLabel = default;
}

// The engine owns the renderers. Record shuffle attempts and simulate one missing cable.
internal static class WireShuffle
{
    internal static bool Apply(byte order)
    {
        if (order >= 24)
            return false;
        UiProbe.CableAttempts++;
        if (UiProbe.RejectNextCableOrder)
        {
            UiProbe.RejectNextCableOrder = false;
            return false;
        }
        UiProbe.CableOrder = order;
        return true;
    }
    internal static void Reset() => UiProbe.CableOrder = 0;
}

// Unity supplies ground contacts, line of sight and the print under the crosshair.
// Hunt owns consumption, body validation, marker positions and timing.
internal static class TrailView
{
    public static RatController Aimed { get; private set; }
    public static bool Tick(ChefController chef, bool active, float seconds)
    {
        UiProbe.TrailSeconds = active ? seconds : 0;
        Aimed = active ? UiProbe.AimedPrint : null;
        return active && UiProbe.Following;
    }
    public static void Reset()
    {
        UiProbe.TrailSeconds = 0;
        Aimed = null;
    }
}

// TrapView runs unchanged. Record every request for a ground ring before Unity renders it.
internal static class TrapCoat
{
    internal static bool Use(Mousetrap trap)
    {
        bool coated = UiProbe.CoatNextTrap;
        UiProbe.CoatNextTrap = false;
        return coated;
    }

    internal static bool Holding(Placeable place) => false;
}

internal static class TrapPreview
{
    public static void Mark(Cast cast, double now) =>
        UiProbe.TrapMarks.Add((cast.Actor, new Vector3(cast.X, cast.Y, cast.Z)));
    public static void Draw(ChefController chef) { }
    public static void Clear() => UiProbe.TrapMarks.Clear();
}

// NativeHud.Echo sets these once. The native icon can outlive its deadline while fading.
internal sealed class AlertMessageElement : MonoBehaviour
{
    public GameObject gameObject = new();
    public Vector3 WorldPos;
    public float MaxTime;
    public void ResetTime() { }
}

// Keep DecoyGroup's real routes, jumps and individual collision checks. Only the copied meshes are omitted.
internal sealed class StandIn
{
    public static StandIn Mirrors(Transform[] anchors, RatController rat)
    {
        UiProbe.Decoys += anchors.Length;
        UiProbe.DecoyAnchors = anchors;
        return new StandIn();
    }
    public void Follow() { }
    public void Release() { }
}

// Drive the real host broadcast on a flat floor. Scene geometry is supplied by the fixture.
internal static class FieldEffects
{
    internal const int Walls = 1;
    internal const float BodyHeight = .11f;
    private static Transform _decoy;
    private static ChefController _cook;
    private static double _placed;
    private static bool _alerted;
    private static ulong _actor;
    private static double _expires;

    internal static bool Floor(Vector3 position, out RaycastHit hit) =>
        Physics.Raycast(position, Vector3.down, out hit, .25f, Walls, QueryTriggerInteraction.Ignore);
    internal static bool Path(Vector3 start, Vector3 end, out Vector3 ground, float startLift = 0, float endLift = 0)
    {
        ground = new Vector3(end.x, 0, end.z);
        return UiProbe.AllowSceneEffect;
    }
    static FieldEffects()
    {
        TaskScene.Eligible = () => (ServiceGoals.CanCook(), ServiceGoals.CanClog(), ServiceGoals.CanUseDoors());
        TaskScene.PracticeToilets = () => ToiletPair.Find(requireNearby: true)?.Status ?? 0;
        TaskScene.Nearest = ServiceTask.FindNearest;
        TaskScene.CurrentGoals = () => new TaskStep().CurrentGoals();
        TaskScene.Targets = (goal, rat) =>
        {
            var output = new List<Component>();
            TaskStep.Collect(goal, rat, output, TaskStep.FindPickups);
            return output;
        };
        TaskScene.MoleHint = actor => GoalLock.Hint(actor, GameCanvas.instance.GetScreen<GameScreen>(), NativeHud.Text, hideProgress: true);
        TaskScene.ReceivedProgress = () => ServiceTask.Progress;
        TaskScene.DrawLive = mask => ServiceTask.Draw(GameManager.instance, (GoalPool)mask);
        TaskScene.DrawExperimental = mask => ServiceTask.DrawExperimental(GameManager.instance, (GoalPool)mask);
        TaskScene.Experimental = active => ServiceTask.Experimental = active;
        TaskScene.BeginExperimental = (roles, features) =>
        {
            Session.EndHostMatch();
            ServiceTask.Experimental = true;
            return Session.BeginMatch(true, roles, (TaskFeatures)features);
        };
        UiProbe.BowlInBounds = BowlStage.InBounds;
        UiProbe.ClearBowlStage = BowlStage.Clear;
        UiProbe.CareProgress = TrapSnare.CareProgress;
        UiProbe.CareElapsed = TrapSnare.CareElapsed;
        UiProbe.TrapRemaining = TrapSnare.Remaining;
        UiProbe.InjuryStart = TrapView.InjuryStart;
        UiProbe.CanTreatSelf = TrapSnare.CanTreatSelf;
        UiProbe.CueDone = TrapSnare.CueDone;
        UiProbe.UntrapDone = TrapSnare.UntrapDone;
        UiProbe.Held = CaughtTrap.Held;
        UiProbe.Poisoned = TrapSnare.Poisoned;
        UiProbe.PoisonLeft = TrapView.PoisonLeft;
        UiProbe.ShowPoisonMarker = TrapView.ShowPoisonMarker;
        UiProbe.Locked = CaughtTrap.Locked;
        UiProbe.RequestCare = Session.RequestCare;
        UiProbe.ChefDouble = () => ChefDouble;
        UiProbe.SentryTarget = () => Sentry.Target;
        UiProbe.NearestReport = chef => ChefMovement.NearestReport(chef, chef.NetworkManager.ServerTime.Time, out var marker)
            ? marker.WorldPos : (Vector3?)null;
        AudioProbe.WardenStep = BreathAudio.UpdateWarden;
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
            // Registered roles start with the round's first broadcast. Like the practice room, a later redraw starts them itself.
            bool opened = Session.Epoch != 0 && Equals(typeof(Plugin).GetField("_opened",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null), Session.Epoch);
            Jobs.Start(rats, chefs, Restaurant.Layout);
            if (opened)
                RoleRuntime.Launch();
        };
    }
    public static void Clear()
    {
        UiProbe.FieldClears++;
        AimFx.Clear();
        DuelWarningFlash.Clear();
        ChefMovement.ClearReports();
        Recall.Reset();
        Tug.Reset();
        RemoveDecoy(_actor);
        Hunt.ClearView();
        TrapView.Clear();
        UiProbe.DecoyActive = null;
        UiProbe.DecoyAnchors = null;
    }
    public static Transform DecoyFor(ulong actor) =>
        actor == _actor && (Time.time < _expires || Recall.Pending(actor)) ? _decoy : null;
    internal static Transform ChefDouble => DecoyFor(_actor);
    internal static Transform WardenHand(ulong actor) => DecoyFor(actor)
        ? new Transform { position = _decoy.position + Vector3.up + _decoy.forward * .4f } : null;
    internal static void DismissWarden(ulong actor)
    {
        if (Recall.Pending(actor))
            Recall.Interrupt(actor);
        else if (DecoyFor(actor) && _cook && _cook.IsServer)
            Session.Emit(new Cast { Kind = EffectKind.WardenEnd, Actor = actor, Start = _placed });
    }
    public static float ScarecrowLeft(ulong actor, double now) =>
        DecoyFor(actor) ? Mathf.Max(0, (float)(_expires - now)) : 0;
    public static void RemoveDecoy(ulong actor)
    {
        if (actor == _actor)
        {
            Sentry.Reset();
            BreathAudio.ClearWarden();
            UiProbe.Patrol = null;
            _cook = null;
            _decoy = null;
            Warden.Ended(actor);
        }
    }
    public static bool SafeReturn(ChefController chef, Vector3 point) => !Physics.Wall;
    public static void Scarecrow(ChefController chef)
    {
        var forward = chef.CharacterController.transform.forward;
        Emit(chef, EffectKind.Scarecrow, (float)(System.Math.Atan2(forward.x, forward.z) * 180 / System.Math.PI));
    }
    public static bool TryDecoy(RatController rat, float heading, out bool blocked)
    {
        blocked = false;
        if (!rat.IsGroundedOrClimbing)
            return false;
        if (Emit(rat, EffectKind.Rat, heading))
            return true;
        blocked = true;
        return false;
    }

    internal static bool CopyBowls(Transform[] anchors, RatEnterable bowl)
    {
        UiProbe.Decoys += anchors.Length;
        UiProbe.DecoyAnchors = anchors;
        return true;
    }

    private static bool Emit(PlayerController owner, EffectKind kind, float yaw)
    {
        // On this flat floor the trickster's cast starts below its visuals, without a lateral offset.
        var point = owner is RatController rat ? rat.AllVisuals.position : owner.CharacterController.transform.position;
        var cast = new Cast
        {
            Actor = owner.NetworkObjectId,
            Kind = kind,
            Start = owner.NetworkManager.ServerTime.Time,
            X = point.x,
            Y = kind == EffectKind.Rat ? 0 : point.y,
            Z = point.z,
            Yaw = yaw
        };
        if (kind == EffectKind.Rat)
        {
            var caster = (RatController)owner;
            if (caster.EnteredObject is RatEnterable bowl)
            {
                cast.Kind = EffectKind.Bowl;
                cast.Actor = bowl.NetworkObjectId;
            }
            if (!DecoyGroup.CanStart(caster, cast))
                return false;
        }
        Session.Emit(cast);
        return true;
    }

    public static void Play(Cast cast)
    {
        if (cast.Kind is EffectKind.LuckyEscape or EffectKind.LuckySlip)
        {
            var rat = GameManager.instance.RatControllers.Find(r => r && r.IsSpawned && r.NetworkObjectId == cast.Actor);
            EscapeNotice.Show(cast, rat);
            return;
        }
        if (cast.Kind == EffectKind.DuelWarning)
        {
            DuelWarning.Receive(cast.Actor, cast.Start);
            return;
        }
        if (cast.Kind == EffectKind.SnarePrompt)
        {
            CaughtTrap.Prompt(cast);
            return;
        }
        if (cast.Kind == EffectKind.FighterStun)
        {
            foreach (var chef in GameManager.instance.ChefControllers)
                if (chef.NetworkObjectId == cast.Actor)
                    ChefStun.Apply(chef, cast.Start, Fighter.StunSeconds, "chef.stunned");
            return;
        }
        if (cast.Kind == EffectKind.Away)
        {
            AwaySign.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.WardenEnd)
        {
            if (cast.Start == _placed && !Recall.Pending(cast.Actor))
                RemoveDecoy(cast.Actor);
            return;
        }
        if (cast.Kind == EffectKind.WardenHold)
        {
            if (_alerted && _cook && _cook.IsSpawned && _cook.NetworkObjectId == _actor &&
                cast.Start == _placed && !Recall.Pending(_actor) && DecoyFor(_actor))
                Sentry.Hold(_cook, cast);
            return;
        }
        if (cast.Kind == EffectKind.ChefChoice)
        {
            ChefChoice.Receive(cast);
            return;
        }
        if (cast.Kind == EffectKind.ShepherdJump)
        {
            ShepherdJump.Apply(cast);
            return;
        }
        if (cast.Kind == EffectKind.MoleMark)
        {
            NativeHud.MoleMark(cast);
            return;
        }
        if (cast.Kind == EffectKind.PoisonAlarm)
        {
            PoisonAlarm.Show(cast);
            return;
        }
        if (cast.Kind is EffectKind.ExileFailed or EffectKind.ExileReturned)
        {
            NativeHud.ExileReturned(cast);
            return;
        }
        if (cast.Kind == EffectKind.ExileFine)
        {
            NativeHud.Announce(Exiler.Text.Format("exile.fined", Mathf.Max(1, Mathf.RoundToInt(cast.Yaw))));
            return;
        }
        if (cast.Kind == EffectKind.NoCageSite)
        {
            CageHint.NoSite(cast);
            return;
        }
        if (cast.Kind is EffectKind.ExileRing or EffectKind.GambleRing)
        {
            AimFx.Play(cast);
            return;
        }
        UiProbe.LastActor = cast.Actor;
        if (cast.Kind == EffectKind.Tug)
            Tug.Apply(cast);
        // Count network delivery only. ContractCheck checks the owner gate on the actual HUD call.
        if (cast.Kind == EffectKind.Alert && !_alerted && cast.Actor == _actor && cast.Start == _placed &&
            DecoyFor(_actor) && !Recall.Pending(_actor))
        {
            _alerted = true;
            _decoy.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z), Quaternion.Euler(0, cast.Yaw, 0));
            UiProbe.Patrol = null;
            UiProbe.SentrySignals++;
        }
        if (cast.Kind == EffectKind.Trap)
            TrapView.Apply(cast);
        if (cast.Kind == EffectKind.Echo)
        {
            var game = GameManager.instance;
            var limit = game.GetControlledPlayerController() is ChefController chef &&
                LocalView.TryGetState(chef, out var frame) && frame.Style == ChefStyle.Shepherd ?
                ShepherdJump.MarkerSeconds : EchoChef.MarkerSeconds;
            ChefMovement.Report(new AlertMessageElement
            {
                WorldPos = new Vector3(cast.X, cast.Y, cast.Z),
                MaxTime = Mathf.Min(limit, (float)(cast.Start - game.NetworkManager.ServerTime.Time))
            }, cast);
            UiProbe.Echoes++;
            UiProbe.EchoActor = cast.Actor;
            UiProbe.EchoX = cast.X;
            UiProbe.EchoUntil = cast.Start;
        }
        if (cast.Kind is EffectKind.Rat or EffectKind.Bowl)
        {
            var game = GameManager.instance;
            var rat = game.RatControllers.Find(r => r.IsSpawned && (cast.Kind == EffectKind.Bowl
                ? r.EnteredObject is RatEnterable bowl && bowl.NetworkObjectId == cast.Actor && bowl.EnteredBy == r
                : r.NetworkObjectId == cast.Actor));
            if (!rat || !MirrorMotion.Active(cast.Start, game.NetworkManager.ServerTime.Time, Trickster.DecoySeconds))
                return;
            var group = new DecoyGroup(rat, cast);
            float seconds = Trickster.DecoySeconds;
            if (group.Follow(new Transform()))
                UiProbe.DecoyActive = now => MirrorMotion.Active(cast.Start, now, seconds) && group.Follow();
        }
        if (cast.Kind == EffectKind.Scarecrow)
        {
            var chef = GameManager.instance.ChefControllers.Find(candidate => candidate.IsSpawned && candidate.NetworkObjectId == cast.Actor);
            if (!chef)
                return;
            _actor = cast.Actor;
            _placed = cast.Start;
            _alerted = false;
            _cook = chef;
            _expires = cast.Start + Warden.DurationSeconds;
            _decoy = new Transform { eulerAngles = new Vector3(0, cast.Yaw) };
            _decoy.SetPositionAndRotation(new Vector3(cast.X, cast.Y, cast.Z), Quaternion.Euler(0, cast.Yaw, 0));
            if (chef.IsServer)
            {
                // Scenarios advance the real host patrol explicitly. Unity normally derives these fields from rotation.
                var patrol = new Patrol(chef, _decoy);
                UiProbe.Patrol = seconds =>
                {
                    patrol.Tick(Sentry.Target, seconds);
                    _decoy.forward = _decoy.rotation * Vector3.forward;
                    float yaw = (float)(System.Math.Atan2(_decoy.forward.x, _decoy.forward.z) * 180 / System.Math.PI);
                    _decoy.eulerAngles = new Vector3(0, yaw);
                };
            }
            Sentry.Watch(chef, _decoy, cast.Start);
            UiProbe.Doubles++;
        }
        if (cast.Kind is EffectKind.RecallStart or EffectKind.RecallLand or EffectKind.RecallBlocked)
            Recall.Apply(cast);
        if (cast.Kind == EffectKind.Swapped)
        {
            UiProbe.SwapNotices++;
            var me = GameManager.instance.GetControlledPlayerController();
            bool spirit = me is GhostController;
            bool held = cast.Yaw != 0f || (me is RatController mouse && mouse.IsHeldByChef);
            string other = Words.Events["swap.name"];
            foreach (var player in GameManager.instance.AllPlayerControllers)
                if (player && player.IsSpawned && player.NetworkObjectId == cast.Actor)
                {
                    other = SwapRules.DisplayName(player.UserNameVar.Value.ToString()) ?? other;
                    break;
                }
            NativeHud.Announce(Words.Events.Format(HudCueRules.SwappedKey(spirit, held), other), urgent: held);
        }
    }
}

// Each pull shows one sheet and plays one sound on every machine. Count them here.
internal static class PaperSheet
{
    internal static void Fly(UnityEngine.Transform rack) => UiProbe.PaperSheets++;
}

// Viewport sampling and drawing require Unity. Only record delivery after the actual Session checks.
internal static class ScoutAlert
{
    internal static void Receive(ulong chefActor, ulong ratActor, double sampledAt, bool seen) =>
        UiProbe.ScoutSight.Add((chefActor, ratActor, sampledAt, seen));
}

// Camera and controls still run through PuppetView. Rendering needs the Unity scene.
internal static class PuppetLook
{
    public static void Tick() { }
    public static void Reset() { }
}

internal static class PropLook
{
    public static void Tick() { }
    public static void Reset() { }
    public static void ClearView(UnityEngine.Vector3 camera) { }
}
