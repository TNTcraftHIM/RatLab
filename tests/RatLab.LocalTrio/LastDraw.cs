using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "LastDraw";
    private const string Tag = "lastdraw", PilotJob = "Tarot", ChefJob = "Listen";
    // lastdraw.ini.example uses the shortest supported non-default cooldown.
    private const int DrawCooldown = 10;
    private static int Draws => _seatRound == 1 ? 2 : 1;
    private static int _deal;
    private static bool Win => _deal == Draws;
    internal static Vector2 Move { get; private set; }
    private static readonly Vector3 Lane = new(-10.887f, 0, -3.924f);
    private static ulong _owner, _ghost, _current, _sender;
    private static bool Reader => Net.LocalClientId == _owner;
    private static int _keys, _keyFrame, _packets, _requestBytes, _rolls, _mask, _seen, _wire, _depth, _revives, _ticket, _chance;
    private static int Card => Win ? 15 : 7;
    private static bool _watch, _flashed, _rolling;
    private static string _phase, _key;
    private static Random.State? _saved;
    private static Type _hud;
    private static object _blank, _sent, _received;
    private static ulong _wirePartner;
    private static double _until;
    private static (ulong Owner, ulong Chef, ulong Reader, ulong Other, ulong New)? _retired;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        _hud = Advanced("TarotHud");
        _blank = Activator.CreateInstance(Advanced("TarotResult"));
        HarmonyMethod Watch(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetTauntTriggered)),
            postfix: Watch(nameof(SawKey)));
        harmony.Patch(AccessTools.Method(_session, "OnPress"), prefix: Watch(nameof(SawPress)));
        harmony.Patch(AccessTools.Method(Advanced("Tarot"), "LastDraw"), prefix: Watch(nameof(BeforeRoll)),
            postfix: Watch(nameof(AfterRoll)), finalizer: Watch(nameof(RestoreRandom)));
        harmony.Patch(AccessTools.Method(typeof(GameManager), nameof(GameManager.ReviveGhostRatServerRpc)),
            prefix: Watch(nameof(BeforeRevive)), postfix: Watch(nameof(AfterRevive)));
        harmony.Patch(AccessTools.Method(_session, "SendTarot"), prefix: Watch(nameof(Sent)));
        harmony.Patch(AccessTools.Method(Advanced("Tarot"), "Receive"), prefix: Watch(nameof(Received)));
    }

    private static void ResetMeasurements()
    {
        _deal = _keys = _packets = _rolls = _mask = _seen = _wire = _depth = _revives = _chance = 0;
        _ticket = _keyFrame = -1;
        _ghost = _current = _sender = _wirePartner = 0;
        _until = 0;
        _watch = _flashed = _rolling = false;
        _phase = _key = null;
        _sent = _received = null;
        _retired = null;
        Move = Vector2.zero;
    }

    // This build has no GetTauntTriggered override. Observe a real keyboard action once per frame.
    private static void SawKey(bool __result)
    {
        if (!__result || _keyFrame == Time.frameCount)
            return;
        _keyFrame = Time.frameCount;
        _badPacket |= !Reader || _key == null || !Keyboard.current.fKey.wasPressedThisFrame;
        Log($"lastKey r={_seatRound} stage={_key} ghost={_current} key=F count={++_keys}");
    }

    // Count server dispatches independently of remote arrivals. The local host skips the wire.
    private static void SawPress(object[] __args)
    {
        if (!Host)
            return;
        ulong sender = (ulong)__args[0];
        object press = __args[1];
        ulong role = (ulong)Read(press, "Role");
        if (role != RoleBook.Key("Tarot") || (ulong)Read(press, "TargetPlusOne") != 0)
        {
            _badPacket = true;
            return;
        }
        int bytes = sender == Net.LocalClientId ? 0 : _requestBytes;
        _requests++;
        // One foreign request, then one draw and one rejected resend per card.
        int expected = _phase switch
        {
            "wrong" => 1,
            "draw" or "retry" => 2 * _deal,
            "cooldown" or "replay" => 2 * _deal + 1,
            _ => -1
        };
        _badPacket |= sender != _sender || _requests != expected;
        Log($"lastRequest r={_seatRound} stage={_phase} sender={sender} message=Press role={role:x16} bytes={bytes}");
    }

    // Keep the real role check, threshold comparison and settlement. Only choose a boundary input
    // to Unity's RNG. Ticket 5 must lose and 4 must win against the same non-default 5% preset.
    private static void BeforeRoll(GhostController ghost)
    {
        _rolls++;
        _badPacket |= !Host || _rolls != _deal || _phase is not ("draw" or "retry") || !ghost || ghost.OwnerClientId != _owner ||
            ghost.NetworkObjectId != _ghost || !Controlled(ghost);
        if (_badPacket)
            return;
        var odds = Read(Advanced("Plugin"), "CardOdds");
        _chance = (int)AccessTools.Property(odds.GetType(), "Item").GetValue(odds,
            new[] { Enum.Parse(Advanced("TarotCard"), "Angel") });
        _rolling = true;
        _saved = Random.state;
        for (int i = 0; i < 4096; i++)
        {
            var state = Random.state;
            int ticket = Random.Range(0, 100);
            if (ticket != (Win ? 4 : 5))
                continue;
            _ticket = ticket;
            Random.state = state;
            return;
        }
        throw new InvalidOperationException("No boundary ticket in 4096 trials.");
    }

    private static void RestoreRandom()
    {
        _rolling = false;
        if (_saved is Random.State saved)
            Random.state = saved;
        _saved = null;
    }

    private static void BeforeRevive(NetworkBehaviourReference __0)
    {
        if (!Host || _depth++ != 0)
            return;
        _badPacket |= !_rolling || !Win || !__0.TryGet(out GhostController ghost) || !ghost ||
            ghost.NetworkObjectId != _ghost || ghost.OwnerClientId != _owner || !Controlled(ghost);
    }

    private static void AfterRevive()
    {
        if (!Host || --_depth != 0)
            return;
        _badPacket |= ++_revives != 1 || Net.SpawnManager.SpawnedObjects.ContainsKey(_ghost) ||
            Game.RatControllers.Count(Living) != 1;
    }

    private static bool ResultOk(object record) => (ulong)Read(record, "Caster") == _ghost &&
        (ulong)Read(record, "Target") == _ghost && Convert.ToByte(Read(record, "Card")) == Card &&
        Convert.ToByte(Read(record, "Reveal")) == 15 && (sbyte)Read(record, "ShareDelta") == 0 &&
        (Win ? (ulong)Read(record, "Partner") != _ghost : (ulong)Read(record, "Partner") == 0);

    private static void Sent(object[] __args)
    {
        ulong to = (ulong)__args[0];
        object result = __args[1];
        int bit = to == _owner ? 1 : to == _shell.OwnerClientId ? 2 : 0;
        _badPacket |= !Host || !_rolling || bit == 0 || (_mask & bit) != 0 || !ResultOk(result) ||
            (_sent != null && !_sent.Equals(result)) || !(Math.Abs((double)Read(result, "Until") - ServerNow - 4) < .001);
        _sent = result;
        _mask |= bit;
    }

    private static void AfterRoll(bool __result)
    {
        int count = (_mask & 1) + ((_mask >> 1) & 1);
        _badPacket |= !__result || !_rolling || _chance != 5 || count != 2 || _revives != (Win ? 1 : 0) || _depth != 0;
        if (_sent == null)
            return;
        Log($"lastRoll r={_seatRound} ghost={_ghost} chance={_chance} ticket={_ticket} " +
            $"card={Convert.ToByte(Read(_sent, "Card"))} reveal={Convert.ToByte(Read(_sent, "Reveal"))} " +
            $"partner={Read(_sent, "Partner")} sent={count} revived={_revives}");
    }

    private static void Received(object[] __args)
    {
        _received = __args[0];
        _seen++;
        double until = (double)Read(_received, "Until");
        _badPacket |= !_watch || Cook || _seen != 1 || !ResultOk(_received) ||
            !(until > ServerNow && until <= ServerNow + 4.1) ||
            (Host ? !_received.Equals(_sent) : _wire != 1 || until != _until || (ulong)Read(_received, "Partner") != _wirePartner);
        _until = until;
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
                    _badPacket |= packet.Name("Job") is not ("None" or "Chef" or "Ghost" or "Tarot") ||
                        packet.Name("Style") != "Listen" || packet.Get<int>("Layout") != 0;
                }
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Tarot", "cooldown", "TarotCooldown", DrawCooldown),
                    ("Listen", "warning", "WarningTenths", 5));
                break;
            case "Press":
                _packets++;
                _requestBytes = packet.Bytes;
                _badPacket |= !Host || sender == Net.LocalClientId || _phase == null || sender != _sender ||
                    packet.Epoch != _epoch || !DrawsLast(packet);
                break;
            case "Choice":
                _badPacket |= !Host || sender == Net.LocalClientId || _seatRound != 2 ||
                    sender != Game.ChefClientIdVar.Value || packet.Choice != 4;
                break;
            case "Card":
                _wire++;
                _wirePartner = packet.Get<ulong>("Partner");
                _until = packet.Get<double>("Until");
                _badPacket |= Host || Cook || !_watch || _wire != 1 || sender != NetworkManager.ServerClientId ||
                    packet.Get<ulong>("Caster") != _ghost || packet.Get<ulong>("Target") != _ghost ||
                    packet.Get<byte>("Card") != Card || packet.Get<byte>("Reveal") != 15 ||
                    packet.Get<sbyte>("ShareDelta") != 0 || (!Win && _wirePartner != 0);
                break;
            case "Sight":
                if (_retired is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    ulong chef = packet.Get<ulong>("Chef"), rat = packet.Get<ulong>("Rat");
                    bool valid = Host && _seatRound == 2 && sender == old.Owner && packet.Epoch == _epoch && chef == old.Chef &&
                        (rat == old.Reader || rat == old.Other || rat == old.New) &&
                        packet.Get<double>("SampledAt") is >= 0 and < double.PositiveInfinity && packet.Get<byte>("Seen") <= 1;
                    _badPacket |= !valid;
                    Log($"retired sight epoch={packet.Epoch} sender={sender} chef={chef} rat={rat} valid={valid}");
                }
                else
                    _badPacket |= !Host || _seatRound != 2 || !SightPacket.Matches(packet, sender, Epoch, Game);
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static bool EmptyHud() => Read(_hud, "_root") == null && Read(_hud, "_face") == null &&
        _blank.Equals(Read(_hud, "_result")) && Read(_hud, "_caster") == null &&
        Read(_hud, "_target") == null && Read(_hud, "_partner") == null;

    private static void TickScenario()
    {
        if (_epoch == 0)
            return;
        if (!_watch || Cook)
        {
            _badPacket |= !EmptyHud();
            return;
        }
        if (Win || _flashed)
            return;
        var root = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
        if (!root || !root.gameObject.activeInHierarchy || Read(_hud, "_face") is not Component face || !face ||
            Convert.ToByte(Read(face, "Card")) != 15)
            return;
        var title = root.Find("Reading/Name")?.GetComponent<TextMeshProUGUI>();
        var effect = root.Find("Reading/Effect")?.GetComponent<TextMeshProUGUI>();
        _flashed = Visible(title) && title.text == "天使" && effect && string.IsNullOrEmpty(effect.text);
    }

    private static bool ReadCanvas(string name)
    {
        var viewer = Game.GetControlledPlayerController();
        var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
        if (!Controlled(viewer) || !viewer.IsOwner || viewer.NetworkObjectId != Id("Actor") ||
            _received == null || !_received.Equals(Read(_hud, "_result")) || ServerNow >= _until ||
            (ulong)Read(_hud, "_viewer") != viewer.NetworkObjectId || !panel || !panel.gameObject.activeInHierarchy ||
            !panel.TryGetComponent<CanvasGroup>(out var group) || group.alpha < .9f || group.blocksRaycasts)
            return false;
        UnityEngine.Canvas.ForceUpdateCanvases();
        var seal = panel.Find("Card/Seal")?.GetComponent<Graphic>();
        var mesh = seal ? seal.canvasRenderer.GetMesh() : null;
        TextMeshProUGUI Line(string key) => panel.Find("Reading/" + key)?.GetComponent<TextMeshProUGUI>();
        // The Angel names the mouse that came back. The Fool only says who drew it.
        bool mine = viewer.UserNameVar.Value.ToString() == name;
        string heading = Row(Line("Target")), title = Row(Line("Name")), effect = Row(Line("Effect")), by = Row(Line("Caster"));
        if (!seal || !seal.isActiveAndEnabled || seal.canvasRenderer.cull || !mesh || mesh.vertexCount < 4 ||
            Convert.ToByte(Read(seal, "Card")) != Card || heading != (!Win ? "-" : mine ? "你" : name) ||
            title != (Win ? "天使" : "愚者") || effect != (Win ? "复活了" : "空牌，没有效果") ||
            by != (Win ? "-" : mine ? "由你抽的" : $"由 {name} 抽的"))
            return false;
        Log($"lastCanvas r={_seatRound} viewer={viewer.NetworkObjectId} caster={Read(_received, "Caster")} " +
            $"target={Read(_received, "Target")} heading={heading} title={title} effect={effect} by={by} vertices={mesh.vertexCount}");
        return true;
    }

    private static bool Controlled(PlayerController player) => player && player.IsSpawned &&
        player.OwnerClientId == player.ControllingClientIdVar.Value && player.IsOwner == player.IsControlled &&
        Game.GetControlledPlayerControllerForClient(player.OwnerClientId) == player;

    private static bool Living(RatController rat) => rat && rat.IsSpawned && rat.OwnerClientId == _owner &&
        rat.RatStateVar.Value != RatController.RatState.Dead && rat.ControllingClientIdVar.Value == _owner;

    private static bool Corpse(RatController rat) => rat && rat.IsSpawned && rat.OwnerClientId == _owner &&
        rat.RatStateVar.Value == RatController.RatState.Dead && rat.ControllingClientIdVar.Value == 999 &&
        !rat.IsControlled && !rat.HeldObject && !rat.IsHeldByChef;

    private static PlayerController Current() => Game.GetControlledPlayerControllerForClient(_owner);
    private static bool Eligible => Fresh && Job == "Tarot" &&
        Game.GetControlledPlayerController() is GhostController && (double)Read(State, "BoostUntil") == 0;
    private static bool StableRound => Fresh && Epoch == _epoch && !_badPacket && !Paired &&
        Game.CurrentGameState.Value == GameState.InGame && Game.CurrentGameResult.Value == GameResult.None &&
        Controlled(_chef) && Controlled(_shell) && !_shell.IsStunnedOrDead() && !_chef.IsHoldingItem &&
        !(bool)Read(Advanced("Projection"), "Active");
    private static Vector3 Feet(PlayerController player) => player.CharacterController.transform.position;
    private static int Gap(Vector3 a, Vector3 b) => Mathf.RoundToInt(Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude * 1000);

    private static bool Blocked(PlayerController player)
    {
        var controller = player.CharacterController;
        var bounds = controller.bounds;
        float radius = .85f * Mathf.Min(bounds.extents.x, bounds.extents.z);
        var half = Vector3.up * Mathf.Max(0, bounds.extents.y - radius - .035f);
        return Physics.OverlapCapsule(bounds.center - half, bounds.center + half, radius,
            LayerMask.GetMask("Default", "DontPush", "Cage"), QueryTriggerInteraction.Ignore)
            .Any(c => c && c != controller && !c.transform.IsChildOf(player.transform));
    }

    private static bool Prompt(bool ready)
    {
        var rows = Canvas.GetScreen<GameScreen>().GetComponentsInChildren<TextMeshProUGUI>();
        bool Shows(string text) => rows.Any(t => Visible(t) && !t.isTextTruncated && t.text == text);
        return Shows("翻牌自救") == ready && Shows("抽到天使就能复活") == ready;
    }

    private static float DrawWait => (float)Read(State, "Wait");
    private static float DrawSpan => (float)Read(State, "Cooldown");
    // The card is visible for four seconds. Both deadlines start on the same server tick.
    private static bool Cooling => DrawSpan == DrawCooldown && DrawWait is > 0 and <= DrawCooldown &&
        Math.Abs(ServerNow + DrawWait - _until - (DrawCooldown - 4)) < 1.6;

    private static string Scores()
    {
        var scores = new SortedDictionary<ulong, string>();
        foreach (var row in Game.ScoreDatas)
            scores.Add(row.ClientId, $"{row.ClientId}/{row.IsChefData}/{row.Value1}/{row.Value2}/{row.Value3}/{row.Value4}");
        if (scores.Count != 3 || !scores.ContainsKey(_owner) || !scores.ContainsKey(_chef.OwnerClientId) ||
            !scores.ContainsKey(_shell.OwnerClientId))
            throw new InvalidOperationException("Missing score rows.");
        return string.Join("|", scores.Values);
    }

    private static IEnumerable<Func<bool>> Die(RatController rat, bool first)
    {
        string stage = first ? "initial" : "again";
        if (Reader)
            rat.TeleportTo(Floor(Lane + Vector3.right * 1.65f), Quaternion.identity);
        yield return SeatGate(stage + "-placed");
        yield return Delay(.5f);
        Require("the living reader has the original controls " + stage, StableRound && Controlled(rat) &&
            !rat.IsInCage() && !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.HeldObject &&
            (!Reader || Job == "Tarot" && Id("Actor") == rat.NetworkObjectId && rat.CanControlCharacter()));
        yield return SeatGate(stage + "-kill");
        if (Reader)
            rat.KillMeServerRpc();
        string job = first ? "Tarot" : "Ghost";
        yield return Until("native death and personal ghost frame " + stage, () =>
            Corpse(rat) && Current() is GhostController ghost && Controlled(ghost) &&
            (!Reader || Fresh && Id("Actor") == ghost.NetworkObjectId && Job == job &&
                Eligible == first && ghost.CanControlCharacter()), 11);
        var soul = (GhostController)Current();
        _current = soul.NetworkObjectId;
        Require("death left a parked body and only the expected ghost " + stage,
            StableRound && soul.OwnerClientId == _owner && !soul.HeldObject && !Game.RatControllers.Any(Living) &&
            Game.AllPlayerControllers.Count(p => p is GhostController && p && p.IsSpawned) == 1 &&
            (!Reader || (double)Read(State, "BoostUntil") == 0 && (!first || DrawWait == 0 && DrawSpan == DrawCooldown)));
        if (Reader)
            yield return Until("ghost action and hint " + stage, () => Prompt(first), 2);
        if (first)
            _ghost = _current;
        Log($"{(first ? "lastGhost" : "lastDead")} r={_seatRound} old={rat.NetworkObjectId} ghost={_current} " +
            $"owner={_owner} job={job} parked={rat.ControllingClientIdVar.Value} eligible={first}");
        yield return SeatGate(stage + "-ghost", _current.ToString(CultureInfo.InvariantCulture));
        Require("same ghost on every endpoint " + stage, Roles.All(r =>
            SeatData(r, stage + "-ghost") == _current.ToString(CultureInfo.InvariantCulture)));
    }

    private static IEnumerable<Func<bool>> Press(string stage)
    {
        if (!Reader)
            yield break;
        _key = stage;
        int count = _keys;
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.F));
        // Explicitly sample the native action even after the ability is retired. The game
        // may no longer ask for it in the ordinary ghost state.
        yield return Until("keyboard F down " + stage, () =>
            Keyboard.current.fKey.wasPressedThisFrame && InputController.instance.GetTauntTriggered() &&
            _keys == count + 1, 2);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return Until("keyboard F up " + stage, () => !Keyboard.current.fKey.isPressed, 1);
        _key = null;
    }

    private static IEnumerable<Func<bool>> Reject(string stage, PlayerController expected)
    {
        bool wrong = stage == "wrong", cooling = stage is "early" or "cooldown";
        bool eligible = wrong || cooling;
        int requests = 2 * _deal + (stage == "early" ? 0 : 1);
        _phase = stage;
        _sender = wrong ? _shell.OwnerClientId : _owner;
        yield return SeatGate(stage + "-ready");
        if (stage is "early" or "spent")
        {
            foreach (var step in Press(stage))
                yield return step;
        }
        else
        {
            // Resend from the wrong seat, during cooldown or after revival.
            // Never manufacture a sender; host dispatch and guest packets take the same path as F.
            if (Net.LocalClientId == _sender)
            {
                var press = AccessTools.Constructor(Advanced("RolePress"),
                        new[] { typeof(ulong), typeof(double), typeof(Vector3), typeof(Vector3), typeof(ulong) })
                    .Invoke(new object[] { RoleBook.Key("Tarot"), ServerNow, Vector3.zero, Vector3.forward, 0UL });
                var wire = Read(_session, "Wire");
                AccessTools.Method(wire.GetType(), "Press").Invoke(wire, new[] { press });
            }
            if (Host)
                yield return Until("server received " + stage, () => _requests == requests, 3);
        }
        yield return SeatGate(stage + "-sent");
        yield return Delay(.45f);
        Require("refused without consuming another chance " + stage, StableRound && Controlled(expected) &&
            Current() == expected && Corpse(_actor) && EmptyHud() &&
            (!Reader || Eligible == eligible && Prompt(wrong) && (!cooling || Cooling)) &&
            _seen == (wrong || Cook ? 0 : 1) && (!Host || _rolls == _deal && _requests == requests));
        yield return SeatGate(stage + "-proof", _rolls.ToString(CultureInfo.InvariantCulture));
        Log($"lastReject r={_seatRound} stage={stage} ghost={_current} eligible={eligible} deals={SeatData("host", stage + "-proof")}");
        _phase = null;
    }

    private static IEnumerable<Func<bool>> ExerciseDraw()
    {
        _owner = _actor.OwnerClientId;
        string name = _actor.UserNameVar.Value.ToString();
        var altar = Object.FindObjectsByType<Pentagram>(FindObjectsSortMode.None).Single(a => a.IsSpawned);
        int stars = Game.RestaurantRatingVar.Value;
        bool Unspent() => altar && altar.IsSpawned && altar.UsesLeftVar.Value == 3 &&
            altar.GetComponentsInChildren<WaxineInteractable>().All(c => !c.IsOnVar.Value);
        Require("clean reader and ordinary altar", StableRound && Controlled(_actor) && !Eligible && EmptyHud() &&
            !string.IsNullOrEmpty(name) && Unspent() && stars > 0 && stars == Game.GoalCountVar.Value &&
            _rolls == 0 && _seen == 0 && _requests == 0 && _keys == 0 &&
            !Game.AllPlayerControllers.Any(p => p is GhostController && p && p.IsSpawned));
        Log($"lastStart r={_seatRound} altar={altar.NetworkObjectId} uses={altar.UsesLeftVar.Value} stars={stars} clean=True");
        foreach (var step in Die(_actor, true))
            yield return step;
        var ghost = (GhostController)Current();
        if (Reader)
            ghost.TeleportTo(Floor(Lane, .14f), Quaternion.identity);
        yield return Until("free ghost on level ground", () => Gap(Feet(ghost), Lane) < 120 && !Blocked(ghost));
        yield return Delay(.4f);
        Require("separate ghost, altar and corpse", Gap(Feet(ghost), Feet(_actor)) > 1000 &&
            Gap(Feet(ghost), altar.transform.position) > 1000 && Unspent());
        var scores = Scores();
        yield return SeatGate("scores", scores);
        Require("three original score rows agree", Roles.All(r => SeatData(r, "scores") == scores));
        foreach (var step in Reject("wrong", ghost))
            yield return step;

        while (_deal < Draws)
        {
            _deal++;
            string stage = _deal == 1 ? "draw" : "retry";
            if (Reader)
            {
                if (_deal > 1)
                    yield return Until("same ghost ready to retry", () => Eligible && DrawWait == 0 && Prompt(true), DrawCooldown + 2);
                Require("ready on original ghost " + stage, StableRound && Controlled(ghost) && Current() == ghost &&
                    Eligible && Id("Actor") == _ghost && DrawWait == 0 && DrawSpan == DrawCooldown && Prompt(true));
                Log($"lastReady r={_seatRound} stage={stage} ghost={_ghost} wait={DrawWait} cooldown={DrawSpan}");
            }
            var landing = Feet(ghost);
            _mask = _seen = _wire = 0;
            _sent = _received = null;
            _until = 0;
            _flashed = false;
            _watch = true;
            _phase = stage;
            _sender = _owner;
            yield return SeatGate(stage + "-ready");
            foreach (var step in Press(stage))
                yield return step;
            bool Settled() => Win ? Current() is RatController rat && Living(rat) && !rat.IsStunnedOrDead() &&
                !rat.IsInCage() && !Net.SpawnManager.SpawnedObjects.ContainsKey(_ghost) : Current() == ghost;
            yield return Until("one roll, current body and role", () => StableRound && Settled() && Controlled(Current()) &&
                (Cook || _seen == 1) && (!Host || _rolls == _deal && _requests == 2 * _deal) &&
                (!Reader || Id("Actor") == Current().NetworkObjectId && Job == "Tarot" && Eligible == !Win &&
                    Prompt(false) && (Win ? DrawWait == 0 : Cooling) && Current().CanControlCharacter()), 8);
            var body = Current();
            ulong linked = Win ? body.NetworkObjectId : 0;
            int error = Win ? Gap(Feet(body), landing) : 0;
            bool blocked = Blocked(body);
            int alive = Game.RatControllers.Count(Living);
            Require("actual body, partner and collision agree", Corpse(_actor) && !blocked && error <= 300 &&
                alive == (Win ? 1 : 0) && Unspent() && (byte)Read(State, "CageMultiplier") == 0 &&
                (!Host || _sent != null && (ulong)Read(_sent, "Partner") == linked) &&
                (Cook || _received != null && (ulong)Read(_received, "Partner") == linked));
            Log($"lastLife r={_seatRound} old={_actor.NetworkObjectId} ghost={_ghost} owner={_owner} " +
                $"body={body.NetworkObjectId} job=Tarot alive={alive} eligible={!Win} uses={altar.UsesLeftVar.Value} " +
                $"errorMm={error} blocked={blocked}");
            if (!Cook)
                yield return Until("named final face on actual viewer", () => ReadCanvas(name), 5);
            Require("only the two mouse clients saw the final face", StableRound && _flashed == (!Cook && !Win) &&
                _wire == (Host || Cook ? 0 : 1) && _seen == (Cook ? 0 : 1) && (!Cook || EmptyHud()));
            Log($"lastCard r={_seatRound} actor={Game.GetControlledPlayerController().NetworkObjectId} seen={_seen} wire={_wire} " +
                $"card={(Cook ? 0 : Card)} reveal={(Cook ? 0 : 15)} partner={(Cook ? 0UL : linked)} " +
                $"until={_until.ToString("R", CultureInfo.InvariantCulture)} face={(Cook ? 0 : Card)} flashed={_flashed}");
            yield return SeatGate(stage + "-shown");
            yield return Until("private result and names cleared", () => ServerNow >= _until && EmptyHud(), 6);
            _watch = false;
            yield return SeatGate(stage + "-hidden");

            var from = Feet(body);
            yield return SeatGate(stage + "-motion-ready");
            if (Reader)
            {
                Move = Vector2.up;
                yield return Until("owner movement", () => Gap(Feet(body), from) > 160, 3);
                Move = Vector2.zero;
            }
            yield return SeatGate(stage + "-motion-done");
            yield return Until("replicated movement after the roll", () => Gap(Feet(body), from) > 80 && Controlled(body), 3);

            if (!Win)
            {
                foreach (var step in Reject("early", ghost))
                    yield return step;
                foreach (var step in Reject("cooldown", ghost))
                    yield return step;
                if (Reader)
                    Log($"lastCooldown r={_seatRound} ghost={_ghost} " +
                        $"wait={DrawWait.ToString("F3", CultureInfo.InvariantCulture)} cooldown={DrawSpan}");
            }
        }

        var revived = (RatController)Current();
        ulong newId = revived.NetworkObjectId;
        foreach (var step in Reject("replay", revived))
            yield return step;
        foreach (var step in Die(revived, false))
            yield return step;
        foreach (var step in Reject("spent", Current()))
            yield return step;

        int packets = (_shell.OwnerClientId == 0 ? 0 : 1) + (_owner == 0 ? 0 : 2 * Draws);
        Require("last draw score and altar unchanged", StableRound && Unspent() && Scores() == scores &&
            Game.RestaurantRatingVar.Value == stars && !Eligible && EmptyHud() && !_rolling && _saved == null &&
            Current() is GhostController final && final && Controlled(final) && final.NetworkObjectId == _current &&
            _keys == (Reader ? 2 * Draws : 0) && _taunts == 0 && _shifts == 0 &&
            (Host ? _requests == 1 + 2 * Draws && _packets == packets && _rolls == Draws && _frames == 0 :
                _requests == 0 && _packets == 0 && _rolls == 0 && _frames > 0));
        _retired = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId, newId);
        Log($"lastEnd r={_seatRound} epoch={_epoch} frames={_frames} keys={_keys} requests={_requests} packets={_packets} " +
            $"altar={altar.NetworkObjectId} uses={altar.UsesLeftVar.Value} stars={stars} clear=True");
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var input = InputController.instance;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        var scheme = input.SchemeOverride;
        try
        {
            input.SchemeOverride = ControlScheme.KeyboardMouse;
            if (keyboard != null || mouse != null)
            {
                actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                actions.Enable();
            }
            foreach (var step in ExerciseDraw())
                yield return step;
        }
        finally
        {
            Move = Vector2.zero;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            input.SchemeOverride = scheme;
            actions.devices = devices;
            foreach (var action in disabled)
                action.Disable();
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }

    private static void VerifyTeardown() =>
        Require("last draw state retired in lobby", !_badPacket && !_watch && !_rolling && _saved == null &&
            EmptyHud() && !Eligible && _depth == 0 && !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned) &&
            Game.RatControllers.All(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead));
}
