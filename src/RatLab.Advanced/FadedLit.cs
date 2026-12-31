using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>沿用游戏里的 HDRP/Lit。只在材质副本上切透明混合，仍由场景深度遮挡。</summary>
internal static class FadedLit
{
    internal static readonly int Tint = Shader.PropertyToID("_BaseColor");
    private static Material _haze;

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

    // 原版那团烟近乎全黑，在暗厨房里像影子。它的材质只支持不透明，所以换成厨师手电灯罩的材质，调成浅灰半透明。
    internal static void Haze(GameObject smoke)
    {
        if (!_haze)
        {
            _haze = Copy(PrefabManager.instance.ChefObject.GetComponentInChildren<ChefController>(true).FlashlightLightOff);
            _haze.SetTexture("_BaseColorMap", null);
            _haze.SetColor("_EmissiveColor", Color.black);
            _haze.SetFloat("_Metallic", 0);
            _haze.SetFloat("_Smoothness", 0);
            // 颜色和浓淡待试玩。
            _haze.SetColor(Tint, new Color(.8f, .8f, .78f, .5f));
        }
        smoke.GetComponent<Renderer>().sharedMaterial = _haze;
    }
}
