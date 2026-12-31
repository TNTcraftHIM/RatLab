using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Advanced;

/// <summary>放逐者落点圈的画面和声音。圈是头顶一盏灯在地上照出的圆，边上描一道发亮的细线。灯照原版手电抄，感叹号、烟和提示音都取原版的。</summary>
internal static class AimFx
{
    // 灯挂在落点正上方这么高，朝正下照。待试玩。
    private const float LampHeight = 1.75f;
    // 光斑边缘要硬，地砖上是一个清楚的圆。
    private const float EdgePercent = 95f;
    // 亮度取原版手电的 2 倍，是拍了 0.5、1、2 三档对比后定的。脚下的预览是同一盏灯的淡版，待试玩。
    private const float Brightness = 2f, PreviewDimmer = .35f;
    // 线宽占圈半径的一成，默认的圈上是 2 厘米。线高 6 毫米，贴着地看也有一道边。待试玩。
    private const float LineWidth = .1f, LineHeight = .006f;
    // 离镜头远了线按这个张角加高，约合 720p 画面上 2 个像素，远处和贴地看都不会细到断开。待试玩。
    private const float LineAngle = .004f;
    private const int Segments = 64;
    // 当场带走时圈只闪这么久。待试玩。
    private const float FlashSeconds = .3f;
    // 原版 AlertMessageElement 把感叹号画在标记点上方 0.25 米。
    private const float AlertLift = .25f;
    // 原版图标 70×70，在 3 米外和默认的圈差不多宽。缩小后立在圆心，圈的两边和近半边还看得见。待试玩。
    private const float AlertScale = .6f;

