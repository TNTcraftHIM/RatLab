namespace RatLab.Advanced;

// Kitchen / Storage 标出正在运转的那一台。
internal enum OvenProgress { Off, Idle, Kitchen, Storage, Done }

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
