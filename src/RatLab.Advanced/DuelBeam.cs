using RatLab.API;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Advanced;

/// <summary>枪手的激光。只在厨师自己的机器上画和响，不发给任何人。材质和灯都照厨师的原版手电抄。</summary>
internal sealed class DuelBeam : MonoBehaviour
{
    // 粗细、颜色和亮度是在练习房里几档并排拍了挑的，厨房和大厅、3 米到 10 米都看过。
    // 从镜头下方 35 厘米、前方 30 厘米射出。原版 75° 视角里这一点在画面下沿外，准星那一片空着。
    private const float Below = .35f, Ahead = .3f;
    // 亮芯的半宽。远端放宽，不然隔着餐厅细得看不见。
    private const float CoreNear = .01f, CoreFar = .025f;
    // 柔光的半宽从 6 厘米起头，到落点正好是判定的粗细。
    private const float GlowNear = .06f;
    // 收紧前的亮圈是判定半径的 1.5 倍，收到 0.7 倍，正好套住一只鼠。收拢占激光亮着的前六成。待试玩。
    private const float LoopWide = 1.5f, LoopTight = .7f, LoopClosed = .6f;
    // 隔得远时亮圈不再跟着变小，至少是距离的 4%，不会缩到准星底下。
    private const float LoopLeast = .04f;
    // 落点的红光只用原版手电一半的亮度，盖不住鼠身。
    private const float LampLevel = .5f;
    // 落空时冒的烟。原版那团只有二十厘米，隔着餐厅看不清。待试玩。
    private const float PuffSize = 2f;
    // 离落点留 3 厘米，免得和墙面抢深度。
    private const float Gap = .03f;
    private const int Rows = 24, Texels = 64;

    private static DuelBeam _beam;

    private readonly Vector3[] _points = new Vector3[2 * (Rows + 2)];
    private readonly Vector3[] _normals = new Vector3[2 * (Rows + 2)];
    private Mesh _core, _glow, _loop;
    private Material _coreInk, _glowInk, _loopInk;
    private Texture2D _soft, _hoop;
    private HDAdditionalLightData _lamp;
    private RatController _rat;
    private Vector3 _end, _hitOffset;
    private float _start;
    private bool _hit;

    internal static bool Lit => _beam && _beam.gameObject.activeSelf;

    internal static void Fire(ChefController chef, Vector3 end, RatController rat)
    {
        if (!_beam)
        {
            _beam = new GameObject("RatLab · 激光").AddComponent<DuelBeam>();
            _beam.Build(chef);
        }
        _beam._rat = rat;
        _beam._hit = rat;
        _beam._end = end;
        _beam._hitOffset = rat ? end - rat.CharacterController.bounds.center : Vector3.zero;
        _beam._start = Time.time;
        _beam.gameObject.SetActive(true);
        _beam.LateUpdate();
        // 通电的两声都是原版电线谜题的：接通是射中，接错是落空。待试听。
        FMODUnity.RuntimeManager.PathToEventReference(rat ? "event:/Interactions/CableZap/Success" :
            "event:/Interactions/CableZap/Fail").Play(GameCamera.instance.Cam.transform.position);
        if (!rat)
            WarpFx.Puff(end, PuffSize);
    }

    internal static void Clear()
    {
        if (_beam)
            Destroy(_beam.gameObject);
        _beam = null;
    }

    private void OnDestroy()
    {
        foreach (Object item in new Object[] { _core, _glow, _loop, _coreInk, _glowInk, _loopInk, _soft, _hoop })
            Destroy(item);
    }

