using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>只替换厨师眼中的鼠身和帽子。显隐、表情、动作、手中物都由原版控制。</summary>
internal static class WispVisual
{
    private static readonly List<(Renderer Mesh, Material[] Original, Material[] Fade, ShadowCastingMode Shadow)> Parts = new();
    private static readonly HashSet<Renderer> Hidden = new();
    private static RatController _rat;
    private static Renderer[] _hat;
    private static Material _skin;
    private static bool _faded;

    internal static void Apply(ChefController chef, in Frame state)
    {
        // 鼠本人只看 HUD，不能因没有厨师视角就每帧清掉自己的渐变。
        if (state.Job == Job.Wisp)
            return;
#if RATLAB_PRACTICE
        Show(chef, Wisp.Target(chef, state));
    }

    // 单机练习预览时，厨师只提供原生透明材质，镜头和移动仍属于本鼠。
    internal static void Show(ChefController chef, RatController rat)
    {
        if (!rat || !rat.AllVisuals || !rat.RatAnimation || !chef || !chef.FlashlightLightOff)
#else
        var rat = Wisp.Target(chef, state);
        if (!rat || !rat.AllVisuals || !rat.RatAnimation || !chef.FlashlightLightOff)
#endif
        {
            Reset();
            return;
        }
        var hat = rat.HatHolder ? rat.HatHolder.HatRenderers : null;
        var skin = rat.RatAnimation.GetRatMaterial();
        if (_rat != rat || _hat != hat || _skin != skin)
            Release();

        float opacity = Wisp.Opacity(rat);
        if (opacity >= 1f)
        {
            Restore();
            return;
        }
        if (!_rat)
        {
            _rat = rat;
            _hat = hat;
            _skin = skin;
            // 名字和说话图标也挂在鼠身上，只取骨骼模型和另生成的帽子。
            foreach (var mesh in rat.AllVisuals.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Add(mesh, chef.FlashlightLightOff);
            if (hat != null)
                foreach (var mesh in hat)
                    if (mesh is MeshRenderer)
                        Add(mesh, chef.FlashlightLightOff);
        }
        if (opacity > 0f)
            RestoreRendering();
        foreach (var part in Parts)
        {
            if (!part.Mesh)
                continue;
            // 完全隐身时跳过绘制，手电也照不出反光。只登记本模块关闭的网格。
            if (opacity == 0f && !part.Mesh.forceRenderingOff)
            {
                part.Mesh.forceRenderingOff = true;
                Hidden.Add(part.Mesh);
            }
            foreach (var material in part.Fade)
            {
                if (!material)
                    continue;
                var color = material.GetColor(FadedLit.Tint);
                color.a = opacity;
                material.SetColor(FadedLit.Tint, color);
            }
            if (!_faded || part.Mesh.sharedMaterial != part.Fade[0])
            {
                part.Mesh.shadowCastingMode = ShadowCastingMode.Off;
                part.Mesh.sharedMaterials = part.Fade;
            }
        }
        _faded = true;
    }

    private static void Add(Renderer mesh, Material lit)
    {
        if (!mesh || mesh.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
            return;
        var original = mesh.sharedMaterials;
        if (original.Length == 0)
            return;
        var fade = new Material[original.Length];
        for (int i = 0; i < original.Length; i++)
        {
            var source = original[i];
            if (!source)
                continue;
            // NewRatShader 的 _MainTexture 是分区遮罩，不能直接当作彩色贴图。
            var copy = fade[i] = FadedLit.Copy(lit);
            if (source.HasProperty("_FurColor"))
            {
                bool skin = mesh.name is "tail" or "ears" or "nose";
                copy.SetColor(FadedLit.Tint, source.GetColor(skin ? "_SkinColor" : "_FurColor"));
            }
            else
            {
                copy.SetColor(FadedLit.Tint, source.HasProperty(FadedLit.Tint) ? source.GetColor(FadedLit.Tint) :
                    source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
                if (source.HasProperty("_Texture"))
                    copy.SetTexture("_BaseColorMap", source.GetTexture("_Texture"));
                else if (source.HasProperty("_BaseColorMap"))
                    copy.SetTexture("_BaseColorMap", source.GetTexture("_BaseColorMap"));
            }
            copy.SetFloat("_Metallic", 0f);
            copy.SetFloat("_Smoothness", .3f);
            copy.SetColor("_EmissiveColor", Color.black);
        }
        Parts.Add((mesh, original, fade, mesh.shadowCastingMode));
    }

    private static void RestoreRendering()
    {
        foreach (var mesh in Hidden)
            if (mesh)
                mesh.forceRenderingOff = false;
        Hidden.Clear();
    }

    // 快速移动和被抱期间还原原材质，保留副本供下一次减速。换皮时不覆盖原版刚写入的新皮肤。
    private static void Restore()
    {
        if (!_faded)
            return;
        RestoreRendering();
        foreach (var part in Parts)
            if (part.Mesh)
            {
                if (part.Mesh.sharedMaterial == part.Fade[0])
                    part.Mesh.sharedMaterials = part.Original;
                part.Mesh.shadowCastingMode = part.Shadow;
            }
        _faded = false;
    }

    internal static void Reset()
    {
        Wisp.Reset();
        Release();
    }

#if RATLAB_PRACTICE
    internal static void Release()
#else
    private static void Release()
#endif
    {
        if (ReferenceEquals(_rat, null))
            return;
        Restore();
        foreach (var part in Parts)
            foreach (var material in part.Fade)
                if (material)
                    Object.Destroy(material);
        Parts.Clear();
        _rat = null;
        _skin = null;
        _hat = null;
    }
}
