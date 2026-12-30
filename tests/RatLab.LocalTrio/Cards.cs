using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Cards";
    private const string Tag = "cards", PilotJob = "Tarot", ChefJob = "Gambler";
    private static int _cardsRound => _seatRound;
    private static Func<bool> CardsGate(string key, string value = "ok") => SeatGate(key, value);
    private static string CardsData(string role, string key) => SeatData(role, key);
    private static int _tarotRequests, _tarotResults, _notices, _wire, _choices, _picks;
    private static int _keyFrame;
    private static Key _key;
    private static byte _picked;
    private static object _lastNotice;
    private static byte[] _noticeBytes, _tarotBytes;
    private static bool _choosing;
    private static (ulong Owner, ulong Chef, ulong Tarot, ulong Partner)? _finished;
    internal static Vector2 Move { get; private set; }
    static partial void WatchTarot(Harmony harmony);

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        WatchTarot(harmony);
        harmony.Patch(AccessTools.Method(Advanced("GambleView"), "Receive"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveHand)));
        harmony.Patch(AccessTools.Method(_session, "RequestGamble"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveChoice)));
        harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetKeyDown), new[] { typeof(Key) }),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(PressBowl)));
    }

    private static void ResetMeasurements()
    {
        _tarotRequests = _tarotResults = _notices = _wire = _choices = _picks = 0;
        _keyFrame = -1;
        _picked = 0;
        _lastNotice = null;
        _noticeBytes = _tarotBytes = null;
        _choosing = false;
        _finished = null;
        Move = Vector2.zero;
    }

    private static void TickScenario()
    {
        // Watch the full hand and both sides of the role swap, including the previous rat becoming chef.
        if (_epoch != 0 && (!_watchDraw || Cook) && !TarotCleared())
            _badPacket = true;
    }

    private static void PressBowl(Key key, ref bool __result)
    {
        if (Time.frameCount == _keyFrame && key == _key)
            __result = true;
    }

    private static void ObserveChoice(uint turn, byte bowl)
    {
        _badPacket |= !_choosing || !Cook || ++_picks != 1 || turn != 1 || bowl != _picked;
    }

    // Inspect every delivery, including direct local dispatch. Never use the host's private Match object.
    private static void ObserveHand(object[] __args)
    {
        _lastNotice = __args[0];
        _notices++;
        var side = Read(_lastNotice, "Side").ToString();
        var result = Read(_lastNotice, "Result").ToString();
        byte bowl = (byte)Read(_lastNotice, "Bowl"), choice = (byte)Read(_lastNotice, "Choice");
        _badPacket |= !Fresh || Epoch != _epoch || (uint)Read(_lastNotice, "Turn") != 1 ||
            (ulong)Read(_lastNotice, "Actor") != Id("Actor") || side != (Cook ? "Chef" : "Rat") ||
            (double)Read(_lastNotice, "Until") <= ServerNow;
        if (_notices == 1)
            _badPacket |= result != "Pending" || choice != 0 || (Cook ? bowl != 0 : bowl is < 1 or > 3);
        else
            _badPacket |= _notices != 2 || !_choosing || result != (_cardsRound == 1 ? "Miss" : "Hit") ||
                bowl is < 1 or > 3 || choice is < 1 or > 3 || (choice == bowl) != (_cardsRound == 2);
        if (!Host)
            _badPacket |= _wire != _notices || _noticeBytes == null ||
                BitConverter.ToUInt32(_noticeBytes, 4) != (uint)Read(_lastNotice, "Turn") ||
                BitConverter.ToDouble(_noticeBytes, 8) != (double)Read(_lastNotice, "Until") ||
                BitConverter.ToUInt64(_noticeBytes, 16) != Id("Actor") ||
                _noticeBytes[24] != (Cook ? 1 : 2) || _noticeBytes[25] != bowl || _noticeBytes[26] != choice ||
                BitConverter.ToInt32(_noticeBytes, 27) != (int)Read(_lastNotice, "Result");
    }

    // No general Cast or task messages belong to this preset. Inspect private bytes before Session reads them.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n is not (FrameBytes or 5 or 9 or 28 or 39 or 31 or SightPacket.Bytes))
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
                    data.Skip(p + 262).Any(b => b != 0);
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
                    data[p + 28] is < 1 or > 8 || data[p + 29] is < 1 or > 8 ||
                    (data[p + 28] == 7 ? data[p + 29] == 7 : data[p + 29] != data[p + 28]) ||
                    (data[p + 28] == 8 ? U(30) != _actor.NetworkObjectId || delta is < -50 or > 50 :
                        U(30) != 0 || delta != 0);
                break;
            case 31:
                _wire++;
                _badPacket |= Host || sender != NetworkManager.ServerClientId || U(16) != Id("Actor") ||
                    data[p + 24] != (Cook ? 1 : 2) || (_wire == 1 && Cook && data[p + 25] != 0);
                _noticeBytes = data.Skip(p).Take(n).ToArray();
                break;
            case 9:
                _choices++;
                _badPacket |= !Host || _cardsRound != 2 || sender != Game.ChefClientIdVar.Value ||
                    !_choosing || I(4) != 1 || data[p + 8] is < 1 or > 3;
                break;
        }
    }

    private static bool CardTablesClear => !(bool)Read(Advanced("GambleView"), "Active") &&
        !(bool)Read(Advanced("GambleView"), "Visible") && (uint)Read(Read(Advanced("GambleView"), "State"), "Turn") == 0 &&
        !GameObject.Find("RatLab Gamble") && !GameObject.Find("RatLab Gamble Result") && !GameObject.Find("RatLab Tarot");

    private static void VerifyTeardown()
    {
        Require("private card views retired in lobby", CardTablesClear && Read(Advanced("GambleView"), "_root") == null &&
            Read(Advanced("GambleView"), "_result") == null && Read(Advanced("TarotHud"), "_root") == null);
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
            _choices == _requests && _picks == (Cook ? 1 : 0) && _tarotRequests == (Host && !Pilot ? 1 : 0) &&
            _tarotResults == (!Host && !Cook ? 1 : 0) && (Host ? _frames == 0 : _frames > 0) &&
            CardTablesClear);
        _finished = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
        Log($"cardsEnd r={_cardsRound} epoch={_epoch} frames={_frames} taunts={_taunts} shifts={_shifts} " +
            $"requests={_requests} choices={_choices} tarotIn={_tarotRequests} tarotOut={_tarotResults} clear=True");
    }
}
