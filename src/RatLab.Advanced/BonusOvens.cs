using UnityEngine;

namespace RatLab.Advanced;

// 房主每局只抽一项。复活或短暂隐藏进度时保留原选择。
internal static class BonusOvens
{
    private static readonly OvenGoal Goal = new();
    private static MicrowaveTimerInteractable[] _ovens;
    private static ToiletPair _toilets;

    internal static OvenProgress State { get; private set; }

    internal static void Reset()
    {
        _ovens = null;
        _toilets = null;
        State = OvenProgress.Off;
        Goal.Reset();
    }

    internal static bool Tick(bool enabled)
    {
        var previous = State;
        State = enabled ? Read() : OvenProgress.Off;
        return State != previous;
    }

    // 练习房可指定抽签结果，仍按同一份场景与主线条件判断能否入池。
    internal static void Draw(System.Func<int, int> pick)
    {
        if (_ovens != null)
            return;
        _ovens = OvenPair.Find();
        _toilets = ToiletPair.Draw(OvenPair.Ready(_ovens), pick);
    }

    private static OvenProgress Read()
    {
        if (_ovens == null)
            Draw(n => Random.Range(0, n));
        if (_toilets != null)
        {
            if (_toilets.TryTick())
                return _toilets.State;
            // 机关失效、主线起冲突或剩余纸团不足。回退后本局不再重抽。
            _toilets = null;
        }
        bool visible = OvenPair.Ready(_ovens);
        Goal.Tick(visible, visible && OvenPair.Running(_ovens[0]), visible && OvenPair.Running(_ovens[1]));
        return Goal.State;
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
