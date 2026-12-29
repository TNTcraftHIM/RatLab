using System;

namespace RatLab.Practice;

internal enum RopeKind { Low, Medium, High }
internal enum RopePace { Normal, Fast, Extreme }

internal sealed class RopeRound
{
    internal const int Count = 15, Limit = 3;
    internal const float Step = .46f, Front = 3.6f, Back = -1.7f;
    internal const float Radius = .04f, HighBottom = .30f;
    private const float Retreat = .26f;

    // 每根绳从前端起跑前的停顿。只变起跑节奏，飞到半路不变速。
    private static readonly float[] Rest = new float[Count]
    {
        .72f, .26f, .40f, .26f, .18f, .22f, .40f, .18f, .26f, .30f, .20f, .16f, .24f, .20f, .28f
    };

    private readonly RopeKind[] _kinds = new RopeKind[Count];
    private readonly float[] _tops = new float[Count];
    private readonly (float First, float Gain, float Wait, int MediumCm) _pace;
    private float _travel = -Rest[0], _lastFoot, _lastHead, _retreat;

    internal RopeRound(int seed, RopePace pace = RopePace.Fast)
    {
        Pace = pace;
        // 保留第一根出绳前的准备时间。极限档最短间隔仍有 .93 秒，满跳约 .79 秒。
        _pace = pace switch
        {
            RopePace.Normal => (2.6f, .22f, 1f, 90),
            RopePace.Fast => (2.8f, .27f, .9f, 97),
            RopePace.Extreme => (3f, .30f, .8f, 103),
            _ => throw new ArgumentOutOfRangeException(nameof(pace))
        };
        var random = new Random(seed);
        // 先轻跳两次，再练按住跳。余下两组各六根，三种绳各两根，跨组也不连出高绳。
        _kinds[2] = RopeKind.Medium;
        for (int start = 3; start < Count; start += 6)
        {
            for (int i = 0; i < 6; i++)
                _kinds[start + i] = (RopeKind)(i % 3);
            do
            {
                for (int i = start + 5; i > start; i--)
                {
                    int j = random.Next(start, i + 1);
                    (_kinds[i], _kinds[j]) = (_kinds[j], _kinds[i]);
                }
            }
            while (Repeats(start));
        }
        for (int i = 0; i < Count; i++)
        {
            _tops[i] = _kinds[i] switch
            {
                RopeKind.Low => random.Next(20, 25) / 100f,
                RopeKind.Medium => (_pace.MediumCm + random.Next(9)) / 100f,
                _ => random.Next(124, 133) / 100f
            };
        }
    }

    private bool Repeats(int start)
    {
        for (int i = start; i < start + 6; i++)
            if (_kinds[i] == _kinds[i - 1] && (_kinds[i] == RopeKind.High || _kinds[i] == _kinds[i - 2]))
                return true;
        return false;
    }

    internal RopePace Pace { get; }
    internal int Wave { get; private set; } = 1;
    internal int Resolved { get; private set; }
    internal int Misses { get; private set; }
    internal RopeKind Kind => _kinds[Wave - 1];
    internal RopeKind Cue => Fell || Resolved == Count ? Kind : _kinds[Resolved];
    internal float Top => _tops[Wave - 1];
    internal bool Fell => Misses == Limit;
    internal bool Won => !Fell && Resolved == Count && _retreat == 0f;
    internal float Speed => SpeedOf(Wave);
    internal float RopeZ => Math.Max(Back, Front - Speed * Math.Max(0f, _travel));
    internal float Offset => (_retreat / Retreat - Misses) * Step;

    private float SpeedOf(int wave) => _pace.First + _pace.Gain * (wave - 1);
    private float Crossing(int wave) => (Front + Step * Misses) / SpeedOf(wave);
    private float End => (Front - Back) / Speed;
    private float NextStart => End + Rest[Wave] * _pace.Wait;
    internal float UntilSweep => Fell || Resolved == Count ? 0f :
        (Resolved == Wave ? NextStart + Crossing(Wave + 1) : Crossing(Wave)) - _travel;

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
                // 只看交会瞬间的胶囊。悬空的高绳下能站鼠，上一跳已落地就不会碰头。
                float fraction = past / delta;
                float foot = footHeight + (_lastFoot - footHeight) * fraction;
                float head = headHeight + (_lastHead - headHeight) * fraction;
                Resolved++;
                if (foot < Top && (Kind != RopeKind.High || head > HighBottom))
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
