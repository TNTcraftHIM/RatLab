using UnityEngine;

namespace RatLab.Advanced;

internal static class OvenPair
{
    internal static MicrowaveTimerInteractable[] Find()
    {
        if (GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return System.Array.Empty<MicrowaveTimerInteractable>();

        var ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None);
        // 餐厅厨房在北、储藏室在南，不能依赖 Unity 枚举顺序。
        if (ovens.Length == 2 && ovens[0].transform.position.z < ovens[1].transform.position.z)
            (ovens[0], ovens[1]) = (ovens[1], ovens[0]);
        return ovens;
    }

    internal static bool Ready(MicrowaveTimerInteractable[] ovens) =>
        ovens is { Length: 2 } && Available(ovens[0]) && Available(ovens[1]);

    private static bool Available(MicrowaveTimerInteractable oven) =>
        oven && oven.IsSpawned && oven.MicrowaveDoor && oven.MicrowaveDoor.IsSpawned;

    internal static bool Running(MicrowaveTimerInteractable oven) =>
        OvenGoal.Running(oven.IsOnVar.Value, oven.MicrowaveDoor.IsOpenVar.Value);
}
