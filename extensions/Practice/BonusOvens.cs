using RatLab.Advanced;

namespace RatLab.Practice;

// 投纸课练习原版的拿放和落物。进度只保存在这次练习中，不向正式任务提交完成。
internal static class BonusOvens
{
    private static readonly OvenGoal Goal = new();
    private static MicrowaveTimerInteractable[] _ovens;
    private static ToiletPair _toilets;

    internal static OvenProgress State { get; private set; }
    internal static int ToiletStatus => _toilets?.Status ?? 0;
    internal static bool CanDrop => State is OvenProgress.Toilets or OvenProgress.Male or OvenProgress.Female;

    internal static void Reset()
    {
        _ovens = null;
        _toilets = null;
        State = OvenProgress.Off;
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
        if (_toilets != null)
        {
            if (_toilets.TryTick())
            {
                State = _toilets.State;
                return;
            }
            // 保留练习房的冲突对照。主线占用马桶后立即停止收纸，重练前不再接管。
            _toilets = null;
        }
        bool visible = OvenPair.Ready(_ovens);
        Goal.Tick(visible, visible && OvenPair.Running(_ovens[0]), visible && OvenPair.Running(_ovens[1]));
        State = Goal.State;
    }
}
