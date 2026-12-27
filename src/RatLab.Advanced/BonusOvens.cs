using UnityEngine;

namespace RatLab.Advanced;

// 房主读取原版机关，厨师和老鼠的交互都以当前网络状态为准。
internal static class BonusOvens
{
    private static readonly OvenGoal Goal = new();
    private static MicrowaveTimerInteractable[] _ovens;

    internal static OvenProgress State => Goal.State;

    internal static void Reset()
    {
        _ovens = null;
        Goal.Reset();
    }

    internal static bool Tick(bool enabled)
    {
        if (enabled)
            _ovens ??= OvenPair.Find();
        bool visible = enabled && OvenPair.Ready(_ovens);
        return Goal.Tick(visible, visible && OvenPair.Running(_ovens[0]), visible && OvenPair.Running(_ovens[1]));
    }
}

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
