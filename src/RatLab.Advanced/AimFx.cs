using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Advanced;

/// <summary>放逐者落点圈的画面和声音。圈是头顶一盏灯在地上照出的圆，灯照原版手电抄，感叹号、烟和提示音都取原版的。</summary>
internal static class AimFx
{
    // 灯挂在落点正上方这么高，朝正下照。待试玩。
    private const float LampHeight = 1.75f;
    // 光斑边缘要硬，地砖上是一个清楚的圆。
    private const float EdgePercent = 95f;
    // 亮度取原版手电的 2 倍，是拍了 0.5、1、2 三档对比后定的。脚下的预览是同一盏灯的淡版，待试玩。
    private const float Brightness = 2f, PreviewDimmer = .35f;
    // 当场带走时圈只闪这么久。待试玩。
    private const float FlashSeconds = .3f;
    // 感叹号浮在圈的正上方。原版自己再抬 0.25 米，贴地的鼠抬眼就看得见。
    private const float AlertHeight = .15f;
    // 原版 AlertMessageElement 把感叹号画在标记点上方 0.25 米，判断在不在画面里要用同一个点。
    private const float AlertLift = .25f;

    private static GameObject _ring, _preview;
    private static double _until;
    private static ChefController _owner;
    private static AlertMessageElement _alert;
    private static CanvasGroup _alertFade;

    internal static void Play(Cast cast)
    {
        var game = GameManager.instance;
        if (!game || !GameCamera.instance)
            return;
        if (cast.Yaw == ExileRingSignal.Empty)
        {
            NativeHud.Say(NativeHud.Text["exile.empty"]);
            return;
        }
        ChefController chef = null;
        foreach (var player in game.AllPlayerControllers)
            if (player is ChefController cook && cook.IsSpawned && cook.NetworkObjectId == cast.Actor)
                chef = cook;
        if (!chef)
            return;
        var spot = new Vector3(cast.X, cast.Y, cast.Z);
        double now = chef.NetworkManager.ServerTime.Time;
        if (cast.Yaw == ExileRingSignal.Lit)
        {
            // 网络慢的客机可能在圈到点之后才收到，这时不再补亮，也不响警示音。
            if (!AimRules.RingLit(cast.Start, now))
                return;
            Light(chef, spot, cast.Start);
            _alert = NativeHud.RingAlert(spot + Vector3.up * AlertHeight, $"ratlab-ring-{cast.Actor}-{cast.Start:R}",
                (float)(cast.Start - now));
            _alertFade = _alert ? _alert.gameObject.AddComponent<CanvasGroup>() : null;
            return;
        }
        // 亮着的圈随带走熄灭。当场带走时圈还没亮过，只闪一下。
        if (_ring && _ring.activeSelf)
            _ring.SetActive(false);
        else
            Light(chef, spot, now + FlashSeconds);
        if (_alert)
            _alert.MaxTime = 0;
        WarpFx.At(spot);
        // 烟自带原版的噗声。再加一声原版的抓起声当作「带走」，待试听。
        FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/Pickup").Play(spot);
    }

    // 厨师技能就绪时，脚下的预览圈跟着准星走。它不标出任何一只鼠。
    internal static void Preview(ChefController chef)
    {
        float radius = chef ? AimRules.RingRadius(ExileAim.BodyRadius()) : 0;
        if (!(radius > 0) || !DuelAim.TryView(chef, out var view) ||
            !DuelAim.Ray(chef, view, out var origin, out var direction) ||
            !ExileAim.Spot(chef, origin, direction, preview: true, out var spot))
        {
            if (_preview)
                _preview.SetActive(false);
            return;
        }
        if (!_preview)
            _preview = Lamp("RatLab · 放逐预览", chef);
        Place(_preview, spot, radius, Brightness * PreviewDimmer);
    }

    internal static void Clear()
    {
        // 感叹号是原版界面上的东西，换局时让它自己收掉。
        if (_alert)
            _alert.MaxTime = 0;
        Object.Destroy(_ring);
        Object.Destroy(_preview);
        _ring = _preview = null;
        _alert = null;
        _alertFade = null;
        _owner = null;
        _until = 0;
    }

    private static void Light(ChefController chef, Vector3 spot, double until)
    {
        float radius = AimRules.RingRadius(ExileAim.BodyRadius());
        if (!(radius > 0))
            return;
        if (!_ring)
        {
            _ring = Lamp("RatLab · 放逐圈", chef);
            _ring.AddComponent<Timer>();
        }
        Place(_ring, spot, radius, Brightness);
        _until = until;
        _owner = chef;
    }

    // 灯照原版手电抄：颜色、色温、亮度和渲染层都一样。不投影子，桌面和桌下的地面都照得到，和判定的那根柱子一致。
    private static GameObject Lamp(string name, ChefController chef)
    {
        var source = chef.FlashlightLight;
        var lamp = new GameObject(name);
        lamp.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        var data = lamp.AddHDLight(LightType.Spot);
        source.GetComponent<HDAdditionalLightData>().CopyTo(data);
        var light = lamp.GetComponent<Light>();
        light.lightUnit = source.lightUnit;
        light.enableSpotReflector = source.enableSpotReflector;
        light.color = source.color;
        light.useColorTemperature = source.useColorTemperature;
        light.colorTemperature = source.colorTemperature;
        light.intensity = source.intensity;
        light.cullingMask = source.cullingMask;
        light.renderingLayerMask = source.renderingLayerMask;
        light.range = LampHeight + AimRules.SpotReach;
        data.EnableShadows(false);
        return lamp;
    }

    private static void Place(GameObject lamp, Vector3 spot, float radius, float dimmer)
    {
        lamp.transform.position = spot + Vector3.up * LampHeight;
        var data = lamp.GetComponent<HDAdditionalLightData>();
        // 锥角按地上的圆算：圆的半径除以灯高。
        data.SetSpotAngle(2f * Mathf.Atan(radius / LampHeight) * Mathf.Rad2Deg, EdgePercent);
        data.lightDimmer = dimmer;
        lamp.SetActive(true);
    }

    private sealed class Timer : MonoBehaviour
    {
        private void Update()
        {
            if (!_owner || _owner.NetworkManager.ServerTime.Time >= _until)
                gameObject.SetActive(false);
            if (!_alertFade)
                return;
            // 原版会把画面外的感叹号贴到屏幕边上当指向标。圈不在画面里时把它藏起来，提示音照常按距离衰减。
            var view = GameCamera.instance.Cam.WorldToViewportPoint(_alert.WorldPos + Vector3.up * AlertLift);
            _alertFade.alpha = view.z > 0 && view.x is >= 0 and <= 1 && view.y is >= 0 and <= 1 ? 1 : 0;
        }
    }
}
