using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Cargo";
    private const string Tag = "cargo", PilotJob = "Packer", ChefJob = "Doorman";
    private static int _cargoRound => _seatRound;
    private static int _packFrames, _raisedFrames, _downFrames;
    private static void ResetMeasurements() => _packFrames = _raisedFrames = _downFrames = 0;
    private static Func<bool> CargoGate(string key, string value = "ok") => SeatGate(key, value);
    private static string CargoData(string role, string key) => SeatData(role, key);
    private static double PackUntil => (double)Read(State, "PackUntil");
    private static byte CurtainDoor => (byte)Read(State, "CurtainDoor");
    private static double CurtainUntil => (double)Read(State, "CurtainUntil");

    private static void InstallScenario(Harmony harmony, string[] args) => WatchPackets(harmony);
    private static void TickScenario() { }

    internal static Vector2 Move => Vector2.zero;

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
        double pack = BitConverter.ToDouble(data, p + 388), curtain = BitConverter.ToDouble(data, p + 396);
        byte door = data[p + 404];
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

    private static bool CargoClear => !GameObject.Find("RatLab · Door curtain") && !GameObject.Find("RatLab · Parcel");

    private static void VerifyTeardown()
    {
        Require("no cargo models or barrier after return", CargoClear && Read(Advanced("CurtainView"), "_root") == null &&
            ((System.Collections.ICollection)Read(Advanced("PackLook"), "Shown")).Count == 0);
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        foreach (var step in CheckPacking())
            yield return step;
        foreach (var step in CheckCurtain())
            yield return step;
        Require("cargo input and real server frames complete", !_badPacket && Fresh && Epoch == _epoch &&
            _taunts == (Pilot ? 2 : 0) && _shifts == (Cook ? 1 : 0) && _requests == (Host && _cargoRound == 2 ? 1 : 0) &&
            (Host ? _frames == 0 : _packFrames > 0 && _raisedFrames > 0 && _downFrames > 0) &&
            NoPackOrCurtain && CargoClear);
        Log($"cargoEnd r={_cargoRound} epoch={_epoch} frames={_frames} taunts={_taunts} shifts={_shifts} requests={_requests} clear=True");
    }
}
