namespace RatLab.API;

/// <summary>由接管整组对局目标的插件实现。设置只作预览，房主开局时按实际结果判断。</summary>
public interface IGoalOverride
{
    bool Selected { get; }
    bool Active { get; }
}
