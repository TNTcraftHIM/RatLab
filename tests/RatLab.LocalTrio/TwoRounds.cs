using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"{Tag}={_seatRound} epoch={Epoch} job={Job} fresh={Fresh} frames={_frames}";
    private static readonly bool RescueTiming = Scenario == "Care" && Environment.GetCommandLineArgs().Contains("-trio-rescue");
    private static int Rounds => Scenario switch
    {
        "Duel" => 4,
        "Spirit" => 1,
        "Care" when !RescueTiming => 1,
        _ => 2
    };
    private static string Outcome => $"{Tag}={Rounds}";
    private static int _seatRound = 1;
    private static int _taunts, _shifts, _requests;
    private static int _f = -1, _shift = -1, _tauntSeen = -1, _shiftSeen = -1;
    private static uint _lastEpoch;
    private static bool Pilot => _actor && _actor.IsOwner;
    private static bool Partner => _shell && _shell.IsOwner;
    private static bool Cook => _chef && _chef.IsOwner;
    private static double ServerNow => Net.ServerTime.Time;
#if TRIO_PROPS
    private const string PartnerJob = "Trickster", PartnerLabel = PartnerJob;
#else
    private const string PartnerJob = "None", PartnerLabel = "ordinary partner";
#endif
    private static int _use = -1;
    private static void UseNext() => _use = Time.frameCount + 1;

    private static Func<bool> SeatGate(string key, string value = "ok") => Gate($"c{_seatRound}-{key}", value);
    private static string SeatData(string role, string key) => Data(role, $"c{_seatRound}-{key}");
    internal static Vector2 Look => Vector2.zero;
    internal static bool PressF => !_stopped && Time.frameCount == _f;
    private static void Taunt() => _f = Time.frameCount + 1;
    internal static bool Pressed(bool use)
    {
        if (use)
            return !_stopped && Time.frameCount == _use;
        if (_stopped || Time.frameCount != _shift)
            return false;
        if (_shiftSeen != Time.frameCount)
        {
            _shiftSeen = Time.frameCount;
            _shifts++;
        }
        return true;
    }

    internal static void ObserveTaunt(RatController rat)
    {
        // A host owner hits the prefix on send and again on execution.
        if (!rat || !rat.IsOwner || _epoch == 0 || _tauntSeen == Time.frameCount)
            return;
        _tauntSeen = Time.frameCount;
        bool control = rat.CanControlCharacter();
        Log($"{Tag}F r={_seatRound} actor={rat.NetworkObjectId} count={++_taunts} control={control}");
        _badPacket |= !PressF || !control || rat != (Partner && PartnerJob != "None" ? _shell : _actor);
    }

    private static Vector3 Floor(Vector3 at, float lift = .035f)
    {
        if (Physics.Raycast(new Vector3(at.x, 1.85f, at.z), Vector3.down, out var hit, 5f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * lift;
        throw new InvalidOperationException("No restaurant floor at " + at);
    }

    private static Vector3 ChefFloor(Vector3 at)
    {
        var cc = _chef.CharacterController;
        return Floor(at, cc.height * .5f - cc.center.y + cc.skinWidth);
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

    private static bool Offered(PlayerController player, Interactable action) => action && action.isActiveAndEnabled &&
        action.InteractionKey == InteractionKey.Use && player.PossibleInteractables.Contains(action) &&
        action.CanBeInteractedBy(player) && player.CanControlCharacter();

    // The native chef updates the eye from the head in LateUpdate. Follow the actual collider while
    // the owner changes and require two consecutive native selections before scheduling any input.
    private static Func<bool> AimBowlAction(string stage, Interactable action, Collider target)
    {
        int stable = 0;
        float next = Now;
        AimChef(target.bounds.center);
        return Until(stage, () =>
        {
            var eye = _chef.CameraPositionTransform;
            var point = target.bounds.center;
            bool selected = Offered(_chef, action);
            stable = selected ? stable + 1 : 0;
            if (Now >= next || stable == 2)
            {
                next = Now + .5f;
                float reach = _chef.MaxGrabDistance;
                var ray = new Ray(eye.position, eye.forward);
                float contact = target.Raycast(ray, out var hit, reach + 1) ? hit.distance : -1;
                var hits = Physics.RaycastAll(ray, reach).OrderBy(h => h.distance)
                    .Select(h => $"{h.collider.name}@{h.distance:F3}");
                string choices = string.Join(",", _chef.PossibleInteractables.Select(x => x.GetType().Name));
                Log($"bowlAim r={_seatRound} action={action.GetType().Name} id={action.NetworkObjectId} " +
                    $"eye={eye.position:F3} aim={eye.forward:F3} pitch={eye.localEulerAngles.x:F2}/{GameCamera.instance.ChefAngleMax:F2} " +
                    $"target={point:F3} distance={Vector3.Distance(eye.position, point):F3} contact={contact:F3} reach={reach:F3} " +
                    $"eligible={action.CanBeInteractedBy(_chef)} hits={string.Join(",", hits)} options={choices} stable={stable}");
            }
            if (stable == 2)
                return true;
            AimChef(point);
            return false;
        }, 3);
    }

    private static IEnumerable<Func<bool>> StartSeatRound()
    {
        _frames = _taunts = _shifts = _requests = 0;
        ResetMeasurements();
        _epoch = 0;
        yield return SeatGate("lobby", Net.LocalClientId.ToString(CultureInfo.InvariantCulture));
        ulong cook = ulong.Parse(SeatData(_seatRound % 2 == 1 ? "host" : "one", "lobby"), CultureInfo.InvariantCulture);
        if (Host)
        {
            yield return WaitForReports();
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.ChefClientIdVar.Value = cook;
        }
        yield return Until("chef selected in lobby", () => Game.ChefClientIdVar.Value == cook &&
            Game.GameModeVar.Value == GameMode.Versus && !Game.InTestModeVar.Value);
        yield return SeatGate("start");
        if (Host)
            Game.StartGameServerRpc();
    }

    private static IEnumerable<Func<bool>> ReadSeats()
    {
        _epoch = Epoch;
        var me = Game.GetControlledPlayerController();
        int features = Scenario == "Spirit" ? 0 : 16;
        Require("new live role round", Fresh && _epoch != 0 && _epoch != _lastEpoch &&
            Game.GameModeVar.Value == GameMode.Versus && !Game.InTestModeVar.Value &&
            Game.CurrentLevel.Id == LevelId.Restaurant && me && me.IsOwner && me.IsControlled &&
            me.NetworkObjectId == Id("Actor") && me.CanControlCharacter() &&
            Convert.ToUInt16(Read(State, "Features")) == features && Convert.ToUInt16(Read(_session, "Features")) == features &&
            (int)Read(State, "Layout") == 0 && (float)Read(State, "Wait") == 0 && !_badPacket);
        _lastEpoch = _epoch;
        yield return SeatGate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        var seats = Roles.Select(r => SeatData(r, "seat").Split('|')).ToArray();
        PlayerController Find(string job)
        {
            var row = seats.Single(s => s[1] == job);
            ulong owner = ulong.Parse(row[0], CultureInfo.InvariantCulture);
            var body = Game.GetControlledPlayerControllerForClient(owner);
            Require("starting body controlled by original owner " + job, body && body.IsSpawned &&
                body.NetworkObjectId == ulong.Parse(row[2], CultureInfo.InvariantCulture) &&
                body.OwnerClientId == owner && body.ControllingClientIdVar.Value == owner &&
                body.IsOwner == body.IsControlled && body.IsOwner == (owner == Net.LocalClientId));
            return body;
        }
        _chef = (ChefController)Find("Chef");
        _actor = (RatController)Find(PilotJob);
        _shell = (RatController)Find(PartnerJob);
        Require($"assigned a real {ChefJob}, {PilotJob} and {PartnerLabel}", !_chef.IsBotVar.Value &&
            _chef.OwnerClientId == Game.ChefClientIdVar.Value && Cook == (_seatRound % 2 == 1 ? Host : Role == "one") &&
            (Cook ? Read(State, "Style").ToString() == ChefJob : Job == (Pilot ? PilotJob : PartnerJob)));
        string identity = $"chef={_chef.NetworkObjectId}/{_chef.OwnerClientId} {PilotJob.ToLowerInvariant()}={_actor.NetworkObjectId}/{_actor.OwnerClientId} " +
            $"partner={_shell.NetworkObjectId}/{_shell.OwnerClientId}";
        Log($"{Tag} r={_seatRound} epoch={_epoch} local={Net.LocalClientId} job={Job} actor={me.NetworkObjectId} {identity}");
        Voice(Tag + _seatRound);
        yield return SeatGate("identity", $"{_epoch}|{identity}|{_modules}");
        Require("three peers agree on assignments and builds",
            Roles.All(r => SeatData(r, "identity") == SeatData(Role, "identity")));
    }

    private static void CheckSeatLobby()
    {
        VerifyTeardown();
        Log($"{Tag}Lobby r={_seatRound} epoch={Epoch} clear=True");
        _chef = null;
        _actor = _shell = null;
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        for (; ; )
        {
            foreach (var step in ReadSeats())
                yield return step;
            foreach (var step in CheckSeatRound())
                yield return step;
            if (_seatRound == Rounds)
                yield break;
            yield return SeatGate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("swap lobby", AtLobby, 45);
            yield return Delay(.55f);
            foreach (var step in ReleaseRound())
                yield return step;
            yield return SeatGate("returned");
            _seatRound++;
            foreach (var step in StartSeatRound())
                yield return step;
            yield return Until("guest chef match", InRound, 70);
            yield return Delay(.85f);
        }
    }
}
