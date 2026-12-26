using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(Computer))]
internal static class ComputerCounter
{
    private static Rewind _attempt = new();
    public static float Progress => _attempt.Spent ? -1f : _attempt.Progress;
    public static void Reset() => _attempt = new Rewind();

    // 输入和提交可能发生在同一帧。只检查帧末的输入框会漏掉中断。
    [HarmonyPrefix, HarmonyPatch(nameof(Computer.InputTextServerRpc))]
    private static void OnInput()
    {
        if (Plugin.Active)
            _attempt.Interrupt();
    }

    [HarmonyPostfix, HarmonyPatch(nameof(Computer.Update))]
    private static void Check(Computer __instance)
    {
        if (!Plugin.Active || _attempt.Spent || !__instance.IsSpawned || !__instance.IsOwner)
            return;

        var pc = __instance;
        int index = pc.CurrentPuzzleIndexVar.Value;
        if (!pc.IsBeingHackedVar.Value ||
            !Rewind.CanRewind(index, pc.Puzzles.Count, pc.IsCompletedVar.Value, pc.CurrentInputVar.Value.Length == 0) ||
            !GameManager.instance.GoalIsActive(GameGoal.HackComputer))
        {
            _attempt.Interrupt();
            return;
        }

        var chef = FindOperator(pc.transform.position);
        if (!chef)
        {
            _attempt.Interrupt();
            return;
        }
        if (!_attempt.Tick(chef.OwnerClientId, index, Time.time))
            return;

        pc.CurrentPuzzleIndexVar.Value = index - 1;
        pc.WrongAnswerClientRpc();
    }

    private static ChefController FindOperator(Vector3 position)
    {
        ChefController first = null;
        foreach (var chef in GameManager.instance.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || chef.IsHoldingItem || chef.FlashlightOnVar.Value ||
                chef.MovementStateVar.Value != ChefMovementState.Crouching ||
                Vector3.Distance(chef.CharacterController.transform.position, position) > Balance.ComputerRadius)
                continue;
            if (_attempt.Operator == chef.OwnerClientId)
                return chef;
            if (!first)
                first = chef;
        }
        return first;
    }
}
