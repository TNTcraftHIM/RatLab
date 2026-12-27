using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只在内存里复用当前角色的骨骼和外观。没有第二个玩家、网络对象或可交互碰撞体。</summary>
internal sealed class StandIn
{
    private readonly Dictionary<Transform, Transform> _bones = new();
    private readonly List<(SkinnedMeshRenderer Source, SkinnedMeshRenderer Copy, int Count)> _faces = new();

    public static StandIn Dress(Transform target, Animator model, Transform mirrorRoot = null)
    {
        var source = model.transform;
        var root = mirrorRoot ? mirrorRoot : source;
        var pose = new StandIn();
        var bones = pose._bones;
        bones.Add(root, target);
        // 只反转替身的局部横轴。左右脚、头部和帽子随当前姿势一起镜像。
        var scale = root.lossyScale;
        if (mirrorRoot)
            scale.x = -scale.x;
        target.localScale = scale;

        Transform Bone(Transform original)
        {
            if (!original)
                return null;
            if (bones.TryGetValue(original, out var existing))
                return existing;
            var copy = new GameObject(original.name).transform;
            copy.SetParent(Bone(original.parent), false);
            bones.Add(original, copy);
            return copy;
        }

        foreach (var shape in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!shape.sharedMesh || shape.name == "eyes_dead")
                continue;
            var copy = Bone(shape.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = shape.sharedMesh;
            copy.sharedMaterials = shape.sharedMaterials;
            copy.bones = shape.bones.Select(Bone).ToArray();
            copy.rootBone = Bone(shape.rootBone);
            copy.localBounds = shape.localBounds;
            copy.updateWhenOffscreen = true;
            int count = shape.sharedMesh.blendShapeCount;
            if (count > 0)
                pose._faces.Add((shape, copy, count));
        }

        var hats = mirrorRoot ? source.GetComponentInChildren<HatHolder>(true) : null;
        if (hats && hats.CurrentHat)
            foreach (var part in hats.CurrentHat.GetComponentsInChildren<MeshRenderer>())
            {
                var node = Bone(part.transform).gameObject;
                node.AddComponent<MeshFilter>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                node.AddComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
            }

        bones.Remove(root);
        pose.Follow();
        return pose;
    }

    // 原版在 LateUpdate 补上转身、视线、眨眼等动作。只读骨骼和表情，不再启动会触发脚步事件的动画器。
    public void Follow()
    {
        foreach (var pair in _bones)
        {
            if (!pair.Key)
                continue;
            pair.Value.localPosition = pair.Key.localPosition;
            pair.Value.localRotation = pair.Key.localRotation;
            pair.Value.localScale = pair.Key.localScale;
        }
        foreach (var (source, copy, count) in _faces)
            if (source)
                for (int i = 0; i < count; i++)
                    copy.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
    }
}
