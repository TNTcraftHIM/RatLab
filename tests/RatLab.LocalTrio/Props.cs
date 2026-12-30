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
    private static byte[] _castBytes;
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
        _castBytes = null;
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
        _badPacket |= _bowlCasts != 1 || !Fresh || _epoch != Epoch || _castYaw is not (>= 0 and < 360) ||
            !(_castStart > 0 && _castStart <= ServerNow + .2 && ServerNow < _castStart + 3) ||
            (Host && !Partner && (_yawRequests == 0 || _firstYaw != _castYaw));
        if (Host)
            return;
        _badPacket |= _bowlPackets != 1 || _castBytes == null ||
            BitConverter.ToUInt64(_castBytes, 8) != _castBowl || BitConverter.ToDouble(_castBytes, 16) != _castStart ||
            BitConverter.ToSingle(_castBytes, 24) != (float)Read(cast, "X") ||
            BitConverter.ToSingle(_castBytes, 28) != (float)Read(cast, "Y") ||
            BitConverter.ToSingle(_castBytes, 32) != (float)Read(cast, "Z") ||
            BitConverter.ToSingle(_castBytes, 36) != _castYaw;
    }

    // Observe raw packets independently of the gameplay handlers. Never issue a skill from the probe.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n is not (FrameBytes or 5 or 8 or 40 or 52 or SightPacket.Bytes))
        {
            _badPacket = true;
            Log($"unexpected props packet size={n} sender={sender}");
            return;
        }
        byte[] data = reader.ToArray();
        uint epoch = BitConverter.ToUInt32(data, p);
        int I(int i) => BitConverter.ToInt32(data, p + i);
        ulong U(int i) => BitConverter.ToUInt64(data, p + i);
        float F(int i) => BitConverter.ToSingle(data, p + i);
        _badPacket |= epoch == 0 || (_epoch != 0 && epoch != _epoch);
        switch (n)
        {
            case FrameBytes:
                _badPacket |= Host || sender != NetworkManager.ServerClientId || I(20) is not (0 or 1) ||
                    data.Skip(p + 262).Any(b => b != 0);
                if (I(20) != 1)
                    return;
                _frames++;
                _badPacket |= I(24) is not (2 or 4 or 10) || I(100) != 0 || I(104) != 0 ||
                    data[p + 149] != 30 || data[p + 152] != 30 || !DefaultCards(data, p);
                if (U(217) != 0 || U(225) != 0)
                {
                    _propFrames++;
                    _badPacket |= !_actor || !_wearItem || U(217) != _actor.NetworkObjectId || U(225) != _wearItem.NetworkObjectId;
                }
                break;
            case 52:
                _requests++;
                var eye = new Vector3(F(28), F(32), F(36));
                var direction = new Vector3(F(40), F(44), F(48));
                double at = BitConverter.ToDouble(data, p + 20);
                bool valid = Host && _actor && _wearItem && sender != Net.LocalClientId && sender == _actor.OwnerClientId &&
                    _requests == 1 && epoch == _epoch && U(4) == _actor.NetworkObjectId && U(12) == _wearItem.NetworkObjectId &&
                    at >= 0 && at <= ServerNow + .1 && ServerNow < at + .35 && direction.sqrMagnitude is > .999f and < 1.001f &&
                    Vector3.Distance(eye, _actor.FirstPersonCameraPosition.position) <= _actor.MaxInteractDistance &&
                    Vector3.Dot(direction, _actor.FirstPersonCameraPosition.forward) >= .7f;
                Log($"wearRequest r={_seatRound} bytes=52 sender={sender} actor={U(4)} item={U(12)} epoch={epoch} valid={valid}");
                _badPacket |= !valid;
                break;
            case 8:
                _yawRequests++;
                if (_yawRequests == 1)
                    _firstYaw = F(4);
                _badPacket |= !Host || !_shell || sender == Net.LocalClientId || sender != _shell.OwnerClientId ||
                    epoch != _epoch || F(4) is not (>= 0 and < 360);
                break;
            case 40:
                _bowlPackets++;
                _badPacket |= Host || sender != NetworkManager.ServerClientId || epoch != _epoch || I(4) != 23 ||
                    _bowlPackets != 1 || new Vector3(F(24), F(28), F(32)).sqrMagnitude is not (>= 0 and < float.PositiveInfinity);
                _castBytes = data.Skip(p).Take(n).ToArray();
                break;
            case 5:
                _badPacket |= !Host || _seatRound != 2 || sender != Game.ChefClientIdVar.Value ||
                    epoch != Epoch || data[p + 4] != 4;
                break;
            case SightPacket.Bytes:
                if (_retired is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    bool sight = Host && _seatRound == 2 && epoch == _epoch && sender == old.Owner &&
                        U(4) == old.Chef && (U(12) == old.Pilot || U(12) == old.Partner) &&
                        BitConverter.ToDouble(data, p + 20) is >= 0 and < double.PositiveInfinity && data[p + 28] <= 1;
                    _badPacket |= !sight;
                    Log($"retired sight epoch={epoch} sender={sender} chef={U(4)} rat={U(12)} valid={sight}");
                }
                else
                    _badPacket |= !Host || _seatRound != 2 || !SightPacket.Matches(data, p, sender, Epoch, Game);
                break;
        }
    }

    private static bool CanHold(PlayerController holder, PickUpInteractable item) => holder && holder.IsSpawned &&
        item && item.IsSpawned && holder.HeldObject == item && item.HeldBy == holder && item.OwnerClientId == holder.OwnerClientId;
    private static bool StockHold(RatController holder, PickUpInteractable item) => CanHold(holder, item);

    private static void AimChef(Vector3 point)
    {
        var eye = _chef.CameraPositionTransform;
        var delta = point - eye.position;
        _chef.CharacterController.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(delta, Vector3.up));
        eye.localEulerAngles = new Vector3(Quaternion.LookRotation(point - eye.position).eulerAngles.x, 0, 0);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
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
