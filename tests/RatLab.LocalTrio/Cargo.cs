using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Cargo";
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"cargo={_cargoRound} epoch={Epoch} job={Job} fresh={Fresh} frames={_frames}";
    private static string Outcome => "cargo=2";
    private static int _cargoRound = 1;
    private static int _taunts, _shifts, _requests, _packFrames, _raisedFrames, _downFrames;
    private static int _f = -1, _shift = -1, _tauntSeen = -1, _shiftSeen = -1;
    private static uint _lastEpoch;
    private static bool Pilot => _actor && _actor.IsOwner;
    private static bool Partner => _shell && _shell.IsOwner;
    private static bool Cook => _chef && _chef.IsOwner;
    private static double ServerNow => Net.ServerTime.Time;
    private static double PackUntil => (double)Read(State, "PackUntil");
    private static byte CurtainDoor => (byte)Read(State, "CurtainDoor");
    private static double CurtainUntil => (double)Read(State, "CurtainUntil");

    private static Func<bool> CargoGate(string key, string value = "ok") => Gate($"c{_cargoRound}-{key}", value);
    private static string CargoData(string role, string key) => Data(role, $"c{_cargoRound}-{key}");
    private static void InstallScenario(Harmony harmony, string[] args) => WatchPackets(harmony);
    private static void TickScenario() { }

    internal static Vector2 Move => Vector2.zero;
    internal static Vector2 Look => Vector2.zero;
    internal static bool PressF => !_stopped && Time.frameCount == _f;
    private static void Taunt() => _f = Time.frameCount + 1;
    internal static bool Pressed(bool use)
    {
        if (use || _stopped || Time.frameCount != _shift)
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
        Log($"cargoF r={_cargoRound} actor={rat.NetworkObjectId} count={++_taunts} control={control}");
        _badPacket |= !PressF || !control || rat != _actor;
    }

    // Observe a copy only. Native objects, local presentation and collisions are checked independently.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n is not (FrameBytes or 5 or SightPacket.Bytes))
        {
            Log($"unexpected cargo packet size={n} sender={sender}");
            _badPacket = true;
            return;
        }
        byte[] data = reader.ToArray();
        uint epoch = BitConverter.ToUInt32(data, p);
        if (n == SightPacket.Bytes)
        {
            _badPacket |= !Host || _cargoRound != 2 || !SightPacket.Matches(data, p, sender, Epoch, Game);
            return;
        }
        if (n == 5)
        {
            byte action = data[p + 4];
            _badPacket |= !Host || _cargoRound != 2 || sender != Game.ChefClientIdVar.Value || epoch == 0 ||
                epoch != Epoch || action is not (0 or 4);
            if (action == 0)
                _requests++;
            return;
        }
        int phase = BitConverter.ToInt32(data, p + 20);
        double pack = BitConverter.ToDouble(data, p + 384), curtain = BitConverter.ToDouble(data, p + 392);
        byte door = data[p + 400];
        _badPacket |= Host || sender != NetworkManager.ServerClientId || epoch == 0 ||
            (_epoch != 0 && epoch != _epoch) || phase is not (0 or 1);
        if (phase == 0)
        {
            _badPacket |= pack != 0 || curtain != 0 || door != 0;
            return;
        }
        int job = BitConverter.ToInt32(data, p + 24);
        _frames++;
        _badPacket |= job is not (0 or 4 or 14) || (job == 4) != (BitConverter.ToInt32(data, p + 100) == 8) ||
            !DefaultPackAndCurtain(data, p) || BitConverter.ToInt32(data, p + 104) != 0 ||
            !(pack is >= 0 and < double.PositiveInfinity && curtain is >= 0 and < double.PositiveInfinity) ||
            (door == 0) != (curtain == 0) || (door != 0 && door != _cargoRound && door != _cargoRound + 2);
        if (pack > 0)
            _packFrames++;
        if (door == _cargoRound)
            _raisedFrames++;
        if (door == _cargoRound + 2)
            _downFrames++;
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

    private static IEnumerable<Func<bool>> StartCargoRound()
    {
        _frames = _taunts = _shifts = _requests = _packFrames = _raisedFrames = _downFrames = 0;
        _epoch = 0;
        yield return CargoGate("lobby", Net.LocalClientId.ToString(CultureInfo.InvariantCulture));
        ulong cook = ulong.Parse(CargoData(_cargoRound == 1 ? "host" : "one", "lobby"), CultureInfo.InvariantCulture);
        if (Host)
        {
            var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType();
            var all = AccessTools.Method(api, "AllHave");
            yield return Until("three matching Advanced reports", () =>
                (bool)all.Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }), 20);
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.ChefClientIdVar.Value = cook;
        }
        yield return Until("cargo lobby assignment", () => Game.ChefClientIdVar.Value == cook &&
            Game.GameModeVar.Value == GameMode.Versus && !Game.InTestModeVar.Value);
        yield return CargoGate("start");
        if (Host)
            Game.StartGameServerRpc();
    }

    private static IEnumerable<Func<bool>> CargoSeats()
    {
        _epoch = Epoch;
        var me = Game.GetControlledPlayerController();
        Require("new live cargo round", Fresh && _epoch != 0 && _epoch != _lastEpoch &&
            Game.GameModeVar.Value == GameMode.Versus && !Game.InTestModeVar.Value &&
            Game.CurrentLevel.Id == LevelId.Restaurant && me && me.IsOwner && me.IsControlled &&
            me.NetworkObjectId == Id("Actor") && me.CanControlCharacter() && NoPackOrCurtain &&
            (int)Read(State, "Layout") == 0 && (float)Read(State, "Wait") == 0 && !_badPacket);
        _lastEpoch = _epoch;
        yield return CargoGate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        var seats = Roles.Select(r => CargoData(r, "seat").Split('|')).ToArray();
        PlayerController Find(string job)
        {
            var row = seats.Single(s => s[1] == job);
            ulong owner = ulong.Parse(row[0], CultureInfo.InvariantCulture);
            var body = Game.GetControlledPlayerControllerForClient(owner);
            Require("cargo body controlled by original owner " + job, body && body.IsSpawned &&
                body.NetworkObjectId == ulong.Parse(row[2], CultureInfo.InvariantCulture) &&
                body.OwnerClientId == owner && body.ControllingClientIdVar.Value == owner &&
                body.IsOwner == body.IsControlled && body.IsOwner == (owner == Net.LocalClientId));
            return body;
        }
        _chef = (ChefController)Find("Chef");
        _actor = (RatController)Find("Packer");
        _shell = (RatController)Find("None");
        Require("cargo assigned a real doorman, packer and ordinary partner", !_chef.IsBotVar.Value &&
            _chef.OwnerClientId == Game.ChefClientIdVar.Value && Cook == (_cargoRound == 1 ? Host : Role == "one") &&
            (Cook ? Read(State, "Style").ToString() == "Doorman" : Job == (Pilot ? "Packer" : "None")));
        string identity = $"chef={_chef.NetworkObjectId}/{_chef.OwnerClientId} packer={_actor.NetworkObjectId}/{_actor.OwnerClientId} " +
            $"partner={_shell.NetworkObjectId}/{_shell.OwnerClientId}";
        Log($"cargo r={_cargoRound} epoch={_epoch} local={Net.LocalClientId} job={Job} actor={me.NetworkObjectId} {identity}");
        Voice("cargo" + _cargoRound);
        yield return CargoGate("identity", $"{_epoch}|{identity}|{_modules}");
        Require("cargo peers agree on assignments and builds",
            Roles.All(r => CargoData(r, "identity") == CargoData(Role, "identity")));
    }

    private static bool CargoClear => !GameObject.Find("RatLab · Door curtain") && !GameObject.Find("RatLab · Parcel");

    private static void CheckCargoLobby()
    {
        Require("no cargo models or barrier after return", CargoClear && Read(Advanced("CurtainView"), "_root") == null &&
            ((System.Collections.ICollection)Read(Advanced("PackLook"), "Shown")).Count == 0);
        Log($"cargoLobby r={_cargoRound} epoch={Epoch} clear=True");
        _chef = null;
        _actor = _shell = null;
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        for (; ; )
        {
            foreach (var step in CargoSeats())
                yield return step;
            foreach (var step in CheckPacking())
                yield return step;
            foreach (var step in CheckCurtain())
                yield return step;
            Require("cargo input and real server frames complete", !_badPacket && Fresh && Epoch == _epoch &&
                _taunts == (Pilot ? 2 : 0) && _shifts == (Cook ? 1 : 0) && _requests == (Host && _cargoRound == 2 ? 1 : 0) &&
                (Host ? _frames == 0 : _packFrames > 0 && _raisedFrames > 0 && _downFrames > 0) &&
                NoPackOrCurtain && CargoClear);
            Log($"cargoEnd r={_cargoRound} epoch={_epoch} frames={_frames} taunts={_taunts} shifts={_shifts} requests={_requests} clear=True");
            if (_cargoRound == 2)
                yield break;
            yield return CargoGate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("cargo swap lobby", AtLobby, 45);
            yield return Delay(.55f);
            foreach (var step in ReleaseRound())
                yield return step;
            yield return CargoGate("returned");
            _cargoRound++;
            foreach (var step in StartCargoRound())
                yield return step;
            yield return Until("guest doorman match", InRound, 70);
            yield return Delay(.85f);
        }
    }
}
