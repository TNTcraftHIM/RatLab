using RatLab.API;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>赌徒的大圈。贴地一道弧线是边界，圈里抽得到的地面铺一层淡色。另一层从厨师脚下往外铺，铺到边线那一刻就抽。</summary>
internal sealed class GambleFloor : MonoBehaviour
{
    private const int Segments = 128;
    // 圈里每边查这么多格，默认的圈一格 12 厘米，桌腿和墙角的影子都分得出。
    private const int Cells = 96;
    // 边线和默认的放逐圈一样宽 2 厘米，高低也按同一条规则。淡色离地 1 厘米，地砖缝和地毯边不会露出来。
    private const float Width = .02f, Lift = .01f;
    // 淡色和往外铺的那层都只有边线的几分之一亮，看得出在圈里，又不糊住地面。待试玩。
    private const float Still = .13f, Front = .14f;
    // 桌腿这样的细影子不把边线切碎，断开不到这么多段的照样连上。一段约 30 厘米。
    private const int Gap = 2;
    // 放逐者的手电照在厨房地砖上就是这个颜色，从录像里量的。大圈没有灯，直接铺这个色。
    private static readonly Color Peach = new(1f, .65f, .42f);

    private readonly bool[] _open = new bool[Cells * Cells];
    private readonly Vector3[] _edge = new Vector3[4 * (Segments + 1)];
    private Mesh _line, _disc;
    private Texture2D _mask;
    private Material _still, _front;
    private Transform _wave;
    private float _traced;

    // 预览只有边线，不铺颜色。
    internal static GameObject Build(string name, Material line, bool preview)
    {
        var ring = new GameObject(name).AddComponent<GambleFloor>();
        ring._line = new Mesh { name = "RatLab · 赌徒圈线" };
        if (preview)
        {
            ring.Part("Line", ring._line, line);
            return ring.gameObject;
        }
        ring._disc = Disc();
        ring._mask = new Texture2D(Cells, Cells, TextureFormat.RGBA32, mipChain: false) { wrapMode = TextureWrapMode.Clamp };
        ring._still = ring.Ink(line, Still);
        ring._front = ring.Ink(line, Front);
        ring.Part("Floor", ring._disc, ring._still);
        ring._wave = ring.Part("Front", ring._disc, ring._front);
        ring.Part("Line", ring._line, line);
        return ring.gameObject;
    }

    // chefHeight 是厨师身体中心离地多高，和 Gamble.InReach 的起点一样。
    internal void Show(Vector3 spot, float radius, float chefHeight)
    {
        Look(spot, radius, chefHeight);
        Draw(radius);
        for (int i = 0; i < 2; i++)
        {
            transform.GetChild(i).localPosition = Vector3.up * Lift * (i + 1);
            transform.GetChild(i).localScale = new Vector3(radius, 1, radius);
        }
    }

    // 预览每帧都跟着厨师走，不查遮挡，整圈都画。半径变了才重建。
    internal void Trace(float radius)
    {
        if (_traced == radius)
            return;
        _traced = radius;
        System.Array.Fill(_open, true);
        Draw(radius);
    }

    // done 从 0 走到 1。圆片放大多少，贴图就跟着取多大一块，墙影留在原地。
    internal void Sweep(float done, float radius)
    {
        done = Mathf.Clamp(done, .01f, 1f);
        _wave.localScale = new Vector3(radius * done, 1, radius * done);
        _front.SetTextureScale("_BaseColorMap", Vector2.one * done);
        _front.SetTextureOffset("_BaseColorMap", Vector2.one * (.5f - done * .5f));
    }

    // 每一格放一只站在地上的鼠，照 Gamble.InReach 的两条线查厨师够不够得着。只在起手时查一次。
    private void Look(Vector3 spot, float radius, float chefHeight)
    {
        var rule = new QueryParameters(FieldEffects.Walls, hitMultipleFaces: false, QueryTriggerInteraction.Ignore);
        var rays = new NativeArray<RaycastCommand>(2 * _open.Length, Allocator.TempJob);
        var hits = new NativeArray<RaycastHit>(rays.Length, Allocator.TempJob);
        for (int i = 0; i < _open.Length; i++)
        {
            var side = new Vector3(i % Cells + .5f, 0, i / Cells + .5f) * (2f * radius / Cells) - new Vector3(radius, 0, radius);
            var toward = side + Vector3.up * (FieldEffects.BodyHeight - chefHeight);
            rays[2 * i] = new RaycastCommand(spot + Vector3.up * chefHeight, toward.normalized, rule, toward.magnitude);
            rays[2 * i + 1] = new RaycastCommand(spot + Vector3.up * Gamble.WallHeight, side.normalized, rule, side.magnitude);
        }
        RaycastCommand.ScheduleBatch(rays, hits, 64).Complete();
        var ink = new Color32[_open.Length];
        for (int i = 0; i < _open.Length; i++)
            _open[i] = !hits[2 * i].collider && !hits[2 * i + 1].collider;
        rays.Dispose();
        hits.Dispose();
        // 每格和周围八格取平均，影子的边是软的，看不出格子。
        for (int i = 0; i < _open.Length; i++)
        {
            int lit = 0;
            for (int n = 0; n < 9; n++)
            {
                int x = Mathf.Clamp(i % Cells + n % 3 - 1, 0, Cells - 1), z = Mathf.Clamp(i / Cells + n / 3 - 1, 0, Cells - 1);
                lit += _open[z * Cells + x] ? 1 : 0;
            }
            ink[i] = new Color32(255, 255, 255, (byte)(lit * 255 / 9));
        }
        _mask.SetPixels32(ink);
        _mask.Apply(updateMipmaps: false);
    }

