using System;
using System.Collections.Generic;

namespace RatLab.Advanced;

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

internal sealed class ToiletGoal
{
    private readonly HashSet<ulong> _delivered = new();
    private bool _consuming;
    public int MaleCount { get; private set; }
    public int FemaleCount { get; private set; }
    public int Status => TaskProgress.ToiletCode(MaleCount, FemaleCount);

    public int Remaining => 2 * TaskProgress.PerToilet - MaleCount - FemaleCount;

    public bool Needs(bool male) => (male ? MaleCount : FemaleCount) < TaskProgress.PerToilet;
    public bool Delivered(ulong paper) => _delivered.Contains(paper);

    // 拒收时不动纸团。只有房主确认原物品已退场才记进度。
    public bool TryDrop(bool male, ulong paper, Func<bool> consume)
    {
        if (_consuming || !Needs(male) || Delivered(paper))
            return false;
        // 退场会同步触发网络回调。同一批回调只能提交当前这一团。
        _consuming = true;
        try
        {
            if (!consume())
                return false;
            _delivered.Add(paper);
            if (male)
                MaleCount++;
            else
                FemaleCount++;
            return true;
        }
        finally
        {
            _consuming = false;
        }
    }
}
