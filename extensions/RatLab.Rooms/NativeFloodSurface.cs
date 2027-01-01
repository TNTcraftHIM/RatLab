using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅的水面。同一片低面数波浪铺两层，都用原版的半透明材质：
/// 下层按水深上色，岸边画白沫；上层在墙脚、桌腿和椅腿周围画一圈白沫。
/// </summary>
internal static class NativeFloodSurface
{
    // 从办公室西墙到前厅东墙。北边压进墙里一点，不露缝。
    internal const float West = -13.45f, East = 15.85f;
    private const float North = NativeFloodedBistro.Bow + .1f, South = -3.4f;
    // 岸线外多铺一截，埋在地板下，波浪起伏时岸边不露网格边。
    private const float Hem = .4f;
    private const int Columns = 34, Rows = 14;
    // 三道长波，合计起伏不到 2 厘米，待试玩。
    private static readonly (Vector2 Way, float Height, float Speed)[] Waves =
    {
        (new Vector2(.9f, .5f) * (2f * Mathf.PI / 3.6f), .008f, .9f),
        (new Vector2(-.4f, .9f) * (2f * Mathf.PI / 2.7f), .006f, 1.1f),
        (new Vector2(.3f, -1f) * (2f * Mathf.PI / 1.9f), .004f, 1.4f)
    };
    internal static readonly float WaveHeight = Waves.Sum(wave => wave.Height);

    // 真浪太平，灯下看不出棱面。只在法线上放大，待试玩。
    private const float Facet = 8f;

    // 从水上往下看，水底的东西随波轻轻晃。Ripple 是波纹的强弱，Thick 是光在水里折过多长一段（米），两样越大晃得越远。
    // 折射率真水是 1.33，调低到 1.1：斜看 45 度时水底整体只偏约 10 厘米，厨师伸手抓鼠不会明显抓偏。
    // Clear 是水面有多光滑。低了水底发糊，高了灯的倒影碎成一块块白斑。练习副本里拍照比出来的，都待试玩。
    private const float Ripple = 1.2f, Index = 1.1f, Thick = 1.2f, Clear = .86f;
    // 法线贴图和水深贴图共用坐标：横向 8 米、纵向 1 米水深一循环。每道波横向、纵向各几个来回，都取整数，接缝才看不见。
    private static readonly (int Across, int Along, float Shift)[] Ripples = { (5, 9, 0f), (-7, 14, 1.3f), (9, -6, 2.6f), (3, 19, 4.1f) };
    private const int RippleSize = 256;

    // 按水深上色的贴图：横向 8 米一循环，纵向 1 米水深。
    private const int DepthWide = 1024, DepthTall = 1024;
    private const float DepthRepeat = 8f, Drift = .015f;
    // 白沫贴图每格 5 厘米。格点碰到家具或墙就画白，向外淡出两格。
    private const float Cell = .05f, Touch = .035f;
    private const int Wide = (int)((East - West) / Cell), Tall = (int)((North - South) / Cell);
    // 每帧问这么多行，约 40 帧问完一遍，涨水的几秒里不会卡一下。
    private const int RowsPerFrame = 6;

    // 青色主要靠 Stain 把水底的东西一起染青，不靠盖一层颜色：老鼠走在水底，盖浓了厨师从上面看不见它。
    // 染过会变暗，用自发光 WaterGlow 补亮。窗前的月光照在水上又亮又青，把水面反的光压到 0.55。
    // 练习副本里同一机位拍照比出来的，都待试玩。
    private static readonly Color Stain = new(.4f, 1f, 1f);
    private const float Sheen = .55f, WaterGlow = 1.4f;
    private static readonly int BaseMap = Shader.PropertyToID("_BaseColorMap");
    private static readonly string[] Donors = { "Frituurpan/frituurpan/Cube.577", "Frituurpan (1)/frituurpan/Cube.505" };

    private static Mesh _waterMesh, _foamMesh;
    private static readonly Vector3[] Grid = new Vector3[(Columns + 1) * (Rows + 1)];
    private static readonly Vector3[] Points = new Vector3[Columns * Rows * 6], Normals = new Vector3[Columns * Rows * 6];
    private static readonly Vector4[] Tangents = Enumerable.Repeat(new Vector4(1f, 0f, 0f, 1f), Columns * Rows * 6).ToArray();
    private static readonly Vector2[] Spots = new Vector2[Columns * Rows * 6], Floats = new Vector2[Columns * Rows * 6];
    private static Material _water, _foam;
    private static Texture2D _depths, _rings, _ripples;
    private static float _time, _ringed;
    private static readonly bool[] Solid = new bool[Wide * Tall];
    private static int _row;