    private bool Reached(Vector3 side)
    {
        int Cell(float at) => Mathf.Clamp((int)((at * .5f + .5f) * Cells), 0, Cells - 1);
        return _open[Cell(side.z) * Cells + Cell(side.x)];
    }

    // 边线只画够得着的那几段圆弧，隔着墙就断开。截面依次是外壁、顶面、内壁，高矮由 Fit 每帧定。
    private void Draw(float radius)
    {
        var lit = new bool[Segments];
        for (int i = 0; i < Segments; i++)
            lit[i] = Reached(Around(i + .5f) * (1f - 1f / Cells));
        for (int i = 0; i < Segments; i++)
            for (int n = 1; n <= Gap && !lit[i]; n++)
                for (int back = 1; back <= Gap + 1 - n && !lit[i]; back++)
                    lit[i] = lit[(i + n) % Segments] && lit[(i - back + Segments) % Segments];
        var triangles = new int[18 * Segments];
        for (int i = 0; i <= Segments; i++)
        {
            for (int k = 0; k < 4; k++)
                _edge[4 * i + k] = Around(i) * (radius - (k < 2 ? 0f : Width));
            // Unity 里顺时针的一面朝外。三段都按这个顺序，外壁朝外、顶面朝上、内壁朝圆心。
            for (int k = 0; k < 3 && i < Segments && lit[i]; k++)
            {
                int at = 6 * (3 * i + k), near = 4 * i + k, next = near + 4;
                triangles[at] = near;
                triangles[at + 1] = triangles[at + 3] = near + 1;
                triangles[at + 2] = triangles[at + 5] = next;
                triangles[at + 4] = next + 1;
            }
        }
        _line.Clear();
        _line.vertices = _edge;
        _line.triangles = triangles;
    }

    // 圈大，近处的边就在脚下，远处的边在十几米外。每一段各按自己离镜头多远算高矮，近处不臃肿，远处不断线。
    internal void Fit(Vector3 eye)
    {
        for (int i = 0; i <= Segments; i++)
        {
            float height = AimFx.LineRise(Vector3.Distance(eye, transform.position + _edge[4 * i]));
            for (int k = 0; k < 4; k++)
                _edge[4 * i + k].y = k is 1 or 2 ? height : -2f * height;
        }
        _line.vertices = _edge;
        _line.RecalculateNormals();
        _line.RecalculateBounds();
    }

    private static Vector3 Around(float i) =>
        new(Mathf.Cos(i * 2f * Mathf.PI / Segments), 0, Mathf.Sin(i * 2f * Mathf.PI / Segments));

    private static Mesh Disc()
    {
        var points = new Vector3[Segments + 1];
        var uv = new Vector2[points.Length];
        var triangles = new int[3 * Segments];
        for (int i = 0; i <= Segments; i++)
        {
            points[i] = i == Segments ? Vector3.zero : Around(i);
            uv[i] = new Vector2(points[i].x, points[i].z) * .5f + Vector2.one * .5f;
            if (i == Segments)
                break;
            (triangles[3 * i], triangles[3 * i + 1], triangles[3 * i + 2]) = (Segments, (i + 1) % Segments, i);
        }
        var disc = new Mesh { name = "RatLab · 赌徒圈面", vertices = points, uv = uv, triangles = triangles };
        disc.RecalculateNormals();
        return disc;
    }

    private Material Ink(Material source, float level)
    {
        var ink = new Material(source);
        ink.SetColor(FadedLit.Tint, new Color(Peach.r, Peach.g, Peach.b, level));
        ink.SetColor("_EmissiveColor", Peach * (1.15f * level));
        ink.SetTexture("_BaseColorMap", _mask);
        // 手电照过来时不反光，免得地上多一道亮条。
        ink.SetFloat("_Smoothness", 0f);
        return ink;
    }

    private Transform Part(string name, Mesh mesh, Material ink)
    {
        var part = new GameObject(name);
        part.transform.SetParent(transform, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var draw = part.AddComponent<MeshRenderer>();
        draw.sharedMaterial = ink;
        draw.shadowCastingMode = ShadowCastingMode.Off;
        draw.receiveShadows = false;
        return part.transform;
    }

    private void OnDestroy()
    {
        foreach (Object item in new Object[] { _line, _disc, _mask, _still, _front })
            Destroy(item);
    }
}