    // 镜头当帧的位置定了以后再摆。射中时一直跟着那只鼠，它跑动也看得出是谁。
    private void LateUpdate()
    {
        float age = Time.time - _start;
        float light = BeamRules.Glow(age, _hit);
        var rig = GameCamera.instance;
        if (light <= 0f || !rig || !rig.Cam)
        {
            gameObject.SetActive(false);
            return;
        }
        // 身体可能只有一侧露出掩体。光芯跟着命中点走，收拢的圆圈仍套住鼠身。
        if (_hit && _rat && _rat.CharacterController)
            _end = _rat.CharacterController.bounds.center + _hitOffset;

        var cam = rig.Cam.transform;
        var eye = cam.position;
        var sight = (_end - eye).normalized;
        var end = _end - sight * Gap;
        var from = eye + cam.forward * Ahead - cam.up * Below;
        float radius = BeamRules.Radius(ExileAim.BodyRadius());
        Ribbon(_core, eye, from, end, CoreNear, CoreFar);
        Ribbon(_glow, eye, from, end, GlowNear, radius);
        Ink(_coreInk, new Color(7f, 2.4f, 1.6f), .95f * light);
        Ink(_glowInk, new Color(3.2f, .28f, .12f), .3f * light);

        // 落点那一圈红光是真的灯，从镜头照过去，照亮的就是激光碰得到的范围。
        float far = (_end - eye).magnitude;
        _lamp.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(sight, cam.up));
        _lamp.SetSpotAngle(2f * Mathf.Atan(radius / far) * Mathf.Rad2Deg, 60f);
        _lamp.lightDimmer = light * LampLevel;

