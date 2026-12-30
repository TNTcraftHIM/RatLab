using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Angel";
    private const string Tag = "angel", PilotJob = "Tarot", ChefJob = "Listen";
    private const byte AngelCard = 15, SunCard = 1;
    private const int RedrawMask = (1 << AngelCard) | (1 << 7); // Angel failed, Fool only belongs to the first draw.
    private static bool Second => _seatRound == 2;
    private static byte ExpectedCard => Second ? AngelCard : SunCard;
    internal static Vector2 Move { get; private set; }
    private static Type _hud;
    private static object _blank, _sent, _received;
    private static Random.State? _savedRandom;
    private static ulong _partnerOwner, _oldId, _ghostId, _wirePartner;
    private static int _draws, _ticket, _sentMask, _seen, _wire, _revives, _rpcDepth;
    private static bool _watch, _drawing, _flashed;
    private static int _picks, _retryTicket, _excluded;
    private static float _before, _mateBefore;
    private static byte _face;
    private static string _view;
    private static double _until;
    private static (ulong Owner, ulong Chef, ulong Tarot, ulong Rat)? _finished;
    private static readonly Vector3 Lane = new(-10.887f, 0, -3.924f);

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        var tarot = Advanced("Tarot");
        _hud = Advanced("TarotHud");
        _blank = Activator.CreateInstance(Advanced("TarotResult"));
        HarmonyMethod Observe(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(tarot, "Draw"), prefix: Observe(nameof(BeforeDraw)),
            postfix: Observe(nameof(AfterDraw)), finalizer: Observe(nameof(RestoreRandom)));
        harmony.Patch(AccessTools.Method(Advanced("TarotOdds"), "Select"), prefix: Observe(nameof(Selection)));
        harmony.Patch(AccessTools.Method(typeof(GameManager), nameof(GameManager.ReviveGhostRatServerRpc)),
            prefix: Observe(nameof(BeforeRevive)), postfix: Observe(nameof(AfterRevive)));
        harmony.Patch(AccessTools.Method(_session, "SendTarot"), prefix: Observe(nameof(OnSend)));
        harmony.Patch(AccessTools.Method(tarot, "Receive"), prefix: Observe(nameof(OnReceive)));
    }

    private static void ResetMeasurements()
    {
        _partnerOwner = _oldId = _ghostId = _wirePartner = 0;
        _draws = _sentMask = _seen = _wire = _revives = _rpcDepth = 0;
        _picks = _excluded = 0;
        _ticket = _retryTicket = -1;
        _watch = _drawing = _flashed = false;
        _view = "none";
        _face = 0;
        _until = 0;
        _finished = null;
        _sent = _received = null;
        Move = Vector2.zero;
    }

    // Observe the actual weighted selection. A direct Sun must not count as a redraw.
    private static void Selection(int ticket, int excluded)
    {
        if (!_drawing || !Host)
            return;
        _picks++;
        if (_picks == 1)
        {
            _badPacket |= ticket != _ticket || excluded != 0;
            return;
        }
        _excluded = excluded;
        _badPacket |= Second || _picks != 2 || ticket != _retryTicket || excluded != RedrawMask;
    }

    // Only choose the RNG state. Removing Angel (2 tickets) and Fool (4) leaves 94;
    // Hierophant, Death and World precede the eight Sun tickets in that reduced pool.
    private static void BeforeDraw(RatController rat, ulong target)
    {
        _badPacket |= !Host || !_watch || ++_draws != 1 || rat != _actor || target != _actor.NetworkObjectId;
        if (_badPacket)
            return;
        _drawing = true;
        _savedRandom = Random.state;
        _before = rat.HungerAmountVar.Value;
        if (!Second)
            _mateBefore = _shell.HungerAmountVar.Value;
        for (int i = 0; i < 32768; i++)
        {
            var state = Random.state;
            int ticket = Random.Range(0, 100);
            if (ticket is not (8 or 9))
                continue;
            int next = Second ? -1 : Random.Range(0, 94);
            if (!Second && next is < 6 or > 13)
                continue;
            _retryTicket = next;
            _ticket = ticket;
            Random.state = state;
            return;
        }
        throw new InvalidOperationException("No matching Angel draw in 32768 attempts.");
    }

    private static void RestoreRandom()
    {
        _drawing = false;
        if (_savedRandom is Random.State saved)
            Random.state = saved;
        _savedRandom = null;
    }

    // A host RPC can run its public wrapper and the nested server implementation.
    // Count one completed outer call on the exact ghost, never either invocation in isolation.
    private static void BeforeRevive(NetworkBehaviourReference __0)
    {
        if (!Host || _rpcDepth++ != 0)
            return;
        _badPacket |= !_drawing || !Second || !__0.TryGet(out GhostController ghost) || !ghost ||
            ghost.NetworkObjectId != _ghostId || ghost.OwnerClientId != _partnerOwner || !Controlled(ghost);
    }

    private static void AfterRevive()
    {
        if (!Host || --_rpcDepth != 0)
            return;
        _badPacket |= ++_revives != 1 || Net.SpawnManager.SpawnedObjects.ContainsKey(_ghostId) ||
            !Game.RatControllers.Any(r => LiveRat(r, _partnerOwner) && r.NetworkObjectId != _oldId);
    }

    private static bool ExpectedResult(object result) => (ulong)Read(result, "Caster") == _actor.NetworkObjectId &&
        (ulong)Read(result, "Target") == _actor.NetworkObjectId &&
        Convert.ToByte(Read(result, "Card")) == ExpectedCard && Convert.ToByte(Read(result, "Reveal")) == ExpectedCard &&
        (sbyte)Read(result, "ShareDelta") == 0 && (Second ?
            (ulong)Read(result, "Partner") != _actor.NetworkObjectId :
            (ulong)Read(result, "Partner") == 0);

    private static void OnSend(object[] __args)
    {
        ulong to = (ulong)__args[0];
        var result = __args[1];
        int bit = to == _actor.OwnerClientId ? 1 : to == _partnerOwner ? 2 : 0;
        double until = (double)Read(result, "Until");
        _badPacket |= !Host || !_drawing || bit == 0 || (_sentMask & bit) != 0 ||
            (_sent != null && !_sent.Equals(result)) || !ExpectedResult(result) ||
            !(Math.Abs(until - ServerNow - 4) < .001);
        _sent = result;
        _sentMask |= bit;
        Log($"drawRecipient destination={to} seat={bit}");
    }

    private static void AfterDraw(bool __result)
    {
        int sent = (_sentMask & 1) + ((_sentMask >> 1) & 1);
        int card = _sent == null ? 0 : Convert.ToByte(Read(_sent, "Card"));
        int reveal = _sent == null ? 0 : Convert.ToByte(Read(_sent, "Reveal"));
        ulong partner = _sent == null ? 0 : (ulong)Read(_sent, "Partner");
        if (!Second)
        {
            float after = _actor.HungerAmountVar.Value, mateAfter = _shell.HungerAmountVar.Value;
            string F(float n) => n.ToString("F6", CultureInfo.InvariantCulture);
            Log($"angelRedraw r=1 ticket={_retryTicket} excluded={_excluded} before={F(_before)} after={F(after)} " +
                $"mateBefore={F(_mateBefore)} mateAfter={F(mateAfter)}");
            _badPacket |= !(_before is > 0 and < .99f) || after != 1f || mateAfter != _mateBefore;
        }
        Log($"angelDraw r={_seatRound} ticket={_ticket} caster={_actor.NetworkObjectId} target={_actor.NetworkObjectId} " +
            $"card={card} reveal={reveal} sent={sent} revived={_revives} partner={partner} picks={_picks}");
        if (Second)
        {
            var current = Game.GetControlledPlayerControllerForClient(_partnerOwner);
            foreach (var player in Game.AllPlayerControllers.Where(p => p &&
                (p.OwnerClientId == _partnerOwner || p.NetworkObjectId == _ghostId)))
                Log($"drawRoster type={player.GetType().Name} actor={player.NetworkObjectId} owner={player.OwnerClientId} " +
                    $"control={player.ControllingClientIdVar.Value} spawned={player.IsSpawned} current={player == current}");
        }
        _badPacket |= !__result || !_drawing || _ticket is not (8 or 9) || _sentMask != 3 ||
            _picks != (Second ? 1 : 2) || _excluded != (Second ? 0 : RedrawMask) ||
            _revives != (Second ? 1 : 0) || _rpcDepth != 0;
    }

    private static void OnReceive(object[] __args)
    {
        var result = __args[0];
        _seen++;
        if (!_watch || Cook || _seen != 1)
        {
            _badPacket = true;
            return;
        }
        _received = result;
        double until = (double)Read(result, "Until");
        _badPacket |= !ExpectedResult(result) || !(until > ServerNow && until <= ServerNow + 4.1) ||
            (Host ? !_received.Equals(_sent) : _wire != 1 || until != _until ||
                (ulong)Read(result, "Partner") != _wirePartner);
        _until = until;
        var local = Game.GetControlledPlayerController();
        Log($"drawDelivery actor={(local ? local.NetworkObjectId.ToString() : "-")} frame={Id("Actor")} job={Job}");
    }

    // Inspect a copy before Session deserializes the 28-byte self draw or the 39-byte private result.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n is not (FrameBytes or 5 or 28 or 39 or SightPacket.Bytes))
        {
            Log($"unexpected angel packet size={n} sender={sender}");
            _badPacket = true;
            return;
        }
        var data = reader.ToArray();
        uint epoch = BitConverter.ToUInt32(data, p);
        int I(int i) => BitConverter.ToInt32(data, p + i);
        ulong U(int i) => BitConverter.ToUInt64(data, p + i);
        double D(int i) => BitConverter.ToDouble(data, p + i);
        _badPacket |= epoch == 0 || (_epoch != 0 && epoch != _epoch);
        switch (n)
        {
            case FrameBytes:
                _badPacket |= Host || sender != NetworkManager.ServerClientId || I(20) is not (0 or 1) ||
                    data[p + 262] != (I(20) == 1 ? 16 : 0) || data.Skip(p + 263).Any(b => b != 0);
                if (I(20) == 1)
                {
                    _frames++;
                    _badPacket |= I(24) is not (0 or 4 or 5 or 14) || I(100) != 0 || I(104) != 0 || !DefaultCards(data, p);
                }
                break;
            case 28:
                _requests++;
                _badPacket |= !Host || !_watch || _requests != 1 || sender == Net.LocalClientId ||
                    sender != _actor.OwnerClientId || U(4) != _actor.NetworkObjectId || U(12) != U(4) ||
                    !(D(20) is >= 0 and < double.PositiveInfinity);
                break;
            case 39:
                _wire++;
                _until = D(20);
                _wirePartner = U(30);
                _badPacket |= Host || Cook || !_watch || _wire != 1 || sender != NetworkManager.ServerClientId ||
                    U(4) != _actor.NetworkObjectId || U(12) != U(4) || data[p + 28] != ExpectedCard ||
                    data[p + 29] != ExpectedCard || data[p + 38] != 0 || (!Second && _wirePartner != 0);
                break;
            case 5:
                _badPacket |= !Host || !Second || sender != Game.ChefClientIdVar.Value || data[p + 4] != 4;
                break;
            case SightPacket.Bytes:
                if (_finished is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    bool valid = Host && Second && sender == old.Owner && epoch == _epoch && U(4) == old.Chef &&
                        (U(12) == old.Tarot || U(12) == old.Rat) && D(20) is >= 0 and < double.PositiveInfinity &&
                        data[p + 28] <= 1;
                    _badPacket |= !valid;
                    Log($"retired sight epoch={epoch} sender={sender} chef={U(4)} rat={U(12)} valid={valid}");
                }
                else
                    _badPacket |= !Host || !Second || !SightPacket.Matches(data, p, sender, Epoch, Game);
                break;
        }
    }

    private static bool NoCard() => Read(_hud, "_root") == null && Read(_hud, "_face") == null &&
        _blank.Equals(Read(_hud, "_result")) && Read(_hud, "_caster") == null &&
        Read(_hud, "_target") == null && Read(_hud, "_partner") == null;

    private static void TickScenario()
    {
        if (_epoch == 0)
            return;
        if (!_watch || Cook)
        {
            _badPacket |= !NoCard();
            return;
        }
        // Neither result should reveal a discarded card, even for a single visible update.
        var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
        if (panel && panel.gameObject.activeInHierarchy && panel.TryGetComponent<CanvasGroup>(out var group) &&
            group.alpha > 0 && Read(_hud, "_face") is Component face && face)
        {
            byte card = Convert.ToByte(Read(face, "Card"));
            _flashed |= card != 0 && card != ExpectedCard;
            _badPacket |= _flashed;
        }
    }

    // A spawn, a private packet and the new personal frame can arrive in different updates.
    // Wait for the final canvas on the controlled rat, never accept just the retired ghost's view.
    private static bool NamedCard(ulong partner)
    {
        if (_received == null || _seen != 1 || ServerNow >= _until || !_received.Equals(Read(_hud, "_result")) ||
            (ulong)Read(_received, "Partner") != partner)
            return false;
        var viewer = Game.GetControlledPlayerController() as RatController;
        var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
        if (!viewer || !Controlled(viewer) || !viewer.IsOwner || viewer != (Pilot ? _actor : _shell) ||
            (ulong)Read(_hud, "_viewer") != viewer.NetworkObjectId || !panel || !panel.gameObject.activeInHierarchy ||
            !panel.TryGetComponent<CanvasGroup>(out var group) || group.alpha < .9f || group.blocksRaycasts)
            return false;
        UnityEngine.Canvas.ForceUpdateCanvases();
        var seal = panel.Find("Card/Seal")?.GetComponent<Graphic>();
        var mesh = seal ? seal.canvasRenderer.GetMesh() : null;
        if (!seal || !seal.isActiveAndEnabled || seal.canvasRenderer.cull || !mesh || mesh.vertexCount < 4 ||
            Convert.ToByte(Read(seal, "Card")) != ExpectedCard)
            return false;
        TextMeshProUGUI Line(string key) => panel.Find("Reading/" + key)?.GetComponent<TextMeshProUGUI>();
        var heading = Line("Target");
        var title = Line("Name");
        var effect = Line("Effect");
        if (!new[] { heading, title, effect }.All(t => Visible(t) && !t.isTextTruncated && !t.isTextOverflowing) ||
            heading.text != $"{_actor.UserNameVar.Value}给自己抽牌" || title.text != (Second ? "天使" : "太阳") ||
            effect.text != (Second ? $"{_shell.UserNameVar.Value}复活了" : $"{_actor.UserNameVar.Value}的饱食度回满了"))
            return false;
        _face = Convert.ToByte(Read(seal, "Card"));
        _view = "rat";
        Log($"angelCanvas r={_seatRound} viewer={viewer.NetworkObjectId} caster={Read(_received, "Caster")} " +
            $"target={Read(_received, "Target")} revived={partner} heading={heading.text} title={title.text} " +
            $"effect={effect.text} vertices={mesh.vertexCount}");
        return true;
    }

    private static bool Controlled(PlayerController player) => player && player.IsSpawned &&
        player.ControllingClientIdVar.Value == player.OwnerClientId && player.IsControlled == player.IsOwner &&
        Game.GetControlledPlayerControllerForClient(player.OwnerClientId) == player;

    private static bool LiveRat(RatController rat, ulong owner) => rat && rat.IsSpawned &&
        rat.OwnerClientId == owner && rat.ControllingClientIdVar.Value == owner &&
        rat.RatStateVar.Value != RatController.RatState.Dead;

    private static bool Parked(RatController rat) => rat && rat.IsSpawned &&
        rat.RatStateVar.Value == RatController.RatState.Dead && rat.ControllingClientIdVar.Value == 999 &&
        !rat.IsControlled && !rat.IsHeldByChef && !rat.HeldObject;

    private static bool CleanRound => !_badPacket && Fresh && Epoch == _epoch && !Paired &&
        Game.CurrentGameState.Value == GameState.InGame && !Game.InTestModeVar.Value &&
        Game.CurrentGameResult.Value == GameResult.None && !(bool)Read(Advanced("Projection"), "Active");

    private static string Scores()
    {
        var rows = new Dictionary<ulong, string>();
        foreach (var row in Game.ScoreDatas)
        {
            ulong id = row.ClientId;
            if ((id == _chef.OwnerClientId && row.IsChefData) ||
                ((id == _actor.OwnerClientId || id == _partnerOwner) && !row.IsChefData))
                rows.Add(id, $"{id}/{row.IsChefData}/{row.Value1}/{row.Value2}/{row.Value3}/{row.Value4}");
        }
        if (rows.Count != 3 || Game.ScoreDatas.Count != 3)
            throw new InvalidOperationException($"Missing original score rows: {rows.Count}/3.");
        return $"{rows[_chef.OwnerClientId]}|{rows[_actor.OwnerClientId]}|{rows[_partnerOwner]}";
    }

    private static int DistanceMm(Vector3 a, Vector3 b) =>
        Mathf.RoundToInt(Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude * 1000);

    private static Vector3 At(PlayerController p) => p.CharacterController.transform.position;

    private static bool AltarUnspent(Pentagram altar)
    {
        if (!altar || !altar.IsSpawned || altar.UsesLeftVar.Value != 3)
            return false;
        var lamps = altar.GetComponentsInChildren<WaxineInteractable>();
        return lamps.Length == 5 && lamps.All(w => w && w.IsSpawned && !w.IsOnVar.Value && w.pentagram == altar);
    }

    // Use the owner's native movement axis after every endpoint has measured the same resting body.
    private static IEnumerable<Func<bool>> Walk(PlayerController body, string key)
    {
        yield return SeatGate(key + "-rest");
        var start = At(body);
        yield return SeatGate(key + "-walk");
        if (body.IsOwner)
        {
            Require(key + " has native owner controls", Controlled(body) && body.CanControlCharacter());
            Move = Vector2.up;
            yield return Until(key + " moved under owner input", () => DistanceMm(start, At(body)) >= 180, 3);
            Move = Vector2.zero;
        }
        yield return SeatGate(key + "-stop");
        yield return Until(key + " movement replicated", () => DistanceMm(start, At(body)) >= 80, 4);
        yield return Delay(.35f);
        Require(key + " retains native ownership", Controlled(body) && DistanceMm(start, At(body)) >= 80);
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        var original = _shell;
        _partnerOwner = original.OwnerClientId;
        _oldId = original.NetworkObjectId;
        bool owner = original.IsOwner;
        var altar = Object.FindObjectsByType<Pentagram>(FindObjectsSortMode.None).Single(a => a.IsSpawned);
        var altarId = altar.NetworkObjectId;
        int stars = Game.RestaurantRatingVar.Value;
        bool NoGhost() => !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned);
        bool SameTeam() => CleanRound && Controlled(_chef) && Controlled(_actor) &&
            LiveRat(_actor, _actor.OwnerClientId) && !_actor.HeldObject && !_chef.IsHoldingItem;
        Require("two live rats, no ghost, full altar and no previous draw", SameTeam() && Controlled(original) &&
            NoGhost() && NoCard() && AltarUnspent(altar) && stars > 0 && stars == Game.GoalCountVar.Value &&
            _seen == 0 && _wire == 0 &&
            Game.RatControllers.Count(r => r && r.IsSpawned) == 2);
        Log($"angelStart r={_seatRound} altar={altarId} uses={altar.UsesLeftVar.Value} stars={stars} clean=True");

        if (Pilot)
            _actor.TeleportTo(Floor(Lane + Vector3.back * .85f), Quaternion.LookRotation(Vector3.back));
        if (owner)
            original.TeleportTo(Floor(Lane + Vector3.right * 1.65f), Quaternion.identity);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return SeatGate("placed", $"{altarId}|{stars}");
        Require("same altar and initial rating", Roles.All(r => SeatData(r, "placed") == $"{altarId}|{stars}"));
        yield return Delay(.65f);

        var landing = Vector3.zero;
        string ghostId = "-";
        if (Second)
        {
            if (owner)
                original.KillMeServerRpc();
            GhostController Soul() => Game.GetControlledPlayerControllerForClient(_partnerOwner) as GhostController;
            yield return Until("native death parks the mouse and gives its owner a free ghost", () =>
                Parked(original) && Controlled(Soul()) && (!owner || Fresh && Job == "Ghost" &&
                    Id("Actor") == Soul().NetworkObjectId && Soul().CanControlCharacter()), 10);
            var ghost = Soul();
            _ghostId = ghost.NetworkObjectId;
            ghostId = _ghostId.ToString(CultureInfo.InvariantCulture);
            yield return SeatGate("ghost", ghostId);
            Require("same non-projection ghost on every endpoint", SameTeam() && !ghost.HeldObject &&
                ghost.OwnerClientId == _partnerOwner && Roles.All(r => SeatData(r, "ghost") == ghostId));
            if (owner)
                ghost.TeleportTo(Floor(Lane, .14f), Quaternion.identity);
            yield return Until("ghost at separate clear floor", () => DistanceMm(At(ghost), Lane) < 120, 5);
            yield return Delay(.45f);
            var start = At(ghost);
            foreach (var wait in Walk(ghost, "ghost"))
                yield return wait;
            landing = At(ghost);
            int split = DistanceMm(landing, At(original)), gap = DistanceMm(landing, altar.transform.position);
            int moved = DistanceMm(landing, start);
            Require("controlled ghost moved away from corpse and altar", SameTeam() && Controlled(ghost) &&
                Parked(original) && split >= 1000 && gap >= 1000 && moved >= 80 && !ghost.HeldObject);
            Log($"angelGhost r=2 old={_oldId} ghost={ghostId} owner={_partnerOwner} parked={original.ControllingClientIdVar.Value} " +
                $"splitMm={split} altarMm={gap} movedMm={moved} control=True");
        }

        if (!Second)
            yield return Until("room to measure the real Sun effect", () => _actor.HungerAmountVar.Value < .985f, 15);

        // The death, if any, is already scored. Compare across the real draw, not across the death.
        yield return Until("three original score rows", () => Game.ScoreDatas.Count == 3, 4);
        string scores = Scores();
        if (Pilot)
        {
            var aimed = AccessTools.Method(Advanced("Tarot"), "Aim").Invoke(null, new object[] { _actor }) as RatController;
            Require("living Tarot reader aims at self with empty hands", aimed && aimed == _actor && Job == "Tarot" &&
                !_actor.HeldObject && !_actor.GetCurrentInteractable() && _actor.CanControlCharacter());
            Log($"angelAim r={_seatRound} actor={_actor.NetworkObjectId} target={aimed.NetworkObjectId} empty=True");
        }
        _watch = true;
        yield return SeatGate("draw", scores);
        Require("same pre-draw original scores on all peers", Roles.All(r => SeatData(r, "draw") == scores));
        if (Pilot)
            Taunt();

        RatController Current() => Game.GetControlledPlayerControllerForClient(_partnerOwner) as RatController;
        bool Result() => (Cook || _seen == 1) && (!Host || _draws == 1) &&
            (!Pilot || _taunts == 1 && (float)Read(State, "Wait") > 0);
        yield return Until("settled draw and restored living controller", () => Result() && SameTeam() &&
            LiveRat(Current(), _partnerOwner) && Controlled(Current()) && NoGhost() &&
            (!owner || Job == "None" && Id("Actor") == Current().NetworkObjectId && Current().CanControlCharacter()) &&
            (!Second || Parked(original) && Current() != original && !Net.SpawnManager.SpawnedObjects.ContainsKey(_ghostId)), 8);
        _shell = Current();
        int error = Second ? DistanceMm(landing, At(_shell)) : 0;
        int live = Game.RatControllers.Count(r => LiveRat(r, _partnerOwner));
        bool gone = NoGhost() && (!Second || !Net.SpawnManager.SpawnedObjects.ContainsKey(_ghostId));
        Require("only one living teammate at the ghost, original corpse retained", SameTeam() && gone &&
            (Second ? Parked(original) && _shell.NetworkObjectId != _oldId && _shell.NetworkObjectId != _ghostId :
                _shell == original && !Parked(original)) && live == 1 && error <= 300 && !_shell.IsInCage() &&
            !_shell.IsStunnedOrDead() && !_shell.IsHeldByChef && (byte)Read(State, "CageMultiplier") == 0);
        Log($"angelLife r={_seatRound} owner={_partnerOwner} old={_oldId} ghost={ghostId} body={_shell.NetworkObjectId} " +
            $"actor={_shell.ControllingClientIdVar.Value} live={live} corpse={Parked(original)} gone={gone} errorMm={error}");

        // NGO object ID zero is legal. Only the outcome defines whether Partner names a revived rat.
        ulong partner = Second ? _shell.NetworkObjectId : 0;
        Require("the sent and received Angel partner matches the living body",
            (!Host || _sent != null && (ulong)Read(_sent, "Partner") == partner) &&
            (Cook || _received != null && (ulong)Read(_received, "Partner") == partner));
        if (!Cook)
            yield return Until("named Angel card on current rat", () => NamedCard(partner), 5);
        int seen = Cook ? 0 : 1;
        Require("one private delivery per mouse and no chef view", SameTeam() && _seen == seen &&
            _wire == (Host ? 0 : seen) && !_flashed &&
            (Cook ? NoCard() && _face == 0 && _received == null && _until == 0 :
                _received != null && _view == "rat" && _face == ExpectedCard));
        int card = _received == null ? 0 : Convert.ToByte(Read(_received, "Card"));
        int reveal = _received == null ? 0 : Convert.ToByte(Read(_received, "Reveal"));
        Log($"angelCard r={_seatRound} actor={Game.GetControlledPlayerController().NetworkObjectId} seen={_seen} wire={_wire} " +
            $"card={card} reveal={reveal} until={_until.ToString("R", CultureInfo.InvariantCulture)} face={_face} flashed={_flashed} view={_view} " +
            $"partner={(_received == null ? 0UL : (ulong)Read(_received, "Partner"))}");
        yield return SeatGate("card");
        yield return Until("original card and names expired", () => ServerNow >= _until && NoCard(), 6);
        _watch = false;
        yield return SeatGate("hidden");

        var from = At(_shell);
        foreach (var wait in Walk(_shell, "mouse"))
            yield return wait;
        int movedMm = DistanceMm(from, At(_shell));
        Require("teammate moves after draw and ScoreData still belongs to original players", SameTeam() &&
            Controlled(_shell) && movedMm >= 80 && _shell.IsOwner == owner && _shell.OwnerClientId == _partnerOwner &&
            Game.GetControlledPlayerController().NetworkObjectId == Id("Actor") &&
            Job == (Cook ? "Chef" : Pilot ? "Tarot" : "None") && !Paired && NoGhost() && (!Second || Parked(original)));
        Log($"angelMove r={_seatRound} body={_shell.NetworkObjectId} owner={_partnerOwner} movedMm={movedMm} input={owner}");
        Require("angel score and altar unchanged", scores == Scores() && altar.NetworkObjectId == altarId &&
            AltarUnspent(altar) && Game.RestaurantRatingVar.Value == stars && NoCard() &&
            _taunts == (Pilot ? 1 : 0) && _shifts == 0 && _requests == (Host && !Pilot ? 1 : 0) &&
            (Host ? _frames == 0 && _draws == 1 && _sentMask == 3 && _revives == (Second ? 1 : 0) :
                _frames > 0 && _draws == 0 && _sentMask == 0 && _revives == 0));
        _finished = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
        Log($"angelEnd r={_seatRound} epoch={_epoch} frames={_frames} taunts={_taunts} requests={_requests} " +
            $"altar={altarId} uses={altar.UsesLeftVar.Value} stars={stars} scores=True clear=True");
    }

    private static void VerifyTeardown()
    {
        Require("angel state retired in lobby", !_badPacket && !_drawing && !_watch && _savedRandom == null &&
            _rpcDepth == 0 && NoCard() && !(bool)Read(Advanced("Projection"), "Active") &&
            !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned) &&
            Game.RatControllers.All(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead));
    }
}