    private static GameObject _ring, _preview;
    private static Mesh _curb;
    private static Material _ink, _inkSoft;
    private static double _until;
    private static ChefController _owner;
    private static AlertMessageElement _alert;
    private static CanvasGroup _alertFade;
    private static Transform _alertSmall;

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
            _alert = NativeHud.RingAlert(spot, $"ratlab-ring-{cast.Actor}-{cast.Start:R}", (float)(cast.Start - now));
            _alertFade = _alert ? _alert.gameObject.AddComponent<CanvasGroup>() : null;
            if (_alert)
                Stand(_alert, spot);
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
            _preview = Build("RatLab · 放逐预览", chef, preview: true);
        Place(_preview, spot, radius, Brightness * PreviewDimmer);
    }

    internal static void Clear()
    {
        // 感叹号是原版界面上的东西，换局时让它自己收掉。
        if (_alert)
            _alert.MaxTime = 0;
        Object.Destroy(_ring);
        Object.Destroy(_preview);
        Object.Destroy(_ink);
        Object.Destroy(_inkSoft);
        Object.Destroy(_curb);
        _ring = _preview = null;
        _ink = _inkSoft = null;
        _curb = null;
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
            _ring = Build("RatLab · 放逐圈", chef, preview: false);
            _ring.AddComponent<Timer>();
        }
        Place(_ring, spot, radius, Brightness);
        _until = until;
        _owner = chef;
    }

    // 一个圈两样东西：头顶的灯和贴地的线。预览用同一盏灯调暗，线换成淡的。
    private static GameObject Build(string name, ChefController chef, bool preview)
    {
        if (!_curb)
        {
            _curb = Curb();
            _ink = Ink(chef, 200, 1f);
            _inkSoft = Ink(chef, 90, .6f);
        }
        var ring = new GameObject(name);

        // 灯照原版手电抄：颜色、色温、亮度和渲染层都一样。不投影子，桌面和桌下的地面都照得到，和判定的那根柱子一致。
        var source = chef.FlashlightLight;
        var lamp = new GameObject("Lamp");
        lamp.transform.SetParent(ring.transform, false);
        lamp.transform.localPosition = Vector3.up * LampHeight;
        lamp.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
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

        var line = new GameObject("Line");
        line.transform.SetParent(ring.transform, false);
        line.AddComponent<MeshFilter>().sharedMesh = _curb;
        var draw = line.AddComponent<MeshRenderer>();
        draw.sharedMaterial = preview ? _inkSoft : _ink;
        draw.shadowCastingMode = ShadowCastingMode.Off;
        draw.receiveShadows = false;
        return ring;
    }

    private static void Place(GameObject ring, Vector3 spot, float radius, float dimmer)
    {
        ring.transform.position = spot;
        var data = ring.transform.GetChild(0).GetComponent<HDAdditionalLightData>();
        // 锥角按地上的圆算：圆的半径除以灯高。
        data.SetSpotAngle(2f * Mathf.Atan(radius / LampHeight) * Mathf.Rad2Deg, EdgePercent);
        data.lightDimmer = dimmer;
        ring.transform.GetChild(1).localScale = new Vector3(radius, LineHeight, radius);
        Fit(ring.transform);
        ring.SetActive(true);
    }

    // 线的粗细每台电脑按自己的镜头算，只改高度，外沿不动。
    private static void Fit(Transform ring)
    {
        var line = ring.GetChild(1);
        var scale = line.localScale;
        scale.y = Mathf.Max(LineHeight, LineAngle * Vector3.Distance(GameCamera.instance.Cam.transform.position, ring.position));
        line.localScale = scale;
    }

    // 借厨师手电的原版材质，调成半透明的暖黄，自己发光。只画朝外的一面，线上不会叠出深浅两层。
    private static Material Ink(ChefController chef, byte alpha, float glow)
    {
        var material = FadedLit.Copy(chef.FlashlightLightOff);
        material.SetColor(FadedLit.Tint, new Color32(255, 176, 64, alpha));
        material.SetColor("_EmissiveColor", new Color(2f, .95f, .22f) * glow);
        return material;
    }

    // 半径 1 的一圈矮沿，截面是外壁、顶面、内壁三段，高 1，往地下再埋 2。外壁立在半径 1 的圆上，
    // 它的脚就是光圆的边，也就是画出来的圈的半径，从哪个角度看线的外沿都落在这个圆上。
    private static Mesh Curb()
    {
        float[] across = { 1f, 1f, 1f - LineWidth, 1f - LineWidth };
        float[] height = { -2f, 1f, 1f, -2f };
        var points = new Vector3[4 * (Segments + 1)];
        var triangles = new int[18 * Segments];
        for (int i = 0; i <= Segments; i++)
        {
            float angle = i * 2f * Mathf.PI / Segments;
            var side = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            for (int k = 0; k < 4; k++)
                points[4 * i + k] = side * across[k] + Vector3.up * height[k];
            // Unity 里顺时针的一面朝外。三段都按这个顺序，外壁朝外、顶面朝上、内壁朝圆心。
            for (int k = 0; k < 3 && i < Segments; k++)
            {
                int at = 6 * (3 * i + k), near = 4 * i + k, next = near + 4;
                triangles[at] = near;
                triangles[at + 1] = near + 1;
                triangles[at + 2] = next;
                triangles[at + 3] = near + 1;
                triangles[at + 4] = next + 1;
                triangles[at + 5] = next;
            }
        }
        var mesh = new Mesh { name = "RatLab · 圈线", vertices = points, triangles = triangles };
        mesh.RecalculateNormals();
        return mesh;
    }

    // 原版把图标的中心对在标记点上方 0.25 米，屏幕上的大小不随远近变。支点挪到底边、标记点下移 0.25 米，
    // 图标的下端就立在圆心的地面上。原版每帧改写图标自己的缩放，所以缩小套在外面一层上。
    private static void Stand(AlertMessageElement alert, Vector3 spot)
    {
        var icon = (RectTransform)alert.transform;
        if (!_alertSmall)
        {
            _alertSmall = new GameObject("RatLab · 圈上的感叹号", typeof(RectTransform)).transform;
            _alertSmall.SetParent(icon.parent, false);
            _alertSmall.localScale = Vector3.one * AlertScale;
        }
        icon.SetParent(_alertSmall, false);
        icon.pivot = new Vector2(.5f, 0f);
        alert.WorldPos = spot + Vector3.down * AlertLift;
    }

    private sealed class Timer : MonoBehaviour
    {
        private void Update()
        {
            if (!_owner || _owner.NetworkManager.ServerTime.Time >= _until)
                gameObject.SetActive(false);
            Fit(transform);
            if (!_alertFade)
                return;
            // 原版会把画面外的感叹号贴到屏幕边上当指向标。圈不在画面里时把它藏起来，提示音照常按距离衰减。
            var view = GameCamera.instance.Cam.WorldToViewportPoint(_alert.WorldPos + Vector3.up * AlertLift);
            _alertFade.alpha = view.z > 0 && view.x is >= 0 and <= 1 && view.y is >= 0 and <= 1 ? 1 : 0;
        }
    }
}
