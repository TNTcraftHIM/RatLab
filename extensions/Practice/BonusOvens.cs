using RatLab.Advanced;

namespace RatLab.Practice;

// 投纸课练习原版的拿放和落物。进度只保存在这次练习中，不向正式任务提交完成。
internal static class BonusOvens
{
    private static readonly OvenGoal Goal = new();
    private static MicrowaveTimerInteractable[] _ovens;
    private static ToiletPair _toilets;

    internal static OvenProgress State => Goal.State;
    internal static int ToiletStatus => _toilets?.Status ?? 0;
    internal static bool CanDrop => ToiletStatus is > 0 and < TaskProgress.ToiletsDone;

    internal static void Reset()
    {
        _ovens = null;
        _toilets = null;
        Goal.Reset();
    }

    internal static void Draw()
    {
        if (_ovens != null)
            return;
        _ovens = OvenPair.Find();
        _toilets = ToiletPair.Find(requireNearby: true);
        Tick();
    }

    internal static void Tick()
    {
        if (_ovens == null)
            return;
        if (_toilets != null && _toilets.TryTick())
            return;
        // 主线占用马桶或纸团不足后，重练前不再接管。
        _toilets = null;
        bool visible = OvenPair.Ready(_ovens);
        Goal.Tick(visible, visible && OvenPair.Running(_ovens[0]), visible && OvenPair.Running(_ovens[1]));
    }
}
