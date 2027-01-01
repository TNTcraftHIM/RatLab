using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅的窗外。街景藏掉，换成夜里的海。海面就是屋里那片水的平面往外铺开，船沉多少、歪多少都跟着走。
/// 雾很浓，十几米外就看不清，所以水平线画在一圈跟着镜头走的远景上，走到哪扇窗都在天边。
/// </summary>
internal static class NativeFloodSea
{
    internal const string SeaName = "RatLab · Sea";
    internal const string SkyName = "RatLab · Sea sky";

    // 北窗和东窗外的街景：运河、路面、栏杆、路灯和对面的楼。都没有灯光组件。
    private static readonly string[] Street = { "gracht", "GameObject", "GameObject (1)", "GameObject (2)", "Plane (1)", "Cube (3)", "Cube (4)" };
    // 屋子的外墙。海只铺在北边和东边，西边和南边没有窗。
    private const float East = 16.1f, North = 8.95f;
    private const float Reach = 75f;
    private const float SkyRadius = 60f;

    // 海面贴图每 12 米一循环。深色的水上散着几道淡淡的浪头，往一边慢慢漂，整片海再轻轻起伏。都是练习副本里拍照比出来的，都待试玩。
    private const float Tile = 12f, Drift = .006f, Heave = .05f, HeavePeriod = 7f;
    private const int MapSize = 512, Strokes = 14;
    private static readonly Color Deep = new(.02f, .10f, .12f), Crest = new(.16f, .36f, .38f);
    private const float Glow = .3f, Smooth = .88f, Ripple = 2f;
    // 环境光的倒影会顺着波纹连成一张网，压到两成，月亮的碎光就显出来了。
    private const float Mirror = .2f;
    private static readonly (int Across, int Along, float Shift)[] Waves = { (2, 3, 0f), (-3, 5, 1.3f), (5, -4, 2.6f), (7, 6, 4.1f), (-6, 9, .7f) };

    // 天边最亮，往上渐暗。月亮画在月光照来的方向，正对着水上的碎光。60 米外的光只剩不到 4%，所以这些亮度远大于 1。
    private static readonly Color Sky = new(.25f, .75f, .85f), Moon = new(.75f, .95f, 1f);
    private const float SkyGlow = 3f, SkyFade = 14f, SkyDim = .25f, SeaDark = .08f;
    private const float MoonSize = 2.2f, MoonGlow = 6f, MoonHalo = 7f, HaloGlow = .06f;

    private static readonly List<Renderer> Hidden = new();
    private static Transform _sea, _sky;
    private static Material _water, _air;
    private static Texture2D _crests, _bumps, _gradient, _mask;
    private static Mesh _plane, _band;
    private static float _time;

    internal static void Build(IReadOnlyList<GameObject> roots, Transform parent)
    {
        foreach (var root in roots.Where(root => root && Street.Contains(root.name)))
            foreach (var part in root.GetComponentsInChildren<Renderer>())
                if (part.enabled)
                {
                    part.enabled = false;
                    Hidden.Add(part);
                }
        _crests = Crests();
        _bumps = NativeFloodSurface.Bumps(SeaName, Waves);
        _gradient = Gradient();
        var donor = roots.First(root => root && root.name == "flour_sack").GetComponentInChildren<MeshRenderer>();
        _water = new Material(donor.sharedMaterial) { name = SeaName, hideFlags = HideFlags.DontSave };
        foreach (var map in _water.GetTexturePropertyNames())
            _water.SetTexture(map, null);
        _water.EnableKeyword("_NORMALMAP");
        _water.EnableKeyword("_MASKMAP");
        // 遮罩贴图的绿通道管环境光，透明通道管光滑度。
        _mask = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = SeaName, hideFlags = HideFlags.DontSave };
        _mask.SetPixel(0, 0, new Color(0f, Mirror, 0f, Smooth));
        _mask.Apply();
        _water.SetTexture("_MaskMap", _mask);
        _water.SetFloat("_AORemapMin", 0f);
        _water.SetFloat("_AORemapMax", 1f);
        _water.SetFloat("_SmoothnessRemapMin", 0f);
        _water.SetFloat("_SmoothnessRemapMax", 1f);
        _water.SetTexture("_BaseColorMap", _crests);
        _water.SetTexture("_NormalMap", _bumps);
        _water.SetTextureScale("_BaseColorMap", Vector2.one);
        _water.SetFloat("_NormalScale", Ripple);
        _water.SetColor("_BaseColor", Color.white);
        _water.SetFloat("_Metallic", 0f);
        _water.SetFloat("_AlbedoAffectEmissive", 1f);
        _water.SetColor("_EmissiveColor", new Color(Glow, Glow, Glow));
        _plane = Plane();
        _sea = Show(SeaName, parent, _plane, _water);

