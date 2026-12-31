using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>放逐者落点圈的画面和声音。材质、感叹号、烟和提示音都取原版的。</summary>
internal static class AimFx
{
    // 圈有两层：贴地的一圈亮线，和一道透光的矮幕。矮幕约到鼠的眼睛那么高，鼠贴着地也看得见，
    // 隔着它还看得清地砖和后面的东西。待试玩。
    private const float VeilHeight = .12f;
    // 亮线的内沿在半径的这个比例上。抬离地面 1 厘米，免得和地砖抢深度。
    private const float LineInner = .88f, LineLift = .01f;
    // 当场带走时圈只闪这么久。待试玩。
    private const float FlashSeconds = .3f;
    // 感叹号浮在圈的正上方。原版自己再抬 0.25 米，合起来刚过光墙，贴地的鼠抬眼就看得见。
    private const float AlertHeight = .15f;
    // 原版 AlertMessageElement 把感叹号画在标记点上方 0.25 米，判断在不在画面里要用同一个点。
    private const float AlertLift = .25f;
    private const int Segments = 48;

    private static Mesh _wall, _flat;
    private static Material _line, _veil, _soft, _faint;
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
        Materials(chef);
        if (!_preview)
            _preview = Build("RatLab · 放逐预览", timed: false);
        Place(_preview, spot, radius, _soft, null, _faint);
    }

    internal static void Clear()
    {
        foreach (Object item in new Object[] { _ring, _preview, _line, _veil, _soft, _faint, _wall, _flat })
            if (item)
                Object.Destroy(item);
        _ring = _preview = null;
        _line = _veil = _soft = _faint = null;
        _wall = _flat = null;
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
        Materials(chef);
        if (!_ring)
            _ring = Build("RatLab · 放逐圈", timed: true);
        bool mine = GameManager.instance.GetControlledPlayerController() == chef;
        // 高高的光柱只给放圈的厨师自己当参照，别人只看见地上的圈。
        Place(_ring, spot, radius, _line, _veil, mine ? _faint : null);
        _until = until;
        _owner = chef;
    }

    private static void Materials(ChefController chef)
    {
        if (_line)
            return;
        _line = Tinted(chef, 200, 1f);
        _veil = Tinted(chef, 30, .6f);
        _soft = Tinted(chef, 90, .6f);
        _faint = Tinted(chef, 26, .25f);
    }

    // 借厨师手电的原版材质。两面都画，站在圈里往外看也看得见。
    private static Material Tinted(ChefController chef, byte alpha, float glow)
    {
        var material = FadedLit.Copy(chef.FlashlightLightOff);
        material.SetColor(FadedLit.Tint, new Color32(255, 176, 64, alpha));
        material.SetColor("_EmissiveColor", new Color(2f, .95f, .22f) * glow);
        material.SetFloat("_CullMode", (float)CullMode.Off);
        material.SetFloat("_CullModeForward", (float)CullMode.Off);
        material.SetFloat("_TransparentCullMode", (float)CullMode.Off);
        return material;
    }

    private static GameObject Build(string name, bool timed)
    {
        if (!_wall)
        {
            _wall = Strip(1f, 1f);
            _flat = Strip(LineInner, 0f);
        }
        var root = new GameObject(name);
        if (timed)
            root.AddComponent<Timer>();
        foreach (string part in new[] { "Line", "Veil", "Pillar" })
        {
            var child = new GameObject(part);
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = part == "Line" ? _flat : _wall;
            var draw = child.AddComponent<MeshRenderer>();
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.receiveShadows = false;
        }
        root.transform.GetChild(0).localPosition = Vector3.up * LineLift;
        return root;
    }

    // 三层各用一种材质，不给材质的那层不画。
    private static void Place(GameObject root, Vector3 spot, float radius, Material line, Material veil, Material pillar)
    {
        root.transform.position = spot;
        var materials = new[] { line, veil, pillar };
        var heights = new[] { 1f, VeilHeight, AimRules.SpotReach };
        for (int i = 0; i < materials.Length; i++)
        {
            var part = root.transform.GetChild(i);
            part.gameObject.SetActive(materials[i]);
            part.localScale = new Vector3(radius, heights[i], radius);
            part.GetComponent<MeshRenderer>().sharedMaterial = materials[i];
        }
        root.SetActive(true);
    }

    // 绕一圈的带子，没有顶和底。height 为 0 时是 inner 到 1 平铺的环，inner 为 1 时是高 height 的竖墙。
    private static Mesh Strip(float inner, float height)
    {
        var points = new Vector3[2 * (Segments + 1)];
        var normals = new Vector3[points.Length];
        var uv = new Vector2[points.Length];
        var triangles = new int[6 * Segments];
        for (int i = 0; i <= Segments; i++)
        {
            float angle = i * 2f * Mathf.PI / Segments;
            var side = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            points[2 * i] = side * inner;
            points[2 * i + 1] = side + Vector3.up * height;
            normals[2 * i] = normals[2 * i + 1] = height > 0 ? side : Vector3.up;
            uv[2 * i] = new Vector2((float)i / Segments, 0);
            uv[2 * i + 1] = new Vector2((float)i / Segments, 1);
            if (i == Segments)
                break;
            int at = 6 * i, low = 2 * i;
            triangles[at] = low;
            triangles[at + 1] = low + 1;
            triangles[at + 2] = low + 2;
            triangles[at + 3] = low + 2;
            triangles[at + 4] = low + 1;
            triangles[at + 5] = low + 3;
        }
        var mesh = new Mesh { name = "RatLab · 光圈" };
        mesh.vertices = points;
        mesh.normals = normals;
        mesh.uv = uv;
        mesh.triangles = triangles;
        return mesh;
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
