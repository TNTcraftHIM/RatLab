using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static IEnumerable<Func<bool>> Rebirth()
    {
        var spirit = Game.GetControlledPlayerControllerForClient(_victimPeer) as GhostController;
        var altar = UnityEngine.Object.FindAnyObjectByType<Pentagram>();
        var candles = altar ? altar.GetComponentsInChildren<WaxineInteractable>() : Array.Empty<WaxineInteractable>();
        Require("real altar and waxines", altar && altar.IsSpawned && altar.UsesLeftVar.Value > 0 &&
            candles.Length > 0 && candles.All(c => c && c.IsSpawned));
        int uses = altar.UsesLeftVar.Value;
        yield return Gate("waxines");
        if (Eater)
        {
            // Only set up the candles. The live ghost must still perform the original altar action.
            foreach (var candle in candles)
                if (!candle.IsOnVar.Value)
                    candle.LightServerRpc(new(_actor));
            Log($"lighting mode=native-candle-rpc count={candles.Length}");
        }
        yield return Until("altar enabled for original victim", () => candles.All(c => c.IsOnVar.Value) &&
            altar.CanBeInteractedBy(spirit), 5);
        if (Victim)
            foreach (var step in AimAltar(spirit, altar))
                yield return step;
        yield return Gate("revive");
        if (Victim)
        {
            bool offered = Prompt(spirit, altar, out var key);
            Log($"altarPrompt shown={offered} key=[{key}] action={altar.GetText(spirit)}");
            Require("own ghost can use original pentagram", Controlled(spirit, _victimPeer) &&
                altar.InteractionKey == InteractionKey.Use && offered);
            _useFrame = Time.frameCount + 1;
        }
        yield return Until("revived owner in a fresh rat", () =>
            Game.GetControlledPlayerControllerForClient(_victimPeer) is RatController replacement &&
            replacement.NetworkObjectId != _victimId && !replacement.IsStunnedOrDead() &&
            Controlled(replacement, _victimPeer) && !spirit && altar.UsesLeftVar.Value == uses - 1 &&
            (!Victim || (Job == "None" && Id("Actor") == replacement.NetworkObjectId && Fresh)), 9);
        _shell = (RatController)Game.GetControlledPlayerControllerForClient(_victimPeer);
        ulong replacementId = _shell.NetworkObjectId;
        Log($"revive old={_victimId} ghost={_ghostId} fresh={replacementId} client={_victimPeer} uses={uses}->{altar.UsesLeftVar.Value} job={Job}");
        yield return Gate("reborn", replacementId.ToString(Culture));
        Require("one stock revive with the same owner and new body", Roles.All(r => Data(r, "reborn") == replacementId.ToString(Culture)) &&
            Game.RatControllers.Count == 2 && !Net.SpawnManager.SpawnedObjects.ContainsKey(_victimId) &&
            !Net.SpawnManager.SpawnedObjects.ContainsKey(_ghostId) && !Danger(out _) &&
            Controlled(_actor, _eaterPeer) && Controlled(_shell, _victimPeer) && _altarPress == (Victim ? 1 : 0));
    }

    private static IEnumerable<Func<bool>> AimAltar(GhostController spirit, Pentagram altar)
    {
        var surface = altar.GetComponent<Collider>();
        Vector3 target = surface ? surface.bounds.center : altar.transform.position;
        float reach = spirit.MaxInteractDistance;
        foreach (float scale in new[] { .72f, .48f, .85f, .32f })
        {
            Vector3 direction = Quaternion.Euler(62f, 0, 0) * Vector3.forward;
            spirit.TeleportTo(target - direction * (reach * scale), Quaternion.LookRotation(direction));
            Physics.SyncTransforms();
            float until = Now + .65f;
            int shown = 0;
            do
            {
                var eye = spirit.FirstPersonCameraPosition;
                eye.rotation = Quaternion.LookRotation(target - eye.position);
                GameCamera.instance.HardsetPosition();
                yield return null;
                shown = Prompt(spirit, altar, out _) ? shown + 1 : 0;
            } while (Now < until && shown < 3);
            Log($"altarRay aim={target:F3} eye={GameCamera.instance.Cam.transform.position:F3} reach={reach:F3} stable={shown} candidates={string.Join(",", spirit.PossibleInteractables.Select(i => i.GetType().Name))}");
            if (shown >= 3)
                yield break;
        }
        Hud("missing-altar");
        throw new InvalidOperationException("no native altar prompt");
    }

    private static bool _counting;
    private static int _samples;
    private static float _native, _actual;
    internal static void Sample(RatController rat, float before)
    {
        if (!_counting || !Eater || rat != _actor || !rat.IsSprinting || !rat.IsControlled)
            return;
        _samples++;
        _native += Time.fixedDeltaTime / rat.Movement.SprintDuration;
        _actual += before - rat.SprintAmountVar.Value;
    }

    private static IEnumerable<Func<bool>> Sprint(bool boosted)
    {
        string key = boosted ? "buff" : "normal";
        if (Eater)
        {
            _actor.TeleportTo(Floor(_lane), Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
        }
        yield return Gate(key + "-placement");
        yield return Delay(.25f);
        if (Eater)
        {
            var origin = Body(_actor);
            _samples = 0;
            _actual = _native = 0;
            _counting = true;
            Move = Vector2.up;
            _sprintFrame = Time.frameCount + 1;
            yield return Until(key + " sprint steps", () => _samples >= 12, 3);
            _counting = false;
            Move = Vector2.zero;
            _releaseFrame = Time.frameCount + 1;
            yield return Until(key + " sprint release", () => !_actor.IsSprinting, 3);
            float metres = Vector3.ProjectOnPlane(Body(_actor) - origin, Vector3.up).magnitude;
            Log($"meter phase={key} samples={_samples} native={_native:F6} actual={_actual:F6} metres={metres:F4} left={_deadlineMeal - Clock:F3}");
            Require(key + " actual movement and native stamina", _samples >= 12 && _native > .01f && metres > .035f &&
                (boosted ? Math.Abs(_actual) < .0002f && Buff == _deadlineMeal && Clock < _deadlineMeal :
                Math.Abs(_actual / _native - 1) < .01f && Clock >= _deadlineMeal && Buff <= Clock));
        }
        yield return Gate(key + "-meter");
    }

    private static bool _frozen, _restored;
    private static float _firstLeft;
    private static readonly object[] ChefArgument = new object[1];
    private static System.Reflection.MethodInfo _stunLeft;
    private static void TrackStun()
    {
        if (_hit <= 0 || _restored)
            return;
        _stunLeft ??= AccessTools.Method(Advanced("ChefStun"), "Left");
        ChefArgument[0] = _chef;
        float left = (float)_stunLeft.Invoke(null, ChefArgument);
        if (left > 0)
        {
            _frozen = true;
            _firstLeft = Mathf.Max(left, _firstLeft);
        }
        else if (_frozen)
            _restored = true;
    }

    private static IEnumerable<Func<bool>> VerifyBuff()
    {
        foreach (var step in Sprint(true))
            yield return step;
        if (Host)
            PlaceChef(_lane + Vector3.right * .72f);
        if (Eater)
            _actor.TeleportTo(Floor(_lane), Quaternion.LookRotation(Vector3.right));
        if (Victim)
            _shell.TeleportTo(Floor(_lane + Vector3.forward * 1.4f), Quaternion.LookRotation(Vector3.left));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return Gate("rush-setup");
        yield return Delay(.65f);
        var target = Body(_chef);
        var gap = target - Body(_actor);
        Require("live empowered rush line", gap.x is > .58f and < .88f && Mathf.Abs(gap.z) < .12f &&
            (!Eater || Power == 35 && Buff > Clock + .5 && _actor.CanControlCharacter()));
        yield return Gate("rush");
        if (Eater)
        {
            _actor.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.right);
            GameCamera.instance.HardsetPosition();
            _f = Time.frameCount + 1;
        }
        yield return Until("chef moved by fed contact", () => Body(_chef).x - target.x > 3.12f &&
            (!Eater || _taunts == 1 && Power == 0) && (!Host || _frozen && _pushes == 1), 5);
        if (Host)
        {
            yield return Until("one second stun expires", () => _restored, 3);
            double span = Clock - _hit;
            Log($"chefStun first={_firstLeft:F4} span={span:F4} held={_chef.IsHoldingItem} controlled={_chef.CanControlCharacter()}");
            Require("one second native-contact stun", _firstLeft is > .55f and <= 1.001f &&
                span is >= .97 and < 1.60 && _chef.CanControlCharacter() && !_chef.IsHoldingItem);
        }
        yield return Gate("rush-ended");
        float travel = Body(_chef).x - target.x;
        Log($"rushResult travel={travel:F4} power={Power} taunts={_taunts} actor={_actor.NetworkObjectId}");
        Require("one paid charge and original knockback", Mathf.Abs(travel - 3.5f) < .18f && Power == 0 &&
            _taunts == (Eater ? 1 : 0) && (!Eater || Buff == _deadlineMeal));
        yield return Until("fifteen seconds elapse", () => Clock >= _deadlineMeal + .55 && (!Eater || Buff == 0), 19);
        foreach (var step in Sprint(false))
            yield return step;
        Require("revival stable past feast expiry", Controlled(_shell, _victimPeer) && Controlled(_actor, _eaterPeer) &&
            _shell.NetworkObjectId != _victimId && Game.RatControllers.Count == 2 && !Danger(out _) &&
            !_shell.IsStunnedOrDead() && !Paired && Fresh && Power == 0 && Buff == 0);
    }
}

[HarmonyPatch(typeof(RatController), "FixedUpdate")]
internal static class MealSprintProbe
{
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static void Before(RatController __instance, out float __state) =>
        __state = __instance.IsSpawned && __instance.IsOwner ? __instance.SprintAmountVar.Value : 0;

    [HarmonyPostfix, HarmonyAfter("ratlab.advanced")]
    private static void After(RatController __instance, float __state) => TrioProbe.Sample(__instance, __state);
}
