using UnityEngine;

namespace RatLab.API;

/// <summary>名单和详情顶上的小图，是一张大图里的一块。</summary>
internal readonly struct Icon
{
    public readonly Texture Texture;
    public readonly Rect Area;

    public Icon(Texture texture, Rect area)
    {
        Texture = texture;
        Area = area;
    }
}
