namespace RatLab.Advanced;

/// <summary>枪手的激光和决斗弹都是有粗细的线。鼠身露在外面的部分沾到线就算，按离中线的距离判。</summary>
internal static class BeamRules
{
    // 激光粗 3 个身位。放逐者的圈画两个身位、沾边就算，合起来也是 3 个。待试玩。
    internal const float Bodies = 3f;
    // 激光亮这么久，灭的那一刻把人拉进决斗。短到打断不了追逐，长到看得清射中了谁。待试玩。
    internal const float Seconds = .25f;
    // 决斗弹比原版的细线粗 8 厘米。房主只说「宽一点点」（#14636），这个数待试玩。
    internal const float BulletRadius = .08f;
    // 客机射中的鼠到了房主这边可能已挪开。冲刺 1.68 米/秒，0.3 秒走 0.5 米。待试玩。
    private const float HostSlack = .5f;

    // body 是鼠的角色半径，一个身位是它的两倍，所以半径 = 身位数 × 鼠的半径。
    internal static float Radius(float body) => Bodies * body;
    internal static float HostReach(float body) => Radius(body) + HostSlack;

    internal static bool Touches(float offset, float radius) => offset <= radius;

    // 沾到几只时取离准星最近的，一样偏取近的，再取编号小的。取整到 0.1 毫米，消掉左右对称时的浮点尾差。
    internal static (int Offset, int Depth, ulong Id) Rank(float offset, float depth, ulong id) =>
        ((int)(offset * 10000f + .5f), (int)(depth * 1000f + .5f), id);

    // 射中的激光亮满再灭，落空的马上开始变暗。1 是最亮。
    internal static float Glow(float age, bool hit)
    {
        float left = 1f - age / Seconds;
        if (left <= 0f)
            return 0f;
        float gone = 1f - left;
        return hit ? 1f - gone * gone * gone * gone : left * left;
    }
}
