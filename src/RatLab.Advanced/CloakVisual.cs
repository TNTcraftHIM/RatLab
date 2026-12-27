using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>各端只替换目标厨师的渲染材质，骨骼、手部动画和控制器继续由原版驱动。</summary>
internal static class CloakVisual
{
    private static readonly List<(Renderer Mesh, Material[] Original, Material[] Fade,
        bool Off, ShadowCastingMode Shadows)> Parts = new();
    private static readonly List<(Light Lamp, bool Enabled)> Lights = new();
    private static readonly Dictionary<Material, Material> Copies = new();
    private static readonly int Tint = Shader.PropertyToID("_BaseColor");
    private static ChefController _chef;
    private static Material[] _flashlight;
    private static bool _hidden;

    public static void Apply(Frame frame)
    {
        var game = GameManager.instance;
        if (frame.Cloak == CloakPhase.None || !game || !game.NetworkManager)
        {
            Reset();
            return;
        }
        double elapsed = game.NetworkManager.ServerTime.Time - frame.CloakAt;
        if (!CloakRules.Active(frame.Cloak, elapsed))
        {
            Reset();
            return;
        }
        if (!_chef || !_chef.IsSpawned || _chef.NetworkObjectId != frame.CloakActor)
        {
            Reset();
            foreach (var chef in game.ChefControllers)
                if (chef && chef.IsSpawned && chef.NetworkObjectId == frame.CloakActor)
                {
                    Bind(chef);
                    break;
                }
            if (!_chef)
                return;
        }

        float opacity = CloakRules.Opacity(frame.Cloak, elapsed);
        if (!_hidden || opacity > 0)
        {
            _hidden = opacity <= 0;
            foreach (var copy in Copies.Values)
            {
                var color = copy.GetColor(Tint);
                color.a = opacity;
                copy.SetColor(Tint, color);
            }
            foreach (var part in Parts)
                if (part.Mesh)
                {
                    part.Mesh.forceRenderingOff = _hidden || part.Off || part.Shadows == ShadowCastingMode.ShadowsOnly;
                    // 原版还会逐帧给眼睛写回材质。
                    if (!_hidden)
                        part.Mesh.sharedMaterials = part.Fade;
                }
        }
        SuppressFlashlight();
    }

    private static void Bind(ChefController chef)
    {
        _chef = chef;
        foreach (var mesh in chef.GetComponentsInChildren<Renderer>(true))
        {
            var original = mesh.sharedMaterials;
            var fade = new Material[original.Length];
            for (int i = 0; i < original.Length; i++)
            {
                var source = mesh == chef.FlashlightRenderer && i == 1 ? chef.FlashlightLightOff : original[i];
                if (!source)
                    continue;
                if (!Copies.TryGetValue(source, out var copy))
                    Copies.Add(source, copy = Transparent(source, chef.FlashlightLightOff));
                fade[i] = copy;
            }
            if (mesh == chef.FlashlightRenderer)
                _flashlight = fade;
            Parts.Add((mesh, original, fade, mesh.forceRenderingOff, mesh.shadowCastingMode));
            mesh.shadowCastingMode = ShadowCastingMode.Off;
        }
        foreach (var lamp in chef.GetComponentsInChildren<Light>(true))
        {
            Lights.Add((lamp, lamp.enabled));
            lamp.enabled = false;
        }
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
    }

    // 衣服和手用 RatFpsShader 裁切，直接改 alpha 不会渐隐。沿用原版 HDRP/Lit 的透明变体和原贴图。
    private static Material Transparent(Material source, Material lit)
    {
        bool custom = source.HasProperty("_Texture");
        var copy = new Material(custom ? lit : source);
        if (custom)
        {
            copy.SetTexture("_BaseColorMap", source.GetTexture("_Texture"));
            copy.SetColor(Tint, source.GetColor("_Color"));
            copy.SetFloat("_Metallic", source.GetFloat("_Metallic"));
            copy.SetFloat("_Smoothness", source.GetFloat("_Smoothness"));
        }
        copy.SetColor("_EmissiveColor", Color.black);
        copy.SetFloat("_SurfaceType", 1);
        copy.SetFloat("_BlendMode", 0);
        copy.SetFloat("_EnableBlendModePreserveSpecularLighting", 0);
        copy.SetFloat("_SrcBlend", (float)BlendMode.One);
        copy.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        copy.SetFloat("_AlphaDstBlend", (float)BlendMode.OneMinusSrcAlpha);
        copy.SetFloat("_ZWrite", 0);
        copy.SetFloat("_ZTestDepthEqualForOpaque", (float)CompareFunction.LessEqual);
        copy.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        copy.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
        copy.SetOverrideTag("RenderType", "Transparent");
        copy.renderQueue = (int)RenderQueue.Transparent;
        return copy;
    }

    // ChefController.LateUpdate 可能晚于插件，重写灯和发光的第二个材质槽。每台相机剔除前再关一次。
    private static void BeforeCamera(ScriptableRenderContext context, Camera camera) => SuppressFlashlight();

    private static void SuppressFlashlight()
    {
        if (!_chef)
            return;
        if (_chef.FlashlightLight)
            _chef.FlashlightLight.enabled = false;
        if (!_hidden && _chef.FlashlightRenderer && _flashlight != null)
            _chef.FlashlightRenderer.sharedMaterials = _flashlight;
    }

    public static void Reset()
    {
        if (ReferenceEquals(_chef, null))
            return;
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        bool live = _chef && _chef.IsSpawned;
        bool on = live && _chef.FlashlightOnVar.Value;
        foreach (var part in Parts)
            if (part.Mesh)
            {
                if (live && part.Mesh == _chef.FlashlightRenderer && part.Original.Length > 1)
                    part.Original[1] = on ? _chef.FlashlightLightOn : _chef.FlashlightLightOff;
                part.Mesh.sharedMaterials = part.Original;
                part.Mesh.shadowCastingMode = part.Shadows;
                part.Mesh.forceRenderingOff = part.Off;
            }
        foreach (var (lamp, enabled) in Lights)
            if (lamp)
                lamp.enabled = live && lamp == _chef.FlashlightLight ? on : enabled;
        foreach (var copy in Copies.Values)
            Object.Destroy(copy);
        Copies.Clear();
        Parts.Clear();
        Lights.Clear();
        _chef = null;
        _flashlight = null;
        _hidden = false;
    }
}