    internal static void Build(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var donor = Donors.Select(path => Find(roots, path)).First(found => found).GetComponent<MeshRenderer>();
        _depths = Depths();
        _rings = new Texture2D(Wide, Tall, TextureFormat.RGBA32, true)
        {
            name = "RatLab · Flood foam",
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Clamp,
            anisoLevel = 8
        };
        _water = Paint(donor.sharedMaterial, NativeFloodedBistro.WaterName, _depths);
        _foam = Paint(donor.sharedMaterial, NativeFloodedBistro.FoamName, _rings);
        _water.SetColor("_BaseColor", new Color(Sheen, Sheen, Sheen));
        _water.SetColor("_EmissiveColor", new Color(WaterGlow, WaterGlow, WaterGlow));
        _water.SetTextureScale(BaseMap, new Vector2(1f / DepthRepeat, 1f));
        Refract();
        _foam.SetTextureScale(BaseMap, new Vector2(1f / (East - West), 1f / (North - South)));
        _foam.SetTextureOffset(BaseMap, new Vector2(-West / (East - West), -South / (North - South)));

        _waterMesh = Sheet(parent, donor, _water);
        _foamMesh = Sheet(parent, donor, _foam);

        _time = 0f;
        Shape();
        var corners = Enumerable.Range(0, Points.Length).ToArray();
        _waterMesh.SetTriangles(corners, 0);
        _foamMesh.SetTriangles(corners, 0);
        // 白沫要盖在水色上。半透明按包围盒中心从远到近画，把水色那层的中心压到地下，它就总是先画。
        // 渲染队列改成 3001 或 sortingOrder 改成 1 都不行，实测这个游戏里整层会消失。
        _foamMesh.bounds = Box(1f);
        _waterMesh.bounds = Box(40f);
        _ringed = NativeFloodedBistro.Sunk;
        _row = 0;
        Probe(Tall);
    }

    private static Bounds Box(float below)
    {
        const float top = 1.2f;
        return new Bounds(new Vector3((West + East) / 2f, (top - below) / 2f, (South + North) / 2f),
            new Vector3(East - West, top + below, North - South + 2f));
    }

