using System;

namespace RatLab.Advanced;

internal enum RopePace { Normal, Fast, Extreme }

internal sealed class RopeRound
{
    internal const int Count = 15, Limit = 3;
    internal const float Step = .46f, Front = 3.6f, Back = -1.7f;
    internal const float Radius = .04f;
    private const float Retreat = .26f;

    // 每根绳从前端起跑前的停顿。只变起跑节奏，飞到半路不变速。
    private static readonly float[] Rest = new float[Count]
    {
        .72f, .26f, .40f, .26f, .18f, .22f, .40f, .18f, .26f, .30f, .20f, .16f, .24f, .20f, .28f
    };

    private readonly float[] _tops = new float[Count];
    private readonly (float First, float Gain, float Wait, float StartMargin) _pace;
    private float _travel = -Rest[0], _lastFoot, _lastHead, _retreat;

    internal RopeRound(int seed, RopePace pace = RopePace.Fast, bool gap = false)
    {
        Pace = pace;
        Gap = gap;
        // 保留第一根出绳前的准备时间。极限档最短间隔仍有 .93 秒，满跳约 .79 秒。
        _pace = pace switch
        {
            RopePace.Normal => (2.6f, .22f, 1f, .30f),
            RopePace.Fast => (2.8f, .27f, .9f, .24f),
            RopePace.Extreme => (3f, .30f, .8f, .19f),
            _ => throw new ArgumentOutOfRangeException(nameof(pace))
        };

        var random = new Random(seed);
        float Height(float min, float max) => (float)(min + (max - min) * random.NextDouble());
        if (gap)
        {
            // 实测轻跳脚底约 .49 米，满跳约 1.16 米。分段抽取穿过缝中心时的脚高，再打乱顺序。
            const float step = (1.14f - .48f) / Count;
            for (int i = 0; i < Count; i++)
                _tops[i] = Height(.48f + step * i, .48f + step * (i + 1));
        }
        else
        {
            // 站立头顶约 .21 米。避开既跳不过又钻不下的高度，至少三根过头绳。
            int jumps = Count - random.Next(Limit, 6);
            _tops[0] = Height(.20f, .40f);
            _tops[1] = Height(1.05f, 1.11f);
            for (int i = 2; i < Count; i++)
                _tops[i] = i < jumps ? Height(.20f, 1.11f) : Height(1.24f, 1.32f);
        }
        for (int i = Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (_tops[i], _tops[j]) = (_tops[j], _tops[i]);
        }
        if (gap)
        {
            for (int i = 0; i < Count; i++)
                _tops[i] -= Margin(i + 1);
        }
    }

    internal RopePace Pace { get; }
    internal bool Gap { get; }
    internal int Wave { get; private set; } = 1;
    internal int Resolved { get; private set; }
    internal int Misses { get; private set; }
    internal float Top => _tops[Wave - 1];
    internal float Bottom => Gap ? 0f : Math.Max(0f, Top - 1f);
    internal float Ceiling => Gap ? Top + .20f + 2f * Margin(Wave) : float.PositiveInfinity;
    internal bool Fell => Misses == Limit;
    internal bool Won => !Fell && Resolved == Count && _retreat == 0f;
    internal float Speed => SpeedOf(Wave);
    internal float RopeZ => Math.Max(Back, Front - Speed * Math.Max(0f, _travel));
    internal float Offset => (_retreat / Retreat - Misses) * Step;

    // 缝宽留足 .20 米鼠身和上下两份余量。同一组飞行期间高度不变。
    private float Margin(int wave) => _pace.StartMargin - .08f * (wave - 1) / (Count - 1);
    private float SpeedOf(int wave) => _pace.First + _pace.Gain * (wave - 1);
    private float Crossing(int wave) => (Front + Step * Misses) / SpeedOf(wave);
    private float End => (Front - Back) / Speed;
    private float NextStart => End + Rest[Wave] * _pace.Wait;

    // 先前的退格必在下根绳到达前走完。每根绳只在越过当前落脚点的瞬间判一次。
    internal void Tick(float delta, float footHeight, float headHeight)
    {
        if (delta <= 0f)
            return;

        _retreat = Math.Max(0f, _retreat - delta);
        _travel += delta;
        while (!Fell)
        {
            if (Resolved < Wave)
            {
                float past = _travel - Crossing(Wave);
                // 跨波的两次单精度减法在恰好抵达时可能剩下不足一微秒。
                if (past < -.000001f)
                    break;
                past = Math.Max(0f, past);
                // 上下两沿共用同一时刻的胶囊，一组只绊一次。
                float fraction = past / delta;
                float foot = footHeight + (_lastFoot - footHeight) * fraction;
                float head = headHeight + (_lastHead - headHeight) * fraction;
                Resolved++;
                if (Gap ? foot < Top || head > Ceiling : foot < Top && head > Bottom)
                {
                    Misses++;
                    _retreat = Math.Max(0f, Retreat - past);
                }
            }
            if (Fell || Wave == Count || _travel < End)
                break;
            _travel -= NextStart;
            Wave++;
        }
        _lastFoot = footHeight;
        _lastHead = headHeight;
    }
}
