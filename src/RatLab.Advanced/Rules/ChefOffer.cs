using System;

namespace RatLab.Advanced;

/// <summary>第一项是已经生效的随机流派，只从同一开局池里再抽至多两个备选。</summary>
internal readonly struct ChefOffer
{
    private readonly ChefStyle _first, _second, _third;
    public int Count { get; }

    private ChefOffer(ChefStyle first, ChefStyle second, ChefStyle third)
    {
        _first = first;
        _second = second;
        _third = third;
        Count = third == ChefStyle.None ? 2 : 3;
    }

    public ChefStyle At(byte slot) => slot switch
    {
        1 when Count > 0 => _first,
        2 when Count > 0 => _second,
        3 when Count == 3 => _third,
        _ => ChefStyle.None
    };

    public static ChefOffer Draw(ChefStyle first, int rats, Func<int, int> pick, Func<ChefStyle, bool> enabled = null)
    {
        if (first == ChefStyle.None)
            return default;
        var pool = JobDraw.ChefPool(rats, enabled);
        if (!pool.Remove(first) || pool.Count == 0)
            return default;
        var second = JobDraw.Take(pool, pick);
        return new ChefOffer(first, second, pool.Count == 0 ? ChefStyle.None : JobDraw.Take(pool, pick));
    }

    public static ChefOffer Read(in Cast cast, ChefStyle fallback)
    {
        static bool Code(float value) => value == (int)ChefStyle.None || value == (int)value && JobDraw.EnabledByDefault((ChefStyle)value);
        if (cast.Kind != EffectKind.ChefChoice || cast.Yaw != 0 || fallback == ChefStyle.None ||
            cast.X != (int)fallback || !Code(cast.X) || !Code(cast.Y) || !Code(cast.Z) || cast.Y == (int)ChefStyle.None ||
            cast.X == cast.Y || cast.X == cast.Z || cast.Y == cast.Z)
            return default;
        return new ChefOffer(fallback, (ChefStyle)cast.Y, (ChefStyle)cast.Z);
    }
}
