using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Advanced;

/// <summary>普通物品合成完白边后，清空原版的遮罩，再单独给任务物件描一圈粗边。</summary>
internal static class TaskOutlinePass
{
    private static List<CustomPass> _passes;
    private static Mask _mask;
    private static FullScreenCustomPass _outline;
    private static float _rangeSquared;

    internal static void Show(SmellovisionUpdater updater, List<Renderer> lines)
    {
        if (_passes != updater.CustomPassVolume.customPasses)
        {
            Clear();
            if (lines.Count == 0)
                return;
            Attach(updater);
        }

        // 镜头到包围盒的距离只用来排除远物。具体哪一段边看得见、隔墙多淡，仍由原版材质决定。
        var eye = GameCamera.instance.Cam.transform.position;
        var nearby = _mask.HighlightRenderers;
        nearby.Clear();
        foreach (var line in lines)
            if (line && line.enabled && !line.forceRenderingOff && line.gameObject.activeInHierarchy &&
                line.bounds.SqrDistance(eye) <= _rangeSquared)
                nearby.Add(line);
        _mask.enabled = _outline.enabled = nearby.Count > 0;
    }

    private static void Attach(SmellovisionUpdater updater)
    {
        // 原版 SmellovisionPass 的第 0、1 道共用白色遮罩，第 2 道合成到画面。
        var passes = updater.CustomPassVolume.customPasses;
        var target = passes[0];
        var selection = updater.CustomPass.RendererMaterial;
        var original = (FullScreenCustomPass)passes[2];
        var material = new Material(original.fullscreenPassMaterial);
        // 练习房对照白盘、厕纸和预订牌的试值。颜色和粗细一起变化，保留原版可见距离。
        material.SetFloat("_OutlineWidth", 6.5f);
        material.SetColor("_OuterColor", new Color(1f, .92f, .3f));
        material.SetFloat("_BehindFactor", .55f);
        float range = selection.GetFloat("_MaxDistance");
        _rangeSquared = range * range;
        _mask = new Mask
        {
            name = "RatLab · 任务遮罩",
            targetColorBuffer = target.targetColorBuffer,
            targetDepthBuffer = target.targetDepthBuffer,
            clearFlags = ClearFlag.None,
            RendererMaterial = selection,
            HighlightRenderers = new()
        };
        _outline = new FullScreenCustomPass
        {
            name = "RatLab · 任务描边",
            targetColorBuffer = original.targetColorBuffer,
            targetDepthBuffer = original.targetDepthBuffer,
            clearFlags = original.clearFlags,
            fetchColorBuffer = original.fetchColorBuffer,
            materialPassName = original.materialPassName,
            fullscreenPassMaterial = material
        };
        passes.Add(_mask);
        passes.Add(_outline);
        _passes = passes;
    }

    internal static void Clear()
    {
        if (_passes == null)
            return;
        _passes.Remove(_mask);
        _passes.Remove(_outline);
        Object.Destroy(_outline.fullscreenPassMaterial);
        _passes = null;
        _mask = null;
        _outline = null;
    }

    private sealed class Mask : SmellovisionCustomPass
    {
        private readonly List<Material> _materials = new();

        protected override void Execute(CustomPassContext ctx)
        {
            // 窗口缩小时 HDRP 会复用大缓冲。只清当前视口会让描边从顶边和右边采到旧遮罩。
            var color = ctx.customColorBuffer.Value;
            var depth = ctx.customDepthBuffer.Value;
            ctx.cmd.SetRenderTarget(color.nameID, depth.nameID);
            ctx.cmd.ClearRenderTarget(true, true, Color.clear);
            CoreUtils.SetRenderTarget(ctx.cmd, color, depth, ClearFlag.None);
            foreach (var line in HighlightRenderers)
            {
                if (!line)
                    continue;
                int count = SubMeshCount(line);
                for (int i = 0; i < count; i++)
                    ctx.cmd.DrawRenderer(line, RendererMaterial, i);
            }
            _materials.Clear();
        }

        private int SubMeshCount(Renderer line)
        {
            // 静态合批的网格还含有别的物件，只取当前 Renderer 的材质槽。
            if (line.isPartOfStaticBatch)
            {
                line.GetSharedMaterials(_materials);
                return _materials.Count;
            }
            var mesh = line is SkinnedMeshRenderer skin ? skin.sharedMesh :
                line.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            return mesh ? mesh.subMeshCount : 1;
        }
    }
}
