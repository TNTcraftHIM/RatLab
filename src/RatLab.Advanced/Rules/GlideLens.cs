using System;

namespace RatLab.Advanced;

// 滑翔时本机镜头多加的视野和侧倾。只算画面，不碰速度和朝向。
internal struct GlideLens
{
    private const float ThirdPersonFov = 10f; // 飞到两倍巡航时，第三人称多几度视野。待试玩
    private const float FirstPersonFov = 6f;  // 第一人称多几度。待试玩
    private const float MaxTilt = 5f;         // 转弯时镜头最多侧倾几度。待试玩
    private const float FullBank = 65f;       // 身体倾到几度时镜头侧倾到底，约等于急转的上限。待试玩
    private const float Smooth = .15f;        // 视野和侧倾跟上动作的秒数。待试玩
    private const float Release = .2f;        // 落地或收翼后，最多几秒复原。待试玩

    private float _rush, _tilt;

    public bool Active => _rush != 0f || _tilt != 0f;

    // 绕视线转的角度。向右转弯时右侧压低，对应 Unity 的负 z。
    public float Roll => -MaxTilt * _tilt;

    public float Fov(bool firstPerson) => _rush * (firstPerson ? FirstPersonFov : ThirdPersonFov);

    // pace 是当前速度除以巡航速度，bank 是转弯倾角（度，向右为正）。
    public void Step(bool gliding, float pace, float bank, float dt)
    {
        if (!gliding)
        {
            _rush = Fade(_rush, dt / Release);
            _tilt = Fade(_tilt, dt / Release);
            return;
        }
        float blend = 1f - (float)Math.Exp(-dt / Smooth);
        _rush += (Clamp(pace - 1f, 0f, 1f) - _rush) * blend;
        _tilt += (Clamp(bank / FullBank, -1f, 1f) - _tilt) * blend;
    }

    // 匀速退回零。指数逼近到 0.2 秒时还剩两成多，做不到按时复原。
    private static float Fade(float value, float step) => value - Clamp(value, -step, step);

    private static float Clamp(float value, float low, float high) => Math.Min(high, Math.Max(low, value));
}
