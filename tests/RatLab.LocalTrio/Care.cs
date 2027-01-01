using System;
using System.Collections.Generic;
using System.Linq;
using FMODUnity;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Care";
    private const string Tag = "care", PilotJob = "Tarot", ChefJob = "Listen";
    internal static Vector2 Move => Vector2.zero;
    private static readonly Vector3 Lane = new(-10.887f, 0, -3.924f);
    private static int _alerts, _slips, _pulses, _starts, _stops, _untrap, _treat, _cries, _squeaks;
    private static double _injury;
    private static bool _listening, _sawAlert;
    [ThreadStatic] private static RatController _timingRat;
    private static int _leadMs, _warnings, _warningFrame;
    private static string _warningStage;
    private static bool Live => Fresh && Epoch == _epoch && !_badPacket && Game.CurrentGameState.Value == GameState.InGame;
    private static bool MovingOn(RatController rat) => rat.IsSpawned && !rat.IsHeldByChef && !rat.IsStunnedOrDead() &&
        !rat.IsInCage() && rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
        Game.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat && (!rat.IsOwner || rat.CanControlCharacter());

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        if (RescueTiming)
            harmony.Patch(AccessTools.Method(Advanced("CageCheck"), "Tick"),
                postfix: new HarmonyMethod(typeof(TrioProbe), nameof(SampleRescue)));
        harmony.Patch(AccessTools.Method(typeof(GameManager), "TryAlertBot"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(AlertAt)));
        harmony.Patch(AccessTools.Method(Advanced("TrapView"), "Cry"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(HearCry)));
        // A real cage alert also uses AlertSound. Count only the FMOD call made
        // synchronously inside the local player's TimingCheck.Step.
        harmony.Patch(AccessTools.Method(typeof(RuntimeManager), nameof(RuntimeManager.PlayOneShot),
            new[] { typeof(EventReference), typeof(Vector3) }),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(HearWarning)));
        harmony.Patch(AccessTools.Method(Advanced("TimingCheck"), "Step"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(BeginTiming)),
            finalizer: new HarmonyMethod(typeof(TrioProbe), nameof(EndTiming)));
    }

    private static void BeginTiming(RatController rat, float elapsedSeconds, float durationSeconds)
    {
        _timingRat = rat;
        _leadMs = Mathf.RoundToInt(durationSeconds * .4f * 1000) - Mathf.RoundToInt(elapsedSeconds * 1000);
    }

    private static void EndTiming() => _timingRat = null;

    private static void HearWarning(EventReference eventReference, Vector3 position)
    {
        var rat = _timingRat;
        if (!rat || !Canvas || Canvas.CurrentScreen is not GameScreen screen ||
            screen.AlertSound.IsNull || eventReference.Guid != screen.AlertSound.Guid)
            return;
        var camera = GameCamera.instance;
        bool atCamera = camera && position.Equals(camera.transform.position);
        var action = rat.GetCurrentInteractable();
        string stage = action is CageDoorInteractable ? "cage" : action is RatReviveInteractable && Caught ? "untrap" :
            Bandaging && rat == _actor ? "self" : "unexpected";
        _warnings++;
        _warningFrame = Time.frameCount;
        _warningStage = stage;
        _badPacket |= !rat.IsControlled || !rat.IsOwner || !atCamera || _leadMs is <= 0 or > 350 ||
            (stage == "self" ? !Pilot || _warnings != 1 : !Partner || rat != _shell ||
                stage != (_warnings == 1 ? "cage" : "untrap")) || CueText("Prompt/Keycap/Key").Length != 0;
        Log($"careTone stage={stage} actor={rat.NetworkObjectId} lead={_leadMs} event=AlertSound atCamera={atCamera}");
    }

    private static void ResetMeasurements()
    {
        _alerts = _slips = _pulses = _starts = _stops = _untrap = _treat = _cries = _squeaks = 0;
        _chefReady = false;
        _retired = null;
        _warnings = _warningFrame = 0;
        _warningStage = null;
        _injury = -1;
        _listening = _sawAlert = false;
    }

    private static void AlertAt(Vector3 worldPos)
    {
        if (_listening && Host && Vector3.Distance(worldPos, Game.RatCage.transform.position) < .08f)
            _alerts++;
    }

    private static void HearCry(object __instance)
    {
        if (_actor && (ulong)Read(__instance, "_actor") == _actor.NetworkObjectId &&
            (double)Read(__instance, "_start") == _injury)
            _squeaks++;
    }

    private static void TickScenario()
    {
        if (_listening && Canvas.CurrentScreen is GameScreen screen && Game.RatCage)
            _sawAlert |= screen.AlertMessageElements.Any(p => p && p.isActiveAndEnabled && string.IsNullOrEmpty(p.Id) &&
                Vector3.Distance(p.WorldPos, Game.RatCage.transform.position) < .1f);
    }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        bool fromHost = !Host && sender == NetworkManager.ServerClientId;
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State" when fromHost:
                if (packet.Name("Phase") == "Match")
                    _frames++;
                break;
            case "Numbers" when fromHost:
                ReadRoleSettings(sender, packet,
                    ("Tarot", "cooldown", "TarotCooldown", 30),
                    ("Listen", "warning", "WarningTenths", 5));
                break;
            case "Choice" when Host && _seatRound == 2 && !_chefReady &&
                sender != Net.LocalClientId && sender == Game.ChefClientIdVar.Value && packet.Epoch == Epoch && packet.Choice == 4:
                _chefReady = true;
                Log($"rescue chef ready epoch={packet.Epoch} sender={sender} choice={packet.Choice}");
                break;
            case "Sight" when Host && _seatRound == 2:
                if (_retired is { } old && Game.CurrentGameState.Value == GameState.InLobby && Epoch == 0)
                {
                    ulong rat = packet.Get<ulong>("Rat");
                    _badPacket |= packet.Epoch != _epoch || sender != old.Owner || packet.Get<ulong>("Chef") != old.Chef ||
                        (rat != old.Pilot && rat != old.Partner) || packet.Get<byte>("Seen") > 1 ||
                        packet.Get<double>("SampledAt") is not (>= 0 and < double.PositiveInfinity);
                }
                else
                    _badPacket |= !SightPacket.Matches(packet, sender, Epoch, Game);
                break;
            case "Effect" when fromHost && packet.Name("Kind") == "Trap":
                if (packet.Get<float>("Yaw") == -2)
                {
                    _badPacket |= !_actor || packet.Get<ulong>("Actor") != _actor.NetworkObjectId || packet.Get<double>("Start") != _injury;
                    _cries++;
                }
                break;
            case "Effect" when fromHost && packet.Name("Kind") == "SnarePrompt" && Pilot &&
                packet.Get<ulong>("Actor") == _actor.NetworkObjectId:
                break;
            case "Slip" when Host && _seatRound == 1 && _actor:
                var slip = packet.Slip;
                _slips++;
                _badPacket |= sender != _actor.OwnerClientId || slip.Actor != _actor.NetworkObjectId ||
                    _slips > 2 || slip.Action != (_slips == 1 ? 1 : 3);
                Log($"careWire epoch={packet.Epoch} sender={sender} actor={slip.Actor} bytes={packet.Bytes} slip={slip.Action}");
                break;
            case "Cage" when Host && _shell && _actor:
                _requests++;
                _badPacket |= sender != _shell.OwnerClientId || packet.Get<ulong>("Actor") != _shell.NetworkObjectId ||
                    packet.Get<ulong>("Door") != Game.RatCage.CageDoorInteractable.NetworkObjectId || packet.Get<byte>("Result") != 2;
                break;
            case "Care" when Host && _shell && _actor:
                byte action = packet.Get<byte>("Action");
                var op = action is 4 or 5 ? _shell : _actor;
                _badPacket |= sender != op.OwnerClientId || packet.Get<ulong>("Actor") != op.NetworkObjectId ||
                    packet.Get<ulong>("Target") != _actor.NetworkObjectId || packet.Get<double>("Start") != _injury ||
                    packet.Get<byte>("Detail") != 0;
                switch (action)
                {
                    case 1:
                        _starts++;
                        break;
                    case 2:
                        _pulses++;
                        break;
                    case 3:
                        _stops++;
                        break;
                    case 4:
                        _treat++;
                        break;
                    case 5:
                        _untrap++;
                        break;
                    default:
                        _badPacket = true;
                        break;
                }
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static void Keys(params Key[] keys) => InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
    private static string CueText(string path)
    {
        var text = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Bottle Check/" + path)?.GetComponent<TextMeshProUGUI>();
        return text && text.isActiveAndEnabled ? text.text : "";
    }

    private static Func<bool> AimUse(Interactable action, Func<Vector3> point)
    {
        var rat = (RatController)Game.GetControlledPlayerController();
        int stable = 0;
        return Until("actual rat interactable " + action.name, () =>
        {
            rat.FirstPersonCameraPosition.LookAt(point());
            stable = Offered(rat, action) ? stable + 1 : 0;
            return stable >= 2;
        }, 5);
    }

    private static IEnumerable<Func<bool>> Miss(string stage, Interactable action)
    {
        yield return Until(stage + " actual E timer and keycap", () => action.IsTimingVar.Value &&
            action.InteractingPlayer == _shell && _shell.GetCurrentInteractable() == action &&
            CueText("Prompt/Keycap/Key").Length > 0 && action.FillAmountVar.Value >= .4f);
        float before = action.FillAmountVar.Value;
        var check = Read(Advanced("TimingCheck"), "_visible");
        var key = ((KeyControl)Read(check, "_button")).keyCode;
        int elapsed = (int)Read(check, "Elapsed");
        Require("a real early prompt with E held " + stage, elapsed >= 0 && elapsed < 750 &&
            Keyboard.current.eKey.isPressed && key is not (Key.E or Key.Q) &&
            _warningFrame < Time.frameCount && _warningStage == (stage == "cage" ? "cage" : "untrap") &&
            InputController.instance.PlayerInput.actions["Interact_Use"].IsPressed());
        Keys(Key.E, key);
        yield return Until("tap " + stage, () => Keyboard.current[key].wasPressedThisFrame && Keyboard.current.eKey.isPressed, 1);
        Keys(Key.E);
        yield return Until("miss keeps " + stage + " moving", () => CueText("Result").Length > 0 &&
            action.IsTimingVar.Value && action.FillAmountVar.Value > before && Keyboard.current.eKey.isPressed, 1);
        Log($"careKey stage={stage} held=E tap={key} ms={elapsed} before={before:F4} after={action.FillAmountVar.Value:F4}");
    }

    private static int Freed()
    {
        foreach (var row in Game.ScoreDatas)
            if (!row.IsChefData && row.ClientId == _shell.OwnerClientId)
                return row.GetValue(ScoreDataField_Rat.RatsFreed);
        return 0;
    }

    private static Func<bool> AimDoor(CageDoorInteractable door)
    {
        var entry = door.GetComponent<Collider>();
        var point = entry.bounds.center;
        var normal = Vector3.ProjectOnPlane(point - Game.RatCage.transform.position, Vector3.up).normalized;
        var pos = Floor(point + normal * .24f);
        _shell.TeleportTo(pos, Quaternion.LookRotation(point - pos - Vector3.up * .085f));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        return AimUse(door, () => entry.bounds.center);
    }

    private static IEnumerable<Func<bool>> CancelSlip(TrapRatInteractable cage)
    {
        var board = cage.GetComponentInChildren<SudokuObject>();
        var cell = board.GetComponentsInChildren<SudokuNumberInteractable>()
            .Where(c => c.CanBeInteractedBy(_actor) && board.GetValue(c.GridX, c.GridY) == 0)
            .OrderBy(c => (c.transform.position - board.transform.position).sqrMagnitude).First();
        // Same in-cage position as the Sudoku lesson. Leave the original puzzle intact.
        var spot = Vector3.MoveTowards(cage.RatTargetTransform.position, board.transform.position, .16f);
        _actor.TeleportTo(spot, Quaternion.LookRotation(cell.transform.position - spot - Vector3.up * .085f));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return AimUse(cell, () => cell.transform.position);
        var use = InputController.instance.PlayerInput.actions["Interact_Use"];
        var bar = Canvas.GetScreen<GameScreen>().StatusBar;
        bool Held() => Keyboard.current.eKey.isPressed && use.IsPressed();
        int Value() => board.GetValue(cell.GridX, cell.GridY);
        Keys(Key.E);
        yield return Until("E fills the selected Sudoku cell", () => Held() && Value() == 1);
        int clearFrames = 0;
        yield return Until("look away from the puzzle with E still down", () =>
        {
            _actor.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(cage.transform.forward + Vector3.up);
            clearFrames = _actor.PossibleInteractables.Any(a => a && a.InteractionKey == InteractionKey.Use) ? 0 : clearFrames + 1;
            return clearFrames >= 2;
        });
        bool clear = Held() && !_actor.GetCurrentInteractable() && bar.transform.parent.localScale == Vector3.zero;
        Require("one digit without starting a slip", clear && Value() == 1 && _actor.IsInCage());
        Log($"careSudoku actor={_actor.NetworkObjectId} key=E cell={cell.GridX},{cell.GridY} value=0/{Value()} heldClear={clear}");
        Keys();
        yield return Until("release E before trying a slip", () => !Keyboard.current.eKey.isPressed && !use.IsPressed());

        // Cancel at half a bar so a real escape cannot take away the helper's rescue.
        Keys(Key.E);
        yield return Until("fresh E starts a partial slip", () => Held() && bar.fillAmount is >= .5f and < 1f &&
            bar.transform.parent.localScale.x > 0, 4);
        float fill = bar.fillAmount;
        Keys();
        yield return Until("release E clears the slip", () => !Keyboard.current.eKey.isPressed && !use.IsPressed() &&
            bar.fillAmount == 0 && bar.transform.parent.localScale == Vector3.zero);
        Require("cancelled slip leaves the rat inside", Live && _actor.IsInCage() && !cage.CageDoorInteractable.IsOpenVar.Value);
        Log($"careSlip actor={_actor.NetworkObjectId} key=E fill={fill:F4} released={!use.IsPressed()}");
    }

    private static IEnumerable<Func<bool>> OpenCage()
    {
        var cage = Game.RatCage;
        var door = cage.CageDoorInteractable;
        var grip = _actor.GetComponentInChildren<RatPickupInteractable>();
        if (Cook)
            _chef.TeleportTo(ChefFloor(Lane + Vector3.right), Quaternion.LookRotation(Vector3.left));
        else if (Pilot)
            _actor.TeleportTo(Floor(Lane), Quaternion.identity);
        else
            _shell.TeleportTo(Floor(Lane + Vector3.back), Quaternion.identity);
        yield return SeatGate("staged");
        yield return Delay(.45f);
        if (Cook)
            grip.StartInteract(_chef);
        yield return Until("native grip", () => _chef.HeldRat == _actor && _actor.IsHeldByChef && grip.CanDropVar.Value);
        yield return SeatGate("grip");
        if (Cook)
            cage.StartInteract(_chef);
        yield return Until("native capture", () => _actor.IsInCage() && !_actor.IsHeldByChef &&
            !_chef.HeldRat && !door.IsOpenVar.Value && !_shell.IsInCage() && Freed() == 0);
        if (Pilot)
            foreach (var wait in CancelSlip(cage))
                yield return wait;
        if (Host)
            yield return Until("one slip start and stop", () => _slips == 2 && Live);
        if (Partner)
            yield return AimDoor(door);
        _listening = true;
        yield return SeatGate("locked");
        if (Partner)
        {
            Keys(Key.E);
            foreach (var wait in Miss("cage", door))
                yield return wait;
        }
        yield return Until("one scored rescue despite the miss", () => door.IsOpenVar.Value && Freed() == 1);
        if (Partner)
            Keys();
        yield return SeatGate("open");
        _listening = false;
        Require("only the chef saw the cage alert", Live && _sawAlert == Cook &&
            _requests == (Host ? 1 : 0) && _alerts == (Host ? 1 : 0));
        Log($"careCage door={door.NetworkObjectId} helper={_shell.NetworkObjectId} reports={_requests} alert={_sawAlert} saved={Freed()}");
        if (Pilot)
            _actor.TeleportTo(Floor(Lane + Vector3.forward * 1.5f), Quaternion.identity);
        yield return Until("uncaged and controlled", () => MovingOn(_actor) && MovingOn(_shell));
        yield return SeatGate("free");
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
            if (_seatRound == 2)
            {
                foreach (var wait in TimedRescues())
                    yield return wait;
                yield break;
            }
            foreach (var wait in OpenCage())
                yield return wait;
            foreach (var wait in TreatTrap())
                yield return wait;
        }
        finally
        {
            Keys();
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
        Require("care state retired in lobby", !_badPacket && !_listening &&
            !(bool)Read(Advanced("SelfCare"), "Active") && Read(Advanced("TimingCheck"), "_visible") == null);
}
