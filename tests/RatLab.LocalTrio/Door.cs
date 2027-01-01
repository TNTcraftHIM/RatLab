using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Door";
    private const string Tag = "door", PilotJob = "Magician", ChefJob = "Listen";
    internal static Vector2 Move { get; private set; }
    private static GhostController _ghost;
    private static BigRotatingDoorInteractable _door;
    private static string _pass;
    private static bool _approach, _exiting;
    private static int[] _order;
    private static int LastRequest => _requests > 0 ? _order[_requests - 1] : -1;
    private static string DoorId => $"{_door.NetworkObjectId}/{_door.NetworkBehaviourId}";
    private static string Lane => $"r={_seatRound} key={_pass}";
    private static string ActionId(int n) => $"{Lane} n={n} door={DoorId}";
    private static bool Carry => _pass == "carry";
    private static bool Holding => _chef.HeldRat == _shell && _shell.IsHeldByChef &&
        _shell.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
    private static bool CorrectHands => Carry ? Holding : !_chef.HeldRat && !_shell.IsHeldByChef;
    private static float TargetAngle => _door.OpenAmountVar.Value;
    private static int AngleError => Mathf.FloorToInt(1000 * Quaternion.Angle(_door.transform.localRotation,
        Quaternion.Euler(0, 0, TargetAngle)));

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        harmony.Patch(AccessTools.Method(typeof(BigRotatingDoorInteractable), "__rpc_handler_1837078540"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(BeforeDoor)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(AfterDoor)));
    }

    private static void ResetMeasurements()
    {
        _pass = null;
        _approach = _exiting = false;
        _ghost = null;
        _door = null;
        Move = Vector2.zero;
    }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State":
                if (ReadState(sender, packet, 16))
                {
                    _frames++;
                    _badPacket |= packet.Name("Job") is not ("Chef" or PilotJob or "Ghost" or PartnerJob) ||
                        packet.Name("Style") != ChefJob || packet.Get<int>("Layout") != 0;
                }
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet, (PilotJob, "cooldown", "SwapCd", 20), (PilotJob, "cost", "SwapCost", 15));
                break;
            case "Choice" when Host && _seatRound == 2 && sender == Game.ChefClientIdVar.Value && packet.Choice == 4:
            case "Sight" when Host && _seatRound == 2 && sender != Net.LocalClientId:
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static bool Controlled(PlayerController p) => p && p.IsSpawned &&
        p.ControllingClientIdVar.Value == p.OwnerClientId && p.IsOwner == p.IsControlled &&
        Game.GetControlledPlayerControllerForClient(p.OwnerClientId) == p;

    private static bool GhostRound => Fresh && Epoch == _epoch && !Paired && !Game.InTestModeVar.Value &&
        Game.CurrentGameState.Value == GameState.InGame && Game.CurrentGameResult.Value == GameResult.None &&
        _actor.IsSpawned && _actor.RatStateVar.Value == RatController.RatState.Dead &&
        _actor.ControllingClientIdVar.Value == 999 && !_actor.IsControlled && !_actor.IsHeldByChef &&
        Controlled(_ghost) && _ghost.OwnerClientId == _actor.OwnerClientId && Controlled(_chef) && Controlled(_shell) &&
        !_shell.IsInCage() && !_shell.IsStunnedOrDead() && !(bool)Read(Advanced("Projection"), "Active");

    // Observe the actual host dispatch, including requests for which QoL skips the original handler.
    // Capture the leaf error before a successful interaction can change the target.
    private static void BeforeDoor(NetworkBehaviour target, out (float Angle, int Error) __state) =>
        __state = _door && target == _door ? (TargetAngle, AngleError) : default;

    private static void AfterDoor(NetworkBehaviour target, __RpcParams rpcParams, bool __runOriginal,
        (float Angle, int Error) __state)
    {
        if (!Host || !_door || target != _door || _pass == null || _requests >= _order.Length)
        {
            _badPacket = true;
            return;
        }
        int n = _order[_requests++];
        ulong sender = rpcParams.Server.Receive.SenderClientId;
        PlayerController actor = n == 3 ? _chef : _ghost;
        bool blocked = n is >= 4 and <= 7 or 9 or 10;
        float before = __state.Angle;
        string motion = "";
        if (n is 5 or 9 or 10)
        {
            var step = _chef.SyncedVelocity.Value;
            var body = _chef.CharacterController;
            var frame = _door.transform.parent;
            float half = Mathf.Abs(Vector3.Dot(_door.transform.position - frame.position, frame.up));
            motion = $" side={DoorAcross} dx={Mathf.RoundToInt(step.x * 1000)} dz={Mathf.RoundToInt(step.z * 1000)} " +
                $"radius={Mathf.RoundToInt(body.bounds.extents.x * 1000)} reach={Mathf.RoundToInt(_chef.MaxGrabDistance * 1000)} " +
                $"half={Mathf.RoundToInt(half * 1000)}";
            _badPacket |= Mathf.Abs(DoorDepth) <= body.bounds.extents.x * 1000;
            if (n == 10)
                _badPacket |= !DoorStill || DoorDepth <= 0;
            else if (n == 5)
                _badPacket |= step.x * DoorDepth >= 0;
            else
            {
                // The capsule has crossed the sill but is still in reach of the swinging leaf.
                float fromHinge = DoorFlat(body.bounds.center - _door.transform.position).magnitude;
                _badPacket |= DoorDepth >= 0 || -DoorDepth > 2000 * half || step.x >= 0 ||
                    fromHinge >= 2 * half + body.bounds.extents.x;
            }
        }
        Log($"doorRecv {ActionId(n)} sender={sender} ran={__runOriginal} before={before} after={TargetAngle} " +
            $"error={__state.Error} depth={DoorDepth} held={Holding}{motion}");
        _badPacket |= !target.IsServer || !GhostRound || !CorrectHands || sender != actor.OwnerClientId ||
            Game.GetControlledPlayerControllerForClient(sender) != actor || __runOriginal == blocked ||
            !AtTarget(n) || (!__runOriginal && before != TargetAngle) || (__state.Error >= 1000) != (n == 4);
    }

    private static bool AtTarget(int n) => n switch
    {
        0 or 1 => _door.IsOpenVar.Value && Mathf.Abs(TargetAngle) == _door.SmallOpenAmount,
        2 or 8 => !_door.IsOpenVar.Value && TargetAngle == 0,
        >= 3 and <= 7 or 9 or 10 => _door.IsFullyOpen,
        _ => false
    };

    private static void SendDoor(int n)
    {
        PlayerController actor = n == 3 ? _chef : _ghost;
        if (!actor.IsOwner)
            return;
        bool ready = n switch
        {
            0 or 1 => AtTarget(2),
            2 => AtTarget(1),
            3 => AtTarget(Carry ? 0 : 2),
            _ => _door.IsFullyOpen
        };
        Require($"stock interaction {n} on the controlled body", ready && actor.CanControlCharacter() &&
            _door.CanBeInteractedBy(actor) && CorrectHands && GhostRound && !_badPacket);
        Log($"doorSend {ActionId(n)} actor={actor.NetworkObjectId}");
        _door.StartInteract(actor);
    }

    private static void TickScenario()
    {
        if (_approach && _chef.SyncedVelocity.Value.x * DoorDepth < 0)
        {
            _approach = false;
            SendDoor(5);
        }
        if (_exiting && DoorDepth < -_chef.CharacterController.bounds.extents.x * 1000)
        {
            _exiting = false;
            SendDoor(9);
        }
    }

    private static IEnumerable<Func<bool>> SeeDoor(int n)
    {
        yield return Until($"received and hinged {n}", () =>
            (!Host || LastRequest == n) && (_badPacket || AtTarget(n) && AngleError < 1000), 5);
        Require($"expected door state, match and grip at {n}", !_badPacket && GhostRound && CorrectHands &&
            AtTarget(n) && AngleError < 1000);
        if (n == 8)
            Log($"doorClosed {Lane} door={DoorId} angle={TargetAngle} error={AngleError} held={Holding}");
        else
            Log($"doorSeen {ActionId(n)} angle={TargetAngle} error={AngleError}");
        string key = $"{_pass}-seen-{n}";
        yield return SeatGate(key, $"{DoorId}|{TargetAngle}");
        Require($"same target on all three peers at {n}", Roles.All(r => SeatData(r, key) == SeatData(Role, key)));
    }

    private static void PositionAtDoor()
    {
        Require("chef retains the expected grip and controls", CorrectHands && GhostRound && !_badPacket);
        Log($"doorAt {Lane} door={DoorId} depth={DoorDepth} across={DoorAcross} held={Holding}");
    }

    private static IEnumerable<Func<bool>> CrossDoor(string key)
    {
        _pass = key;
        _requests = 0;
        // On the return the ghost opens another gap (0) before the chef pushes the door.
        _order = key switch
        {
            "swing" => new[] { 3, 9, 8 },
            "carry" => new[] { 1, 2, 0, 3, 4, 5, 6, 7, 8 },
            _ => new[] { 1, 2, 3, 4, 10, 5, 6, 7, 8 }
        };
        foreach (var step in StageDoor(key))
            yield return step;
        if (Carry)
        {
            var grip = _shell.GetComponentInChildren<RatPickupInteractable>();
            if (Cook)
            {
                Require("live mouse can be picked up", grip.CanBeInteractedBy(_chef));
                grip.StartInteract(_chef);
            }
            yield return Until("live mouse held and droppable", () => Holding && grip.CanDropVar.Value);
        }
        PositionAtDoor();
        yield return SeatGate(key + "-ready");
        foreach (int n in _order.TakeWhile(n => n != 3))
        {
            SendDoor(n);
            foreach (var step in SeeDoor(n))
                yield return step;
        }

        foreach (var step in StageGhost(key, true))
            yield return step;
        var contact = Vector3.zero;
        if (key == "straight")
        {
            foreach (var step in PressClosedDoor(key))
                yield return step;
            contact = DoorFlat(DoorOffset);
        }
        SendDoor(3);
        if (key == "swing")
        {
            // Walk straight through without the stop at the sill used by the other two passes.
            _exiting = _ghost.IsOwner;
        }
        else
        {
            yield return Until("chef pushed the door fully open", () => _door.IsFullyOpen);
            SendDoor(4);
            foreach (var step in SeeDoor(4))
                yield return step;

            if (key == "straight")
            {
                // The closed leaf stopped the chef. Test this same spot after the swing,
                // then walk back so the next close still tests a moving approach from afar.
                Require("chef still at the closed leaf's contact position",
                    DoorStill && Vector3.Distance(contact, DoorFlat(DoorOffset)) <= ContactTolerance);
                yield return SeatGate("contact-open");
                SendDoor(10);
                foreach (var step in SeeDoor(10))
                    yield return step;
                foreach (var step in BackFromDoor(key))
                    yield return step;
            }

            _approach = _ghost.IsOwner;
            foreach (var step in WalkDoor(key, false))
                yield return step;
            Require("ghost challenged the approach", !_approach && (!Host || LastRequest == 5));
            PositionAtDoor();
            yield return SeatGate(key + "-threshold");
            SendDoor(6);
            yield return SeatGate(key + "-again");
            SendDoor(7);
            foreach (var step in SeeDoor(7))
                yield return step;
        }

        foreach (var step in WalkDoor(key, true))
            yield return step;
        PositionAtDoor();
        yield return SeatGate(key + "-clear");
        if (key == "swing")
        {
            Require("ghost tried closing inside the swing", !_exiting && (!Host || LastRequest == 9));
            foreach (var step in SeeDoor(9))
                yield return step;
        }
        SendDoor(8);
        foreach (var step in SeeDoor(8))
            yield return step;
        Require("only the host received the complete sequence", _requests == (Host ? _order.Length : 0));
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        // Same west kitchen hinge and tolerance as RoomsPair.ReorderWalk.
        var hinge = new Vector3(-5.983f, 1.45f, -4.6f);
        _door = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
            .Single(d => d.IsSpawned && Vector3.Distance(d.transform.position, hinge) < .03f);
        Require("stock west door closed and unlocked", AtTarget(2) && _door.CanBeInteractedBy(_chef) &&
            _door.NormalOpenAmount > _door.SmallOpenAmount && _door.SmallOpenAmount > 0);
        if (Pilot)
            _actor.KillMeServerRpc();
        yield return Until("dead mouse retired and ghost controlled", () =>
        {
            _ghost = Game.GetControlledPlayerControllerForClient(_actor.OwnerClientId) as GhostController;
            return GhostRound && (!Pilot || Job == "Ghost" && Id("Actor") == _ghost.NetworkObjectId && _ghost.CanControlCharacter());
        });
        string identity = $"old={_actor.NetworkObjectId} ghost={_ghost.NetworkObjectId} owner={_ghost.OwnerClientId} " +
            $"live={_shell.NetworkObjectId} door={DoorId} small={_door.SmallOpenAmount} full={_door.NormalOpenAmount}";
        Log($"doorGhost r={_seatRound} {identity}");
        yield return SeatGate("ghost", identity);
        Require("same ghost, live mouse and west kitchen door", Roles.All(r => SeatData(r, "ghost") == identity));
        foreach (var key in new[] { "straight", "swing", "carry" })
            foreach (var step in CrossDoor(key))
                yield return step;
        Require("no role input during door interactions", _taunts == 0 && _shifts == 0 && !_badPacket &&
            GhostRound && Holding && Move == Vector2.zero && (Host ? _frames == 0 : _frames > 0));
    }

    private static void VerifyTeardown() =>
        Require("door and ghost retired", !_badPacket && !_door && !_ghost && !_approach && !_exiting &&
            !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned) &&
            Game.RatControllers.All(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead));
}
