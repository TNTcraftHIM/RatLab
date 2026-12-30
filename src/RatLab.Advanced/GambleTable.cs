using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

// 只画桌面和三只相同的倒扣碗。与主相机、场景曝光、出牌和答案无关。
internal static class GambleTable
{
    private const int Width = 1200, Height = 480, Cell = Width / 3;
    private const float Radius = Cell * .318f;
    // 从桌面上方约 29 度观察。桌面上的圆投影为椭圆。
    private const float Tilt = .485f, Rise = .875f;
    private static Texture2D _picture;

    internal static Texture Show()
    {
        if (_picture || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return _picture;

        // 原版碗的局部 +Z 指向口沿。网格禁用 CPU 顶点读取，按实际高径比和釉色画旋转曲面。
        float ratio = .60f;
        Color glaze = new Color32(255, 227, 189, 255);
        foreach (var item in Object.FindObjectsByType<RatEnterable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var bowl = item.transform.Find("bowl");
            if (!bowl || !bowl.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                !bowl.TryGetComponent<MeshRenderer>(out var source) || !source.sharedMaterial)
                continue;
            var size = filter.sharedMesh.bounds.size;
            if (size.x > 0)
                ratio = Mathf.Clamp(size.z / size.x, .5f, .65f);
            if (source.sharedMaterial.HasProperty("_BaseColor"))
                glaze = source.sharedMaterial.GetColor("_BaseColor");
            break;
        }

        float height = Radius * 2 * ratio * Rise;
        float rim = (Height - height + Radius * Tilt * .44f) * .5f;
        var pixels = new Color32[Width * Height];
        Wood(pixels, rim);
        Porcelain(pixels, rim, height, Color.Lerp(glaze, new Color32(255, 248, 224, 255), .5f));
        _picture = new Texture2D(Width, Height, TextureFormat.RGBA32, true)
        {
            name = "RatLab · Three bowls",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        _picture.SetPixels32(pixels);
        _picture.Apply(true, true);
        return _picture;
    }

    private static void Wood(Color32[] pixels, float rim)
    {
        for (int y = 0; y < Height; y++)
        {
            float v = 2f * y / Height - 1;
            float z = (y - rim) / (Radius * Tilt);
            float edge = Mathf.Abs(v * 3 + .21f - Mathf.Round(v * 3 + .21f));
            float seam = Mathf.SmoothStep(.64f, 1f, edge * 56);
            for (int x = 0; x < Cell; x++)
            {
                float dx = (x + .5f - Cell / 2) / Radius;
                float r = dx * dx + z * z;
                float cast = (dx - .22f) * (dx - .22f) + (z - .20f) * (z - .20f);
                // 阴影紧贴碗口，往右后方散开。三列的碗和投影完全相同。
                float shade = 1 - .62f / (1 + Mathf.Pow(r, 13)) - .32f / (1 + cast * cast);
                for (int i = x; i < Width; i += Cell)
                {
                    float u = 2f * i / Width - 1;
                    float grain = Mathf.PerlinNoise(3 + 2 * u, 100 + v * 79 + .7f * Mathf.Sin(u * 7 + v * 19));
                    float light = (1.10f - .18f * u * u - .23f * v * v + .19f * (grain - .5f)) * seam * shade;
                    pixels[y * Width + i] = Rgb(152, 86, 46, light);
                }
            }
        }
    }

    // 每列从碗足向口沿扫过水平截面。先画靠近镜头的截面，下一圈只补新露出的部分。
    private static void Porcelain(Color32[] pixels, float rim, float height, Color cream)
    {
        for (int column = 0; column < Cell; column++)
        {
            float x = (column + .5f - Cell / 2) / Radius;
            if (Mathf.Abs(x) > 1)
                continue;
            int lo = Height, hi = -1;
            const int steps = 192;
            for (int row = steps; row >= 0; row--)
            {
                float t = (float)row / steps;
                float curve = Mathf.Clamp01((t - .22f) / .7f);
                float radius = 1 - .44f * curve * curve * curve;
                float d = radius * radius - x * x;
                if (d <= 0)
                    continue;
                float z = Mathf.Sqrt(d);
                float y = rim + t * height;
                float half = Radius * Tilt * z;
                int bottom = Mathf.RoundToInt(y - half), top = Mathf.RoundToInt(y + half);
                if (row == steps)
                {
                    // 碗足朝上，内凹的圆底和外圈亮边一同保留。
                    for (int p = bottom; p <= top; p++)
                    {
                        float a = (p - y) / (Radius * Tilt);
                        float dist = Mathf.Sqrt(x * x + a * a);
                        float light = dist > .535f ? .70f : dist > .46f ? 1.05f :
                            dist > .425f ? .62f : .91f + x * .1f - a * .08f;
                        Paint(p, Glaze(cream, light));
                    }
                }
                else
                {
                    float slope = t > .92f ? 0 : 2.25f * curve * curve;
                    if (bottom < lo)
                    {
                        var color = Side(t, x / radius, z / radius, slope, cream);
                        for (int p = bottom; p < lo && p <= top; p++)
                            Paint(p, color);
                    }
                    if (top > hi)
                    {
                        var color = Side(t, x / radius, -z / radius, slope, cream);
                        for (int p = top; p > hi && p >= bottom; p--)
                            Paint(p, color);
                    }
                }
                lo = Mathf.Min(lo, bottom);
                hi = Mathf.Max(hi, top);
            }

            void Paint(int y, Color32 color)
            {
                int i = y * Width + column;
                pixels[i] = pixels[i + Cell] = pixels[i + 2 * Cell] = color;
            }
        }
    }

    private static Color32 Side(float t, float x, float z, float slope, Color cream)
    {
        float diffuse = Mathf.Clamp01((.72f * slope - .64f * x + .32f * z) / Mathf.Sqrt(1 + slope * slope));
        float light = .57f + .46f * diffuse + .11f * t;
        if (t < .04f)
            light *= .5f + t * 12;
        // 两道蓝绿釉线围住口沿，弧面高光沿左侧收窄。
        if (t is >= .085f and <= .14f or >= .17f and <= .19f)
            return Rgb(56, 126, 128, light);
        float shine = 1 - Mathf.Clamp01(Mathf.Abs(x + .52f) * 8 + Mathf.Abs(t - .54f) * 2.6f);
        return Glaze(cream, light + shine * .23f);
    }

    private static Color32 Glaze(Color color, float light) =>
        Rgb(color.r * 255, color.g * 255, color.b * 255, light);

    private static Color32 Rgb(float r, float g, float b, float light) =>
        new((byte)Mathf.Min(255, r * light), (byte)Mathf.Min(255, g * light), (byte)Mathf.Min(255, b * light), 255);

    internal static void Clear()
    {
        if (_picture)
            Object.Destroy(_picture);
        _picture = null;
    }
}
