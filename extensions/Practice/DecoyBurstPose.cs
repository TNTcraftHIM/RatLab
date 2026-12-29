using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Practice;

// 只取真鼠的跑步控制器、骨骼和外观。一副不渲染的骨架供六个可见网格共用。
internal sealed class DecoyBurstPose
{
    private readonly List<(Transform Source, Transform Copy)> _nodes = new();
    private readonly List<(SkinnedMeshRenderer Source, Mesh Frame)> _skins = new();
    private readonly List<(Transform Node, Mesh Mesh, Material[] Materials, bool Visible)> _parts = new();
    private readonly Transform _rig;
    private readonly Animator _animator;
    private readonly float _forwardScale;

    internal DecoyBurstPose(Transform parent, RatController rat)
    {
        _rig = new GameObject("RatLab · 跑姿").transform;
        _rig.SetParent(parent, false);
        _rig.localScale = rat.AllVisuals.lossyScale;
        var animation = rat.RatAnimation;
        var driver = animation.Animator;
        var bones = new Dictionary<Transform, Transform> { [rat.AllVisuals] = _rig };
        Transform Bone(Transform source) => CloneNode(source, bones, null);

        var hats = driver.GetComponentInChildren<HatHolder>(true);
        foreach (var skin in driver.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skin.sharedMesh || skin.name == "eyes_dead")
                continue;
            var copy = Bone(skin.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
            copy.enabled = false;
            copy.sharedMesh = skin.sharedMesh;
            copy.bones = skin.bones.Select(Bone).ToArray();
            copy.rootBone = Bone(skin.rootBone);
            copy.updateWhenOffscreen = true;
            for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                copy.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
            var frame = new Mesh { name = "RatLab " + skin.name };
            frame.MarkDynamic();
            _skins.Add((copy, frame));
            bool hide = skin.name == "ears" && hats && hats.CurrentHat && !hats.CurrentHat.ShowEars;
            _parts.Add((copy.transform, frame, skin.sharedMaterials, !hide));
        }
        if (hats && hats.CurrentHat)
            foreach (var part in hats.CurrentHat.GetComponentsInChildren<MeshRenderer>(true))
                _parts.Add((Bone(part.transform), part.GetComponent<MeshFilter>().sharedMesh, part.sharedMaterials, true));

        // 原生 RatAnimation 用局部前进速度驱动步态。独立 Animator 不接管位移，也不播放脚步事件。
        _forwardScale = animation.transform.InverseTransformVector(animation.transform.forward).z;
        _animator = Bone(driver.transform).gameObject.AddComponent<Animator>();
        _animator.fireEvents = false;
        _animator.applyRootMotion = false;
        _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _animator.avatar = driver.avatar;
        _animator.runtimeAnimatorController = driver.runtimeAnimatorController;
        _animator.SetBool("IsGrounded", true);
        _animator.SetFloat("SpeedX", 0f);
    }

    private static void CopyLocal(Transform source, Transform target)
    {
        target.localPosition = source.localPosition;
        target.localRotation = source.localRotation;
        target.localScale = source.localScale;
    }

    private static Transform CloneNode(Transform source, Dictionary<Transform, Transform> bones,
        List<(Transform Source, Transform Copy)> follow)
    {
        if (!source)
            return null;
        if (bones.TryGetValue(source, out var existing))
            return existing;
        var copy = new GameObject(source.name).transform;
        copy.SetParent(CloneNode(source.parent, bones, follow), false);
        CopyLocal(source, copy);
        bones.Add(source, copy);
        follow?.Add((source, copy));
        return copy;
    }

    internal void Attach(Transform target)
    {
        target.localScale = _rig.localScale;
        var nodes = new Dictionary<Transform, Transform> { [_rig] = target };
        foreach (var part in _parts)
        {
            var node = CloneNode(part.Node, nodes, _nodes).gameObject;
            node.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            var surface = node.AddComponent<MeshRenderer>();
            surface.sharedMaterials = part.Materials;
            surface.enabled = part.Visible;
        }
    }

    internal void Speed(float value)
    {
        _animator.SetFloat("Speed", value);
        _animator.SetFloat("SpeedY", value * _forwardScale);
    }

    internal void Draw()
    {
        foreach (var (source, copy) in _nodes)
            if (copy)
                CopyLocal(source, copy);
        foreach (var (source, frame) in _skins)
            source.BakeMesh(frame, useScale: true);
    }

    internal void Release()
    {
        foreach (var (_, frame) in _skins)
            Object.Destroy(frame);
        _skins.Clear();
    }
}
