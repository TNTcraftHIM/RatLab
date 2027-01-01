using RatLab.API;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Advanced;

/// <summary>放逐者和赌徒共用圈的颜色、感叹号和原版提示音。放逐者的小圈用手电照亮落点，赌徒的大圈见 GambleFloor。</summary>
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
    private static bool _gamble;
    private static Bounds _origin;
    private static AlertMessageElement _alert;
    private static CanvasGroup _alertFade;
    private static Transform _alertSmall;

    internal static bool GambleLit(ChefController chef) => _gamble && _ring && _ring.activeSelf && chef &&
        _owner == chef && chef.IsSpawned && AimRules.RingLit(_until, chef.NetworkManager.ServerTime.Time);

    // 原版维护本机正在读条的对象。只有房主结算远端玩家时才需遍历场景。
    internal static bool GambleThreatens(RatController rat) => GambleLit(_owner) &&
        Gamble.CanDraw(rat, _origin, (int)Gambler.RingRadius) && !rat.GetCurrentInteractable();

    internal static void Play(Cast cast)
    {
        var game = GameManager.instance;
        if (!game || !GameCamera.instance || !GameCamera.instance.Cam)
            return;
        bool gamble = cast.Kind == EffectKind.GambleRing;
        if (cast.Yaw == ExileRingSignal.Empty)
        {
            if (!gamble)
                NativeHud.Say(Exiler.Text["exile.empty"]);
            else if (_gamble && _owner && _owner.NetworkObjectId == cast.Actor)
                Hide();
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
            // 过期的圈不补亮。同一轮赌徒预警也不能重建图标、再响一次。
            if (!AimRules.RingLit(cast.Start, now) || (gamble && _gamble && _owner == chef && _until == cast.Start))
                return;
            float radius = gamble ? Gambler.RingRadius : Exiler.RingRadius;
            if (!Light(chef, spot, cast.Start, radius, gamble))
                return;
            if (!gamble || LocalRatThreatened())
                ShowAlert(spot, cast.Start - now);
            return;
        }
        if (cast.Yaw != ExileRingSignal.Taken)
            return;
        // 放逐者当场带走时只闪一下。赌徒总是先亮圈，带走的坐标是鼠的位置，不能再在那里闪一圈。
        if (_ring && _ring.activeSelf && _owner == chef && _gamble == gamble)
            Hide();
        else if (!gamble)
            Light(chef, spot, now + FlashSeconds, Exiler.RingRadius, false);
        // 猜碗时本人由 DuelView.MoveRat、旁人由 AwaySign 出烟和噗声。这里共用额外的抓起声。
        if (!gamble)
            WarpFx.At(spot);
        FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/Pickup").Play(spot);
    }

    private static bool LocalRatThreatened() => GameManager.instance &&
        GameManager.instance.GetControlledPlayerController() is RatController rat && rat &&
        rat.IsOwner && rat.IsControlled && GambleThreatens(rat);

    private static void ShowAlert(Vector3 spot, double left)
    {
        _alert = NativeHud.RingAlert(spot, $"{NativeHud.Ring}{_owner.NetworkObjectId}-{_until:R}", (float)left);
        if (!_alert)
            return;
        _alertFade = _alert.gameObject.AddComponent<CanvasGroup>();
        Stand(_alert, spot);
    }

    // 按住技能键时只给厨师本人看。放逐者的淡光圈跟着准星走，赌徒的圈线跟着脚下走。都不标出任何一只鼠。
    internal static void Preview(ChefController chef, bool gamble = false)
    {
        float radius = !chef ? 0 : gamble ? Gambler.RingRadius : Exiler.RingRadius;
        if (!(radius > 0) || !Spot(chef, gamble, out var spot))
        {
            if (_preview)
                _preview.SetActive(false);
            return;
        }
        // 开局三选一换了流派，上一种预览还留着。
        if (_preview && _preview.TryGetComponent<GambleFloor>(out _) != gamble)
        {
            Object.Destroy(_preview);
            _preview = null;
        }
        if (!_preview)
            _preview = Build(gamble ? "RatLab · 赌徒预览" : "RatLab · 放逐预览", chef, preview: true, gamble);
        if (gamble)
            _preview.GetComponent<GambleFloor>().Trace(radius);
        Place(_preview, spot, radius, gamble ? 0f : Brightness * PreviewDimmer);
    }

    // 现在松开，圈会落在哪。赌徒的圆心和房主起手时取的是同一点。
    private static bool Spot(ChefController chef, bool gamble, out Vector3 spot)
    {
        spot = default;
        if (!gamble)
            return DuelAim.TryView(chef, out var view) && DuelAim.Ray(chef, view, out var origin, out var direction) &&
                ExileAim.Spot(chef, origin, direction, preview: true, out spot);
        var body = chef.CharacterController.bounds;
        spot = new Vector3(body.center.x, body.min.y, body.center.z);
        return true;
    }

    private static void Hide()
    {
        if (_ring)
            _ring.SetActive(false);
        if (_alertFade)
            _alertFade.alpha = 0;
        if (_alert)
            _alert.MaxTime = 0;
        _alert = null;
        _alertFade = null;
        _owner = null;
        _until = 0;
    }

    internal static void Clear()
    {
        Hide();
        if (_alertSmall)
            Object.Destroy(_alertSmall.gameObject);
        _alertSmall = null;
        Object.Destroy(_ring);
        Object.Destroy(_preview);
        Object.Destroy(_ink);
        Object.Destroy(_inkSoft);
        Object.Destroy(_curb);
        _ring = _preview = null;
        _ink = _inkSoft = null;
        _curb = null;
        _gamble = false;
    }

    private static bool Light(ChefController chef, Vector3 spot, double until, float radius, bool gamble)
    {
        if (!(radius > 0) || !chef.FlashlightLightOff || gamble && !chef.CharacterController)
            return false;
        Hide();
        if (_ring && _gamble != gamble)
        {
            Object.Destroy(_ring);
            _ring = null;
        }
        _gamble = gamble;
        if (!_ring)
        {
            _ring = Build(gamble ? "RatLab · 赌徒圈" : "RatLab · 放逐圈", chef, preview: false, gamble: gamble);
            _ring.AddComponent<Timer>();
        }
        if (gamble)
        {
            // 圆心是房主发来的起手位置，身高取这具身体，拼出房主抽人用的那个包围盒。
            var body = chef.CharacterController.bounds.size;
            _origin = new Bounds(spot + Vector3.up * body.y * .5f, body);
            var floor = _ring.GetComponent<GambleFloor>();
            floor.Show(spot, radius, _origin.extents.y);
            // 此帧可能已过 Update。激活前就按剩余时间摆好前沿，复用时也重设贴图。
            Sweep(floor, radius, until - chef.NetworkManager.ServerTime.Time);
        }
        Place(_ring, spot, radius, gamble ? 0f : Brightness);
        _until = until;
        _owner = chef;
        return true;
    }

    private static void Sweep(GambleFloor floor, float radius, double left) =>
        floor.Sweep(1f - (float)(left / Gambler.RingSeconds), radius);

    private static GameObject Build(string name, ChefController chef, bool preview, bool gamble = false)
    {
        if (!_ink)
        {
            _ink = Ink(chef, 200, 1f);
            _inkSoft = Ink(chef, 90, .6f);
        }
        if (gamble)
            return GambleFloor.Build(name, preview ? _inkSoft : _ink, preview);
        if (!_curb)
            _curb = Curb();
        var ring = new GameObject(name);
        AddLamp(ring, chef);
        var line = new GameObject("Line");
        line.transform.SetParent(ring.transform, false);
        line.AddComponent<MeshFilter>().sharedMesh = _curb;
        var draw = line.AddComponent<MeshRenderer>();
        draw.sharedMaterial = preview ? _inkSoft : _ink;
        draw.shadowCastingMode = ShadowCastingMode.Off;
        draw.receiveShadows = false;
        return ring;
    }

    private static void AddLamp(GameObject ring, ChefController chef)
    {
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
    }

    private static void Place(GameObject ring, Vector3 spot, float radius, float dimmer)
    {
        ring.transform.position = spot;
        if (dimmer > 0f)
        {
            var data = ring.transform.GetChild(0).GetComponent<HDAdditionalLightData>();
            // 锥角按地上的圆算：圆的半径除以灯高。
            data.SetSpotAngle(2f * Mathf.Atan(radius / LampHeight) * Mathf.Rad2Deg, EdgePercent);
            data.lightDimmer = dimmer;
        }
        if (ring.TryGetComponent<GambleFloor>(out var floor))
            floor.Fit(GameCamera.instance.Cam.transform.position);
        else
        {
            ring.transform.GetChild(1).localScale = new Vector3(radius, LineHeight, radius);
            Fit(ring.transform);
        }
        ring.SetActive(true);
    }

    // 线的粗细每台电脑按自己的镜头算，只改高度，外沿不动。两种圈都用这一条。
    internal static float LineRise(float distance) => Mathf.Max(LineHeight, LineAngle * distance);

    private static void Fit(Transform ring)
    {
        var line = ring.GetChild(1);
        var scale = line.localScale;
        scale.y = LineRise(Vector3.Distance(GameCamera.instance.Cam.transform.position, ring.position));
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
            double left = _owner && _owner.IsSpawned ? _until - _owner.NetworkManager.ServerTime.Time : 0d;
            if (left <= 0 || !GameCamera.instance || !GameCamera.instance.Cam)
            {
                Hide();
                return;
            }
            if (TryGetComponent<GambleFloor>(out var floor))
            {
                floor.Fit(GameCamera.instance.Cam.transform.position);
                Sweep(floor, Gambler.RingRadius, left);
                // 地圈始终可见。离开危险区只藏图标，重新进圈时复用它，不再播放警报。
                if (!LocalRatThreatened())
                {
                    if (_alertFade)
                        _alertFade.alpha = 0;
                    return;
                }
                if (ReferenceEquals(_alert, null))
                    ShowAlert(transform.position, left);
            }
            else
                Fit(transform);
            if (!_alertFade)
                return;
            // 原版会把画面外的感叹号贴到屏幕边上当指向标。圈不在画面里时把它藏起来，提示音照常按距离衰减。
            var view = GameCamera.instance.Cam.WorldToViewportPoint(_alert.WorldPos + Vector3.up * AlertLift);
            _alertFade.alpha = view.z > 0 && view.x is >= 0 and <= 1 && view.y is >= 0 and <= 1 ? 1 : 0;
        }
    }
}
