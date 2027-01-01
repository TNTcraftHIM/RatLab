using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>沉船餐厅的镜头进入水下时，场景渐渐泛青。只改本局自己的后处理，不动角色、镜头姿态和界面。</summary>
internal static class NativeFloodUnder
{
    internal const string VolumeName = "RatLab · Flood under water";

    // 沿用原有的淡入淡出时长，滤色取自水面透光的青色，减弱染色以保留暗处细节。
    private const float Fade = .2f;
    private static readonly Color Tint = new(.70f, 1f, 1f);
    private const float Bend = .1f, Sway = .08f, SwayPeriod = 6f;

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
        var holder = new GameObject(VolumeName);
        holder.transform.SetParent(parent, false);
        // 和原版镜头的暗角用同一层，不改相机的图层遮罩或任何原版配置。
        var camera = GameCamera.instance;
        if (camera && camera.VignetteVolume)
            holder.layer = camera.VignetteVolume.gameObject.layer;
        _volume = holder.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 110f;
        _volume.sharedProfile = _profile;
        _volume.weight = 0f;
        _time = 0f;
    }

    // 只看此帧镜头与水面三角形的位置。沿斜面走、跳进水里和水位涨过眼睛都走同一条路径。
    internal static void Tick(GameCamera camera)
    {
        if (!_volume || camera != GameCamera.instance)
            return;
        var game = GameManager.instance;
        if (!camera.Cam || !game || game.CurrentGameState.Value != GameState.InGame ||
            GameCanvas.instance && GameCanvas.instance.ShowLoadingScreen)
        {
            _volume.weight = 0f;
            return;
        }
        var eye = camera.Cam.transform.position;
        // 地板下只有连通积水的鼠道会进水。穿过洞口时仍按本帧实际波面淡入淡出。
        bool inside = eye.y > 0f || NativeFloodedBistro.FloodedTunnel(eye);
        float depth = inside && NativeFloodSurface.TryHeight(eye, out float height) ? height - eye.y : 0f;
        // 镜头刚没入就能看出水色，深过浪尖振幅后不再加重。
        float target = Mathf.Sqrt(Mathf.Clamp01(depth / NativeFloodSurface.WaveHeight));
        _volume.weight = Mathf.MoveTowards(_volume.weight, target, Time.deltaTime / Fade);
        if (_volume.weight == 0f)
            return;
        _time += Time.deltaTime;
        // 变形的中心绕着屏幕中央慢慢转，看着就是画面在晃。
        float turn = 2f * Mathf.PI * _time / SwayPeriod;
        _lens.center.value = new Vector2(.5f + Sway * Mathf.Sin(turn), .5f + Sway * Mathf.Cos(turn * .7f));
    }

    internal static void Reset()
    {
        // Destroy 要等帧末。先停用并断开配置，返厅当帧就撤掉水色。
        if (_volume)
        {
            _volume.weight = 0f;
            _volume.enabled = false;
            _volume.sharedProfile = null;
        }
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
