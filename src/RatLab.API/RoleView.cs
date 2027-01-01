using System;
using Unity.Netcode;

namespace RatLab.API;

/// <summary>
/// 本人电脑上的手感和画面，每局一份。规则那边的字段在这里读不到，要用就让 <see cref="RoleLogic"/> 发通知过来。
/// 从 <see cref="OnStart"/> 到 <see cref="OnEnd"/> 之间才能用下面的受保护成员。
/// 这里抛出的异常只停掉这台电脑上这个职业的画面，规则照常。
/// </summary>
public abstract class RoleView
{
    private IRoleSeat _seat;

    private IRoleSeat Seat => _seat ??
        throw new InvalidOperationException($"{GetType().Name} is only connected from OnStart to OnEnd.");

    /// <summary>自己此刻控制的身体，可能是幽灵。还没开始时是 null。</summary>
    public PlayerController Player => _seat?.Player;

    /// <summary>自己活着的鼠身，否则是 null。</summary>
    public RatController Rat => Player is RatController rat && rat && rat.RatStateVar.Value != RatController.RatState.Dead
        ? rat : null;

    /// <summary>自己是厨师时的身体，否则是 null。</summary>
    public ChefController Chef => Player as ChefController;

    /// <summary>技能正在生效，由房主说了算。</summary>
    public bool Active => _seat != null && _seat.Active;

    /// <summary>还能持续几秒，和规则那边是同一份。</summary>
    public float Left => _seat?.Left ?? 0f;

    /// <summary>冷却还剩几秒，和规则那边是同一份。</summary>
    public float Wait => _seat?.Wait ?? 0f;

    /// <summary>自己此刻的情形。</summary>
    public Situation Situation => Round.SituationOf(Player);

    /// <summary>自己的水平推力加成，0.35 是 +35%。换职业或结束时自动归零。</summary>
    public float Boost { get; set; }

    /// <summary>这具身体此刻的情形，同 <see cref="Round.SituationOf"/>。</summary>
    protected Situation SituationOf(PlayerController player) => Round.SituationOf(player);

    /// <summary>本局的数值，已经除以 <c>scale</c>。只能读自己登记过的。</summary>
    protected float Number(RoleNumber number) => Seat.Number(number);

    /// <summary>在本机左下角显示词表里的一行，<c>{cooldown}</c> 这样的名字会换成本局数值。</summary>
    protected void Say(string key) => Seat.Say(key);

    /// <summary>发给自己的 <see cref="RoleLogic"/>，由那边的 <c>OnReceive</c> 收。给技能键以外的操作用。</summary>
    protected void Send(byte code) => Seat.Send(code, Array.Empty<byte>());

    /// <summary>发给自己的 <see cref="RoleLogic"/>，附带最多 256 字节的数据，超了抛异常。</summary>
    protected void Send<T>(byte code, in T data) where T : unmanaged => Seat.Send(code, RoleData.Pack(data));

