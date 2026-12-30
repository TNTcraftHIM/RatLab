using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Query the same body on each client. Only the server owns the full treatment clock.
    private static T CareValue<T>(string member) =>
        (T)AccessTools.Method(Advanced("TrapSnare"), member).Invoke(null, new object[] { _actor });
    private static double Injury => (double)AccessTools.Method(Advanced("TrapView"), "InjuryStart")
        .Invoke(null, new object[] { _actor });
    private static float ProgressOfRat => CareValue<float>("CareProgress");
    private static bool Caught => CareValue<bool>("Caught");
    private static bool Bandaging => (bool)Read(Advanced("SelfCare"), "Active");

    private static Mousetrap StageTrap()
    {
        // Use the registered native prefab or borrow an existing untriggered trap. Let the
        // actual owner Update, pressure collider and rat stun determine the outcome.
        var prefab = Net.NetworkConfig.Prefabs.Prefabs.FirstOrDefault(p => p.Prefab && p.Prefab.GetComponent<Mousetrap>());
        var point = Floor(Lane);
        if (prefab != null)
        {
            var trap = UnityEngine.Object.Instantiate(prefab.Prefab, point, Quaternion.identity).GetComponent<Mousetrap>();
            trap.NetworkObject.Spawn(destroyWithScene: true);
            return trap;
        }
        var stock = UnityEngine.Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None)
            .First(t => t && t.IsSpawned && t.IsOwner && !t.HasTriggeredVar.Value && !t.Pickup.HeldBy);
        stock.Placeable.SetPositionAndRotationServerRpc(point, Quaternion.identity);
        return stock;
    }

    private static IEnumerable<Func<bool>> TreatTrap()
    {
        var help = _actor.GetComponentInChildren<RatReviveInteractable>();
        if (Cook)
            _chef.TeleportTo(ChefFloor(Lane + Vector3.right * 1.65f), Quaternion.LookRotation(Vector3.left));
        var trap = Host ? StageTrap() : null;
        yield return SeatGate("trap", Host ? trap.NetworkObjectId.ToString() : "-");
        ulong id = ulong.Parse(SeatData("host", "trap"));
        yield return Until("all peers see the same armed ground trap", () =>
        {
            if (!trap && Net.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj))
                trap = obj.GetComponent<Mousetrap>();
            return trap && trap.IsSpawned && !trap.Pickup.HeldBy && !trap.HasTriggeredVar.Value &&
                Vector3.Distance(trap.transform.position, Lane) < .3f;
        });
        yield return SeatGate("armed");
        yield return Delay(.5f);
        if (Pilot)
        {
            var box = trap.CheckCollider.bounds;
            var spot = box.center;
            spot.y = box.max.y + .02f + _actor.CharacterController.transform.position.y - _actor.CharacterController.bounds.min.y;
            _actor.TeleportTo(spot, Quaternion.identity);
        }
        yield return Until("the original pressure test and owned stun confirm one injury", () =>
            trap.HasTriggeredVar.Value && _actor.RatStateVar.Value == RatController.RatState.Stunned && Caught &&
            Injury >= 0 && (float)Read(State, "TrapMeters") == (Pilot ? 12f : 0f));
        _injury = Injury;
        Log($"careTrap trap={id} target={_actor.NetworkObjectId} injury={_injury:R} stunned=True caught=True");
        yield return SeatGate("caught");
        if (Partner)
        {
            var point = _actor.CharacterController.bounds.center;
            var pos = Floor(point + Vector3.forward * (_shell.MaxInteractDistance * .94f));
            _shell.TeleportTo(pos, Quaternion.LookRotation(point - pos - Vector3.up * .085f));
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            yield return AimUse(help, () => _actor.CharacterController.bounds.center);
            Keys(Key.E);
            foreach (var wait in Miss("untrap", help))
                yield return wait;
        }
        yield return Until("one untrap miss while helping", () => Caught && CareValue<bool>("UntrapDone") && _squeaks == 1);
        Require("the disarm is independent of healing", Live && ProgressOfRat == 0 && !CareValue<bool>("CueDone") &&
            Mathf.Abs(help.InteractionTime - 4f) < .01f && help.IsTimingVar.Value && help.InteractingPlayer == _shell);
        yield return Until("native disarm frees and wakes the same rat", () => !Caught && MovingOn(_actor) &&
            !help.IsTimingVar.Value && Injury == _injury && ProgressOfRat == 0);
        if (Partner)
            Keys();
        Log($"careFree target={_actor.NetworkObjectId} injury={_injury:R} caught=False cries={_squeaks} progress=0");
        yield return SeatGate("released");
        yield return Delay(.45f);
        if (Pilot)
        {
            Keys(Key.Q);
            yield return Until("the actual Q action starts self care", () => Keyboard.current.qKey.isPressed && Bandaging &&
                InputController.instance.PlayerInput.actions["Interact_Use_2"].IsPressed(), 3);
            yield return Until("self treatment reaches its first prompt", () =>
                CueText("Prompt/Keycap/Key").Length > 0 && Bandaging && ProgressOfRat >= .4f, 6);
            Require("Q warning precedes the first treatment prompt", _warnings == 1 &&
                _warningStage == "self" && _warningFrame < Time.frameCount);
            Log($"careSelf actor={_actor.NetworkObjectId} held=Q progress={ProgressOfRat:F4}");
            Keys();
            yield return Until("Q released", () => !Keyboard.current.qKey.isPressed && !Bandaging);
        }
        if (Host)
            yield return Until("one start, pulses and a stop", () => _starts == 1 && _pulses > 0 && _stops == 1);
        yield return SeatGate("paused");
        yield return Delay(.25f);
        if (!Partner)
        {
            Require("self-care paused without resolving its prompt", ProgressOfRat is >= .4f and < .5f &&
                !CareValue<bool>("CueDone") && Injury == _injury);
            Log($"carePause target={_actor.NetworkObjectId} progress={ProgressOfRat:F4}");
        }
        yield return SeatGate("resume");
        if (Partner)
        {
            yield return AimUse(help, () => _actor.CharacterController.bounds.center);
            float start = Now;
            Keys(Key.E);
            yield return Until("E begins at the saved progress", () => help.IsTimingVar.Value &&
                help.InteractingPlayer == _shell && help.FillAmountVar.Value >= .4f, 1);
            Log($"careResume helper={_shell.NetworkObjectId} progress={help.FillAmountVar.Value:F4} delay={Now - start:F3}");
            foreach (var wait in Miss("treat", help))
                yield return wait;
        }
        yield return Until("one shared treatment miss", () => CareValue<bool>("CueDone") && _squeaks == 2);
        Require("the same helper resumes the saved injury", Live && !Caught && help.IsTimingVar.Value &&
            help.InteractingPlayer == _shell && help.FillAmountVar.Value >= .4f && Injury == _injury);
        yield return Until("treatment completes on all three peers", () => !help.IsTimingVar.Value &&
            Injury < 0 && ProgressOfRat == 0 && MovingOn(_actor) && MovingOn(_shell) &&
            (float)Read(State, "TrapMeters") == 0f);
        if (Partner)
            Keys();
        yield return SeatGate("healed");
        yield return Delay(.3f);
        Require("two distinct cues, one wound, no extra cry or retained input", Live && _squeaks == 2 &&
            _warnings == (Host ? 0 : Pilot ? 1 : 2) &&
            (Host ? _frames == 0 && _untrap == 1 && _treat == 1 && _starts == 1 && _stops == 1 && _pulses > 0 :
                _frames > 0 && _cries == 2) && !Bandaging && !Caught && !Keyboard.current.eKey.isPressed &&
            !Keyboard.current.qKey.isPressed && Freed() == 1 && _taunts == 0 && _shifts == 0);
        Log($"careEnd epoch={_epoch} frames={_frames} q={_starts}/{_pulses}/{_stops} untrap={_untrap} treat={_treat} " +
            $"cries={_squeaks} received={_cries} tones={_warnings} healed=True free=True");
    }
}
