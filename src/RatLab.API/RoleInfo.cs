using System;
using System.Collections.Generic;

namespace RatLab.API;

/// <summary>
/// 一个职业的登记表，交给 <see cref="Roles.Register"/>。登记时会复制一份，之后再改不生效。
/// 只有名字和词表必填，主动职业还要有 <see cref="Logic"/>。
/// </summary>
public sealed class RoleInfo
{
    /// <param name="name">小写字母、数字和连字符，同一个插件里不重复。它也是配置文件的节名，发布后别改。</param>
    /// <param name="words">要有 <c>名字</c>、<c>名字.use</c> 和每个数值的 <c>名字.键名</c>，<c>名字.tip</c> 可以不写。</param>
    public RoleInfo(string name, TextTable words)
    {
        Name = name;
        Words = words;
    }

    internal string Name { get; }
    internal TextTable Words { get; }

    /// <summary>给老鼠还是给厨师，默认 <see cref="RoleSide.Rats"/>。</summary>
    public RoleSide Side { get; set; } = RoleSide.Rats;

    /// <summary>老鼠怎么配队，默认 <see cref="RoleDuty.Support"/>。厨师不看。</summary>
    public RoleDuty Duty { get; set; } = RoleDuty.Support;

    /// <summary>开局至少几只鼠才抽，默认 1。普通鼠也算，中途离开不重算。</summary>
    public int MinRats { get; set; } = 1;

    /// <summary>同一局能不能发给几只鼠，默认不能。厨师不看。</summary>
    public bool Repeatable { get; set; }

    // 只由别的职业中途策反指派，不进设置页、不进开局抽签，也没有自己的开关。
    internal bool Recruited { get; set; }

    /// <summary>没有按键和冷却。<see cref="Logic"/> 照样可以写，但 <see cref="RoleLogic.Active"/> 一直是 false。</summary>
    public bool Passive { get; set; }

    /// <summary>冷却，单位是秒，从放成那一刻算。老鼠不填就没有冷却，厨师不填就用房主调的通用冷却。</summary>
    public RoleNumber Cooldown { get; set; }

    /// <summary>冷却由规则自己管：冷却中也会调 <c>OnUse</c>，放成后不自动计时，要自己写 <c>Wait</c>。</summary>
    public bool OwnCooldown { get; set; }

    /// <summary>持续时间，单位是秒，不填就是瞬发。</summary>
    public RoleNumber Duration { get; set; }

    /// <summary>用储备代替 <see cref="Cooldown"/> 和 <see cref="Duration"/>，填了它就不能再填那两项。</summary>
    public RoleReserve Reserve { get; set; }

    /// <summary>另外给房主调的数值，按填的顺序排在设置页上。冷却、持续时间和储备用到的不用再写一遍。</summary>
    public IReadOnlyList<RoleNumber> Numbers { get; set; } = Array.Empty<RoleNumber>();

    /// <summary>从默认挡住的情形里放开哪些。</summary>
    public Situation AllowWhile { get; set; }

    /// <summary>在默认之外再挡哪些。</summary>
    public Situation BlockWhile { get; set; }

    /// <summary>为每名抽到的玩家新建一份规则，每局一份，只在房主的电脑上调用。</summary>
    public Func<RoleLogic> Logic { get; set; }

    /// <summary>为抽到职业的本人新建一份画面，每局一份，只在他自己的电脑上调用。</summary>
    public Func<RoleView> View { get; set; }

    /// <summary>收到 <see cref="RoleLogic"/> 发来的通知时，在收到的那台电脑上调用一次。</summary>
    public Action<RoleSignal> Received { get; set; }
}
