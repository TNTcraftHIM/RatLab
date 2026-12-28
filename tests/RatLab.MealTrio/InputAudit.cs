using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static PlayerController _performing;
    private static int _presses, _releases, _altarPress;

    [HarmonyPatch]
    private static class ObserveInput
    {
        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionEndTriggered))]
        private static void End(InteractionKey key, ref bool __result)
        {
            if (key == InteractionKey.Use)
                __result |= EndUse;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintEnded))]
        private static void EndSprintInput(ref bool __result) => __result |= EndSprint;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprint))]
        private static void SprintHeld(ref bool __result) => __result |= Sprinting;

        [HarmonyPrefix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
        private static void Enter(PlayerController __instance) => _performing = __instance;

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
        private static void Exit() => _performing = null;

        [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
        private static void Down(Interactable __instance, PlayerController po)
        {
            if (!_watch || !po || !po.IsOwner || !po.IsControlled)
                return;
            bool native = po == _performing && _useFrame == Time.frameCount &&
                po.PossibleInteractables.Contains(__instance);
            if (Eater && __instance == _action)
            {
                Log($"keyDown attempt={++_presses} viaPlayer={native} frame={Time.frameCount} binding=Use");
                _badPacket |= !native || _presses != _phase;
            }
            if (Victim && __instance is Pentagram && po is GhostController)
            {
                Log($"altarKey count={++_altarPress} viaPlayer={native} frame={Time.frameCount} binding=Use");
                _badPacket |= !native;
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StopInteract))]
        private static void Up(Interactable __instance, PlayerController po)
        {
            if (!_watch || !Eater || __instance != _action || po != _actor || _phase != 1)
                return;
            bool native = _performing == po && Time.frameCount == _stopFrame && _action.IsTimingVar.Value &&
                po.PossibleInteractables.Contains(_action);
            _badPacket |= !native;
            Log($"keyUp count={++_releases} viaPlayer={native} frame={Time.frameCount} fill={_action.FillAmountVar.Value:F4}");
        }
    }
}