    private static Mesh Sheet(Transform parent, MeshRenderer donor, Material material)
    {
        var mesh = new Mesh { name = material.name, hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        var sheet = new GameObject(material.name, typeof(MeshFilter), typeof(MeshRenderer));
        sheet.transform.SetParent(parent, false);
        sheet.GetComponent<MeshFilter>().sharedMesh = mesh;
        var paint = sheet.GetComponent<MeshRenderer>();
        paint.sharedMaterial = material;
        paint.renderingLayerMask = donor.renderingLayerMask;
        paint.shadowCastingMode = ShadowCastingMode.Off;
        paint.allowOcclusionWhenDynamic = false;
        return mesh;
    }

    internal static void Reset()
    {
        foreach (var made in new Object[] { _waterMesh, _foamMesh, _water, _foam, _depths, _rings, _ripples })
            if (made)
                Object.Destroy(made);
        _waterMesh = _foamMesh = null;
        _water = _foam = null;
        _depths = _rings = _ripples = null;
    }

    internal static void Tick(float target)
    {
        _time += Time.deltaTime;
        Shape();
        if (_row == Tall && target != _ringed)
        {
            _ringed = target;
            _row = 0;
        }
        if (_row < Tall)
            Probe(Mathf.Min(RowsPerFrame, Tall - _row));
    }

    private static bool DiagonalAC(int row, int column) => ((row + column) & 1) == 0;

    // 直接查本帧画出的三角面。水面法线刻意夸大了波浪，不能拿来反推高度。
    internal static bool TryHeight(Vector3 at, out float height)
    {
        height = 0f;
        var min = Grid[0];
        var max = Grid[Grid.Length - 1];
        if (!_waterMesh || at.x < min.x || at.x > max.x || at.z < min.z || at.z > max.z)
            return false;

        float x = (at.x - min.x) / (max.x - min.x) * Columns;
        float z = (at.z - min.z) / (max.z - min.z) * Rows;
        int column = Mathf.Min((int)x, Columns - 1), row = Mathf.Min((int)z, Rows - 1);
        x -= column;
        z -= row;
        bool first = DiagonalAC(row, column) ? x <= z : x + z <= 1f;
        int i = (row * Columns + column) * 6 + (first ? 0 : 3);
        var a = Points[i];
        var n = Vector3.Cross(Points[i + 1] - a, Points[i + 2] - a);
        height = a.y - ((at.x - a.x) * n.x + (at.z - a.z) * n.z) / n.y;
        return true;
    }

    // 每个三角面各用各的顶点，法线取面的朝向，和原版一样有棱有角。
    private static void Shape()
    {
        float shore = NativeFloodedBistro.ShoreAt(NativeFloodedBistro.Sunk), slope = NativeFloodedBistro.SlopeAt(NativeFloodedBistro.Sunk);
        for (int row = 0, i = 0; row <= Rows; row++)
            for (int column = 0; column <= Columns; column++, i++)
            {
                float x = Mathf.Lerp(West, East, column / (float)Columns), z = Mathf.Lerp(shore - Hem, North, row / (float)Rows);
                float y = (z - shore) * slope;
                foreach (var (way, height, speed) in Waves)
                    y += height * Mathf.Sin(way.x * x + way.y * z + speed * _time);
                Grid[i] = new Vector3(x, y, z);
            }
        int next = 0;
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            var normal = Vector3.Cross(b - a, c - a).normalized;
            normal = (normal + (normal - NativeFloodedBistro.Up) * Facet).normalized;
            Put(a);
            Put(b);
            Put(c);
            void Put(Vector3 point)
            {
                Points[next] = point;
                Normals[next] = normal;
                Floats[next] = new Vector2(point.x, point.y);
                Spots[next++] = new Vector2(point.x, point.z);
            }
        }
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                int at = row * (Columns + 1) + column;
                Vector3 a = Grid[at], b = Grid[at + Columns + 1], c = Grid[at + Columns + 2], d = Grid[at + 1];
                // 相邻格子换对角线，看不出成排的斜纹。
                if (DiagonalAC(row, column))
                {
                    Face(a, b, c);
                    Face(a, c, d);
                }
                else
                {
                    Face(a, b, d);
                    Face(b, c, d);
                }
            }
        foreach (var mesh in new[] { _waterMesh, _foamMesh })
        {
            mesh.SetVertices(Points);
            mesh.SetNormals(Normals);
            mesh.SetTangents(Tangents);
        }
        _waterMesh.SetUVs(0, Floats);
        _foamMesh.SetUVs(0, Spots);
        _water.SetTextureOffset(BaseMap, new Vector2(Mathf.Repeat(_time * Drift, 1f), 0f));
    }

    private static Material Paint(Material source, string name, Texture2D map)
    {
        var copy = new Material(source) { name = name, hideFlags = HideFlags.DontSave };
        copy.DisableKeyword("_MAPPING_TRIPLANAR");
        copy.DisableKeyword("_NORMALMAP");
        copy.DisableKeyword("_DOUBLESIDED_ON");
        // 油面原来按世界坐标贴图，这里改用网格自带的坐标。
        copy.SetFloat("_UVBase", 0f);
        copy.SetColor("_UVMappingMask", new Color(1f, 0f, 0f, 0f));
        copy.SetTexture(BaseMap, map);
        copy.SetColor("_BaseColor", Color.white);
        copy.SetFloat("_Metallic", 0f);
        copy.SetFloat("_Smoothness", .82f);
        copy.SetFloat("_ZWrite", 0f);
        copy.SetFloat("_TransparentZWrite", 0f);
        // 两面都画，鼠在水下也看得见桌腿边的白沫。
        copy.SetFloat("_CullMode", 0f);
        copy.SetFloat("_CullModeForward", 0f);
        copy.SetFloat("_AlbedoAffectEmissive", 1f);
        copy.SetColor("_EmissiveColor", new Color(.12f, .12f, .12f));
        return copy;
    }

    // 这个构建里只有原版水洼和马桶水用到的那几种折射，开关要和水洼一模一样，少一个就没有效果。HDRP 的扭曲没有开。
    private static void Refract()
    {
        _ripples = Bumps("RatLab · Flood ripples", Ripples);
        _water.EnableKeyword("_NORMALMAP");
        _water.EnableKeyword("_REFRACTION_PLANE");
        // 1 是平板那种折射。
        _water.SetFloat("_RefractionModel", 1f);
        _water.SetFloat("_Ior", Index);
        _water.SetFloat("_Thickness", Thick);
        // 光走完整个厚度，正好染成 Stain。
        _water.SetColor("_TransmittanceColor", Stain);
        _water.SetFloat("_ATDistance", Thick);
        _water.SetTexture("_NormalMap", _ripples);
        _water.SetFloat("_NormalScale", Ripple);
        _water.SetFloat("_Smoothness", Clear);
        // 水色只画朝上的一面。从水底往上看，反光会白成一片，连眼前的厨师都挡住。
        _water.SetFloat("_CullMode", (float)CullMode.Back);
        _water.SetFloat("_CullModeForward", (float)CullMode.Back);
    }

    /// <summary>几道斜着的正弦波叠成的法线贴图，四边接得上。</summary>
    internal static Texture2D Bumps(string name, (int Across, int Along, float Shift)[] waves)
    {
        var map = new Texture2D(RippleSize, RippleSize, TextureFormat.RGBA32, true, true)
        {
            name = name,
            hideFlags = HideFlags.DontSave,
            wrapMode = TextureWrapMode.Repeat,
            anisoLevel = 8
        };
        var pixels = new Color[RippleSize * RippleSize];
        for (int i = 0; i < pixels.Length; i++)
        {
            float u = i % RippleSize / (float)RippleSize, v = i / RippleSize / (float)RippleSize;
            var lean = Vector2.zero;
            foreach (var (across, along, shift) in waves)
                lean += new Vector2(across, along).normalized * Mathf.Cos(2f * Mathf.PI * (across * u + along * v) + shift);
            var normal = new Vector3(lean.x / waves.Length, lean.y / waves.Length, 1f).normalized;
            pixels[i] = new Color(normal.x * .5f + .5f, normal.y * .5f + .5f, normal.z * .5f + .5f, 1f);
        }
        map.SetPixels(pixels);
        map.Apply(true, true);
        return map;
    }

    // 岸边一道白沫，往里是一道道断开的浅色波纹，像画出来的水。水色先浅青，越深越沉。
    private static Texture2D Depths()
    {
        var map = new Texture2D(DepthWide, DepthTall, TextureFormat.RGBA32, true)
        {
            name = "RatLab · Flood depth",
            hideFlags = HideFlags.DontSave,
            wrapModeU = TextureWrapMode.Repeat,
            wrapModeV = TextureWrapMode.Clamp,
            anisoLevel = 8
        };
        Color shallow = new(.46f, .90f, .86f, .05f), middle = new(.20f, .70f, .72f, .08f), deep = new(.10f, .50f, .58f, .10f),
            foam = new(.45f, .50f, .50f, .85f), ripple = new(.36f, .50f, .48f, .55f);
        // 每道波纹所在的水深，单位米。
        float[] ripples = { .026f, .07f, .12f, .17f, .22f, .28f, .34f, .40f, .46f, .52f, .58f, .64f, .71f, .78f };
        var pixels = new Color[DepthWide * DepthTall];
        for (int u = 0; u < DepthWide; u++)
        {
            float turn = u * 2f * Mathf.PI / DepthWide;
            float Wobble(float shift) => .003f * Mathf.Sin(5f * turn + shift) + .002f * Mathf.Sin(13f * turn + 2f * shift) + .0012f * Mathf.Sin(23f * turn);
            for (int v = 0; v < DepthTall; v++)
            {
                float depth = (v + .5f) / DepthTall;
                pixels[v * DepthWide + u] = depth + Wobble(0f) < .009f ? foam :
                    depth < .3f ? Color.Lerp(shallow, middle, depth / .3f) : Color.Lerp(middle, deep, (depth - .3f) / .5f);
            }
            for (int i = 0; i < ripples.Length; i++)
            {
                // 每道的断口位置不同，两头收尖。
                float body = Mathf.Sin(3f * turn + 2.4f * i) + .7f * Mathf.Sin(5f * turn - 1.7f * i) - .8f;
                if (body <= 0f)
                    continue;
                float centre = ripples[i] + Wobble(i), half = .0022f * Mathf.Min(1f, body * 1.5f);
                for (int v = Mathf.FloorToInt((centre - half) * DepthTall); v <= Mathf.CeilToInt((centre + half) * DepthTall); v++)
                {
                    float cover = Mathf.Clamp01((half - Mathf.Abs((v + .5f) / DepthTall - centre)) * DepthTall + .5f);
                    ref var pixel = ref pixels[v * DepthWide + u];
                    pixel = Color.Lerp(pixel, ripple, cover);
                }
            }
        }
        map.SetPixels(pixels);
        map.Apply(true, true);
        return map;
    }

    // 在将要停住的水面高度上逐格问一遍「这里有没有实物」，问完整张再换贴图。
    private static void Probe(int rows)
    {
        float shore = NativeFloodedBistro.ShoreAt(_ringed), slope = NativeFloodedBistro.SlopeAt(_ringed);
        using var asks = new NativeArray<OverlapSphereCommand>(Wide * rows, Allocator.TempJob);
        using var hits = new NativeArray<ColliderHit>(Wide * rows, Allocator.TempJob);
        var filter = new QueryParameters(1, false, QueryTriggerInteraction.Ignore);
        var writer = asks;
        for (int i = 0; i < asks.Length; i++)
        {
            // 岸上的格子没有水，挪到地下问，问不到东西。浅处抬高一点，免得碰到地板。
            float z = South + (_row + i / Wide + .5f) * Cell, y = z > shore ? Mathf.Max(Touch + .02f, (z - shore) * slope) : -50f;
            writer[i] = new OverlapSphereCommand(new Vector3(West + (i % Wide + .5f) * Cell, y, z), Touch, filter);
        }
        OverlapSphereCommand.ScheduleBatch(asks, hits, 256, 1).Complete();
        for (int i = 0; i < hits.Length; i++)
            Solid[_row * Wide + i] = hits[i].instanceID != 0;
        _row += rows;
        if (_row == Tall)
            Ring();
    }

    private static void Ring()
    {
        var pixels = new Color32[Wide * Tall];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(242, 255, 255, 0);
        // 碰到的格子最白，隔一格淡一半。
        for (int row = 1; row < Tall - 1; row++)
            for (int column = 1; column < Wide - 1; column++)
            {
                if (!Solid[row * Wide + column])
                    continue;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        ref var near = ref pixels[(row + y) * Wide + column + x];
                        near.a = (byte)Mathf.Max(near.a, x == 0 && y == 0 ? 215 : 120);
                    }
            }
        // 油瓶地道的两个洞口开局就被水盖住。从洞里仰看，借双面白沫层画一点水纹，折射仍只朝上。
        TintOpening(NativeFloodedBistro.EastNorthOpening);
        TintOpening(NativeFloodedBistro.EastSouthOpening);
        _rings.SetPixels32(pixels);
        _rings.Apply(true);

        void TintOpening(Vector3 opening)
        {
            // 原洞口约半米宽，最后两格淡出。已有的墙脚白沫优先。
            const int radius = 6;
            int column = Mathf.RoundToInt((opening.x - West) / Cell), row = Mathf.RoundToInt((opening.z - South) / Cell);
            for (int y = -radius; y < radius; y++)
                for (int x = -radius; x < radius; x++)
                {
                    ref var pixel = ref pixels[(row + y) * Wide + column + x];
                    if (pixel.a != 0)
                        continue;
                    float u = x + .5f, v = y + .5f;
                    float fade = Mathf.Clamp01((radius - Mathf.Sqrt(u * u + v * v)) / 2f);
                    float crest = Mathf.Max(0f, Mathf.Cos(v * Mathf.PI / 2f + .8f * Mathf.Sin(u * .6f)));
                    pixel = new Color32(74, 180, 192, (byte)(fade * (28f + 26f * crest * crest)));
                }
        }
    }

    private static Transform Find(IReadOnlyList<GameObject> roots, string path)
    {
        int split = path.IndexOf('/');
        var root = roots.FirstOrDefault(found => found && found.name == path.Substring(0, split));
        return root ? root.transform.Find(path.Substring(split + 1)) : null;
    }
}
