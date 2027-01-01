namespace RatLab.API;

/// <summary>
/// 由接管整局目标的插件实现。接管生效后，RatLab.Advanced 本局停用职业对抗和任务异化（包括扩展任务）。
/// 向餐厅任务池添加单个任务请用 <c>Tasks.Register</c>，无需实现此接口。
/// </summary>
public interface IGoalOverride
{
    /// <summary>设置页预览时是否选中了接管整局目标的玩法。实际开局以 <c>Active</c> 为准。</summary>
    bool Selected { get; }

    /// <summary>本局是否实际接管整组目标。请在房主触发 <c>Round.Started</c> 前确定结果。</summary>
    bool Active { get; }
}
