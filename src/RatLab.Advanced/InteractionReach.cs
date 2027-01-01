using UnityEngine;

namespace RatLab.Advanced;

internal static class InteractionReach
{
    // 代抽按两只鼠实际的水平碰撞半径算。身子之间沿用 5 厘米间隙，待试玩。
    private const float ContactGap = .05f;

    internal static float ContactDistance(Bounds first, Bounds second) =>
        first.extents.x + second.extents.x + ContactGap;

    // 傀儡师和通灵师自动选附近的身体，沿用 1.0.0 两个控制器原点之间的距离，待试玩。
    internal const float BodySearch = .75f;
    internal const float BodySearchSquared = BodySearch * BodySearch;

    // 原版先选伤鼠。叫醒、拆夹和治疗再查两鼠的位置，沿用 1.0.0 上限，待试玩。
    private const float AssistLimit = .75f;

    internal static bool CanAssist(RatController helper, RatController target) =>
        Vector3.Distance(helper.CharacterController.transform.position, target.CharacterController.transform.position) <=
            Mathf.Max(AssistLimit, helper.MaxInteractDistance + helper.InteractRadius);

    // 厨师操作夹子和任务机关时，从镜头复核到交互点。沿用 1.0.0 的额外余量，待试玩。
    internal const float ChefUseSlack = .2f;
}
