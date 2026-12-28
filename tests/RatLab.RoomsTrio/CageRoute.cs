using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int _press = -1, _triggered, _ticks;
    private static PlayerController _driver, _interacting;
    private static Interactable _target;
    private static Vector3 _goal, _last;
    private static float _peak, _travel;
    private static Func<Vector3> _aim;
    private static bool _walking;
    internal static bool PressF => false;
    internal static void ObserveTaunt(RatController rat) { }
    private static PlayerController Local => Game.GetControlledPlayerController();
    private static Transform Eye => Host ? _chef.CameraPositionTransform : ((RatController)Local).FirstPersonCameraPosition;
    private static bool Held => _chef.HeldRat == _actor && _actor.IsHeldByChef &&
        _actor.HeldByVar.Value.TryGet(out ChefController holder, Net) && holder == _chef;
    private static bool Free => !_chef.HeldRat && !_actor.IsHeldByChef && !_actor.IsInCage() && !_actor.IsStunnedOrDead();
    private static int Score(PlayerController player, ScoreDataField_Rat field = ScoreDataField_Rat.TimesTrapped)
    {
        foreach (var row in Game.ScoreDatas)
            if (row.IsChefData == (player is ChefController) && row.ClientId == player.OwnerClientId)
                return row.IsChefData ? row.GetValue(ScoreDataField_Chef.RatsCaught) : row.GetValue(field);
        return -1;
    }
    private static int Saved => Score(_shell, ScoreDataField_Rat.RatsFreed);
    private static bool NoGoal => Game.RestaurantRatingVar.Value == 2 && Game.CurrentGameResult.Value == GameResult.None &&
        Score(_actor, ScoreDataField_Rat.GoalsCompleted) == 0 && Score(_shell, ScoreDataField_Rat.GoalsCompleted) == 0;
    private static Vector3 At(float x, float z) => new(x, 1, z);

    internal static Vector2 Look
    {
        get
        {
            if (_stopped || _aim == null)
                return Vector2.zero;
            var eye = Eye;
            var wanted = Quaternion.LookRotation(_aim() - eye.position).eulerAngles;
            var current = eye.eulerAngles;
            var settings = GameSettings.Current;
            bool invert = Host ? settings.CurrentCamSettings.InvertY : settings.KeyboardMouseCameraSettings.InvertY;
            float scale = Mathf.Max(.0001f, GameCamera.instance.FirstPersonSensitivity * settings.CurrentCamSettings.Sensitivity);
            return new Vector2(Mathf.Clamp(Mathf.DeltaAngle(current.y, wanted.y), -22, 22),
                Mathf.Clamp(Mathf.DeltaAngle(current.x, wanted.x), -16, 16) * (invert ? 1 : -1)) / scale;
        }
    }

    internal static Vector2 Move
    {
        get
        {
            if (!_walking || !_driver || _stopped || Local != _driver)
                return Vector2.zero;
            var rat = _driver as RatController;
            Vector3 delta = Flat(_goal - Body(_driver));
            var velocity = Flat(rat ? rat.Velocity : _chef.Velocity);
            float drag = rat ? rat.Movement.Drag : _chef.Drag;
            var input = delta - velocity * (drag / Mathf.Max(.01f, 1 - drag));
            if (input.magnitude < .026f)
                return Vector2.zero;
            var view = rat ? GameCamera.instance.transform : _driver.CharacterController.transform;
            return new Vector2(Vector3.Dot(input.normalized, Flat(view.right).normalized),
                Vector3.Dot(input.normalized, Flat(view.forward).normalized));
        }
    }

    [HarmonyPatch]
    private static class Observe
    {
        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.CurrentSchemeIsController), MethodType.Getter)]
        private static void Controller(ref bool __result)
        {
            if (_aim != null && !_stopped)
                __result = true;
        }
        [HarmonyPostfix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
        private static void RatStep(RatController __instance) => Sample(__instance);
        [HarmonyPostfix, HarmonyPatch(typeof(ChefController), "FixedUpdate")]
        private static void ChefStep(ChefController __instance) => Sample(__instance);
        [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
        private static void Begin(PlayerController __instance) => _interacting = __instance;
        [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
        private static void End() => _interacting = null;
        [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
        private static void Used(Interactable __instance, PlayerController po)
        {
            if (_target == null || po != Local || __instance.InteractionKey != InteractionKey.Use)
                return;
            if (_target != __instance || _interacting != po || Time.frameCount != _press ||
                !po.PossibleInteractables.Contains(__instance))
                _inputFailure = "wrong Use target or input source";
            _triggered++;
        }
    }

    private static void Sample(PlayerController player)
    {
        if (!_walking || _driver != player)
            return;
        var current = Body(player);
        float step = Gap(current, _last);
        _peak = Mathf.Max(step, _peak);
        _travel += step;
        _last = current;
        _ticks++;
        if (step > .18f || !_driver.CanControlCharacter() || !Active)
            _inputFailure = $"physical walk interrupted step={step} body={current}";
        var speed = Flat(player is RatController rat ? rat.Velocity : _chef.Velocity);
        if (Gap(current, _goal) < .067f && speed.magnitude < .008f)
            _walking = false;
    }

    // Setup only: never relocate a carried or caged body. Every measured leg uses the game's input and collision.
    private static void Stage(PlayerController player, Vector3 p, Vector3 forward)
    {
        if (!player.IsOwner)
            return;
        if (player.HeldObject || (player is ChefController cook && cook.IsHoldingItem) ||
            (player is RatController rat && (rat.IsHeldByChef || rat.IsInCage())))
            throw new InvalidOperationException("placement requires a free body");
        var cc = player.CharacterController;
        float lift = player is ChefController ? cc.height * .5f - cc.center.y + cc.skinWidth : .035f;
        player.TeleportTo(p + Vector3.up * lift, Quaternion.LookRotation(forward));
        if (player is ChefController chef)
            chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Log($"stageBody owner={player.OwnerClientId} at={Body(player):F3}");
    }

    private static IEnumerable<Func<bool>> Walk(string name, PlayerController player, Vector3 goal, bool carry = false)
    {
        yield return Gate("leg-" + name);
        Vector3 start = Body(player), last = start;
        float max = 0;
        int seen = 0;
        if (player.IsOwner)
        {
            _ticks = 0;
            _travel = _peak = 0;
            _last = start;
            _driver = player;
            _goal = goal;
            _walking = true;
        }
        yield return Until("walk " + name, () =>
        {
            if (carry && !Held)
                throw new InvalidOperationException("dropped while carrying");
            Vector3 current = Body(player);
            max = Mathf.Max(max, Gap(last, current));
            last = current;
            seen++;
            if (seen % 32 == 0)
                Log($"walking id={name} body={current:F3} target={goal:F3} gap={Gap(current, goal):F3} owner={player.IsOwner}");
            return (!player.IsOwner || !_walking) && Gap(current, goal) < .16f;
        }, 10);
        yield return Gate("arrived-" + name);
        float delta = Gap(Body(player), start);
        Log($"walk id={name} owner={player.IsOwner} seen={seen} delta={delta:F4} gap={Gap(Body(player), goal):F4} peak={max:F4} ticks={(player.IsOwner ? _ticks : 0)} fixed={(player.IsOwner ? _peak : 0):F4} carried={carry}");
        Require("real movement " + name, delta > .31f && Gap(Body(player), goal) < .19f && max < 1.6f &&
            (!player.IsOwner || (_ticks >= 5 && _travel > .35f && _peak > 0 && _peak <= .18f)) && (!carry || Held));
        _driver = null;
    }

    private static IEnumerable<Func<bool>> Use(string name, Interactable action, Func<Vector3> aim)
    {
        _aim = aim;
        int frames = 0, stable = 0;
        yield return Until("native candidate " + name, () =>
        {
            float angle = Vector3.Angle(Eye.forward, aim() - Eye.position);
            bool selected = Local.PossibleInteractables.Contains(action) && action.CanBeInteractedBy(Local);
            stable = selected && angle < 6 ? stable + 1 : 0;
            if (++frames % 20 == 0)
                Log($"aim id={name} eye={Eye.position:F3} target={aim():F3} angle={angle:F1} distance={Vector3.Distance(Eye.position, aim()):F3} choices={string.Join(",", Local.PossibleInteractables.Select(c => c.GetType().Name))}");
            return stable >= 2;
        }, 8);
        _triggered = 0;
        _target = action;
        _press = Time.frameCount + 1;
        yield return Until("Use " + name, () => _triggered > 0, 2);
        Require("input " + name, _triggered == 1 && Local.IsOwner && Local.IsControlled && Local.CanControlCharacter());
        Log($"use action={name} player={Local.OwnerClientId} object={action.NetworkObjectId} candidate=True viaPlayer=True stable={stable}");
        _target = null;
        if (name != "rescue")
            _aim = null;
    }

    private static IEnumerable<Func<bool>> CaptureAndFree()
    {
        Require("clean start", Free && !Door.IsOpenVar.Value && NoGoal && Score(_chef) == 0 && Score(_actor) == 0 && Saved == 0);
        Stage(_chef, At(46.62f, 54.02f), Vector3.forward);
        Stage(_actor, At(46.62f, 55.62f), Vector3.back);
        Stage(_shell, At(45.70f, 54.03f), Vector3.right);
        yield return Gate("staged");
        yield return Delay(.8f);
        foreach (var wait in Walk("approach", _actor, At(46.62f, 54.99f)))
            yield return wait;
        var grip = _actor.GetComponentInChildren<RatPickupInteractable>();
        Require("clean intercept", Free && Gap(Body(_chef), Body(_actor)) is > .7f and < 1.22f && grip);
        yield return Gate("grab");
        if (Host)
        {
            var hit = grip.GetComponentsInChildren<SphereCollider>().Single(c => c.name == "GrabSize");
            foreach (var wait in Use("grab", grip, () => hit.bounds.center))
                yield return wait;
        }
        yield return Until("native grip", () => Held && grip.CanDropVar.Value &&
            Vector3.Distance(Body(_actor), _chef.RatHoldTransform.position) < .65f, 10);
        Log($"grip chef={_chef.NetworkObjectId} prisoner={_actor.NetworkObjectId} released=False dropAllowed=True");
        yield return Gate("held");
        foreach (var wait in Walk("carry", _chef, At(46.62f, 56), true))
            yield return wait;
        if (Host)
            foreach (var wait in Use("cage", Cage, () => Center + new Vector3(.43f, .53f, 0)))
                yield return wait;
        yield return Until("native cage and scores", () => !_chef.HeldRat && !_actor.IsHeldByChef && _actor.IsInCage() &&
            !Door.IsOpenVar.Value && Score(_chef) == 1 && Score(_actor) == 1 && Saved == 0, 11);
        Require("one real caging", NoGoal && !_shell.IsInCage() && Gap(Body(_actor), Center) < .80f);
        Log($"caged id={Cage.NetworkObjectId} caught=1 trapped=1 freed=0 open=False stars=2");
        yield return Gate("caged");
        // Clear the chef from the lock path after scoring. Do not teleport the prisoner out of the cage.
        Stage(_chef, At(51, 52.35f), Vector3.back);
        Stage(_shell, At(46.13f, 55.18f), Vector3.forward);
        yield return Gate("helper-staged");
        yield return Delay(.6f);
        foreach (var wait in Walk("helper", _shell, At(46.13f, 56)))
            yield return wait;
        Require("only helper free at the closed door", _actor.IsInCage() && !_shell.IsInCage() && !Door.IsOpenVar.Value && Saved == 0);
        yield return Gate("rescue");
        if (_shell.IsOwner)
        {
            var entry = Door.GetComponent<Collider>();
            foreach (var wait in Use("rescue", Door, () => entry.bounds.center))
                yield return wait;
        }
        yield return Until("rescue is timed", () => Door.IsTimingVar.Value && Door.InteractingPlayer == _shell &&
            Door.FillAmountVar.Value is > 0 and < 1, 8);
        Log($"timer helper={_shell.OwnerClientId} fill={Door.FillAmountVar.Value:F4} seconds={Door.InteractionTime:F3}");
        yield return Until("rescue credited", () => Door.IsOpenVar.Value && Saved == 1, 21);
        _aim = null;
        Log($"opened helper={_shell.OwnerClientId} caught={Score(_chef)} trapped={Score(_actor)} freed={Saved} open={Door.IsOpenVar.Value}");
        yield return Gate("opened");
        if (_shell.IsOwner)
            Stage(_shell, At(46.14f, 54.25f), Vector3.forward);
        yield return Delay(.44f);
        foreach (var wait in Walk("exit", _actor, At(46.64f, 56)))
            yield return wait;
        yield return Until("free after door recloses", () => Free && !_shell.IsInCage() && !Door.IsOpenVar.Value, 10);
        Require("one native rescue and both free", Score(_chef) == 1 && Score(_actor) == 1 && Saved == 1 &&
            Score(_shell) == 0 && Score(_actor, ScoreDataField_Rat.RatsFreed) == 0 && NoGoal && Gap(Body(_actor), Center) > 1.15f);
        Log("rescued caught=1 trapped=1 freed=1 bothFree=True open=False stars=2");
        yield return Gate("rescued");
    }
}
