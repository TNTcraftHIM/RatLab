using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只在内存里复用当前角色的骨骼和外观。没有第二个玩家、网络对象或可交互碰撞体。</summary>
internal static class StandIn
{
    public static void Dress(Transform target, Animator model, bool running)
    {
        var source = model.transform;
        target.localScale = source.lossyScale;
        var bones = new Dictionary<Transform, Transform> { [source] = target };

        Transform Bone(Transform original)
        {
            if (!original)
                return null;
            if (bones.TryGetValue(original, out var existing))
                return existing;
            var copy = new GameObject(original.name).transform;
            copy.SetParent(Bone(original.parent), false);
            copy.localPosition = original.localPosition;
            copy.localRotation = original.localRotation;
            copy.localScale = original.localScale;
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
            for (int i = 0; i < shape.sharedMesh.blendShapeCount; i++)
                copy.SetBlendShapeWeight(i, shape.GetBlendShapeWeight(i));
        }
        if (!running)
            return;

        var hats = source.GetComponentInChildren<HatHolder>(true);
        if (hats && hats.CurrentHat)
            foreach (var part in hats.CurrentHat.GetComponentsInChildren<MeshRenderer>())
            {
                var node = Bone(part.transform).gameObject;
                node.AddComponent<MeshFilter>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                node.AddComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
            }

        var runner = target.gameObject.AddComponent<Animator>();
        runner.avatar = model.avatar;
        runner.runtimeAnimatorController = model.runtimeAnimatorController;
        runner.fireEvents = false;
        runner.applyRootMotion = false;
        runner.SetBool("IsGrounded", true);
        runner.SetFloat("Speed", Balance.DecoySpeed);
        runner.SetFloat("SpeedY", Balance.DecoySpeed);
        runner.Update(.08f);
    }
}
