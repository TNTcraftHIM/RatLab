using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Props";
    private const string Tag = "props", PilotJob = "Puppeteer", ChefJob = "Listen";
    internal static Vector2 Move { get; private set; }
    private static int _bowlCasts, _bowlPackets, _yawRequests, _propFrames;
    private static ulong _castBowl;
    private static double _castStart;
    private static float _castYaw, _firstYaw;
    private static Packet _castPacket;
    private static PickUpInteractable _wearItem;
    private static (ulong Owner, ulong Chef, ulong Pilot, ulong Partner)? _retired;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        harmony.Patch(AccessTools.Method(Advanced("FieldEffects"), "Play"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveDecoy)));
    }

    private static void TickScenario() { }

    private static void ResetMeasurements()
    {
        _bowlCasts = _bowlPackets = _yawRequests = _propFrames = 0;
        _castBowl = 0;
        _castStart = _firstYaw = _castYaw = 0;
        _castPacket = null;
        _retired = null;
        _wearItem = null;
        Move = Vector2.zero;
    }

    private static void ObserveDecoy(object[] __args)
    {
        var cast = __args[0];
        int kind = (int)Read(cast, "Kind");
        if (kind != 23)
        {
            Log($"unexpected prop effect kind={kind}");
            _badPacket = true;
            return;
        }
        _bowlCasts++;
        _castBowl = (ulong)Read(cast, "Actor");
        _castStart = (double)Read(cast, "Start");
        _castYaw = (float)Read(cast, "Yaw");
        bool badYaw = RoleBook.Ported("Trickster") && _shell && !_shell.InFirstPersonVar.Value
            ? Mathf.Abs(Mathf.DeltaAngle(_shell.FirstPersonCameraPosition.eulerAngles.y, _castYaw)) > .01f
            : Mathf.Abs(Mathf.DeltaAngle(_firstYaw, _castYaw)) > .01f;
        _badPacket |= _bowlCasts != 1 || !Fresh || _epoch != Epoch || _castYaw is not (>= 0 and < 360) ||
            !(_castStart > 0 && _castStart <= ServerNow + .2 && ServerNow < _castStart + 3) ||
            (Host && !Partner && (_yawRequests == 0 || badYaw));
        if (Host)
            return;
        _badPacket |= _bowlPackets != 1 || !cast.Equals(_castPacket?.Body);
    }

    // Observe raw packets independently of the gameplay handlers. Never issue a skill from the probe.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        Vector3 Point(string x, string y, string z) => new(packet.Get<float>(x), packet.Get<float>(y), packet.Get<float>(z));
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State":
                if (!ReadState(sender, packet, 16))
                    return;
                _frames++;
                _badPacket |= packet.Name("Job") is not ("Trickster" or "Chef" or "Puppeteer") ||
                    packet.Name("Style") != "Listen" || packet.Get<int>("Layout") != 0;
                ulong wearer = packet.Get<ulong>("PuppetActor"), worn = packet.Get<ulong>("PuppetShell");
                if (wearer != 0 || worn != 0)
                {
                    _propFrames++;
                    _badPacket |= !_actor || !_wearItem || wearer != _actor.NetworkObjectId || worn != _wearItem.NetworkObjectId;
                }
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Trickster", "cooldown", "TricksterCd", 30),
                    ("Trickster", "boost", "SixDecoyBoostSeconds", 3),
                    ("Trickster", "decoy", "SixDecoyTenths", 30),
                    ("Listen", "warning", "WarningTenths", 5));
                if (!RoleBook.Ported("Puppeteer"))
                {
                    if (RoleBook.HasTuning("PuppetCost"))
                        _badPacket |= packet.Get<byte>("PuppetCost") != 5;
                    if (RoleBook.HasTuning("PuppetDrainTenths"))
                        _badPacket |= packet.Get<byte>("PuppetDrainTenths") != 10;
                    if (RoleBook.HasTuning("PuppetCd"))
                        _badPacket |= packet.Get<byte>("PuppetCd") != 20;
                }
                break;
            case "Press" when packet.Role == "Puppeteer":
                _requests++;
                var direction = Point("Dx", "Dy", "Dz");
                double at = packet.Get<double>("At");
                ulong item = packet.Get<ulong>("TargetPlusOne") - 1;
                bool valid = Host && _actor && _wearItem && sender != Net.LocalClientId && sender == _actor.OwnerClientId &&
                    _requests == 1 && packet.Epoch == _epoch && item == _wearItem.NetworkObjectId &&
                    at >= 0 && at <= ServerNow + .1 && ServerNow < at + .35 && direction.sqrMagnitude is > .999f and < 1.001f &&
                    Vector3.Distance(Point("X", "Y", "Z"), _actor.FirstPersonCameraPosition.position) <= _actor.MaxInteractDistance &&
                    Vector3.Dot(direction, _actor.FirstPersonCameraPosition.forward) >= .7f;
                Log($"wearRequest r={_seatRound} message={packet.Kind} role={packet.RoleKey:x16} bytes={packet.Bytes} " +
                    $"sender={sender} item={item} epoch={packet.Epoch} valid={valid}");
                _badPacket |= !valid;
                break;
            case "Press" when packet.Role == "Trickster":
                _yawRequests++;
                // Ported Trickster sends the 3D camera forward via RoleAim.TryView; legacy sent a level vector.
                var aim = Point("Dx", "Dy", "Dz");
                if (_yawRequests == 1)
                    _firstYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
                _badPacket |= !Host || !_shell || sender == Net.LocalClientId || sender != _shell.OwnerClientId ||
                    packet.Epoch != _epoch || packet.Get<ulong>("TargetPlusOne") != 0 ||
                    (!RoleBook.Ported("Trickster") && aim.y != 0) ||
                    packet.Get<double>("At") is not (>= 0 and < double.PositiveInfinity) ||
                    aim.sqrMagnitude is not (> .999f and < 1.001f);
                break;
            case "Effect":
                _bowlPackets++;
                _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch != _epoch || packet.Name("Kind") != "Bowl" ||
                    _bowlPackets != 1 || Point("X", "Y", "Z").sqrMagnitude is not (>= 0 and < float.PositiveInfinity);
                _castPacket = packet;
                break;
            case "Action":
                _badPacket |= !Host || _seatRound != 2 || sender != Game.ChefClientIdVar.Value ||
                    packet.Epoch != Epoch || packet.Action != 4;
                break;
            case "Sight":
                if (_retired is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    ulong chef = packet.Get<ulong>("Chef"), rat = packet.Get<ulong>("Rat");
                    bool sight = Host && _seatRound == 2 && packet.Epoch == _epoch && sender == old.Owner &&
                        chef == old.Chef && (rat == old.Pilot || rat == old.Partner) &&
                        packet.Get<double>("SampledAt") is >= 0 and < double.PositiveInfinity && packet.Get<byte>("Seen") <= 1;
                    _badPacket |= !sight;
                    Log($"retired sight epoch={packet.Epoch} sender={sender} chef={chef} rat={rat} valid={sight}");
                }
                else
                    _badPacket |= !Host || _seatRound != 2 || !SightPacket.Matches(packet, sender, Epoch, Game);
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static bool Unpaired => !Paired && Id("PuppetActor") == 0 && Id("PuppetShell") == 0 &&
        Read(_puppet, "PropActor") == null && Read(_puppet, "Prop") == null;
    private static bool Masked => _actor.RatAnimation.RatRenderers.Count > 0 &&
        _actor.RatAnimation.RatRenderers.All(r => r && r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.Off);

    // Move one existing triangle to an open floor. Only the original writer can stage it.
    private static string PlacePickup(Vector3 point)
    {
        var item = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(i => i.IsSpawned && i.IsOwner && !i.HeldBy && i.ItemId == "cheese" && i.CanBeInteractedBy(_actor) &&
                i.CanBeInteractedBy(_chef) && i.TryGetComponent<RatEatable>(out var food) && food.FoodAmount > 0 &&
                !food.InstantlyEat && !food.IsPoisonedVar.Value && i.GetComponent<Rigidbody>() &&
                i.TryGetComponent<NetworkTransform>(out var nt) && nt.IsSpawned && nt.CanCommitToTransform)
            .OrderBy(i => i.NetworkObjectId).FirstOrDefault();
        Require("existing edible cheese writable on the server", item);
        var body = item.GetComponent<Rigidbody>();
        var solids = item.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger && c.attachedRigidbody == body).ToArray();
        Require("the real food has a solid collider", solids.Length > 0);
        var box = solids[0].bounds;
        foreach (var other in solids.Skip(1))
            box.Encapsulate(other.bounds);
        var position = body.position + Floor(point, box.extents.y + .01f) - box.center;
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = position;
        item.GetComponent<NetworkTransform>().Teleport(position, body.rotation, item.transform.localScale);
        Physics.SyncTransforms();
        return item.NetworkObjectId.ToString(CultureInfo.InvariantCulture);
    }

    private static bool AtFeet(PickUpInteractable item)
    {
        var parts = item.GetComponentsInChildren<MeshRenderer>().Where(m => m.enabled && !m.forceRenderingOff &&
            m.shadowCastingMode != ShadowCastingMode.ShadowsOnly).ToArray();
        if (parts.Length == 0)
            return false;
        var bounds = parts[0].bounds;
        foreach (var renderer in parts.Skip(1))
            bounds.Encapsulate(renderer.bounds);
        return Vector3.ProjectOnPlane(bounds.center - _actor.AllVisuals.position, Vector3.up).magnitude < .12f &&
            Mathf.Abs(bounds.min.y - _actor.CharacterController.bounds.min.y) < .12f;
    }

    private static IEnumerable<Func<bool>> CheckTransfer()
    {
        var point = new Vector3(-10.887f, 0, -3.924f);
        var start = point - Vector3.forward * .235f;
        if (Pilot)
            _actor.TeleportTo(Floor(start, .125f), Quaternion.LookRotation(Vector3.forward));
        else if (Partner)
            _shell.TeleportTo(Floor(start + Vector3.left * .58f, .125f), Quaternion.LookRotation(Vector3.right));
        else
            _chef.TeleportTo(ChefFloor(start + Vector3.right * 1.25f), Quaternion.LookRotation(Vector3.left));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return SeatGate("food", Host ? PlacePickup(point) : "ok");
        ulong id = ulong.Parse(SeatData("host", "food"), CultureInfo.InvariantCulture);
        yield return Until("spawned cheese", () => Net.SpawnManager.SpawnedObjects.ContainsKey(id));
        var item = _wearItem = Net.SpawnManager.SpawnedObjects[id].GetComponent<PickUpInteractable>();
        var grip = _actor.GetComponentInChildren<RatPickupInteractable>();
        var body = item.GetComponent<Rigidbody>();
        var food = item.GetComponent<RatEatable>();
        var shapes = item.GetComponentsInChildren<Collider>(true).Where(c => c.attachedRigidbody == body)
            .Select(c => (Part: c, Enabled: c.enabled)).ToArray();
        string pickup = item.GetText(_chef), original = grip.GetText(_chef);
        double Boost() => (double)Read(State, "BoostUntil");
        float Wait() => (float)Read(State, "Wait");
        bool Empty() => !_actor.HeldObject && !_chef.IsHoldingItem && !item.HeldBy && item.OwnerClientId == 0;
        bool Worn() => !Paired && Id("PuppetActor") == _actor.NetworkObjectId && Id("PuppetShell") == id &&
            ReferenceEquals(Read(_puppet, "Prop"), item) && ReferenceEquals(Read(_puppet, "PropActor"), _actor) &&
            StockHold(_actor, item) && Masked && !_actor.InFirstPersonVar.Value && AtFeet(item);
        Func<bool> Observe(string stage)
        {
            bool worn = stage is "worn" or "moving", taken = stage == "taken";
            bool held = _chef.HeldRat || _actor.IsHeldByChef || _shell.IsHeldByChef;
            string by = item.HeldBy ? item.HeldBy.NetworkObjectId.ToString(CultureInfo.InvariantCulture) : "-";
            Log($"props-item r={_seatRound} stage={stage} item={item.NetworkObjectId} by={by} owner={item.OwnerClientId} " +
                $"rat={held} pair={Id("PuppetActor")}/{Id("PuppetShell")} masked={Masked} third={!_actor.InFirstPersonVar.Value} " +
                $"wait={Wait().ToString("F3", CultureInfo.InvariantCulture)} boost={Boost().ToString("R", CultureInfo.InvariantCulture)}");
            Require("original object and control " + stage, !_badPacket && Fresh && Epoch == _epoch && !held &&
                item && item.IsSpawned && item.NetworkObjectId == id && !_shell.HeldObject && !_shell.EnteredObject &&
                Game.GetControlledPlayerController().CanControlCharacter() && !food.IsTimingVar.Value &&
                shapes.Length > 0 && shapes.All(s => s.Part && s.Part.enabled == (!worn && s.Enabled)) &&
                (worn ? Worn() && !_chef.IsHoldingItem && grip.GetText(_chef) == pickup && !string.IsNullOrEmpty(pickup) &&
                    pickup != original && (!Pilot || _actor.PossibleInteractables.Count == 0 && !_actor.InFirstPerson()) :
                    Unpaired && !Masked && _actor.InFirstPersonVar.Value && grip.GetText(_chef) == original &&
                    (taken ? CanHold(_chef, item) && !_actor.HeldObject : Empty())));
            Require("only the wearer spends cooldown or escapes " + stage,
                (Pilot && stage != "ready" ? Wait() is > 0 and <= 20 && (float)Read(State, "Cooldown") == 20 : Wait() == 0) &&
                (Pilot && taken ? Boost() > ServerNow && Boost() <= ServerNow + 2.1 : Boost() == 0));
            return SeatGate("wear-" + stage);
        }

        yield return Until("food arrived at the same landing", () => Empty() &&
            Vector3.ProjectOnPlane(item.transform.position - point, Vector3.up).magnitude < .18f &&
            Vector3.Distance(_actor.CharacterController.transform.position, _shell.CharacterController.transform.position) < .75f);
        yield return Delay(.45f);
        if (Pilot)
        {
            _actor.FirstPersonCameraPosition.LookAt(shapes.First(s => s.Enabled && !s.Part.isTrigger).Part.bounds.center);
            Log($"wear aim eye={_actor.FirstPersonCameraPosition.position:F3} target={item.transform.position:F3} reach={_actor.MaxInteractDistance:F3}");
            yield return Until("native crosshair picks this cheese", () => _actor.PossibleInteractables.Contains(item) &&
                item.CanBeInteractedBy(_actor) && _actor.InFirstPerson());
        }
        yield return SeatGate("wear-aim");
        yield return Delay(.6f);
        float before = _actor.HungerAmountVar.Value;
        yield return Observe("ready");
        if (Pilot)
            Taunt();
        yield return Delay(.32f);
        Log($"wear received pair={Id("PuppetActor")}/{Id("PuppetShell")} actual={_actor.HeldObject?.NetworkObjectId} " +
            $"itemBy={item.HeldBy?.NetworkObjectId} owner={item.OwnerClientId} masked={Masked} third={!_actor.InFirstPersonVar.Value}");
        yield return Until("matching original pickup, mask and owner", () => Worn() && (!Pilot || Wait() > 0), 5);
        if (Host)
            Require("wearing charges one five-point fee", before - _actor.HungerAmountVar.Value is >= .049f and < .09f);
        yield return Observe("worn");
        var from = _actor.CharacterController.transform.position;
        if (Pilot)
        {
            UseNext();
            Move = Vector2.right;
            yield return Until("walking while interaction is suppressed", () =>
                Vector3.Distance(from, _actor.CharacterController.transform.position) > .14f, 3);
            Move = Vector2.zero;
        }
        yield return Until("visible prop moved on every peer", () => Worn() &&
            Vector3.Distance(from, _actor.CharacterController.transform.position) > .09f, 4);
        yield return Delay(.35f);
        yield return Observe("moving");
        if (Cook)
        {
            var center = _actor.CharacterController.bounds.center;
            _chef.TeleportTo(ChefFloor(center + Vector3.right * 1.05f), Quaternion.LookRotation(Vector3.left));
            yield return Delay(.25f);
            AimChef(_actor.CharacterController.bounds.center);
            Log($"wear grab eye={_chef.CameraPositionTransform.position:F3} target={_actor.CharacterController.bounds.center:F3} " +
                $"aim={_chef.CameraPositionTransform.forward:F3} reach={_chef.MaxGrabDistance:F3}");
            yield return Until("original chef pickup aimed at the disguised rat", () => _chef.PossibleInteractables.Contains(grip) &&
                grip.CanBeInteractedBy(_chef) && grip.GetText(_chef) == pickup, 4);
        }
        yield return SeatGate("wear-grab");
        double attempt = ServerNow;
        if (Cook)
            UseNext();
        yield return Delay(.25f);
        Log($"wear handoff chef={_chef.HeldObject?.NetworkObjectId} heldRat={_chef.HeldRat?.NetworkObjectId} " +
            $"itemBy={item.HeldBy?.NetworkObjectId} owner={item.OwnerClientId} boost={Boost():R}");
        yield return Until("original cheese handed to the chef", () => Unpaired && !Masked && _actor.InFirstPersonVar.Value &&
            !_actor.HeldObject && CanHold(_chef, item) && (!Pilot || Boost() > ServerNow) && grip.GetText(_chef) == original &&
            shapes.All(s => s.Part && s.Part.enabled == s.Enabled), 4);
        if (Pilot)
            Require("escape starts at the handoff", Boost() >= attempt + 1.75 && Boost() <= ServerNow + 2.1);
        yield return Observe("taken");
        if (Cook)
            item.Drop(_chef);
        yield return Until("chef drops the same object and the original boost expires", () => Empty() && Boost() == 0);
        yield return SeatGate("wear-free");
        yield return Observe("clear");
    }

    private static void VerifyTeardown()
    {
        Require("original props and bowls cleared in lobby", Unpaired && BowlSceneClear() &&
            Read(Advanced("PropLook"), "_actor") == null && Read(Advanced("FieldEffects"), "_root") == null &&
            (!_wearItem || !_wearItem.IsSpawned));
        Require("trailing packets match retired round", !_badPacket);
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        Require("fresh props session with no stale shells", Unpaired && BowlSceneClear() &&
            !_chef.IsHoldingItem && !_actor.HeldObject && !_shell.HeldObject && !_actor.EnteredObject && !_shell.EnteredObject);
        foreach (var step in CheckTransfer())
            yield return step;
        foreach (var step in CheckPropBowls())
            yield return step;
        Require("one original transfer and a single bowl cast", Fresh && Epoch == _epoch && !_badPacket &&
            _taunts == (Cook ? 0 : Pilot ? 1 : 2) && _shifts == 0 && _requests == (Host && !Pilot ? 1 : 0) &&
            _yawRequests == (Host && !Partner ? 2 : 0) && _bowlCasts == 1 && _bowlPackets == (Host ? 0 : 1) &&
            (Host ? _frames == 0 : _frames > 0 && _propFrames > 0) && Unpaired && BowlSceneClear() &&
            !_chef.IsHoldingItem && !_actor.IsHeldByChef && !_shell.IsHeldByChef && !_shell.EnteredObject);
        _retired = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
        Log($"propsEnd r={_seatRound} epoch={_epoch} frames={_frames} taunts={_taunts} requests={_requests} " +
            $"yaw={_yawRequests} casts={_bowlCasts} wire={_bowlPackets} bowl={_castBowl} " +
            $"start={_castStart.ToString("R", CultureInfo.InvariantCulture)} clear=True");
    }
}
