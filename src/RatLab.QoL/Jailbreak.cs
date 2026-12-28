using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.QoL;

[HarmonyPatch]
internal static class Jailbreak
{
    private static (int round, int frame) _census = (-1, -1);
    private static int _alive;
    private static int _trapped;
    private static int _sudokuRound = -1;
    private static CageDoorInteractable _pendingTimer;

    // 原版每帧读取两次开门时长，只进行一次物理查询。
    private static void CountRats()
    {
        var now = (Round.Id, Time.frameCount);
        if (_census == now)
            return;
        _census = now;
        _alive = _trapped = 0;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.RatStateVar.Value == RatController.RatState.Dead)
                continue;
            _alive++;
            if (rat.IsInCage())
                _trapped++;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.InteractionTime), MethodType.Getter)]
    private static void Shorten(CageDoorInteractable __instance, ref float __result)
    {
        if (!Plugin.FasterRescue || !__instance.IsTimingVar.Value || __instance.IsOpenVar.Value || __result <= 1f)
            return;
        CountRats();
        __result = Rescue.Duration(__result, _alive, _trapped);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SudokuObject), nameof(SudokuObject.CompleteSudokuClientRpc))]
    private static void Solved(SudokuObject __instance)
    {
        if (!Plugin.Sudoku || _sudokuRound == Round.Id || !__instance.IsOwner || !__instance.IsCompletedVar.Value)
            return;

        // 空笼不储存开锁机会。直接同步门状态，避免把手动救援分记给错误的人。
        _sudokuRound = Round.Id;
        var cage = GameManager.instance.RatCage;
        var door = cage ? cage.CageDoorInteractable : null;
        if (!door || !door.IsSpawned || !door.IsOwner || door.IsOpenVar.Value)
            return;
        CountRats();
        if (_trapped == 0)
            return;

        CancelOpening(door);
        _pendingTimer = door;
        door.IsOpenVar.Value = true;
        door.PlayCageOpenSoundClientRpc();
        Panel.Notify(Plugin.Copy["sudoku.solved"]);
    }

    // 在原版首次扣时间前设置倒计时。厨师提前关门和之后的计时仍由原版处理。
    [HarmonyPrefix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.Update))]
    private static void StartTimer(CageDoorInteractable __instance, ref float ___openTimer)
    {
        if (!Plugin.Sudoku || _sudokuRound != Round.Id || !__instance.IsOwner || !__instance.IsOpenVar.Value)
            return;

        if (__instance == _pendingTimer)
        {
            _pendingTimer = null;
            ___openTimer = 5f;
        }
        if (__instance.IsTimingVar.Value)
            CancelOpening(__instance);
    }

    private static void CancelOpening(CageDoorInteractable door)
    {
        door.IsTimingVar.Value = false;
        door.FillAmountVar.Value = 0f;
    }
}
