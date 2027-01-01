using UnityEngine;

namespace RatLab.Advanced;

/// <summary>
/// 挂在洗手间抽纸架上的原版交互组件。准星、距离、改键和右下角那行提示都由原版处理。
/// 它没有联网身份，按下时只发模组自己的请求，不能调用基类的 RPC。
/// </summary>
internal sealed class PaperDispenser : Interactable
{
    private float _readyAt;

    // 跟原版服务铃一样，抽完一张后提示收起半秒。
    public override bool CanBeInteractedBy(PlayerController po) =>
        po is RatController && Time.time >= _readyAt && PaperTask.CanPull;

    public override string GetText(PlayerController po) => PaperTask.Open ? TaskBook.PaperPrompt : TaskBook.TakePaperPrompt;

    public override void CompleteInstantInteraction(PlayerController po)
    {
        _readyAt = Time.time + PaperTaskRules.Interval;
        Session.RequestPaper(po.NetworkObjectId);
    }

    // 纸架有半米多高，从架子边上够到时离中心还很远，按最近的一处算。
    internal Vector3 Closest(Vector3 from) => allColliders[0].bounds.ClosestPoint(from);

    // 和飘纸一样沿纸架的 -X 朝室内出纸，留出纸团的碰撞空间。
    internal Vector3 Outlet => Closest(transform.position - transform.right) - transform.right * .15f;
}
