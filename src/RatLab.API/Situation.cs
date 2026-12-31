using System;

namespace RatLab.API;

/// <summary>
/// 一具身体此刻的情形，可以同时有几种。以后可能加值，
/// 所以只查自己要的那几位，别拿整个值和 <see cref="None"/> 比。昏迷不在这里，昏迷时谁都放不了技能。
/// </summary>
[Flags]
public enum Situation
{
    None = 0,
    /// <summary>被厨师抱着。老鼠默认放不了。</summary>
    Held = 1,
    /// <summary>在鼠笼里。老鼠默认放不了。</summary>
    Caged = 2,
    /// <summary>被鼠夹夹住或被守望者扣住。老鼠默认放不了。</summary>
    Trapped = 4,
    /// <summary>正在读条。老鼠默认放不了，免得误按打断手上的事。</summary>
    Busy = 8,
    /// <summary>在鼠洞口或正在穿洞。</summary>
    Tunnel = 16,
    /// <summary>躲在碗下或容器里。</summary>
    Covered = 32,
    /// <summary>老鼠叼着东西，或厨师抱着鼠、拿着东西。厨师默认放不了。</summary>
    Carrying = 64,
    /// <summary>离地。</summary>
    Airborne = 128,
    /// <summary>死后变成幽灵。放开它的职业，只在首次死亡后能放成一次。</summary>
    Ghost = 256,
    /// <summary>身体此刻不归他管，有人对它调过 <see cref="Round.Occupy"/>。谁都放不了，声明了也不放开。</summary>
    Away = 512
}
