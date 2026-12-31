using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.API;

/// <summary>沿用游戏里的 HDRP/Lit。只在材质副本上切透明混合，仍由场景深度遮挡。职业特效和地图共用，所以放在 API 里。</summary>
internal static class FadedLit
{
    internal static readonly int Tint = Shader.PropertyToID("_BaseColor");

    internal static Material Copy(Material source)
    {
        var copy = new Material(source);
        copy.SetFloat("_SurfaceType", 1);
        copy.SetFloat("_BlendMode", 0);
        copy.SetFloat("_EnableBlendModePreserveSpecularLighting", 0);
        copy.SetFloat("_SrcBlend", (float)BlendMode.One);
        copy.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        copy.SetFloat("_AlphaDstBlend", (float)BlendMode.OneMinusSrcAlpha);
        copy.SetFloat("_ZWrite", 0);
        copy.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.LessEqual);
        copy.SetFloat("_ZTestTransparent", (float)CompareFunction.LessEqual);
        copy.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        copy.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
        copy.SetOverrideTag("RenderType", "Transparent");
        copy.renderQueue = (int)RenderQueue.Transparent;
        return copy;
    }
}
