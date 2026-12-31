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
    // 外部职业各带一张图，没带或读不出来的记成 null，改用爪印。
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> Own = new();
    private const string Paw = "job.none";

    internal static RawImage Create(RectTransform anchor)
    {
        var image = anchor.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    /// <summary>房规板、HUD 和开场介绍都从这里取图。键可以是图集里的键、登记职业的编号，或名单上用的登记名。
    /// 不是职业的键、图集没读到，都返回 null。</summary>
    internal static RatLab.API.Icon? Find(string key)
    {
        if (Array.IndexOf(Keys, key) < 0 && Registered(key) is { } role)
        {
            if (BuiltInRoles.Has(role))
                // 自带职业搬成登记的以后，图还在图集里原来那一格。
                key = RoleList.Art(role.Side, role.Name);
            else
            {
                if (!Own.TryGetValue(role.Id, out var icon))
                    Own.Add(role.Id, icon = LoadOwn(role));
                if (icon)
                    return new RatLab.API.Icon(icon, new Rect(0, 0, 1, 1));
                key = Paw;
            }
        }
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

    // HUD 和开场介绍按「插件 GUID.名字」问，名单按登记名问。两个插件的职业重名时，编号对得上的优先。
    private static RatLab.API.Role Registered(string key)
    {
        RatLab.API.Role named = null;
        foreach (var role in RatLab.API.Roles.All)
            if (role.Id == key)
                return role;
            else if (role.Name == key)
                named ??= role;
        return named;
    }

    // 图是作者给的，读坏了只影响这一个图标。
    private static Texture2D LoadOwn(RatLab.API.Role role)
    {
        string name = $"RatLab.{role.Name}.png";
        using var stream = role.Plugin.GetType().Assembly.GetManifestResourceStream(name);
        if (stream != null)
        {
            using var reader = new BinaryReader(stream);
            var icon = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = role.Id,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            if (ImageConversion.LoadImage(icon, reader.ReadBytes(checked((int)stream.Length)), true) &&
                icon.width == Tile && icon.height == Tile)
                return icon;
            UnityEngine.Object.Destroy(icon);
        }
        Debug.LogWarning($"[{role.Guid}] {role.Id} has no {Tile}x{Tile} {name}. Showing the paw instead.");
        return null;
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
        foreach (var icon in Own.Values)
            if (icon)
                UnityEngine.Object.Destroy(icon);
        Own.Clear();
    }
}
