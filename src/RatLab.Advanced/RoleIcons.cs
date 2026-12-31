using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 单张图集由 eng/role-icons.cjs 从 guide/roles 编译。名称取 Words 的稳定键，与语言无关。
internal static class RoleIcons
{
    private const int Columns = 7, Tile = 64;
    private static readonly string[] Keys =
    {
        "job.fighter", "job.glider", "job.magician", "job.medium", "job.mole", "job.none", "job.puppeteer",
        "job.scout", "job.shaman", "job.tarot", "job.trickster", "job.wildcard", "job.wisp", "style.cloak",
        "style.exile", "style.gambler", "style.gunslinger", "style.hunter", "style.listen", "style.scarecrow", "style.shepherd"
    };
    private static readonly int Rows = (Keys.Length + Columns - 1) / Columns;
    private static Texture2D _atlas;
    private static bool _loaded;

    internal static RawImage Create(RectTransform anchor)
    {
        var image = anchor.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    /// <summary>房规板按名单项的键来取图。不是职业的键、图集没读到，都返回 null。</summary>
    internal static RatLab.API.Icon? Find(string key)
    {
        int i = Array.IndexOf(Keys, key);
        if (i >= 0 && !_loaded)
            Load();
        if (i < 0 || !_atlas)
            return null;
        // PNG 从左上排起，UI 纹理坐标从左下起。每格四周留两个透明像素。
        return new RatLab.API.Icon(_atlas, new Rect((i % Columns) / (float)Columns,
            (Rows - 1 - i / Columns) / (float)Rows, 1f / Columns, 1f / Rows));
    }

    internal static void Set(RawImage image, string key)
    {
        if (Find(key) is not { } icon)
        {
            if (image.enabled)
                image.enabled = false;
            return;
        }
        if (image.enabled && image.texture == icon.Texture && image.uvRect == icon.Area)
            return;
        image.texture = icon.Texture;
        image.uvRect = icon.Area;
        image.enabled = true;
    }

    private static void Load()
    {
        _loaded = true;
        using var stream = typeof(RoleIcons).Assembly.GetManifestResourceStream("RatLab.RoleIcons.png");
        if (stream != null)
        {
            using var reader = new BinaryReader(stream);
            byte[] png = reader.ReadBytes(checked((int)stream.Length));
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = "RatLab role icons",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            if (ImageConversion.LoadImage(atlas, png, true) && atlas.width == Columns * Tile && atlas.height == Rows * Tile)
            {
                _atlas = atlas;
                return;
            }
            UnityEngine.Object.Destroy(atlas);
        }
        Debug.LogWarning("[RatLab] Role icon atlas unavailable. Showing role names only.");
    }

    internal static void Clear()
    {
        if (_atlas)
            UnityEngine.Object.Destroy(_atlas);
        _atlas = null;
        _loaded = false;
    }
}
