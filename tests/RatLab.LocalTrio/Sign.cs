using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Sign";
    private const string Tag = "sign", PilotJob = "Magician", ChefJob = "Listen";
    internal static Vector2 Move { get; private set; }
    private static PickUpInteractable _sign, _ring, _loose;
    private static readonly List<string> Calls = new();
    private static int _depth;
    private static bool _drawing;
    private static RatController _winner;
    private static readonly Vector3 Lane = new(-10.887f, 0, -3.924f); // Props.CheckTransfer

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        HarmonyMethod Hook(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(typeof(GameManager), "PickGoals"),
            prefix: Hook(nameof(BeginDraw)), finalizer: Hook(nameof(EndDraw)));
        harmony.Patch(AccessTools.Method(typeof(GameManager), nameof(GameManager.GetPickableGoals)),
            postfix: Hook(nameof(OrderTheft)));
        foreach (string rpc in new[] { nameof(PickUpInteractable.PickupServerRpc), nameof(PickUpInteractable.DropServerRpc) })
            harmony.Patch(AccessTools.Method(typeof(PickUpInteractable), rpc),
                prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveItem)) { priority = Priority.First },
                postfix: Hook(nameof(AfterItem)));
    }

    private static void BeginDraw() => _drawing = Host;
    private static void EndDraw() => _drawing = false;

    // As in GoalsPair/Draw, arrange two native draws without consuming the game's random numbers.
    private static void OrderTheft(List<GameGoal> __result)
    {
        if (!_drawing)
            return;
        // These two otherwise sort ahead of the two opening theft goals after the draw.
        __result.Remove(GameGoal.SleepingPill);
        __result.Remove(GameGoal.PlayTape);
        var state = Random.state;
        try
        {
            int first = Random.Range(0, __result.Count);
            int second = Random.Range(0, __result.Count - 1);
            Place(GameGoal.StealReservedSign, first);
            Place(GameGoal.StealRing, second >= first ? second + 1 : second);
        }
        finally { Random.state = state; }

        void Place(GameGoal goal, int slot)
        {
            int source = __result.IndexOf(goal);
            (__result[source], __result[slot]) = (__result[slot], __result[source]);
        }
    }

    // Read only. Count a local server wrapper and its nested execution once, including rejected requests.
    private static void ObserveItem(PickUpInteractable __instance, NetworkBehaviourReference player, MethodBase __originalMethod)
    {
        if (_depth++ != 0 || !Host || !_sign || !player.TryGet(out RatController rat))
            return;
        string item = __instance == _sign ? "S" : __instance == _ring ? "R" : __instance == _loose ? "L" : null;
        if (item == null)
            return;
        string op = __originalMethod.Name == nameof(PickUpInteractable.PickupServerRpc) ? "+" : "-";
        Calls.Add(item + op + rat.NetworkObjectId);
        Log($"itemRequest r={_seatRound} call={Calls.Last()} held={__instance.HeldBy?.NetworkObjectId} hand={rat.HeldObject?.NetworkObjectId}");
    }

    private static void AfterItem() => _depth--;
    private static void TickScenario() { }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State":
                if (ReadState(sender, packet, 16))
                    _frames++;
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet, ("Magician", "cooldown", "SwapCd", 20), ("Magician", "cost", "SwapCost", 15));
                break;
            case "Press" when Host && _actor && sender == _actor.OwnerClientId && RolePressed(packet, PilotJob):
                _requests++;
                break;
            case "Effect" when !Host && packet.Name("Kind") is "Swapping" or "Swapped":
                break;
            case "Choice" when Host && _seatRound == 2 && sender == Game.ChefClientIdVar.Value && packet.Choice == 4:
            case "Sight" when Host && _seatRound == 2 && sender != Net.LocalClientId:
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static void ResetMeasurements()
    {
        Move = Vector2.zero;
        _winner = null;
        _sign = _ring = _loose = null;
        Calls.Clear();
    }

    private static Vector3 At(RatController rat) => rat.CharacterController.transform.position;
    private static int Mm(Vector3 from, Vector3 to) => Mathf.RoundToInt(Vector3.ProjectOnPlane(to - from, Vector3.up).magnitude * 1000);
    private static bool FreeToWalk(RatController rat) => rat && rat.IsSpawned && !rat.IsHeldByChef && !rat.IsStunnedOrDead() &&
        rat.ControllingClientIdVar.Value == rat.OwnerClientId && Game.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat &&
        (!rat.IsOwner || rat.IsControlled && rat.CharacterController.enabled && rat.CanControlCharacter());

    // Stage the original unheld items on a clear floor, never move a rat or an item during a movement sample.
    private static void SetDown(PickUpInteractable item, Vector3 point)
    {
        var body = item.GetComponent<Rigidbody>();
        var sync = item.GetComponent<NetworkTransform>();
        Require("only the unclaimed item's writer places it", !item.HeldBy && item.IsOwner && sync.CanCommitToTransform);
        var box = item.GetComponentsInChildren<Collider>().First(c => c.enabled && !c.isTrigger && c.attachedRigidbody == body).bounds;
        var position = body.position + Floor(point, box.extents.y + .01f) - box.center;
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = position;
        sync.Teleport(position, body.rotation, item.transform.localScale);
    }

    private static IEnumerable<Func<bool>> Stage(string key)
    {
        if (!Cook)
        {
            var me = Pilot ? _actor : _shell;
            me.TeleportTo(Floor(Lane + (Pilot ? Vector3.left : Vector3.right) * .16f, .125f), Quaternion.identity);
        }
        if (Host)
        {
            SetDown(_sign, Lane + Vector3.forward * .19f);
            if (key == "ring")
                SetDown(_ring, Lane + Vector3.forward * .18f + (_actor.OwnerClientId == 0 ? Vector3.left : Vector3.right) * .23f);
            if (key == "loose")
                SetDown(_loose, Lane + Vector3.forward * .18f + (_actor.OwnerClientId == 0 ? Vector3.right : Vector3.left) * .23f);
        }
        Physics.SyncTransforms();
        yield return SeatGate(key + "-placed");
        yield return Delay(.6f);
        Require(key + " two free mice and a revealed sign", FreeToWalk(_actor) && FreeToWalk(_shell) &&
            !_actor.HeldObject && !_shell.HeldObject && _sign.CanBeInteractedBy(_actor) && _sign.CanBeInteractedBy(_shell));
    }

    private static void Use(RatController rat, PickUpInteractable item)
    {
        if (!rat.IsOwner)
            return;
        Require("native interaction available " + item.ItemId, FreeToWalk(rat) && item.CanBeInteractedBy(rat));
        item.StartInteract(rat);
    }

    private static RatController Other(RatController rat) => rat == _actor ? _shell : _actor;
    private static bool Held(PickUpInteractable item, RatController rat) => rat ? StockHold(rat, item) :
        item && item.IsSpawned && !item.HeldBy && item.OwnerClientId == NetworkManager.ServerClientId;

    private static IEnumerable<Func<bool>> Act(string key, Action send, RatController sign = null,
        RatController ring = null, RatController loose = null)
    {
        yield return SeatGate(key + "-go");
        send();
        int count = key is "race" or "loose" or "ring" ? 2 : 1;
        if (Host)
            yield return Until(key + " host requests", () => Calls.Count >= count);
        yield return SeatGate(key + "-seen", string.Join(",", Calls));
        string calls = SeatData("host", key + "-seen");
        if (key == "race")
            sign = _winner = calls.StartsWith($"S+{_actor.NetworkObjectId},", StringComparison.Ordinal) ? _actor : _shell;

        PickUpInteractable Hand(RatController rat) => rat == sign ? _sign : rat == ring ? _ring : rat == loose ? _loose : null;
        bool Ready() => Held(_sign, sign) && Held(_ring, ring) && Held(_loose, loose) &&
            _actor.HeldObject == Hand(_actor) && _shell.HeldObject == Hand(_shell);
        yield return Until(key + " both grips and all three owners", Ready, 5);
        yield return Delay(.25f);
        Require(key + " stable grips and live controls", Ready() && FreeToWalk(_actor) && FreeToWalk(_shell) &&
            !_badPacket && (Host ? Calls.Count == count : Calls.Count == 0));
        string Link(PickUpInteractable item) => $"{item.HeldBy?.NetworkObjectId.ToString() ?? "-"}/{item.OwnerClientId}";
        Log($"signStep r={_seatRound} key={key} calls={calls} sign={Link(_sign)} ring={Link(_ring)} loose={Link(_loose)} " +
            $"hands={_actor.HeldObject?.NetworkObjectId.ToString() ?? "-"}/{_shell.HeldObject?.NetworkObjectId.ToString() ?? "-"} control=True");
        Calls.Clear();
    }

    private static IEnumerable<Func<bool>> Walk(string key, RatController holder)
    {
        yield return SeatGate(key + "-rest");
        var a = At(_actor);
        var b = At(_shell);
        yield return SeatGate(key + "-walk");
        if (!Cook)
        {
            Move = key == "race" ? (Pilot ? Vector2.left : Vector2.right) : Vector2.up;
            yield return Until(key + " owner input", () => (Pilot ? Mm(a, At(_actor)) : Mm(b, At(_shell))) >= 180, 3);
            Move = Vector2.zero;
        }
        yield return SeatGate(key + "-stop");
        yield return Until(key + " both mice moved", () => Mm(a, At(_actor)) >= 80 && Mm(b, At(_shell)) >= 80, 4);
        yield return Delay(.45f);
        Require(key + " motion retains sign and controls", Held(_sign, holder) && FreeToWalk(_actor) && FreeToWalk(_shell));
        Log($"signWalk r={_seatRound} key={key} magicianMm={Mm(a, At(_actor))} partnerMm={Mm(b, At(_shell))} " +
            $"input={!Cook} holder={holder.NetworkObjectId} owner={_sign.OwnerClientId}");
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        var items = Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None);
        _sign = items.Single(i => i.IsSpawned && i.GameGoal == GameGoal.StealReservedSign);
        _ring = items.Single(i => i.IsSpawned && i.GameGoal == GameGoal.StealRing);
        Require("both theft goals active", Game.GoalIsActive(GameGoal.StealReservedSign) && Game.GoalIsActive(GameGoal.StealRing));
        if (Host)
            _loose = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .First(i => i.IsSpawned && i.IsOwner && !i.HeldBy && i.ItemId == "cheese" && i.CanBeInteractedBy(_actor));
        yield return SeatGate("cheese", Host ? _loose.NetworkObjectId.ToString() : "-");
        _loose = Net.SpawnManager.SpawnedObjects[ulong.Parse(SeatData("host", "cheese"))].GetComponent<PickUpInteractable>();
        Log($"signItems r={_seatRound} sign={_sign.NetworkObjectId} ring={_ring.NetworkObjectId} loose={_loose.NetworkObjectId}");
        foreach (var step in Stage("race"))
            yield return step;
        // Commit both requests before either rat can turn the second interaction into a drop on receipt.
        foreach (var step in Act("race", () =>
        {
            if (!Cook)
            {
                var me = Pilot ? _actor : _shell;
                _sign.PickupServerRpc(new(me), me.OwnerClientId);
            }
        }))
            yield return step;
        var loser = Other(_winner);
        foreach (var step in Act("foreign", () => Use(loser, _sign), _winner))
            yield return step;
        foreach (var step in Walk("race", _winner))
            yield return step;

        // The magician always starts the exchange with the sign, irrespective of who won the race.
        if (_winner != _actor)
        {
            foreach (var step in Act("pass", () => Use(_shell, _sign)))
                yield return step;
            foreach (var step in Act("take", () => Use(_actor, _sign), _actor))
                yield return step;
        }
        yield return Delay(.5f);
        Vector3 origin = At(_actor), destination = At(_shell), card = _sign.transform.position;
        yield return SeatGate("swap");
        foreach (var step in Act("exchange", () => { if (Pilot) Taunt(); }))
            yield return step;
        yield return Until("exchanged places", () => Mm(At(_actor), destination) < 160 && Mm(At(_shell), origin) < 160, 4);
        int separation = Mm(origin, destination), drift = Mm(card, _sign.transform.position);
        Require("sign left at departure", separation > 400 && drift < separation / 2);
        Log($"signSwap r={_seatRound} distanceMm={separation} driftMm={drift} magicianErrorMm={Mm(At(_actor), destination)} " +
            $"partnerErrorMm={Mm(At(_shell), origin)}");
        foreach (var step in Act("retake", () => Use(_shell, _sign), _shell))
            yield return step;
        foreach (var step in Act("stale", () => { if (Pilot) _sign.Drop(_actor); }, _shell))
            yield return step;
        foreach (var step in Walk("stale", _shell))
            yield return step;
        foreach (var step in Act("release", () => Use(_shell, _sign)))
            yield return step;

        var guest = _actor.OwnerClientId == NetworkManager.ServerClientId ? _shell : _actor;
        var mate = Other(guest);
        foreach (string key in new[] { "loose", "ring" })
        {
            foreach (var step in Stage(key))
                yield return step;
            bool ring = key == "ring";
            if (ring)
                foreach (var step in Act("carry", () => Use(mate, _ring), ring: mate))
                    yield return step;
            foreach (var step in Act(key, () =>
            {
                Use(guest, _sign);
                if (guest.IsOwner)
                    Require(key + " second use precedes pickup acknowledgement", !guest.HeldObject);
                Use(guest, ring ? _ring : _loose);
            }, guest, ring ? mate : null))
                yield return step;
            foreach (var step in Walk(key, guest))
                yield return step;
            foreach (var step in Act(key + "-drop", () => Use(guest, _sign), ring: ring ? mate : null))
                yield return step;
            foreach (var step in Act(key + "-resume", () => Use(guest, _loose), ring: ring ? mate : null, loose: guest))
                yield return step;
            foreach (var step in Act(key + "-clear", () => Use(guest, _loose), ring: ring ? mate : null))
                yield return step;
        }
        foreach (var step in Act("done", () => Use(mate, _ring)))
            yield return step;
        Require("one exchange and both owners free", _taunts == (Pilot ? 1 : 0) && _requests == (Host && !Pilot ? 1 : 0) &&
            (Host ? _frames == 0 : _frames > 0) && !Busy && Fresh && Epoch == _epoch && !_badPacket);
    }

    private static void VerifyTeardown() =>
        Require("sign objects retired", !_badPacket && !_drawing && !_sign && !_ring && !_loose && _depth == 0 && Calls.Count == 0);
}
