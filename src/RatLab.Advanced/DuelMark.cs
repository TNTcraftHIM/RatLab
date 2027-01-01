using RatLab.API;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>枪上的激光瞄准器。能决斗时从枪口拉一条细红线到准星指的地方，够得着的鼠身上套一个圈。只在枪手自己的机器上画和响，不发给任何人。</summary>
// 枪和镜头都在 LateUpdate 里就位，排在它们后面画，线才一直贴着枪口。
[DefaultExecutionOrder(10000)]
internal sealed class DuelMark : MonoBehaviour
{
    // 线宽和红点按离镜头的远近放大，远近看着一样粗。红点比准星大一圈，不然正好被准星盖住。2、5、10 米都拍过。待试玩。
    private const float Thin = .004f, Dot = .08f;
    // 亮度都以按下那一刻为 1。平时的线、锁到鼠的线、鼠身上的圈。待试玩。
    private const float Idle = .35f, Locked = .6f, Faint = .2f;
    // 平时的圈是判定半径的 1.5 倍，按下后收到 0.7 倍，正好套住一只鼠。收拢占锁定那一小会儿的前六成。待试玩。
    private const float Wide = 1.5f, Tight = .7f, Closed = .6f;
    // 隔得远时圈不再跟着变小，收紧后至少是距离的 4%，不会缩到准星底下。
    private const float Least = .04f;
    // 客机要等房主一个来回才进场。淡掉以后空这么久再亮，免得进场前又闪出来。
    private const float Linger = .25f;
    // 落空时冒的烟。原版那团只有二十厘米，隔着餐厅看不清。待试玩。
    internal const float PuffSize = 2f;
    private const int Texels = 64;

    private static readonly Color Red = new(5f, .5f, .25f), White = new(3.6f, 3.4f, 3f);
    private static DuelMark _mark;

    private LineRenderer _line;
    private MeshRenderer _dot, _ring;
    private Texture2D _soft, _hoop;
    private ChefController _chef;
    private RatController _rat;
    private Vector3 _end;
    private float _start = float.NegativeInfinity;
    private bool _caught;

    private float Age => Time.time - _start;

    /// <summary>刚按下，这一下还没打完。</summary>
    internal static bool Lit => _mark && _mark.Age < BeamRules.Seconds;

    // 能决斗时每帧叫一次。chef 为空就收起来，锁定途中枪脱了手也一样。
    internal static void Preview(ChefController chef)
    {
        if (!_mark)
        {
            if (!chef)
                return;
            _mark = new GameObject("RatLab · 激光瞄准器").AddComponent<DuelMark>();
            _mark.Build(chef);
        }
        _mark._chef = chef;
        if (!chef)
            _mark._start = float.NegativeInfinity;
    }

    internal static void Fire(ChefController chef, Vector3 end, RatController rat)
    {
        Preview(chef);
        _mark._rat = rat;
        _mark._caught = rat;
        _mark._start = Time.time;
        // 两声都是原版电线谜题的：接通是射中，接错是落空。待试听。
        FMODUnity.RuntimeManager.PathToEventReference(rat ? "event:/Interactions/CableZap/Success" :
            "event:/Interactions/CableZap/Fail").Play(GameCamera.instance.Cam.transform.position);
        if (!rat)
            WarpFx.Puff(end, PuffSize);
    }

    internal static void Clear()
    {
        if (_mark)
            Destroy(_mark.gameObject);
        _mark = null;
    }

    private void OnDestroy()
    {
        foreach (Object item in new Object[] { _line.sharedMaterial, _dot.sharedMaterial, _ring.sharedMaterial, _soft, _hoop })
            Destroy(item);
    }