        var flat = roots.First(root => root && root.name == "Minimap").GetComponentsInChildren<MeshRenderer>(true).First(part => part.name == "Quad");
        _air = new Material(flat.sharedMaterial) { name = SkyName, hideFlags = HideFlags.DontSave };
        _air.SetTexture("_UnlitColorMap", _gradient);
        _air.SetColor("_UnlitColor", Color.white);
        _band = Band();
        _sky = Show(SkyName, parent, _band, _air);
        _time = 0f;
    }

    private static Transform Show(string name, Transform parent, Mesh mesh, Material look)
    {
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        var paint = part.GetComponent<MeshRenderer>();
        paint.sharedMaterial = look;
        paint.shadowCastingMode = ShadowCastingMode.Off;
        paint.allowOcclusionWhenDynamic = false;
        return part.transform;
    }

    internal static void Tick()
    {
        _time += Time.deltaTime;
        var eye = GameCamera.instance.Cam.transform.position;
        // 鼠窝和决斗这些场地在屋子东边，海会从那里穿过，镜头到了那边就收起来。
        bool aboard = NativeFloodedBistro.Aboard(eye);
        _sea.gameObject.SetActive(aboard);
        _sky.gameObject.SetActive(aboard);
        var level = Quaternion.FromToRotation(Vector3.up, NativeFloodedBistro.Up);
        float swell = Heave * Mathf.Sin(2f * Mathf.PI * _time / HeavePeriod);
        // 网格的原点放在北墙根，绕那里转。
        _sea.SetPositionAndRotation(new Vector3(0f, NativeFloodedBistro.Surface(North) + swell, North), level);
        _sky.SetPositionAndRotation(eye, level);
        _water.SetTextureOffset("_BaseColorMap", new Vector2(_time * Drift, -_time * Drift * .6f));
    }

    internal static void Reset()
    {
        foreach (var part in Hidden)
            if (part)
                part.enabled = true;
        Hidden.Clear();
        foreach (var made in new Object[] { _water, _air, _crests, _bumps, _gradient, _mask, _plane, _band })
            if (made)
                Object.Destroy(made);
        _water = _air = null;
        _crests = _bumps = _gradient = _mask = null;
        _plane = _band = null;
        _sea = _sky = null;
    }

    // 北边一条、东边一条，绕开屋子。
    private static Mesh Plane()
    {
        var points = new List<Vector3>();
        var corners = new List<int>();
        void Sheet(float west, float east, float south, float north)
        {
            int at = points.Count;
            points.AddRange(new[] { new Vector3(west, 0f, south), new(west, 0f, north), new(east, 0f, north), new(east, 0f, south) });
            corners.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
        }
        Sheet(-Reach, Reach, 0f, Reach);
        Sheet(East, Reach, -Reach - North, 0f);
        var mesh = new Mesh { name = SeaName, hideFlags = HideFlags.DontSave };
        mesh.SetVertices(points);
        mesh.SetUVs(0, points.Select(p => new Vector2(p.x, p.z) / Tile).ToArray());
        mesh.SetNormals(points.Select(_ => Vector3.up).ToArray());
        mesh.SetTangents(points.Select(_ => new Vector4(1f, 0f, 0f, 1f)).ToArray());
        mesh.SetTriangles(corners, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // 一圈竖着的远景，朝里看。纵向贴图按仰角排，中线就是水平线。
    private const float Top = 50f, Bottom = -30f;
    private static Vector3 Way(float turn, float rise) => Quaternion.Euler(0f, -turn, 0f) * Quaternion.Euler(0f, 0f, rise) * Vector3.right;

    private static Mesh Band()
    {
        const int around = 48, tall = 8;
        var points = new List<Vector3>();
        var spots = new List<Vector2>();
        var corners = new List<int>();
        for (int i = 0; i <= around; i++)
            for (int j = 0; j <= tall; j++)
            {
                points.Add(Way(360f * i / around, Mathf.Lerp(Bottom, Top, j / (float)tall)) * SkyRadius);
                spots.Add(new Vector2(i / (float)around, j / (float)tall));
            }
        for (int i = 0; i < around; i++)
            for (int j = 0; j < tall; j++)
            {
                int a = i * (tall + 1) + j, b = a + 1, c = a + tall + 2, d = a + tall + 1;
                corners.AddRange(new[] { a, c, b, a, d, c });
            }
        var mesh = new Mesh { name = SkyName, hideFlags = HideFlags.DontSave };
        mesh.SetVertices(points);
        mesh.SetUVs(0, spots);
        mesh.SetTriangles(corners, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D Gradient()
    {
        const int wide = 1024, tall = 512;
        var map = new Texture2D(wide, tall, TextureFormat.RGBAHalf, false) { name = SkyName, hideFlags = HideFlags.DontSave, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
        var pixels = new Color[wide * tall];
        var toMoon = -(NativeFloodLight.MoonFrom * Vector3.forward);
        var round = Enumerable.Range(0, wide).Select(i => Vector3.Dot(Way(360f * (i + .5f) / wide, 0f), toMoon)).ToArray();
        for (int row = 0; row < tall; row++)
        {
            float rise = Mathf.Lerp(Bottom, Top, (row + .5f) / tall), flat = Mathf.Cos(rise * Mathf.Deg2Rad), up = Mathf.Sin(rise * Mathf.Deg2Rad) * toMoon.y;
            var air = Sky * (SkyGlow * (rise < 0f ? SeaDark : Mathf.Lerp(SkyDim, 1f, Mathf.Exp(-rise / SkyFade))));
            for (int i = 0; i < wide; i++)
            {
                var pixel = air;
                if (rise > 0f)
                {
                    float off = Mathf.Acos(Mathf.Clamp(round[i] * flat + up, -1f, 1f)) * Mathf.Rad2Deg;
                    // 圆边留四分之一度的过渡。
                    pixel += Moon * (MoonGlow * (Mathf.Clamp01((MoonSize - off) * 4f + .5f) + HaloGlow * Mathf.Exp(-off / MoonHalo)));
                }
                pixel.a = 1f;
                pixels[row * wide + i] = pixel;
            }
        }
        map.SetPixels(pixels);
        map.Apply(false, true);
        return map;
    }

    // 深色的水上散着一道道断开的浪头，和屋里水面上画的波纹一个样子。
    private static Texture2D Crests()
    {
        var map = new Texture2D(MapSize, MapSize, TextureFormat.RGBA32, true) { name = SeaName, hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        var pixels = Enumerable.Repeat(Deep, MapSize * MapSize).ToArray();
        var dice = new System.Random(7);
        for (int k = 0; k < Strokes; k++)
        {
            float x = (float)dice.NextDouble() * MapSize, y = (float)dice.NextDouble() * MapSize, length = 14f + 26f * (float)dice.NextDouble(), phase = 6f * (float)dice.NextDouble();
            for (float t = -1f; t <= 1f; t += .02f)
            {
                float thick = 1.9f * (1f - t * t), px = x + t * length, py = y + 2.5f * Mathf.Sin(t * 2.6f + phase);
                for (int dy = -3; dy <= 3; dy++)
                {
                    float cover = Mathf.Clamp01(thick - Mathf.Abs(dy) + .5f);
                    int at = Mathf.FloorToInt(Mathf.Repeat(py + dy, MapSize)) * MapSize + Mathf.FloorToInt(Mathf.Repeat(px, MapSize));
                    pixels[at] = Color.Lerp(pixels[at], Crest, cover * .8f);
                }
            }
        }
        map.SetPixels(pixels);
        map.Apply(true, true);
        return map;
    }
}
