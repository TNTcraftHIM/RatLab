using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Duel";
    private const string Tag = "duel", PilotJob = "Scout", ChefJob = "Gunslinger";
    private static string Mode => _seatRound <= 2 ? "hit" : _seatRound == 3 ? "empty" : "timeout";
    private static bool Flash => _seatRound % 2 == 1;
    private static RatController _target, _witness;
    private static GunInteractable _gun;
    private static Type _view;
    private static int _sounds, _warnings, _packets, _initialAmmo, _shots, _frozen;
    private static int _departed, _returned;
    private static int _sightReports, _sightRelays, _readyRequests;
    private static (uint Epoch, ulong Chef, ulong Cook, ulong Scout, ulong Reader, ulong Other) _seats;
    private static readonly List<(Packet Packet, ulong Sender)> EarlySight = new();
    private static ulong _warned;
    private static bool _watch, _warning, _red, _refire, _unblocked;
    private static double _at, _due, _lockedAt, _pull, _entered, _deadlineAt, _last, _hit, _until, _left;
    private static float _drift;
    private static Vector3 _heldAt, _home;
    private static object View => Read(_view, "State");
    private static string PhaseOf(object view) => Read(view, "Phase").ToString();
    private static long Ms(double seconds) => (long)Math.Round(seconds * 1000);
    private static bool InRoom(Vector3 p) => Mathf.Abs(p.x - 96) < 4 && Mathf.Abs(p.z - 112) < 5;
    private static PlayerController Me => Game.GetControlledPlayerController();
    private static bool Participant => Role != "two";
    internal static Vector2 Move => _watch && Participant && _hit > 0 && _left == 0 ? Vector2.right : Vector2.zero;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        _view = Advanced("DuelView");
        var warning = Advanced("DuelWarningFlash");
        HarmonyMethod Hook(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(Advanced("DuelWarning"), "Receive"),
            prefix: Hook(nameof(ReceiveWarning)), postfix: Hook(nameof(CheckedWarning)));
        harmony.Patch(AccessTools.Method(warning, "Play"), prefix: Hook(nameof(BeforeWarning)), postfix: Hook(nameof(AfterWarning)));
        harmony.Patch(AccessTools.Method(warning, "OnPopulateMesh", new[] { typeof(VertexHelper) }), postfix: Hook(nameof(WarningGraphic)));
        harmony.Patch(AccessTools.Method(typeof(FMOD.Studio.EventInstance), "start"), postfix: Hook(nameof(StartedSound)));
        harmony.Patch(AccessTools.Method(_view, "Receive"), postfix: Hook(nameof(ObservedView)));
        harmony.Patch(AccessTools.Method(_view, "Leave"), postfix: Hook(nameof(ObservedReturn)));
        if (Host)
        {
            harmony.Patch(AccessTools.Method(Advanced("Duel"), "Begin"), postfix: Hook(nameof(ObservedLock)));
            harmony.Patch(AccessTools.Method(Advanced("Duel"), "Fire"), postfix: Hook(nameof(ObservedShot)));
        }
    }

    private static void ResetMeasurements()
    {
        // The duel preset leaves Gunslinger.Shots at its registered default.
        _initialAmmo = (int)RoleBook.Number(ChefJob, "shots").DefaultValue;
        _watch = _warning = _red = _refire = _unblocked = false;
        _sounds = _warnings = _packets = _shots = _frozen = 0;
        _departed = _returned = 0;
        _sightReports = _sightRelays = _readyRequests = 0;
        _seats = default;
        EarlySight.Clear();
        _warned = 0;
        _drift = 0;
        _at = _due = _lockedAt = _pull = _entered = _deadlineAt = _last = _hit = _until = _left = 0;
    }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        bool wasBad = _badPacket;
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet, (ChefJob, "shots", "DuelShots", _initialAmmo), (ChefJob, "time", "DuelSeconds", 10));
                break;
            case "State":
                _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Name("Phase") is not ("Match" or "Off");
                _frames++;
                break;
            case "Choice":
                // A remote chef announces control even if the preset offers no alternate style.
                // This can arrive before ReadSeats has copied the live session epoch into _epoch.
                _readyRequests++;
                bool ready = Host && _seatRound is 2 or 4 && sender != Net.LocalClientId &&
                    sender == Game.ChefClientIdVar.Value && packet.Epoch == Epoch &&
                    packet.Bytes == 6 && packet.Choice == 4 && _readyRequests == 1;
                Log($"chef ready r={_seatRound} epoch={packet.Epoch}/{Epoch} sender={sender} action={packet.Choice} valid={ready}");
                _badPacket |= !ready;
                break;
            case "Effect":
                _badPacket |= Host || sender != NetworkManager.ServerClientId;
                if (packet.Name("Kind") == "DuelWarning")
                {
                    _packets++;
                    double due = packet.Get<double>("Start");
                    Log($"warning packet r={_seatRound} epoch={packet.Epoch} actor={packet.Get<ulong>("Actor")} now={Ms(ServerNow)} due={Ms(due)} left={Ms(due - ServerNow)}");
                    _badPacket |= !_watch || !_target || !_target.IsOwner || packet.Bytes != 41 ||
                        packet.Get<ulong>("Actor") != _target.NetworkObjectId || due <= ServerNow;
                }
                break;
            case "Away":
                // Occupy and Release are broadcast to both guests for each participant.
                // This is separate from the Effect unicast to the targeted mouse.
                int seat = _chef && packet.AwayBody == _chef.NetworkObjectId ? 1 :
                    _target && packet.AwayBody == _target.NetworkObjectId ? 2 : 0;
                _badPacket |= Host || !_watch || sender != NetworkManager.ServerClientId || seat == 0 ||
                    (_returned & seat) != 0 || packet.AwayFlag == ((_departed & seat) != 0);
                if (packet.AwayFlag)
                    _departed |= seat;
                else
                    _returned |= seat;
                break;
            case "Press":
                _badPacket |= !Host || sender != Game.ChefClientIdVar.Value || packet.Role != ChefJob;
                _requests++;
                break;
            case "Send":
                _badPacket |= !Host || sender != Game.ChefClientIdVar.Value || packet.Role != ChefJob || packet.Code != 1;
                break;
            case "Sight":
                if (_seats.Epoch == 0)
                    EarlySight.Add((packet, sender));
                else
                    CheckSight(packet, sender);
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
        if (!wasBad && _badPacket && packet != null)
            Log($"packet rejected kind={packet.Kind} sender={sender} epoch={packet.Epoch}/{_epoch} role={packet.Role} bytes={packet.Bytes} watching={_watch} away={_departed}/{_returned}");
    }

    // The chef reports either mouse to the host. The host forwards only to the corresponding
    // Scout. Keep the verified round IDs through lobby return, when live bodies can be gone.
    private static void CheckSight(Packet packet, ulong sender)
    {
        ulong chef = packet.Get<ulong>("Chef"), rat = packet.Get<ulong>("Rat");
        bool valid = packet.Epoch == _seats.Epoch && chef == _seats.Chef && sender != Net.LocalClientId &&
            packet.Get<byte>("Seen") <= 1 && packet.Get<double>("SampledAt") is >= 0 and < double.PositiveInfinity;
        int count;
        if (Host)
        {
            valid &= sender == _seats.Cook && (rat == _seats.Scout || rat == _seats.Other);
            count = ++_sightReports;
        }
        else
        {
            valid &= sender == NetworkManager.ServerClientId && Net.LocalClientId == _seats.Reader && rat == _seats.Scout;
            count = ++_sightRelays;
        }
        if (count == 1 || !valid)
            Log($"sight route={(Host ? "report" : "relay")} epoch={packet.Epoch} sender={sender} chef={chef} rat={rat} scout={_seats.Scout}/{_seats.Reader} valid={valid}");
        _badPacket |= !valid;
    }

    private static void ReceiveWarning(ulong actor, double until)
    {
        var local = Me;
        double now = ServerNow;
        Log($"warning receive r={_seatRound} epoch={Epoch} actor={actor} now={Ms(now)} due={Ms(until)} left={Ms(until - now)} " +
            $"localMs={Ms(Net.LocalTime.Time)} frameMs={Ms(Time.unscaledDeltaTime)} " +
            $"roles={Read(_session, "Roles")} test={Game.InTestModeVar.Value} local={(local ? local.NetworkObjectId.ToString() : "-")} " +
            $"owner={local && local.IsOwner} fresh={Fresh} frame={Id("Actor")} job={Job} phase={PhaseOf(View)}");
    }

    private static void CheckedWarning() =>
        Log($"warning received r={_seatRound} plays={_warnings} sounds={_sounds} now={Ms(ServerNow)}");

    private static void BeforeWarning(RatController rat, double until, bool flash)
    {
        _warning = true;
        _warnings++;
        _warned = rat.NetworkObjectId;
        _at = ServerNow;
        _due = until;
        Log($"warning play r={_seatRound} actor={_warned} now={Ms(_at)} due={Ms(until)} flash={flash}");
        _badPacket |= !_watch || rat != _target || !rat.IsOwner || flash != Flash;
    }
    private static void AfterWarning() => _warning = false;

    // The fixture is muted. Observe the successful start of the actual FMOD event inside Play.
    private static void StartedSound(FMOD.Studio.EventInstance __instance, FMOD.RESULT __result)
    {
        if (!_warning)
            return;
        if (__result == FMOD.RESULT.OK && __instance.getDescription(out var sound) == FMOD.RESULT.OK &&
            sound.getPath(out var path) == FMOD.RESULT.OK && path == "event:/Interactions/CableZap/Success")
            _sounds++;
        else
            _badPacket = true;
    }

    private static void WarningGraphic(Graphic __instance, VertexHelper mesh)
    {
        if (!_watch)
            return;
        var vertex = default(UIVertex);
        int corners = 0;
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            if (vertex.color.r > 220 && vertex.color.g < 70 && vertex.color.b < 70 && vertex.color.a > 200)
                corners++;
        }
        _red |= corners >= 4 && __instance.isActiveAndEnabled && !__instance.raycastTarget &&
            __instance.canvasRenderer.GetAlpha() > 0;
    }

    private static void ObservedLock(bool __result)
    {
        if (!_watch || !__result)
            return;
        _lockedAt = ServerNow;
        _pull = (double)Read(Advanced("Duel"), "_pullAt");
    }

    private static void ObservedShot(bool __result)
    {
        if (_watch && __result)
        {
            _last = ServerNow;
            _shots++;
        }
    }

    private static void ObservedView()
    {
        if (!_watch)
            return;
        var state = View;
        if (PhaseOf(state) == "Active" && _entered == 0)
        {
            _entered = ServerNow;
            _deadlineAt = (double)Read(state, "Until");
        }
        if (PhaseOf(state) == "Hit" && _hit == 0)
        {
            _hit = ServerNow;
            _until = (double)Read(state, "Until");
            _heldAt = Me.CharacterController.transform.position;
        }
    }

    private static void ObservedReturn()
    {
        if (_watch && _entered > 0 && _left == 0)
            _left = ServerNow;
    }

    private static void Click(string action)
    {
        InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(MouseButton.Left));
        _release = Time.frameCount + 1;
        Log($"duelInput r={_seatRound} action={action} frame={_release}");
    }
    private static int _release = -1;

    private static void TickScenario()
    {
        if (_release == Time.frameCount)
        {
            if (!Mouse.current.leftButton.wasPressedThisFrame)
                Log($"missed left click frame={Time.frameCount} phase={PhaseOf(View)}");
            _badPacket |= !Mouse.current.leftButton.wasPressedThisFrame;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState());
            _release = -1;
        }
        if (!_watch || _hit == 0 || _left != 0 || PhaseOf(View) != "Hit")
            return;
        _frozen++;
        if (!Participant)
            return;
        var position = Me.CharacterController.transform.position;
        _drift = Mathf.Max(_drift, Vector3.Distance(_heldAt, position));
        _unblocked |= Me.CanControlCharacter() || !InRoom(position) || (byte)Read(View, "Ammo") != _initialAmmo - 1;
        if (Cook && !_refire && _release == -1 && !Mouse.current.leftButton.isPressed)
        {
            Click("refire");
            _refire = true;
        }
    }

    private static void FlashSetting(bool value)
    {
        var settings = SharedGameSettings.Current;
        var field = AccessTools.Field(settings.GetType(), "ThunderEnabled");
        if (field != null)
            field.SetValue(settings, value);
        else
            AccessTools.Property(settings.GetType(), "ThunderEnabled").SetValue(settings, value);
        Require("temporary flash preference", SharedGameSettings.Current.ThunderEnabled == value);
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        _seats = (_epoch, _chef.NetworkObjectId, _chef.OwnerClientId, _actor.NetworkObjectId, _actor.OwnerClientId, _shell.NetworkObjectId);
        foreach (var (packet, sender) in EarlySight)
            CheckSight(packet, sender);
        EarlySight.Clear();
        ulong bench = ulong.Parse(SeatData("two", "seat").Split('|')[0], CultureInfo.InvariantCulture);
        _witness = _actor.OwnerClientId == bench ? _actor : _shell;
        _target = _witness == _actor ? _shell : _actor;
        Require("independent third seat and updated wire", _witness.OwnerClientId == bench &&
            _target.IsOwner == (Participant && !Cook) && Code("DuelPhase", "Hit") == 5 &&
            Code("EffectKind", "DuelWarning") == 31);
        var original = SharedGameSettings.Current.ThunderEnabled;
        var keyboard = Cook && Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Cook && Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        try
        {
            FlashSetting(Flash);
            if (Cook)
            {
                input.SchemeOverride = ControlScheme.KeyboardMouse;
                if (keyboard != null || mouse != null)
                {
                    actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                    actions.Enable();
                }
            }
            foreach (var wait in Trial())
                yield return wait;
        }
        finally
        {
            _watch = false;
            if (Cook)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState());
                input.SchemeOverride = scheme;
                actions.devices = devices;
                foreach (var action in disabled)
                    action.Disable();
                if (mouse != null)
                    InputSystem.RemoveDevice(mouse);
                if (keyboard != null)
                    InputSystem.RemoveDevice(keyboard);
            }
            FlashSetting(original);
        }
    }

    private static Collider GunTarget() => _target.GetComponentsInChildren<Collider>()
        .First(c => c.enabled && c.CompareTag("GunHitbox"));

    private static Func<bool> Sight(bool miss)
    {
        int stable = 0;
        return Until("real camera and gun sight", () =>
        {
            var eye = _chef.CameraPositionTransform;
            var point = miss ? eye.position + Vector3.forward * 2 + Vector3.up : GunTarget().bounds.center;
            AimChef(point);
            var camera = GameCamera.instance.Cam;
            var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
            var first = Physics.RaycastAll(ray, 100, _gun.ShootMask, QueryTriggerInteraction.Collide)
                .Where(h => !h.collider.GetComponentInParent<ChefController>() &&
                    (!h.collider.GetComponentInParent<RatController>() || h.collider.CompareTag("GunHitbox")))
                .OrderBy(h => h.distance).FirstOrDefault().collider;
            bool aimed = first && Vector3.Angle(ray.direction, point - camera.transform.position) < 2 &&
                (miss ? !first.GetComponentInParent<RatController>() :
                    first.CompareTag("GunHitbox") && first.GetComponentInParent<RatController>() == _target);
            stable = aimed ? stable + 1 : 0;
            if (stable == 0 && Time.frameCount % 18 == 0)
                Log($"aim miss={miss} eye={eye.position:F3} aim={ray.direction:F3} target={point:F3} first={first?.name}");
            return stable >= 6;
        }, 5);
    }

    private static IEnumerable<Func<bool>> Trial()
    {
        yield return Until("original restaurant weapon", () => _chef.HeldObject && CanHold(_chef, _chef.HeldObject) &&
            _chef.HeldObject.TryGetComponent(out _gun) && _gun.IsSpawned);
        int liveAmmo = _gun.BulletCountVar.Value;
        // Use the measured open office lane. Only owners stage their initial positions.
        var lane = new Vector3(-10.887f, 0, -3.924f);
        if (Cook)
        {
            var at = ChefFloor(lane + Vector3.right * 1.65f);
            var facing = Quaternion.LookRotation(Vector3.left);
            _chef.TeleportTo(at, facing);
            _chef.Visuals.SetPositionAndRotation(at, facing);
        }
        else if (_target.IsOwner)
            _target.TeleportTo(Floor(lane, .125f), Quaternion.identity);
        else
            _witness.TeleportTo(Floor(new Vector3(-9, 0, -5.55f), .125f), Quaternion.identity);
        yield return Delay(.75f);
        if (Cook)
            yield return Sight(false);
        _home = Me.CharacterController.transform.position;
        _watch = true;
        string ready = $"duelReady r={_seatRound} mode={Mode} target={_target.NetworkObjectId}/{_target.OwnerClientId} " +
            $"witness={_witness.NetworkObjectId}/{_witness.OwnerClientId} gun={_gun.NetworkObjectId} flash={SharedGameSettings.Current.ThunderEnabled}";
        Log(ready);
        yield return SeatGate("ready", ready);
        Require("same gun, target, spectator and flash preference", Roles.All(r => SeatData(r, "ready") == ready));
        if (Cook)
        {
            _shift = Time.frameCount + 1;
            Log($"duelInput r={_seatRound} action=challenge frame={_shift}");
        }

        yield return Until("personal Active frame and local stage", () => _entered > 0 && PhaseOf(View) == "Active" &&
            GameObject.Find("RatLab · Duel") && InRoom(Me.CharacterController.transform.position) == Participant, 6);
        yield return Delay(.12f);
        Log($"duelWarning r={_seatRound} packets={_packets} sounds={_sounds} red={_red} actor={_warned} at={Ms(_at)} due={Ms(_due)}");
        bool target = _target.IsOwner;
        Require("duel warning reached only the target", _warnings == (target ? 1 : 0) && _sounds == _warnings &&
            _packets == (target && !Host ? 1 : 0) && _red == (target && Flash) &&
            (!target || _warned == _target.NetworkObjectId && _at < _due && _due - _at <= .35) &&
            (!Host || _lockedAt > 0 && Math.Abs(_pull - _lockedAt - .25) < .001));
        var state = View;
        int ammo = (byte)Read(state, "Ammo");
        Log($"duelStage r={_seatRound} lock={Ms(_lockedAt)} pull={Ms(_pull)} entered={Ms(_entered)} deadline={Ms(_deadlineAt)} ammo={ammo}");
        Require("active personal view identifies both players and gun", ammo == _initialAmmo &&
            (ulong)Read(state, "Chef") == _chef.NetworkObjectId && (ulong)Read(state, "Rat") == _target.NetworkObjectId &&
            (ulong)Read(state, "Gun") == _gun.NetworkObjectId && Math.Abs(_deadlineAt - _entered - 10) <= .16);
        yield return SeatGate("stage");

        // The regular mouse spawn is behind a barrel. Stage a clear shot down the middle aisle,
        // then leave both bodies untouched through the hit, pause and ordinary return.
        bool win = Mode == "hit";
        if (win && target)
            _target.TeleportTo(new Vector3(96, 1.125f, 111.60f), Quaternion.identity);
        yield return Delay(.70f);
        if (Cook && Mode != "timeout")
            yield return Sight(!win);
        yield return SeatGate("fire");
        int expectedShots = win ? 1 : Mode == "empty" ? ammo : 0;
        if (Cook)
        {
            for (int shot = 1; shot <= expectedShots; shot++)
            {
                yield return Until("live gun accepts a left click", () => _chef.CanControlCharacter() &&
                    _chef.PossibleInteractables.Contains(_gun) && _gun.CanBeInteractedBy(_chef) &&
                    !Mouse.current.leftButton.isPressed, 3);
                Click(win ? "hit" : "miss");
                if (shot < expectedShots)
                    yield return Until("replicated shot spent", () => PhaseOf(View) == "Active" &&
                        (byte)Read(View, "Ammo") == ammo - shot, 3);
            }
        }

        string result = win ? "Won" : "Lost";
        yield return Until("result and return", () => _left > 0 && PhaseOf(View) == result, 14);
        float home = Participant ? Vector3.Distance(_home, Me.CharacterController.transform.position) : 0;
        int remaining = (byte)Read(View, "Ammo");
        Log($"duelEnd r={_seatRound} phase={PhaseOf(View)} shots={_shots} last={Ms(_last)} hit={Ms(_hit)} until={Ms(_until)} " +
            $"left={Ms(_left)} frozen={_frozen} drift={Ms(_drift)} refire={_refire} home={Ms(home)} ammo={remaining}");
        if (win)
            Require("duel held the result and blocked movement and firing", _hit > 0 && _frozen >= 2 && !_unblocked &&
                _drift <= .04f && _refire == Cook && Math.Abs(_left - _until) <= .16 && _left - _hit >= .10 &&
                (!Host || Math.Abs(_until - _last - .30) <= .002));
        else
            Require("loss returned without the hit pause", _hit == 0 &&
                (Mode == "empty" ? !Host || Math.Abs(_left - _last) <= .2 : Math.Abs(_left - _deadlineAt) <= .18));
        yield return Until("real weapon and both bodies back in the restaurant", () =>
            !InRoom(_chef.CharacterController.transform.position) && !InRoom(_target.CharacterController.transform.position) &&
            !InRoom(_witness.CharacterController.transform.position) && !GameObject.Find("RatLab · Duel") &&
            (win ? CanHold(_chef, _gun.GetComponent<PickUpInteractable>()) : !_chef.HeldObject) &&
            _gun.BulletCountVar.Value == liveAmmo + (win ? 2 : 0), 5);
        bool packets = !_badPacket && (Host || _frames > 0);
        bool bodies = _departed == (Host ? 0 : 3) && _returned == _departed;
        bool inputs = _shifts == (Cook ? 1 : 0) && _requests == (Host && !Cook ? 1 : 0) && _taunts == 0;
        bool fire = _shots == (Host ? expectedShots : 0) && remaining == ammo - expectedShots;
        bool safe = home < .18f && !_target.IsStunnedOrDead() && !_witness.IsStunnedOrDead();
        bool cleared = !GameObject.Find("RatLab Duel Warning");
        Log($"return checks packets={packets} bad={_badPacket} frames={_frames} sightReports={_sightReports} sightRelays={_sightRelays} " +
            $"bodies={bodies} away={_departed}/{_returned} inputs={inputs} shifts={_shifts} requests={_requests} taunts={_taunts} " +
            $"fire={fire} shots={_shots} remaining={remaining} safe={safe} home={Ms(home)} targetStunned={_target.IsStunnedOrDead()} " +
            $"witnessStunned={_witness.IsStunnedOrDead()} warningCleared={cleared}");
        Require("duel returned both bodies without an extra shot", packets && bodies && inputs && fire && safe && cleared);
    }

    private static void VerifyTeardown()
    {
        Require("duel state retired in lobby", !_watch && !_badPacket && PhaseOf(View) == "None" &&
            !GameObject.Find("RatLab · Duel") && !GameObject.Find("RatLab Duel Warning"));
        _target = _witness = null;
        _gun = null;
    }
}
