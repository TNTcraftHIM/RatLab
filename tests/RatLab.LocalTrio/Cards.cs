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
    private static Packet _noticePacket, _tarotPacket;
    private static (ulong Owner, ulong Chef, ulong Tarot, ulong Partner)? _finished;
    internal static Vector2 Move { get; private set; }
    static partial void WatchTarot(Harmony harmony);

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        WatchTarot(harmony);
        WatchGambleRing(harmony);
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
        _noticePacket = _tarotPacket = null;
        _finished = null;
        _warning = null;
        Move = Vector2.zero;
    }

    private static void TickScenario()
    {
        // Keep watching across role swaps, including the previous rat becoming chef.
        if (_epoch == 0)
            return;
        SampleGambleRing();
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
            _badPacket |= _wire != _notices || !_lastNotice.Equals(_noticePacket?.Body);
        Log($"kitchenNotice phase={result} side={Field("Side")} actor={Field("Actor")} bowl={bowl} " +
            $"wire={_wire} left={until - ServerNow:F3} valid={!_badPacket}");
    }

    // Inspect both the public warning and private messages before Session reads them.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State":
                if (!ReadState(sender, packet, 16))
                    return;
                _frames++;
                string job = packet.Name("Job");
                _badPacket |= job is not ("None" or "Chef" or "Tarot") ||
                    packet.Name("Style") != (job == "Chef" ? "Gambler" : "Listen") || packet.Get<int>("Layout") != 0;
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Tarot", "cooldown", "TarotCooldown", 30),
                    ("Gambler", "cooldown", "GambleCooldown", 30),
                    ("Gambler", "range", "GambleRange", 6),
                    ("Gambler", "time", "GambleSeconds", 6));
                break;
            case "Sight":
                // The host enters InLobby synchronously. A final sight sample can arrive while the guest
                // still sees the old restaurant. Session ignores it. Verify it against the retired bodies.
                if (_finished is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    ulong chef = packet.Get<ulong>("Chef"), rat = packet.Get<ulong>("Rat");
                    bool valid = Host && _cardsRound == 2 && packet.Epoch == _epoch && sender == old.Owner && sender != Net.LocalClientId &&
                        chef == old.Chef && chef != rat && (rat == old.Tarot || rat == old.Partner) &&
                        packet.Get<double>("SampledAt") is >= 0 and < double.PositiveInfinity && packet.Get<byte>("Seen") <= 1;
                    _badPacket |= !valid;
                    Log($"retired sight epoch={packet.Epoch} sender={sender} chef={chef} rat={rat} valid={valid}");
                }
                else
                    _badPacket |= !Host || _cardsRound != 2 || !SightPacket.Matches(packet, sender, Epoch, Game);
                break;
            case "Choice":
                _badPacket |= !Host || _cardsRound != 2 || sender != Game.ChefClientIdVar.Value || packet.Epoch != Epoch ||
                    packet.Choice != 4;
                break;
            case "Effect":
                ReadGambleEffect(packet, sender);
                break;
            case "Refuse" when packet.Role == "Gambler":
                _badPacket |= Host || !Cook || sender != NetworkManager.ServerClientId || packet.Epoch != Epoch ||
                    _warning == null || _warning.Case == "draw" || ++_warning.Refused != 1;
                break;
            case "Away":
                _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch != Epoch ||
                    (packet.AwayBody != _chef?.NetworkObjectId && packet.AwayBody != _actor?.NetworkObjectId &&
                     packet.AwayBody != _shell?.NetworkObjectId);
                break;
            case "Press" when packet.Role == "Gambler":
                _requests++;
                _badPacket |= !Host || _cardsRound != 2 || sender != Game.ChefClientIdVar.Value || packet.Epoch != Epoch ||
                    !RolePressed(packet, "Gambler");
                break;
            case "Press":
                _tarotRequests++;
                _badPacket |= !Host || sender == Net.LocalClientId || !_actor || sender != _actor.OwnerClientId || !DrawsFor(packet, _shell);
                break;
            case "Card":
                _tarotResults++;
                _tarotPacket = packet;
                byte card = packet.Get<byte>("Card");
                int delta = packet.Get<sbyte>("ShareDelta");
                ulong partner = packet.Get<ulong>("Partner");
                _badPacket |= Host || Cook || !_watchDraw || _tarotResults != 1 || sender != NetworkManager.ServerClientId ||
                    packet.Epoch != Epoch || !_actor || !_shell || packet.Get<ulong>("Caster") != _actor.NetworkObjectId ||
                    packet.Get<ulong>("Target") != _shell.NetworkObjectId || !ExpectedTarot(card, packet.Get<byte>("Reveal")) ||
                    (card == Lovers ? partner != _actor.NetworkObjectId || delta is < -50 or > 50 : partner != 0 || delta != 0);
                break;
            case "Gamble":
                _wire++;
                _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch != Epoch ||
                    packet.Get<uint>("Turn") != 1 || packet.Get<ulong>("Actor") != Id("Actor") ||
                    packet.Name("Side") != (Cook ? "Chef" : "Rat") ||
                    (packet.Get<byte>("Bowl") != 0 && (Cook || _wire != 1 || packet.Name("Result") != "Preparing"));
                _noticePacket = packet;
                break;
            case "Ready":
                ulong body = packet.Get<ulong>("Actor");
                _badPacket |= !Host || sender == Net.LocalClientId || packet.Epoch != Epoch || packet.Get<uint>("Turn") != 1 ||
                    !Net.SpawnManager.SpawnedObjects.TryGetValue(body, out var owner) ||
                    owner.OwnerClientId != sender || !ReadyActors.Add(body);
                break;
            default:
                Unexpected(packet, sender);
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
        foreach (var step in CheckEmptyRings())
            yield return step;
        foreach (var step in CheckBowls())
            yield return step;
        Require("no late tarot events or views", !_badPacket && !_watchDraw && TarotCleared() &&
            _readerCount == (Cook ? 0 : 1) && _shownHands == _readerCount && _tarotResults == (!Host && !Cook ? 1 : 0));
        Require("cards messages and private renderers complete", !_badPacket && Fresh && Epoch == _epoch &&
            _taunts == (Pilot ? 2 : 0) && _shifts == (Cook ? 3 : 0) && _requests == (Host && _cardsRound == 2 ? 3 : 0) &&
            _wire == (Host ? 0 : _notices) && _tarotRequests == (Host && !Pilot ? 1 : 0) &&
            _tarotResults == (!Host && !Cook ? 1 : 0) && (Host ? _frames == 0 : _frames > 0) &&
            CardTablesClear);
        _finished = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
        Log($"cardsEnd r={_cardsRound} epoch={_epoch} frames={_frames} taunts={_taunts} shifts={_shifts} " +
            $"requests={_requests} readyIn={ReadyActors.Count} tarotIn={_tarotRequests} tarotOut={_tarotResults} clear=True");
    }
}
