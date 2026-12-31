namespace RatLab.Advanced;

internal static class PaperTaskRules
{
    // 次数由房主决定，各档难度都一样。间隔照原版服务铃，每只鼠各算各的。
    internal const int Pulls = 20;
    internal const float Interval = .5f;
    // 客机隔半秒按下的两次，路上会挤近几十毫秒。房主多收这么多，不白按一次。待试玩。
    internal const float Early = .1f;
}
