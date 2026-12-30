using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Cards";
    private const string Tag = "cards", PilotJob = "Tarot", ChefJob = "Gambler";
    private static int _cardsRound => _seatRound;
    private static Func<bool> CardsGate(string key, string value = "ok") => SeatGate(key, value);
    private static string CardsData(string role, string key) => SeatData(role, key);
    private static int _tarotRequests, _tarotResults, _wire, _ready;
    private static readonly Dictionary<string, double> HandTimes = new();
    private static readonly HashSet<ulong> ReadyActors = new();
    private static int _notices => HandTimes.Count;
    private static bool SeenHand(string phase) => HandTimes.ContainsKey(phase);
    private static double HandUntil(string phase) => HandTimes.TryGetValue(phase, out double until) ? until : 0;
    private static byte _answer;
    private static ulong[] _bowlIds;
    private static object _lastNotice;
    private static byte[] _noticeBytes, _tarotBytes;
    private static (ulong Owner, ulong Chef, ulong Tarot, ulong Partner)? _finished;
    internal static Vector2 Move { get; private set; }
    static partial void WatchTarot(Harmony harmony);

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        WatchTarot(harmony);
        harmony.Patch(AccessTools.Method(Advanced("GambleView"), "Receive"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveHand)));
        harmony.Patch(AccessTools.Method(_session, "ReadyGamble"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveReady)));
    }

    private static void ResetMeasurements()
    {
        _tarotRequests = _tarotResults = _wire = _ready = 0;
        HandTimes.Clear();
        ReadyActors.Clear();
        _answer = 0;
        _bowlIds = null;
        _lastNotice = null;
        _noticeBytes = _tarotBytes = null;
        _finished = null;
        Move = Vector2.zero;
    }

    private static void TickScenario()
    {
        // Keep watching across role swaps, including the previous rat becoming chef.
        if (_epoch == 0)
            return;
        _badPacket |= (!_watchDraw || Cook) && !TarotCleared() ||
            (_answer == 0 || SeenHand("Lifting")) && ViewAnswer != 0 ||
            _notices == 0 && (HandVisible || InHand);
    }

    private static void ObserveReady(uint turn, ulong actor)
    {
        _ready++;
        _badPacket |= _ready != 1 || !Fresh || Epoch != _epoch || turn != 1 || actor != Id("Actor") ||
            _notices != 1 || !SeenHand("Preparing");
        Log($"kitchenReady actor={actor} turn={turn} direct={Host} valid={!_badPacket}");
    }

    // Inspect every delivery, including local dispatch. Only the rat's first packet has an answer.
    private static void ObserveHand(object[] __args)
    {
        _lastNotice = __args[0];
        object Field(string key) => Read(_lastNotice, key);
        string result = Field("Result").ToString();
        byte bowl = (byte)Field("Bowl");
        ulong[] ids = { (ulong)Field("Left"), (ulong)Field("Middle"), (ulong)Field("Right") };
        double until = (double)Field("Until");
        string expected = _notices switch
        {
            0 => "Preparing",
            1 => "Pending",
            2 => "Lifting",
            3 => _cardsRound == 1 ? "Miss" : "Chasing",
            4 when _cardsRound == 2 => "Hit",
            _ => null
        };
        _badPacket |= !Fresh || Epoch != _epoch || (uint)Field("Turn") != 1 || result != expected ||
            (ulong)Field("Actor") != Id("Actor") || Field("Side").ToString() != (Cook ? "Chef" : "Rat") ||
            until is not (> 0 and < double.PositiveInfinity) || !HandTimes.TryAdd(result, until);
        if (result == "Preparing")
        {
            _bowlIds = ids;
            _answer = bowl;
            // Carry an already-held direction into the first deal. The other deal enters neutral.
            if (!Cook && _cardsRound == 1)
                Move = Vector2.right;
            _badPacket |= (Cook ? bowl != 0 : bowl is < 1 or > 3) || ids.Distinct().Count() != 3 ||
                ids.Any(i => i == _chef.NetworkObjectId || i == _actor.NetworkObjectId || i == _shell.NetworkObjectId);
        }
        else
            _badPacket |= bowl != 0 || ids.Any(i => i != 0) || _ready != 1;
        if (!Host)
            _badPacket |= _wire != _notices || _noticeBytes == null ||
                BitConverter.ToUInt32(_noticeBytes, 4) != (uint)Field("Turn") ||
                BitConverter.ToDouble(_noticeBytes, 8) != until || BitConverter.ToUInt64(_noticeBytes, 16) != Id("Actor") ||
                _noticeBytes[24] != (Cook ? 1 : 2) || _noticeBytes[25] != bowl ||
                BitConverter.ToInt32(_noticeBytes, 26) != (int)Field("Result") ||
                ids.Where((id, i) => BitConverter.ToUInt64(_noticeBytes, 30 + 8 * i) != id).Any();
        Log($"kitchenNotice phase={result} side={Field("Side")} actor={Field("Actor")} bowl={bowl} " +
            $"wire={_wire} left={until - ServerNow:F3} valid={!_badPacket}");
    }

    // No general Cast or task messages belong to this preset. Inspect private bytes before Session reads them.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n is not (FrameBytes or 5 or 16 or 28 or 39 or 54 or SightPacket.Bytes))
        {
            Log($"unexpected cards packet size={n} sender={sender}");
            _badPacket = true;
            return;
        }
        byte[] data = reader.ToArray();
        int I(int i) => BitConverter.ToInt32(data, p + i);
        ulong U(int i) => BitConverter.ToUInt64(data, p + i);
        uint epoch = BitConverter.ToUInt32(data, p);
        _badPacket |= epoch == 0 || (_epoch != 0 && epoch != _epoch);
        switch (n)
        {
            case FrameBytes:
                _badPacket |= Host || sender != NetworkManager.ServerClientId || I(20) is not (0 or 1) ||
                    data[p + 262] != (I(20) == 1 ? 16 : 0) || data.Skip(p + 263).Any(b => b != 0);
                if (I(20) != 1)
                    return;
                _frames++;
                _badPacket |= I(24) is not (0 or 4 or 14) || I(100) != (I(24) == 4 ? 8 : 0) ||
                    I(104) != 0 || !DefaultCards(data, p);
                break;
            case SightPacket.Bytes:
                // The host enters InLobby synchronously. A final sight sample can arrive while the guest
                // still sees the old restaurant. Session ignores it. Verify it against the retired bodies.
                if (_finished is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    bool valid = Host && _cardsRound == 2 && epoch == _epoch && sender == old.Owner && sender != Net.LocalClientId &&
                        U(4) == old.Chef && U(4) != U(12) && (U(12) == old.Tarot || U(12) == old.Partner) &&
                        BitConverter.ToDouble(data, p + 20) is >= 0 and < double.PositiveInfinity && data[p + 28] <= 1;
                    _badPacket |= !valid;
                    Log($"retired sight epoch={epoch} sender={sender} chef={U(4)} rat={U(12)} valid={valid}");
                }
                else
                    _badPacket |= !Host || _cardsRound != 2 || !SightPacket.Matches(data, p, sender, Epoch, Game);
                break;
            case 5:
                _badPacket |= !Host || _cardsRound != 2 || sender != Game.ChefClientIdVar.Value || epoch != Epoch ||
                    data[p + 4] is not (0 or 4);
                if (data[p + 4] == 0)
                    _requests++;
                break;
            case 28:
                _tarotRequests++;
                _badPacket |= !Host || sender == Net.LocalClientId || !_actor || !_shell ||
                    sender != _actor.OwnerClientId || U(4) != _actor.NetworkObjectId || U(12) != _shell.NetworkObjectId ||
                    !(BitConverter.ToDouble(data, p + 20) is >= 0 and < double.PositiveInfinity);
                break;
            case 39:
                _tarotResults++;
                _tarotBytes = data.Skip(p).Take(n).ToArray();
                int delta = unchecked((sbyte)data[p + 38]);
                _badPacket |= Host || Cook || !_watchDraw || _tarotResults != 1 || sender != NetworkManager.ServerClientId ||
                    epoch != Epoch || !_actor || !_shell ||
                    U(4) != _actor.NetworkObjectId || U(12) != _shell.NetworkObjectId ||
                    !ExpectedTarot(data[p + 28], data[p + 29]) ||
                    (data[p + 28] == Lovers ? U(30) != _actor.NetworkObjectId || delta is < -50 or > 50 :
                        U(30) != 0 || delta != 0);
                break;
            case 54:
                _wire++;
                _badPacket |= Host || sender != NetworkManager.ServerClientId || epoch != Epoch ||
                    I(4) != 1 || U(16) != Id("Actor") || data[p + 24] != (Cook ? 1 : 2) ||
                    (data[p + 25] != 0 && (Cook || _wire != 1 || I(26) != 5));
                _noticeBytes = data.Skip(p).Take(n).ToArray();
                break;
            case 16:
                ulong body = U(8);
                _badPacket |= !Host || sender == Net.LocalClientId || epoch != Epoch || I(4) != 1 ||
                    !Net.SpawnManager.SpawnedObjects.TryGetValue(body, out var owner) ||
                    owner.OwnerClientId != sender || !ReadyActors.Add(body);
                break;
        }
    }

    private static bool CardTablesClear => !InHand && !HandVisible && (uint)Read(Hand, "Turn") == 0 && ViewAnswer == 0 &&
        !GameObject.Find("RatLab Bowl") && !GameObject.Find("RatLab Bowl Cover") && !GameObject.Find("RatLab Tarot");

    private static void VerifyTeardown()
    {
        Require("private card views retired in lobby", CardTablesClear && Read(Advanced("BowlHud"), "_root") == null &&
            Read(Advanced("BowlHud"), "_cover") == null && Read(Advanced("TarotHud"), "_root") == null);
        Require("trailing packets match retired round", !_badPacket && TarotCleared());
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        var settings = BepInEx.Bootstrap.Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Require("new Cards preset keeps empty cage movement enabled", settings.TryGetEntry<bool>("Match",
            "MoveEmptyCage", out var cage) && (bool)cage.DefaultValue && cage.Value);
        foreach (var step in CheckTarot())
            yield return step;
        foreach (var step in CheckBowls())
            yield return step;
        Require("no late tarot events or views", !_badPacket && !_watchDraw && TarotCleared() &&
            _readerCount == (Cook ? 0 : 1) && _shownHands == _readerCount && _tarotResults == (!Host && !Cook ? 1 : 0));
        Require("cards messages and private renderers complete", !_badPacket && Fresh && Epoch == _epoch &&
            _taunts == (Pilot ? 2 : 0) && _shifts == (Cook ? 1 : 0) && _requests == (Host && _cardsRound == 2 ? 1 : 0) &&
            _wire == (Host ? 0 : _notices) && _tarotRequests == (Host && !Pilot ? 1 : 0) &&
            _tarotResults == (!Host && !Cook ? 1 : 0) && (Host ? _frames == 0 : _frames > 0) &&
            CardTablesClear);
        _finished = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
        Log($"cardsEnd r={_cardsRound} epoch={_epoch} frames={_frames} taunts={_taunts} shifts={_shifts} " +
            $"requests={_requests} readyIn={ReadyActors.Count} tarotIn={_tarotRequests} tarotOut={_tarotResults} clear=True");
    }
}
