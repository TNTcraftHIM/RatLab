namespace RatLab.Advanced;

/// <summary>一枚旧印只认当时的身体和控制者。复活、换身或交还物权时不能把它转给别人。</summary>
internal readonly struct HuntSource
{
    public readonly RatController Body;
    public readonly ulong Actor, Owner;
    private readonly ulong _controller;

    public HuntSource(RatController rat)
    {
        Body = rat;
        Actor = rat.NetworkObjectId;
        Owner = Plugin.Seat(rat);
        _controller = rat.ControllingClientIdVar.Value;
    }

    // 客机没有房主的在线名单，只按原版的控制者查当前身体。陪练共用本机所有权，由各自席位区分。
    public bool Current => Body && Body.IsSpawned && Body.NetworkObjectId == Actor && Plugin.Seat(Body) == Owner &&
        _controller != RatStatus.Parked && Body.ControllingClientIdVar.Value == _controller &&
        (Body.IsServer ? RatStatus.CurrentBody(Body) :
            _controller == Owner && GameManager.instance.GetControlledPlayerControllerForClient(Owner) == Body) &&
        Body.RatStateVar.Value != RatController.RatState.Dead && !Body.IsHeldByChef && !Body.IsInCage() &&
        !Shepherd.IsMole(Owner) && !Puppet.IsShell(Body);

    // 只在取样时检查是否能定位。跳跃会打断后续留印，不影响已分析的身体。
    public static bool Detectable(RatController rat) =>
        RatStatus.CanLocate(rat) && rat.CharacterController && rat.CharacterController.enabled &&
        rat.TeleporterFadeProgress <= .05f && !(rat.HideInObjectHelper && rat.HideInObjectHelper.IsInObject) &&
        !rat.GetCurrentDeathZone();
}
