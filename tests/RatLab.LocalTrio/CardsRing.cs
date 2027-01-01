using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private sealed class RingObservation
    {
        internal readonly string Case;
        internal readonly RatController Runner;
        internal TeleportTube Exit;
        internal readonly List<Vector3> Smoke = new();
        internal RingObservation(string name, RatController runner) => (Case, Runner) = (name, runner);
        internal GameObject Root;
        internal Vector3 Center, Point, Home;
        internal double Lit, Until, End, Off;
        internal int Radius, Samples, Drift, LastFrame = -1, Wire, Refused, Tones, FirstWait;
        internal bool Alert, Faded, Taken;
        internal object Packet;
        // Only the host samples the candidates and the one actual draw.
        internal int Initial, Final, From, To, ChefMove, Draws;
        internal bool Tube, Covered;
        internal RatController Picked;
    }

    private static RingObservation _warning;
    private static string RingPosition(Vector3 p) => $"{Millimeters(p.x)},{Millimeters(p.y)},{Millimeters(p.z)}";
    private static int DistanceMm(Vector3 a, Vector3 b) => Millimeters(GroundPlane(a - b).magnitude);

    private static void WatchGambleRing(Harmony harmony)
    {
        HarmonyMethod Observe(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(Advanced("AimFx"), "Play"), postfix: Observe(nameof(PlayedRing)));
        harmony.Patch(AccessTools.Method(Advanced("AimFx"), "Hide"), prefix: Observe(nameof(HidingRing)));
        harmony.Patch(AccessTools.Method(typeof(FMODUnity.RuntimeManager), "CreateInstanceWithinMaxDistance",
            new[] { typeof(FMOD.GUID), typeof(Vector3), typeof(FMOD.Studio.EventInstance).MakeByRefType() }),
            postfix: Observe(nameof(RingTone)));
        harmony.Patch(AccessTools.Method(_local, "Receive"), postfix: Observe(nameof(RingWait)));
        harmony.Patch(AccessTools.Method(Advanced("WarpFx"), "Puff"), postfix: Observe(nameof(RingPuff)));
        harmony.Patch(AccessTools.Method(Advanced("Gamble"), "Draw"),
            prefix: Observe(nameof(BeforeBowlDraw)), postfix: Observe(nameof(AfterBowlDraw)));
        harmony.Patch(AccessTools.Method(typeof(RatController), "FixedUpdate"),
            prefix: Observe(nameof(BeforePaceStep)), postfix: Observe(nameof(AfterPaceStep)));
    }

    private static void ReadGambleEffect(Packet packet, ulong sender)
    {
        _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch != Epoch;
        ulong actor = packet.Get<ulong>("Actor");
        if (packet.Name("Kind") == "Away")
        {
            // Away signs live until the existing private hand ends, including after the ring has closed.
            _badPacket |= actor != _chef.NetworkObjectId && actor != _actor.NetworkObjectId && actor != _shell.NetworkObjectId;
            return;
        }
        var ring = _warning;
        if (ring == null || packet.Name("Kind") != "GambleRing" || actor != _chef.NetworkObjectId ||
            ring.Packet != null || ++ring.Wire > 2)
        {
            Unexpected(packet, sender);
            return;
        }
        ring.Packet = packet.Body;
    }

    private static void PlayedRing(object[] __args)
    {
        object cast = __args[0];
        if (Read(cast, "Kind").ToString() != "GambleRing")
            return;
        var ring = _warning;
        if (ring == null || !Fresh || Epoch != _epoch || (ulong)Read(cast, "Actor") != _chef.NetworkObjectId ||
            !Host && !cast.Equals(ring.Packet))
        {
            _badPacket = true;
            return;
        }
        ring.Packet = null;
        var point = new Vector3((float)Read(cast, "X"), (float)Read(cast, "Y"), (float)Read(cast, "Z"));
        double stamp = (double)Read(cast, "Start");
        float signal = (float)Read(cast, "Yaw");
        if (signal != 0)
        {
            ring.Taken = signal == 1;
            ring.Point = point;
            _badPacket |= ring.Lit == 0 || ring.End != 0 || stamp < ring.Until ||
                signal != (ring.Case == "draw" ? 1 : 2) || !ring.Taken && point != ring.Center;
            ring.End = stamp;
            if (ring.Case == "run")
                Move = Vector2.zero;
            return;
        }

        var fx = Advanced("AimFx");
        _badPacket |= ring.Lit != 0 || _notices != 0 || InHand || Read(fx, "_owner") as ChefController != _chef ||
            (double)Read(fx, "_until") != stamp || Convert.ToInt32(Read(cast, "Kind")) != 32;
        ring.Lit = ServerNow;
        ring.Until = stamp;
        ring.Center = point;
        ring.Root = Read(fx, "_ring") as GameObject;
        var alert = Read(fx, "_alert") as AlertMessageElement;
        ring.Alert = alert;
        _badPacket |= alert && (alert.MaxTime <= 0 || Vector3.Distance(alert.WorldPos + Vector3.up * .25f, point) >= .01f ||
            !alert.Id.StartsWith($"ratlab-ring-{_chef.NetworkObjectId}-", StringComparison.Ordinal));
        if (Host)
        {
            var origin = _chef.CharacterController.bounds;
            _badPacket |= Vector3.Distance(point, new Vector3(origin.center.x, origin.min.y, origin.center.z)) > .01f;
            ring.From = DistanceMm(ring.Runner.CharacterController.bounds.center, point);
            ring.Initial = Candidates(origin).Length;
        }
        SampleGambleRing();
        if (ring.Case == "run" && (Cook || Pilot))
            Move = Vector2.up;
    }

    private static void SampleGambleRing()
    {
        var ring = _warning;
        if (ring == null || ring.Lit == 0 || ring.Off != 0 || ring.LastFrame == Time.frameCount)
            return;
        ring.LastFrame = Time.frameCount;
        var line = ring.Root ? ring.Root.transform.Find("Line") : null;
        if (!line || !line.gameObject.activeInHierarchy || !line.TryGetComponent<MeshRenderer>(out var edge) || !edge.enabled)
        {
            _badPacket = true;
            return;
        }
        ring.Samples++;
        if (ring.Case == "tube")
            _badPacket |= !InsideExit(ring.Exit, ring.Runner);
        // GambleFloor builds the radius into the mesh. Its transform has unit scale.
        var extents = edge.bounds.extents;
        ring.Radius = Millimeters(extents.x);
        ring.Drift = Math.Max(ring.Drift, Millimeters(Vector3.Distance(line.position, ring.Center)));
        _badPacket |= ring.Radius != 6000 || Millimeters(extents.z) != 6000 || ring.Drift > 10 ||
            ServerNow < ring.Until && (InHand || _notices != 0 || Cook && (float)Read(State, "Wait") > 0);
        if (!ring.Alert)
            _badPacket |= Read(Advanced("AimFx"), "_alert") is AlertMessageElement;
        else if (Pilot && ring.Case == "run" && ServerNow < ring.Until &&
            DistanceMm(_actor.CharacterController.bounds.center, ring.Center) > 6000)
            ring.Faded |= Read(Advanced("AimFx"), "_alertFade") is CanvasGroup fade && fade && fade.alpha == 0;
    }

    // The original GameScreen plays AlertSound at the ring center before AimFx.Play returns.
    private static void RingTone(FMOD.GUID __0, Vector3 __1, bool __result)
    {
        if (_warning is not { Off: 0 } ring || !Canvas || Canvas.CurrentScreen is not GameScreen screen ||
            screen.AlertSound.IsNull || !__0.Equals(screen.AlertSound.Guid))
            return;
        var root = Read(Advanced("AimFx"), "_ring") as GameObject;
        if (root && root.activeSelf && Vector3.Distance(root.transform.position, __1) < .01f)
        {
            ring.Tones++;
            _badPacket |= !__result;
        }
    }

    // Refresh sends the first cooldown in the same server tick as the closing effect, to either chef owner.
    private static void RingWait()
    {
        if (_warning is { End: > 0, FirstWait: 0 } ring && Cook)
            ring.FirstWait = Millimeters((float)Read(State, "Wait"));
    }

    private static void HidingRing()
    {
        if (_warning is { Lit: > 0, Off: 0 } ring && ring.Root && ring.Root.activeSelf)
            ring.Off = ServerNow;
    }

    private static void RingPuff(Vector3 position, bool __result)
    {
        // On the target's client movement makes the puff. Other peers see it when the away sign appears.
        if (__result && _warning is { Lit: > 0 } ring)
            ring.Smoke.Add(position);
    }

    private static RatController[] Candidates(Bounds origin)
    {
        var game = Advanced("Gamble");
        var reach = AccessTools.Method(game, "InReach");
        var available = AccessTools.Method(game, "Available");
        return Game.RatControllers.Where(rat => rat && rat.IsSpawned && rat.CharacterController.enabled &&
            !rat.GetCurrentInteractable() && !rat.GetCurrentTeleport() && !rat.EnteredObject &&
            Game.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat &&
            (bool)available.Invoke(null, new object[] { rat }) &&
            (bool)reach.Invoke(null, new object[] { origin, rat.CharacterController.bounds.center, 6 })).ToArray();
    }

    private static void BeforeBowlDraw(ChefController chef, Bounds origin, int range)
    {
        var ring = _warning;
        if (!Host || ring == null || ++ring.Draws != 1 || chef != _chef || range != 6 ||
            ring.Until == 0 || ServerNow < ring.Until || _notices != 0)
        {
            _badPacket = true;
            return;
        }
        _badPacket |= Vector3.Distance(new Vector3(origin.center.x, origin.min.y, origin.center.z), ring.Center) > .01f;
        var runner = ring.Runner;
        ring.To = DistanceMm(runner.CharacterController.bounds.center, ring.Center);
        ring.ChefMove = DistanceMm(chef.CharacterController.bounds.center, ring.Center);
        // Even a wall or the ceiling could exclude this rat from the draw. Check the actual
        // tube decision independently, while the original rat is still at the entrance.
        var gamble = Advanced("Gamble");
        ring.Tube = (bool)AccessTools.Method(gamble, "InTube").Invoke(null, new object[] { runner });
        if (ring.Case == "tube")
            _badPacket |= !InsideExit(ring.Exit, runner) || !ring.Tube ||
                (bool)AccessTools.Method(gamble, "Available").Invoke(null, new object[] { runner });
        ring.Covered = runner.EnteredObject && CoveredBy(runner, runner.EnteredObject);
        var pool = Candidates(origin);
        ring.Final = pool.Length;
        if (pool.Length == 2)
        {
            // Preview the stock reservoir draw, then restore the stream before the unmodified host call.
            var state = Random.state;
            try
            { ring.Picked = pool[Random.Range(0, 2) == 0 ? 1 : 0]; }
            finally { Random.state = state; }
            ring.Home = ring.Picked.CharacterController.transform.position;
        }
    }

    private static void AfterBowlDraw(RatController __result) =>
        _badPacket |= _warning == null || _warning.Picked != __result;

    private static void FinishGambleRing(RatController target)
    {
        var r = _warning;
        bool draw = target, run = r.Case == "run";
        bool warned = !Cook && (draw || run && Pilot);
        float cooldown = RoleNumber("Gambler", "cooldown", "GambleCooldown");
        int firstWait = Cook ? Millimeters(draw ? cooldown : cooldown / 6f) : 0;
        int wait = Cook ? Millimeters((float)Read(State, "Wait")) : 0;
        int smoke = draw ? r.Smoke.Count(p => Vector3.Distance(p, r.Point) < .15f) : r.Smoke.Count;
        Require("gamble ring rendered once at its original center until the shared deadline",
            !_badPacket && r.Alert == warned && r.Tones == (warned ? 1 : 0) && r.Faded == (run && Pilot) &&
            r.Samples >= 2 && r.Drift <= 10 && r.Root && !r.Root.activeSelf &&
            r.Lit < r.Until && r.Until - r.Lit <= .6 && (!Host || Math.Abs(r.Until - r.Lit - .5) < .000001) &&
            r.Off >= r.Until - .1 && r.Off <= r.Until + .25 && r.End >= r.Until && r.Taken == draw &&
            r.Wire == (Host ? 0 : 2) && r.Refused == (!Host && Cook && !draw ? 1 : 0) &&
            smoke == (draw ? 1 : 0) && r.FirstWait == firstWait &&
            (Cook ? wait > 0 && wait <= r.FirstWait && (float)Read(State, "Cooldown") == cooldown : wait == 0));
        if (Host)
        {
            Require("only the final in-range free rats enter the native bowl draw",
                r.Draws == 1 && r.Initial == (draw ? 2 : run ? 1 : 0) && r.Final == (draw ? 2 : 0) &&
                r.From <= 6000 && (run ? r.To > 6000 && r.ChefMove >= 100 : r.To <= 6000) &&
                r.Tube == (r.Case == "tube") && r.Covered == (r.Case == "cover") &&
                r.Picked == target && (!draw || Vector3.Distance(r.Home, r.Point) < .01f));
            Log($"pool r={_cardsRound} case={r.Case} initial={r.Initial} final={r.Final} runner={r.Runner.NetworkObjectId} " +
                $"from={r.From} to={r.To} chefMove={r.ChefMove} tube={r.Tube} cover={r.Covered}");
        }
        static string TimeText(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        Log($"ring r={_cardsRound} case={r.Case} epoch={_epoch} chef={_chef.NetworkObjectId} center={RingPosition(r.Center)} " +
            $"until={TimeText(r.Until)} lit={TimeText(r.Lit)} off={TimeText(r.Off)} end={TimeText(r.End)} " +
            $"result={(r.Taken ? "Taken" : "Empty")} point={RingPosition(r.Point)} radius={r.Radius} alert={r.Alert} " +
            $"tones={r.Tones} faded={r.Faded} samples={r.Samples} drift={r.Drift} smoke={smoke} wire={r.Wire} " +
            $"firstWait={r.FirstWait} wait={wait} target={target?.NetworkObjectId ?? 0}");
        _warning = null;
    }

    // Only stage the starting points. Both players then walk via the ordinary input hook.
    // Tables, the cage and loose props vary per round. Pick one continuous lane on the host.
    private static string RunningLane()
    {
        int mask = LayerMask.GetMask("Default", "DontPush", "Cage");
        bool FloorAt(Vector3 p) => Physics.Raycast(p + Vector3.up * .4f, Vector3.down, out var hit, .5f,
            mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y) < .04f;
        for (int z = 8; z >= -19; z--)
            for (int x = -13; x <= 14; x++)
            {
                var at = new Vector3(x, 0, z);
                if (!FloorAt(at))
                    continue;
                foreach (var direction in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                {
                    var edge = at + direction * 5.87f;
                    if (!FloorAt(edge) || !FloorAt(edge + direction) ||
                        Physics.CheckCapsule(at + Vector3.up * .4f, at + Vector3.up * 1.60f, .36f, mask, QueryTriggerInteraction.Ignore) ||
                        Physics.CapsuleCast(at + Vector3.up * .4f, at + Vector3.up * 1.6f, .36f, direction, 2, mask, QueryTriggerInteraction.Ignore) ||
                        Physics.CapsuleCast(at + Vector3.up * .17f, at + Vector3.up * 1.2f, .14f, direction, 7, mask, QueryTriggerInteraction.Ignore))
                        continue;
                    return $"{x}|{z}|{(int)direction.x}|{(int)direction.z}";
                }
            }
        throw new InvalidOperationException("No unobstructed seven-metre restaurant lane");
    }

    private static void ParkOtherRat(RatController rat, Vector3 origin)
    {
        var places = new[] { new Vector3(-10.887f, 0, -3.924f), new Vector3(12, 0, 6), BowlFloor };
        var spot = places.OrderByDescending(p => GroundPlane(p - origin).sqrMagnitude).First();
        rat.TeleportTo(Floor(spot, .125f), Quaternion.identity);
    }

    // A separate motion sample one metre inside the nominal edge. It never triggers the ability.
    // Count actual rat updates; at 24 render frames/s several physics steps can run in one frame.
    private sealed class PaceSample
    {
        internal Vector3 Center, Start, Finish;
        internal bool Sprint, Measuring, WrongInput;
        internal int Steps;
        internal float Elapsed;
        internal bool Done => Elapsed >= .5f - .00001f;
    }

    private static PaceSample _pace;

    private static void BeforePaceStep(RatController __instance)
    {
        var p = _pace;
        if (p == null || p.Done || __instance != _actor)
            return;
        var input = InputController.instance;
        bool moving = input.GetMove().y > .95f && input.GetSprint() == p.Sprint;
        if (!p.Measuring)
        {
            if (!moving)
                return;
            p.Measuring = true;
            p.Start = _actor.CharacterController.bounds.center;
            p.Center = _chef.CharacterController.bounds.center;
        }
        p.WrongInput |= !moving || !_actor.CanControlCharacter() || _actor.IsSprinting != p.Sprint ||
            _actor.HeldObject || _actor.EnteredObject || _actor.GetCurrentTeleport();
    }

    private static void AfterPaceStep(RatController __instance)
    {
        if (_pace is not { Measuring: true, Done: false } p || __instance != _actor)
            return;
        p.Steps++;
        p.Elapsed += Time.fixedDeltaTime;
        p.Finish = _actor.CharacterController.bounds.center;
    }

    private static IEnumerable<Func<bool>> MeasurePace()
    {
        var p = new PaceSample { Sprint = _cardsRound == 2 };
        var temporary = Keyboard.current == null;
        var keyboard = temporary ? InputSystem.AddDevice<Keyboard>() : Keyboard.current;
        Require("empty handed stationary runner before the pace sample", Pilot && _actor.CanControlCharacter() &&
            _actor.CharacterController.isGrounded && GroundPlane(_actor.Velocity).magnitude < .02f &&
            !_actor.HeldObject && !_actor.IsSprinting && _actor.SprintAmountVar.Value > .5f);
        _pace = p;
        PhysicalMouseInput = true;
        try
        {
            InputSystem.QueueStateEvent(keyboard, p.Sprint ? new KeyboardState(Key.W, Key.LeftShift) : new KeyboardState(Key.W));
            yield return Until("half a second of native rat movement", () => p.Done, 3);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Until("native rat movement keys released", () => InputController.instance.GetMove() == Vector2.zero &&
                !InputController.instance.GetSprint() && !_actor.IsSprinting, 1);
        }
        finally
        {
            _pace = null;
            PhysicalMouseInput = false;
            if (temporary)
                InputSystem.RemoveDevice(keyboard);
        }
        int start = DistanceMm(p.Start, p.Center), finish = DistanceMm(p.Finish, p.Center);
        int travel = DistanceMm(p.Start, p.Finish), ms = Millimeters(p.Elapsed);
        Require("native pace measured from one metre inside the edge", !p.WrongInput && p.Steps > 0 &&
            Math.Abs(start - 5000) <= 30 && Math.Abs(ms - 500) <= 25 && travel > 0 && finish > start &&
            finish - start <= travel + 2 && _notices == 0 && _warning == null);
        Log($"pace r={_cardsRound} actor={_actor.NetworkObjectId} mode={(p.Sprint ? "sprint" : "walk")} " +
            $"start={start} finish={finish} travel={travel} ms={ms} steps={p.Steps} escaped={finish > 6000}");
    }

    private static IEnumerable<Func<bool>> CheckEmptyRings()
    {
        yield return CardsGate("ring-lane", Host ? RunningLane() : "ok");
        var lane = CardsData("host", "ring-lane").Split('|').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        var origin = new Vector3(lane[0], 0, lane[1]);
        var direction = new Vector3(lane[2], 0, lane[3]);
        if (Cook)
            _chef.TeleportTo(ChefFloor(origin), Quaternion.LookRotation(direction));
        else if (Pilot)
            _actor.TeleportTo(Floor(origin + direction * 5f, .125f), Quaternion.LookRotation(direction));
        else
            ParkOtherRat(_shell, origin);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return CardsGate("pace-start");
        yield return Delay(.75f);
        if (Pilot)
            foreach (var step in MeasurePace())
                yield return step;
        yield return CardsGate("pace-finished");
        if (Pilot)
            _actor.TeleportTo(Floor(origin + direction * 5.87f, .125f), Quaternion.LookRotation(direction));
        foreach (var step in EmptyRing("run", _actor))
            yield return step;

        if (_cardsRound == 1)
        {
            // Agree on the very same linked exit. In particular, the chef's local tube visuals are hidden.
            string Exit() => Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None)
                .Where(t => t.IsSpawned && !t.IsNestTeleporter && t.LinkedTeleporter)
                .OrderByDescending(t => t.GetComponentsInChildren<Collider>().Any(c => c.enabled && c.isTrigger))
                .ThenBy(t => t.NetworkObjectId).First().NetworkObjectId.ToString(CultureInfo.InvariantCulture);
            yield return CardsGate("tube-id", Host ? Exit() : "ok");
            ulong tubeId = ulong.Parse(CardsData("host", "tube-id"), CultureInfo.InvariantCulture);
            var tube = Net.SpawnManager.SpawnedObjects[tubeId].GetComponent<TeleportTube>();
            var mouth = tube.StartPoint.position;
            var outside = GroundPlane(mouth - tube.EndPoint.position).normalized;
            var middle = Vector3.Lerp(mouth, tube.EndPoint.position, .5f);
            if (Cook)
                _chef.TeleportTo(ChefFloor(mouth + outside * 1.6f), Quaternion.LookRotation(-outside));
            else if (Partner)
                _shell.TeleportTo(middle, Quaternion.LookRotation(outside));
            else
                ParkOtherRat(_actor, mouth);
            Physics.SyncTransforms();
            yield return CardsGate("tube-staged");
            yield return Delay(.65f);
            yield return Until("native tube overlap before the warning", () => InsideExit(tube, _shell));
            foreach (var step in EmptyRing("tube", _shell, tube))
                yield return step;
        }
        else
        {
            yield return CardsGate("ring-bowl", Host ? PlacePropBowl() : "ok");
            ulong id = ulong.Parse(CardsData("host", "ring-bowl"), CultureInfo.InvariantCulture);
            var spawned = Net.SpawnManager.SpawnedObjects;
            yield return Until("native bowl on the kitchen floor", () => spawned.ContainsKey(id) &&
                Vector3.Distance(spawned[id].transform.position, BowlFloor) < .55f);
            var bowl = spawned[id].GetComponent<RatEnterable>();
            if (Cook)
                _chef.TeleportTo(ChefFloor(BowlFloor + Vector3.right * .88f), Quaternion.LookRotation(Vector3.left));
            else if (Pilot)
                ParkOtherRat(_actor, BowlFloor);
            else
            {
                _shell.TeleportTo(Floor(BowlFloor, .11f), Quaternion.identity);
                Physics.SyncTransforms();
                yield return Delay(.55f);
                _shell.FirstPersonCameraPosition.LookAt(bowl.GetComponentInChildren<BoxCollider>().bounds.center);
                GameCamera.instance.HardsetPosition();
                yield return Until("E reaches the original bowl", () => Offered(_shell, bowl));
                UseNext();
            }
            yield return Until("the native bowl hides the rat", () => UnderBowl(bowl));
            foreach (var step in EmptyRing("cover", _shell))
                yield return step;
            if (Partner)
                bowl.StartInteract(_shell);
            yield return Until("rat leaves the original bowl", () => !_shell.EnteredObject && !bowl.EnteredBy &&
                bowl.OwnerClientId == NetworkManager.ServerClientId);
        }
        yield return CardsGate("ring-free");
    }

    // TeleportTube.Update disables the visual subtree, including every trigger, only on the chef.
    // Retain the native test on both rat clients and verify the same body at that exit on all three.
    private static int MouthDistance(TeleportTube exit, RatController rat) =>
        Millimeters(Vector3.Distance((exit.StartPoint.position + exit.EndPoint.position) * .5f,
            rat.CharacterController.bounds.center));

    private static bool InsideExit(TeleportTube exit, RatController rat)
    {
        if (!exit || !exit.IsSpawned || !exit.LinkedTeleporter || exit.LinkedTeleporter.LinkedTeleporter != exit ||
            MouthDistance(exit, rat) > 100)
            return false;
        var current = rat.GetCurrentTeleport();
        return Cook ? !current && !exit.Visuals.gameObject.activeInHierarchy &&
            exit.GetComponentsInChildren<Collider>().Length == 0 :
            current == exit && exit.Visuals.gameObject.activeInHierarchy;
    }

    private static IEnumerable<Func<bool>> EmptyRing(string name, RatController runner, TeleportTube exit = null)
    {
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return CardsGate(name + "-placed");
        yield return Delay(.75f);
        var sample = _warning = new RingObservation(name, runner) { Exit = exit };
        yield return CardsGate(name + "-ready");
        if (Cook)
            _shift = Time.frameCount + 1;
        yield return Until("empty ring " + name, () => sample.End != 0 && sample.Off != 0 &&
            (!Cook || Host || sample.Refused == 1), 4);
        yield return Delay(.2f);
        Require("no private hand or grip after " + name, CardTablesClear && _notices == 0 &&
            _ready == 0 && !GameObject.Find("RatLab · Away") && !_chef.IsHoldingItem && !_actor.IsHeldByChef && !_shell.IsHeldByChef &&
            (!Cook || _chef.CanControlCharacter()) &&
            (name != "cover" || UnderBowl(_shell.EnteredObject)) && (name != "tube" || InsideExit(exit, runner)));
        if (name == "tube")
            Log($"tubeProof r={_cardsRound} id={exit.NetworkObjectId} runner={runner.NetworkObjectId} " +
                $"raw={runner.GetCurrentTeleport() == exit} visible={exit.Visuals.gameObject.activeInHierarchy} " +
                $"active={exit.GetComponentsInChildren<Collider>().Length} total={exit.GetComponentsInChildren<Collider>(true).Length} " +
                $"distance={MouthDistance(exit, runner)}");
        FinishGambleRing(null);
        if (Cook)
        {
            float seconds = sample.FirstWait / 1000f;
            yield return Until("empty ring cooldown expires " + name,
                () => ServerNow >= sample.End + seconds && (float)Read(State, "Wait") == 0, seconds + 2);
        }
        yield return CardsGate(name + "-done");
    }
}
