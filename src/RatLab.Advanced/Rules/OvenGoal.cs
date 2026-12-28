using System;

namespace RatLab.Advanced;

// Frame 保留原来的 int 和双炉取值。Male / Female 表示已经收到纸团的一侧。
internal enum OvenProgress { Off, Idle, Kitchen, Storage, Done, Toilets, Male, Female, ToiletsDone }

internal sealed class OvenGoal
{
    private bool _completed;
    public OvenProgress State { get; private set; }

    // 开门时原版计时器可能还没在 Update 中停机。
    public static bool Running(bool isOn, bool doorOpen) => isOn && !doorOpen;

    public void Reset()
    {
        _completed = false;
        State = OvenProgress.Off;
    }

    public bool Tick(bool visible, bool kitchen, bool storage)
    {
        var previous = State;
        // 关闭仅隐藏本局结果，重新开放时不再结算。
        _completed |= visible && kitchen && storage;
        State = !visible ? OvenProgress.Off :
            _completed ? OvenProgress.Done :
            kitchen ? OvenProgress.Kitchen :
            storage ? OvenProgress.Storage : OvenProgress.Idle;
        return State != previous;
    }
}

internal sealed class ToiletGoal
{
    private ulong? _male, _female;

    public OvenProgress State => _male.HasValue
        ? _female.HasValue ? OvenProgress.ToiletsDone : OvenProgress.Male
        : _female.HasValue ? OvenProgress.Female : OvenProgress.Toilets;

    public int Remaining => (_male.HasValue ? 0 : 1) + (_female.HasValue ? 0 : 1);

    // 一局只抽一次。两项都能玩时等概率，原版洗手间任务优先。
    public static bool Draw(bool conflict, int nearby, bool ovensReady, Func<int, int> pick) =>
        !conflict && nearby >= 2 && (!ovensReady || pick(2) == 1);

    public bool Needs(bool male) => !(male ? _male : _female).HasValue;

    // 拒收时不动纸团。只有房主确认原物品已退场才记进度。
    public bool TryDrop(bool male, ulong paper, Func<bool> consume)
    {
        if (!Needs(male) || _male == paper || _female == paper || !consume())
            return false;
        if (male)
            _male = paper;
        else
            _female = paper;
        return true;
    }
}
