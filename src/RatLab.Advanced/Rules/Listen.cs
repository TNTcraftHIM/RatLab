namespace RatLab.Advanced;

/// <summary>循声者本局锁定的六项时长，开局由房主按登记表数值交给监听计时器。</summary>
internal readonly struct ListenTimings
{
    internal readonly float Windup;
    internal readonly float ScanSeconds;
    internal readonly float FollowWindow;
    internal readonly float FollowWindup;
    internal readonly float RootSeconds;
    internal readonly float MarkerSeconds;

    internal ListenTimings(float windup, float scanSeconds, float followWindow,
        float followWindup, float rootSeconds, float markerSeconds)
    {
        Windup = windup;
        ScanSeconds = scanSeconds;
        FollowWindow = followWindow;
        FollowWindup = followWindup;
        RootSeconds = rootSeconds;
        MarkerSeconds = markerSeconds;
    }
}

/// <summary>首声按服务器时间依次预警、监听，第二声在预警结束时直接结算。</summary>
internal sealed class Listen
{
    private readonly ListenTimings _timings;

    internal Listen(ListenTimings timings) => _timings = timings;

    public int Sequence { get; private set; }
    public Cue Stage { get; private set; }
    public bool Pending => Stage != Cue.None;
    public double Until { get; private set; }
    public bool Follow { get; private set; }
    public double FollowUntil { get; private set; }
    public double RootUntil { get; private set; }

    public bool CanFollow(double now, bool hit) =>
        hit && Sequence > 0 && !Follow && Stage is Cue.Listening or Cue.None && now < FollowUntil;

    public bool Expired(double now, bool hit) =>
        !Pending && now >= Until && (!hit || now >= (Follow ? RootUntil : FollowUntil));

    // 同局换厨师身体时停止当前效果，保留已经发出的序号和追加冷却。
    public void Cancel()
    {
        Stage = Cue.None;
        Until = FollowUntil = RootUntil = 0;
    }

    public bool TryBegin(double now)
    {
        if (Pending)
            return false;
        Begin(now, false);
        return true;
    }

    public bool TryFollow(double now, bool hit)
    {
        if (!CanFollow(now, hit))
            return false;
        Begin(now, true);
        return true;
    }

    private void Begin(double now, bool follow)
    {
        Follow = follow;
        Stage = follow ? Cue.FollowWindup : Cue.Windup;
        Until = now + (follow ? _timings.FollowWindup : _timings.Windup);
        FollowUntil = follow ? 0 : Until + _timings.ScanSeconds + _timings.FollowWindow;
        RootUntil = 0;
        Sequence++;
    }

    public (Cue Cue, double Until) Feedback(bool chef, bool hit)
    {
        // 首次听见就给厨师追加提示。未按第二声时，其他鼠仍在原定监听期内。
        if (Pending && !(Stage == Cue.Listening && hit))
            return (Stage, Until);
        if (!hit)
            return (chef ? Cue.Miss : Cue.Quiet, Until);
        if (Follow)
            return (Cue.Rooted, chef ? Until : RootUntil);
        return (chef ? Cue.Heard : Cue.Detected, FollowUntil);
    }

    public bool Advance(double now)
    {
        if (!Pending || now < Until)
            return false;

        if (Stage == Cue.Windup)
        {
            Stage = Cue.Listening;
            Until += _timings.ScanSeconds;
            // 房主卡顿跨过整段监听时，不能用结束后的移动补判。
            if (now < Until)
                return true;
        }
        Stage = Cue.None;
        if (Follow)
        {
            // 第二声在这次实际取样时才开始定身。
            RootUntil = now + _timings.RootSeconds;
            Until = now;
        }
        Until += _timings.MarkerSeconds;
        return true;
    }

    // 走动也会触发。原版同步速度仅取地面水平分量，略过静止时的微小抖动。
    public static bool Footstep(bool grounded, float velocityX, float velocityZ)
    {
        float speedSquared = velocityX * velocityX + velocityZ * velocityZ;
        return grounded && speedSquared > .05f * .05f && speedSquared < float.PositiveInfinity;
    }

    // 受伤痛叫沿用原来的速度门槛。
    public static bool Audible(float velocityX, float velocityZ) =>
        velocityX * velocityX + velocityZ * velocityZ > 0.5f * 0.5f;
}