    /// <summary>
    /// 准星周围 <paramref name="degrees"/> 度以内、<paramref name="metres"/> 米以内、看得见又合格的玩家，
    /// 取夹角最小的那个，没有就是 null。被别处拉走的人（<see cref="Situation.Away"/>）不算。
    /// 夹角从镜头量，距离是两人 <c>CharacterController.transform.position</c> 之间的，在 <c>OnUse</c> 里照样量就对得上。
    /// </summary>
    protected PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits) =>
        Seat.Nearest(degrees, metres, fits);

    /// <summary>抽到职业后调一次，这时本局数值已经到了。</summary>
    protected virtual void OnStart() { }

    /// <summary>自己的 <see cref="RoleLogic"/> 发来的通知，在 <see cref="RoleInfo.Received"/> 之后调。</summary>
    protected virtual void OnReceive(in RoleSignal signal) { }

    /// <summary>每帧一次，没在生效时也调。</summary>
    protected virtual void OnTick() { }

    /// <summary>职业结束时调一次，用来收掉自己放的画面和声音。</summary>
    protected virtual void OnEnd() { }

    /// <summary>现在按下去会选中谁，他身上会亮轮廓。每帧问一次，按下时发给房主。</summary>
    protected virtual NetworkObject Target() => null;

    /// <summary>
    /// 按住技能键瞄准、松开才放。按下的那一帧和按着的每一帧都以 <paramref name="held"/> 为 true 调一次，在 <see cref="OnTick"/> 之后，
    /// 预览画在这里。松开、作废或职业结束时以 false 再调一次，把预览收掉，这一次的返回值不看。点一下就松开也照样走一遍。
    /// </summary>
    /// <param name="held">键还按着，而且情形和冷却都允许放。</param>
    /// <returns>
    /// 按下那一帧返回 false，就照常一按就放，默认如此。返回 true 就先不放，等松开那一刻再调 <see cref="OnPress"/>，眼位和准星也取那一刻的。
    /// 按着的时候返回 false，或者情形、冷却变了，这一下就作废，要重新按。
    /// </returns>
    protected virtual bool OnAim(bool held) => false;

    /// <summary>
    /// 自己按下技能键的那一刻，在发给房主之前调，<see cref="OnAim"/> 等松开的职业是松开的那一刻。画面和声音在这里放，规则仍由 <c>OnUse</c> 判断。
    /// 只在这一下会发给房主时才调：情形不允许或还在冷却时不调，<see cref="RoleInfo.OwnCooldown"/> 的职业冷却中也调，
    /// 生效期间再按、放开 <see cref="Situation.Held"/> 的职业被抱着时按也调。<see cref="Blocked"/> 有原因时照样调，要不要拦由这里决定。
    /// </summary>
    /// <param name="target">进来时是 <see cref="Target"/> 选中的，可以换成别的，也可以换成 null。</param>
    /// <returns>返回 false 就不发，房主不知道按过，开局三选一也不会因此选定。</returns>
    protected virtual bool OnPress(ref NetworkObject target) => true;

    /// <summary>
    /// 自己的限制，返回原因的词表键，能放就返回 null。只管显示，规则要在 <c>OnUse</c> 里再判一次。
    /// 原因写在技能条上面一行，右侧先写 <see cref="Status"/>，没有才写「不能用」。情形不允许和冷却排在它前面，那时不问它。
    /// 生效中也不问，只写还剩多久，<see cref="RoleInfo.OwnCooldown"/> 的职业例外，它们生效中还能再按。
    /// </summary>
    protected virtual string Blocked() => null;

    /// <summary>技能条上面那一行，返回词表键。没有特别的事就返回 null，那一行空着，不要在这里介绍技能。</summary>
    protected virtual string Hint() => null;

    /// <summary>
    /// 换掉技能条右侧默认的文字，直接返回要写的短文字，不换就返回 null。
    /// 冷却、生效和 <see cref="Blocked"/> 有原因时都先用它，情形不允许时只写那个情形。
    /// 用储备的职业右侧一直写还剩几秒，这里返回的动作名只写在原版那一行按键上，生效时也写。
    /// </summary>
    protected virtual string Status() => null;

    /// <summary>
    /// 技能条填多满，0 是空，1 是满，超出的按最近的一头算。返回 null 就按默认画：生效时是剩余时间，冷却时是进度。
    /// 每帧问一次。
    /// </summary>
    protected virtual float? Fill() => null;

    /// <summary>技能条要不要亮成金色，默认跟着 <see cref="Active"/>。被动职业没有生效，靠它表示正在起作用。每帧问一次。</summary>
    protected virtual bool Glow() => Active;

    // 受保护的方法只有派生类能调，运行底子从下面这几个进来。
    internal void Connect(IRoleSeat seat) => _seat = seat;
    internal void Disconnect() => _seat = null;
    internal void RunStart() => OnStart();
    internal void RunReceive(in RoleSignal signal) => OnReceive(signal);
    internal void RunTick() => OnTick();
    internal void RunEnd() => OnEnd();
    internal NetworkObject AskTarget() => Target();
    internal bool AskAim(bool held) => OnAim(held);
    internal bool AskPress(ref NetworkObject target) => OnPress(ref target);
    internal string AskBlocked() => Blocked();
    internal string AskHint() => Hint();
    internal string AskStatus() => Status();
    internal float? AskFill() => Fill();
    internal bool AskGlow() => Glow();
}
