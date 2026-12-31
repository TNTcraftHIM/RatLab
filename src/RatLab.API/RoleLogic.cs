using System;

namespace RatLab.API;

/// <summary>
/// 职业的规则，只在房主的电脑上运行。每名抽到的玩家每局一份，状态写成普通字段就行，下一局自然清空。
/// 从 <see cref="OnStart"/> 到 <see cref="OnEnd"/> 之间才能用下面的受保护成员，构造函数里还读不到玩家和数值。
/// 这里抛出的异常会让这名玩家本局变成没有职业，对局继续。
/// </summary>
public abstract class RoleLogic
{
    private IRoleHost _host;

    private IRoleHost Host => _host ??
        throw new InvalidOperationException($"{GetType().Name} is only connected from OnStart to OnEnd.");

    /// <summary>他此刻控制的身体，可能是幽灵。断线或还没开始时是 null。</summary>
    public PlayerController Player => _host?.Player;

    /// <summary>活着的鼠身，否则是 null。复活后是新的身体。</summary>
    public RatController Rat => Player is RatController rat && rat && rat.RatStateVar.Value != RatController.RatState.Dead
        ? rat : null;

    /// <summary>厨师，否则是 null。</summary>
    public ChefController Chef => Player as ChefController;

    /// <summary>技能正在生效。被动职业一直是 false。</summary>
    public bool Active => _host != null && _host.Active;

    /// <summary>
    /// 还能持续几秒。在 <see cref="OnUse"/> 里写它可以换掉默认的持续时间，写成
    /// <see cref="float.PositiveInfinity"/> 就一直到自己收。<see cref="OnStop"/> 里读到的是停下时还剩多少，0 是时间用完。
    /// </summary>
    protected float Left { get => Host.Left; set => Host.Left = value; }

    /// <summary>
    /// 冷却还剩几秒，可以加减。写成 <see cref="float.PositiveInfinity"/> 就本局不能再放，适合一局一次的技能。
    /// 用储备的职业写不了。
    /// </summary>
    protected float Wait { get => Host.Wait; set => Host.Wait = value; }

    /// <summary>本局的冷却值。厨师没填时，是按开局鼠数算好的通用冷却。</summary>
    protected float Cooldown => Host.Cooldown;

    /// <summary>本局的数值，已经除以 <c>scale</c>。只能读自己登记过的。</summary>
    protected float Number(RoleNumber number) => Host.Number(number);

    /// <summary>这具身体此刻的情形，同 <see cref="Round.SituationOf"/>。</summary>
    protected Situation SituationOf(PlayerController player) => Round.SituationOf(player);

    /// <summary>
    /// 把一具身体拉去别处，在 <see cref="Release"/> 或 <see cref="OnEnd"/> 之前别的职业不能选它，它也放不了技能。
    /// 拉自己不会让自己收招。
    /// </summary>
    protected void Occupy(PlayerController player) => Host.Occupy(Given(player));

    /// <summary>还回 <see cref="Occupy"/> 拉走的身体。没拉过或已经不在场就什么都不做。</summary>
    protected void Release(PlayerController player) => Host.Release(Given(player));

    /// <summary>在本人左下角显示词表里的一行，按他的语言，<c>{cooldown}</c> 这样的名字会换成本局数值。</summary>
    protected void Say(string key) => Host.Say(key);

    /// <summary>
    /// 在 <see cref="OnUse"/> 里没放成时告诉本人为什么，写词表里的一行，技能条同时抖一下。
    /// 只在本人电脑上判断不出、要房主才知道的原因用它，写完照常返回 false。
    /// </summary>
    protected void Refuse(string key) => Host.Refuse(key);

    /// <summary>提前收招，当场就调 <see cref="OnStop"/>。没在生效时什么都不做。</summary>
    protected void Stop() => Host.Stop();

    /// <summary>通知本人。先到 <see cref="RoleInfo.Received"/>，再到他的 <see cref="RoleView"/>。</summary>
    protected void SignalSelf(byte code) => Host.SignalSelf(code, Array.Empty<byte>());

    /// <summary>通知本人，附带最多 256 字节的数据，超了抛异常。</summary>
    protected void SignalSelf<T>(byte code, in T data) where T : unmanaged => Host.SignalSelf(code, RoleData.Pack(data));

    /// <summary>通知一名玩家。已经不在场的人和没有电脑的机器厨师，发给他们的直接丢掉。</summary>
    protected void SignalTo(PlayerController player, byte code) => Host.SignalTo(Given(player), code, Array.Empty<byte>());

    /// <summary>通知一名玩家，附带最多 256 字节的数据，超了抛异常。</summary>
    protected void SignalTo<T>(PlayerController player, byte code, in T data) where T : unmanaged =>
        Host.SignalTo(Given(player), code, RoleData.Pack(data));

    /// <summary>通知房里每个人，包括本人和厨师。</summary>
    protected void SignalAll(byte code) => Host.SignalAll(code, Array.Empty<byte>());

    /// <summary>通知房里每个人，附带最多 256 字节的数据，超了抛异常。</summary>
    protected void SignalAll<T>(byte code, in T data) where T : unmanaged => Host.SignalAll(code, RoleData.Pack(data));

    /// <summary>抽到职业后调一次。这时全员都收到了本局数值，可以发通知。复活后不再调。</summary>
    protected virtual void OnStart() { }

    /// <summary>按下技能键，而且冷却好了、情形也允许。返回 false 表示没放成，不进冷却。</summary>
    protected virtual bool OnUse(in RoleUse use) => true;

    /// <summary>生效期间又按了一次。默认没反应，想提前收招就调 <see cref="Stop"/>。</summary>
    protected virtual void OnAgain(in RoleUse use) { }

    /// <summary>收到本人 <c>RoleView.Send</c> 发来的操作。内容来自他的电脑，要自己核对。</summary>
    protected virtual void OnReceive(in RoleSignal signal) { }

    /// <summary>从 <see cref="OnStart"/> 之后到 <see cref="OnEnd"/> 之前每帧一次，没在生效时也调。</summary>
    protected virtual void OnTick() { }

    /// <summary>生效过之后停下来时调一次，不管是时间用完、自己收还是被打断。</summary>
    protected virtual void OnStop() { }

    /// <summary>职业结束时调一次，只调一次：对局结束、断线、被换走或出错。还在生效的先调 <see cref="OnStop"/>。</summary>
    protected virtual void OnEnd() { }

    // 身体可能刚被销毁，那不是作者的错。没赋过值的才是。
    private static PlayerController Given(PlayerController player) => player is null
        ? throw new ArgumentNullException(nameof(player)) : player;

    // 受保护的方法只有派生类能调，运行底子从下面这几个进来。
    // 名字带 Run，免得自带职业在自己的程序集里起名时撞上。
    internal void Connect(IRoleHost host) => _host = host;
    internal void Disconnect() => _host = null;
    internal void RunStart() => OnStart();
    internal bool RunUse(in RoleUse use) => OnUse(use);
    internal void RunAgain(in RoleUse use) => OnAgain(use);
    internal void RunReceive(in RoleSignal signal) => OnReceive(signal);
    internal void RunTick() => OnTick();
    internal void RunStop() => OnStop();
    internal void RunEnd() => OnEnd();
}
