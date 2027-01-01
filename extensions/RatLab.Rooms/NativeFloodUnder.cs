using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>沉船餐厅里，镜头没进水面以下时整屏泛一点青，画面缓缓晃。只动本机画面，不影响走路和准星指的方向。</summary>
internal static class NativeFloodUnder
{
    internal const string VolumeName = "RatLab · Flood under water";

    // 都待试玩。变形大了会晕，从小的开始：练习副本里量过，屏宽 1280 时画面边缘每秒挪约 6 个像素，准星附近约 1 个。
    private const float Bend = .2f, Sway = .16f, SwayPeriod = 6f;
    // 过水面时用多少秒淡入淡出。
    private const float Fade = .2f;
    private static readonly Color Tint = new(.85f, .97f, 1f);

    private static Volume _volume;
    private static VolumeProfile _profile;
    private static LensDistortion _lens;
    private static float _time;

    internal static void Build(Transform parent)
    {
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.hideFlags = HideFlags.DontSave;
        _profile.Add<ColorAdjustments>().colorFilter.Override(Tint);
        _lens = _profile.Add<LensDistortion>();
        _lens.intensity.Override(Bend);
        _lens.center.Override(Vector2.one / 2f);
        foreach (var part in _profile.components)
            part.hideFlags = HideFlags.DontSave;
        _volume = new GameObject(VolumeName).AddComponent<Volume>();
        _volume.transform.SetParent(parent, false);
        _volume.isGlobal = true;
        _volume.priority = 110f;
        _volume.sharedProfile = _profile;
        _volume.weight = 0f;
        _time = 0f;
    }

    // 地板下的鼠道比水面低，但不算在水里。
    private static bool Under(Vector3 eye) =>
        NativeFloodedBistro.Aboard(eye) && eye.y > 0f && eye.y < NativeFloodedBistro.Surface(eye.z);

    internal static void Tick()
    {
        _time += Time.deltaTime;
        bool under = Under(GameCamera.instance.Cam.transform.position);
        _volume.weight = Mathf.MoveTowards(_volume.weight, under ? 1f : 0f, Time.deltaTime / Fade);
        // 变形的中心绕着屏幕中央慢慢转，看着就是画面在晃。
        float turn = 2f * Mathf.PI * _time / SwayPeriod;
        _lens.center.value = new Vector2(.5f + Sway * Mathf.Sin(turn), .5f + Sway * Mathf.Cos(turn * .7f));
    }

    internal static void Reset()
    {
        if (_profile)
        {
            foreach (var part in _profile.components)
                Object.Destroy(part);
            Object.Destroy(_profile);
        }
        _profile = null;
        _lens = null;
        _volume = null;
    }
}
