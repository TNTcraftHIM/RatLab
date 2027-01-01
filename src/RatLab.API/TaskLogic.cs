using System;

namespace RatLab.API;

/// <summary>本局餐厅任务的完成判定，只在房主端运行。</summary>
public abstract class TaskLogic : IDisposable
{
    internal Func<bool> IsLive { get; set; }

    /// <summary>
    /// 事件回调累计进度前先检查此属性。只有本局任务已揭晓、未锁定且尚未判定完成时才为 true。
    /// 构造时规则尚未激活，开始释放后也返回 false。
    /// </summary>
    protected bool CanProgress => IsLive?.Invoke() == true;

    /// <summary>
    /// 当前任务已揭晓且没有锁定时检查完成条件。完成时返回 true 并给出完成者，否则返回 false。
    /// 房主在原版结算循环之外轮询。框架记住第一次成功，扣星和署名由原版处理。
    /// </summary>
    public abstract bool TryComplete(GameManager game, out PlayerController completedBy);

    /// <summary>任务已结算、被替换或对局结束时，解除事件订阅并收回临时物件。</summary>
    public virtual void Dispose() { }
}