    private void LateUpdate()
    {
        // 拉人的这一小会儿一直跟着那只鼠，别的时候看准星这一刻够得着谁。
        bool caught = _caught && Age < BeamRules.Seconds + Linger;
        bool on = _chef && (caught ? DuelGun.Held(_chef) && GameCamera.instance && _rat && _rat.CharacterController :
            DuelAim.TrySelect(_chef, out _rat, out _end));
        // 枪手自己看不见的鼠不套圈，和放逐者的预览同一条规则。按下去照样拉得走，只是不替他找出来。
        bool marked = on && _rat && (caught || ExileAim.Seen(_chef, _rat));
        _line.enabled = on;
        _ring.enabled = marked;
        _dot.enabled = on && !marked;
        if (!on)
            return;
        if (caught)
            _end = _rat.CharacterController.bounds.center;

        var cam = GameCamera.instance.Cam.transform;
        var from = DuelGun.Held(_chef).GunFront.position;
        float near = (from - cam.position).magnitude, far = (_end - cam.position).magnitude;
        float gone = Mathf.Clamp01(Age / BeamRules.Seconds), flash = (1f - gone) * (1f - gone);
        _line.SetPosition(0, from);
        _line.SetPosition(1, _end);
        _line.startWidth = Thin * near;
        _line.endWidth = Thin * far;
        Light(_line, Red, Mathf.Max(flash, caught ? 0f : marked ? Locked : Idle));
        if (!marked)
        {
            Face(_dot, _end, cam, Dot * far);
            Light(_dot, Red, Mathf.Max(flash, Locked));
            return;
        }
        float radius = BeamRules.Radius(ExileAim.BodyRadius());
        float open = caught ? 1f - Mathf.Clamp01(gone / Closed) : 1f;
        Face(_ring, _rat.CharacterController.bounds.center, cam,
            2f * Mathf.Max(radius, far * Least / Tight) * Mathf.Lerp(Tight, Wide, open * open));
        // 圈先亮满，收完再跟着线一起淡掉。
        Light(_ring, White, caught ? 1f - gone * gone * gone * gone : Faint);
    }

    private static void Face(MeshRenderer quad, Vector3 at, Transform cam, float size)
    {
        quad.transform.SetPositionAndRotation(at, cam.rotation);
        quad.transform.localScale = Vector3.one * size;
    }

    // 只靠自发光，不吃餐厅的灯，所以底色是黑的。透明度管看得清后面多少。
    private static void Light(Renderer part, Color color, float level)
    {
        part.sharedMaterial.SetColor(FadedLit.Tint, new Color(0, 0, 0, .95f * level));
        part.sharedMaterial.SetColor("_EmissiveColor", color * level);
    }

    private void Build(ChefController chef)
    {
        _soft = Paint(r => Mathf.Exp(-5f * r * r) - Mathf.Exp(-5f));
        _hoop = Paint(r => Mathf.Exp(-Mathf.Pow((r - .82f) / .07f, 2f)));
        _dot = Quad(Ink(chef, _soft));
        _ring = Quad(Ink(chef, _hoop));
        _line = gameObject.AddComponent<LineRenderer>();
        _line.sharedMaterial = Ink(chef, _soft);
        // 顺着线取贴图正中那一列，只有两侧淡出，两头不淡。
        _line.sharedMaterial.SetTextureScale("_BaseColorMap", Vector2.up);
        _line.sharedMaterial.SetTextureOffset("_BaseColorMap", new Vector2(.5f, 0));
        foreach (var part in new Renderer[] { _line, _dot, _ring })
        {
            part.shadowCastingMode = ShadowCastingMode.Off;
            part.receiveShadows = false;
            part.enabled = false;
        }
    }

    private MeshRenderer Quad(Material ink)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        // 立即去掉自带的碰撞体，延后销毁会在这一帧挡住枪线。
        DestroyImmediate(quad.GetComponent<Collider>());
        quad.transform.SetParent(transform, false);
        var draw = quad.GetComponent<MeshRenderer>();
        draw.sharedMaterial = ink;
        return draw;
    }

    // 枪口常常伸到台面里，鼠又贴着地，都不能被身前的东西挡断。终点是镜头看得见的，不会透露墙后有什么。
    private static Material Ink(ChefController chef, Texture2D shape)
    {
        var ink = FadedLit.Copy(chef.FlashlightLightOff);
        ink.SetTexture("_BaseColorMap", shape);
        ink.SetTextureScale("_BaseColorMap", Vector2.one);
        ink.SetTextureOffset("_BaseColorMap", Vector2.zero);
        ink.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.Always);
        ink.SetFloat("_ZTestTransparent", (float)CompareFunction.Always);
        return ink;
    }

    // 白底，只有透明度随离中心的远近变。shape 收 0（中心）到 1（边缘）。
    private static Texture2D Paint(System.Func<float, float> shape)
    {
        var pixels = new Color[Texels * Texels];
        for (int i = 0; i < pixels.Length; i++)
        {
            float r = (new Vector2(i % Texels + .5f, i / Texels + .5f) * 2f / Texels - Vector2.one).magnitude;
            pixels[i] = new Color(1, 1, 1, r < 1f ? Mathf.Clamp01(shape(r)) : 0f);
        }
        var texture = new Texture2D(Texels, Texels, TextureFormat.RGBA32, mipChain: false) { wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels(pixels);
        texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
        return texture;
    }
}