        if (!_hit)
        {
            _loop.Clear();
            return;
        }
        float close = Mathf.Clamp01(age / (BeamRules.Seconds * LoopClosed));
        float size = Mathf.Max(1f, far * LoopLeast / (radius * LoopTight)) * radius *
            Mathf.Lerp(LoopWide, LoopTight, 1f - (1f - close) * (1f - close));
        var center = end - _hitOffset;
        _loop.vertices = new[]
        {
            center + (-cam.right - cam.up) * size, center + (cam.right - cam.up) * size,
            center + (-cam.right + cam.up) * size, center + (cam.right + cam.up) * size
        };
        _loop.normals = new[] { -sight, -sight, -sight, -sight };
        _loop.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
        _loop.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        _loop.RecalculateBounds();
        Ink(_loopInk, new Color(4f, 3.2f, 2f), .95f * light);
    }

    // 一条正对镜头的光带。两侧淡出，远端多接半个圆，收成圆头。
    private void Ribbon(Mesh mesh, Vector3 eye, Vector3 from, Vector3 end, float near, float far)
    {
        var sight = (end - eye).normalized;
        var side = Vector3.Cross(end - from, sight).normalized;
        var onward = Vector3.ProjectOnPlane(end - from, sight).normalized;
        float first = (from - eye).magnitude, last = (end - eye).magnitude;
        for (int i = 0; i <= Rows + 1; i++)
        {
            // 按离镜头的远近等比分段，画面上每段差不多长，柔边才不会被透视扯歪。
            float along = Mathf.Min(1f, (float)i / Rows);
            float t = Mathf.Clamp01((first * Mathf.Pow(last / first, along) - first) / (last - first));
            float half = Mathf.Lerp(near, far, t);
            var middle = Vector3.Lerp(from, end, t) + (i > Rows ? onward * far : Vector3.zero);
            _points[2 * i] = middle - side * half;
            _points[2 * i + 1] = middle + side * half;
            _normals[2 * i] = _normals[2 * i + 1] = -sight;
        }
        mesh.vertices = _points;
        mesh.normals = _normals;
        mesh.RecalculateBounds();
    }

    // 只靠自发光，不吃餐厅的灯，所以底色是黑的。透明度管看得清后面多少。
    private static void Ink(Material material, Color light, float alpha)
    {
        material.SetColor(FadedLit.Tint, new Color(0, 0, 0, alpha));
        material.SetColor("_EmissiveColor", light);
    }

    private void Build(ChefController chef)
    {
        _soft = Paint(r => Mathf.Exp(-5f * r * r) - Mathf.Exp(-5f));
        _hoop = Paint(r => Mathf.Exp(-Mathf.Pow((r - .82f) / .07f, 2f)));
        _coreInk = Light(chef, _soft);
        _glowInk = Light(chef, _soft);
        _loopInk = Light(chef, _hoop);
        // 鼠贴着地，圈的下半边会埋进地里。它只套在厨师已经射中的鼠身上，不会透露墙后的东西。
        _loopInk.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.Always);
        _loopInk.SetFloat("_ZTestTransparent", (float)CompareFunction.Always);
        _core = Draw("Core", _coreInk);
        _glow = Draw("Glow", _glowInk);
        _loop = Draw("Loop", _loopInk);

        var uv = new Vector2[_points.Length];
        var triangles = new int[6 * (Rows + 1)];
        for (int i = 0; i <= Rows + 1; i++)
        {
            float v = i > Rows ? 1f : .5f;
            uv[2 * i] = new Vector2(0, v);
            uv[2 * i + 1] = new Vector2(1, v);
            if (i > Rows)
                break;
            int at = 6 * i, low = 2 * i;
            triangles[at] = low;
            triangles[at + 1] = triangles[at + 4] = low + 2;
            triangles[at + 2] = triangles[at + 3] = low + 1;
            triangles[at + 5] = low + 3;
        }
        foreach (var mesh in new[] { _core, _glow })
        {
            mesh.vertices = _points;
            mesh.uv = uv;
            mesh.triangles = triangles;
        }

        var source = chef.FlashlightLight;
        var lamp = new GameObject("Lamp");
        lamp.transform.SetParent(transform, false);
        _lamp = lamp.AddHDLight(LightType.Spot);
        source.GetComponent<HDAdditionalLightData>().CopyTo(_lamp);
        var light = lamp.GetComponent<Light>();
        light.lightUnit = source.lightUnit;
        light.enableSpotReflector = source.enableSpotReflector;
        light.intensity = source.intensity;
        light.cullingMask = source.cullingMask;
        light.renderingLayerMask = source.renderingLayerMask;
        light.range = source.range;
        light.useColorTemperature = false;
        light.color = new Color(1f, .12f, .06f);
        // 灯就在镜头上，照得到的都是看得到的，用不着影子。也不让空气里的灰尘发红。
        _lamp.EnableShadows(false);
        _lamp.affectsVolumetric = false;
    }

    private Mesh Draw(string part, Material material)
    {
        var child = new GameObject(part);
        child.transform.SetParent(transform, false);
        var mesh = new Mesh { name = "RatLab · 激光 " + part };
        mesh.MarkDynamic();
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var draw = child.AddComponent<MeshRenderer>();
        draw.sharedMaterial = material;
        draw.shadowCastingMode = ShadowCastingMode.Off;
        draw.receiveShadows = false;
        return mesh;
    }

    private static Material Light(ChefController chef, Texture2D shape)
    {
        var material = FadedLit.Copy(chef.FlashlightLightOff);
        material.SetTexture("_BaseColorMap", shape);
        material.SetTextureScale("_BaseColorMap", Vector2.one);
        material.SetTextureOffset("_BaseColorMap", Vector2.zero);
        material.SetFloat("_CullMode", (float)CullMode.Off);
        material.SetFloat("_CullModeForward", (float)CullMode.Off);
        material.SetFloat("_TransparentCullMode", (float)CullMode.Off);
        return material;
    }

    // 白底，只有透明度随离中心的远近变。shape 收 0（中心）到 1（边缘）。
    private static Texture2D Paint(System.Func<float, float> shape)
    {
        var pixels = new Color[Texels * Texels];
        for (int y = 0; y < Texels; y++)
            for (int x = 0; x < Texels; x++)
            {
                float across = (x + .5f) / Texels * 2f - 1f, up = (y + .5f) / Texels * 2f - 1f;
                float r = Mathf.Sqrt(across * across + up * up);
                pixels[y * Texels + x] = new Color(1, 1, 1, r < 1f ? Mathf.Clamp01(shape(r)) : 0f);
            }
        var texture = new Texture2D(Texels, Texels, TextureFormat.RGBA32, mipChain: false) { wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels(pixels);
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        return texture;
    }
}
