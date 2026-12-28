using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>放置预览只复制手中原夹的网格和材质，不带动画、碰撞或交互。</summary>
internal static class TrapModel
{
    internal static Transform Create(Mousetrap source)
    {
        // 拿起已触发的夹子时，等原版合页复位再缓存待发姿势。
        if (!source.Animator || source.HasTriggeredVar.Value || source.Animator.IsInTransition(0))
            return null;
        var root = new GameObject("RatLab · 夹口").transform;
        root.localScale = source.transform.lossyScale;
        CopyBranch(source.Animator.transform, root);
        return root;
    }

    private static void CopyBranch(Transform source, Transform parent)
    {
        var part = new GameObject(source.name);
        var copy = part.transform;
        copy.SetParent(parent, false);
        copy.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
        copy.localScale = source.localScale;
        if (source.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh &&
            source.TryGetComponent<MeshRenderer>(out var renderer))
        {
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var mesh = part.AddComponent<MeshRenderer>();
            mesh.sharedMaterials = renderer.sharedMaterials;
            mesh.shadowCastingMode = ShadowCastingMode.Off;
        }
        for (int i = 0; i < source.childCount; i++)
            CopyBranch(source.GetChild(i), copy);
    }
}
