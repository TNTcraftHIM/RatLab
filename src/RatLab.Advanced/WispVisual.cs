using System.Collections.Generic;
using RatLab.API;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>各端只替换幽影的鼠身和帽子。显隐、表情、动作、手中物都由原版控制。</summary>
internal static class WispVisual
{
    private static readonly List<(Renderer Mesh, Material[] Original, Material[] Fade, ShadowCastingMode Shadow)> Parts = new();
    private static readonly HashSet<Renderer> Hidden = new();
    private static RatController _rat;
    private static Renderer[] _hat;
    private static Material _skin;
    private static bool _faded;
    private static float _lastOpacity = float.NaN;

    internal static void Apply(in Frame state)
    {
        if (state.WispActorPlusOne == 0)
            Reset();
        else
            Show(null, Wisp.Target(state));
    }

    // 练习预览可直接提供场上的厨师。其他视角只在创建透明材质副本时取一次。
    internal static void Show(ChefController chef, RatController rat)
    {
        if (!rat || !rat.AllVisuals || !rat.RatAnimation)
        {
            // 第一人称沿用原版隐藏，只交回网格，保留本人提示使用的渐变和读条。
            Release();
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
            if (!chef)
                chef = Stealth.CurrentChef(GameManager.instance);
            if (!chef || !chef.FlashlightLightOff)
                return;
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
            _lastOpacity = float.NaN;
        }
        bool writeOpacity = opacity != _lastOpacity;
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
            if (writeOpacity)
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
        _lastOpacity = opacity;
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
            // 鼠身、腿和帽子也是分开的网格，和隐行者一样写入深度。
            copy.SetFloat("_ZWrite", 1);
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
        _lastOpacity = float.NaN;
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
        _lastOpacity = float.NaN;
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
