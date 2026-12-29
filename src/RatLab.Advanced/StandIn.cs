using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只在内存里复用当前角色的骨骼和外观。没有第二个玩家、网络对象或可交互碰撞体。</summary>
internal sealed class StandIn
{
    private readonly Dictionary<Transform, Transform> _bones = new();
    private readonly List<(SkinnedMeshRenderer Source, SkinnedMeshRenderer Copy, int Count)> _faces = new();
    private readonly List<(SkinnedMeshRenderer Source, Mesh Frame)> _skins = new();

    public static StandIn Mirror(Transform target, RatController rat) =>
        Dress(target, rat.RatAnimation.Animator.transform, rat.AllVisuals, mirror: true);

    // 原版双手和动画器同属 Visuals。只取当前启用的网格，避开动画器下停用的旧手。
    public static void Scarecrow(Transform target, ChefController chef) =>
        Dress(target, chef.Visuals, chef.Visuals, mirror: false);

    // 原版追鼠时在红眼和熄灯之间交替。假人只切到红眼一次，保持到该替身消失。
    public static void Alert(Transform anchor, ChefController chef)
    {
        if (!anchor || !chef || !chef.Visuals)
            return;
        var eyes = chef.Visuals.GetComponentInChildren<ChefEyeUpdater>();
        if (!eyes || !eyes.RobotEyeChasing || eyes.Renderer is not SkinnedMeshRenderer face || !face)
            return;
        foreach (var copy in anchor.GetComponentsInChildren<SkinnedMeshRenderer>())
            if (copy != face && copy.sharedMesh == face.sharedMesh && copy.sharedMaterial == eyes.RobotEyeNormal)
            {
                copy.sharedMaterial = eyes.RobotEyeChasing;
                return;
            }
    }

    // AI 和玩家共用厨师骨架。仅读取机器人材质，不调用会改动真身的 UpdateAppearance。
    private static Material RobotMaterial(SkinnedMeshRenderer shape)
    {
        if (shape.TryGetComponent(out UpdateMaterialBasedOnChefSkin skin))
            return skin.RobotMaterial;
        if (shape.TryGetComponent(out ChefEyeUpdater eyes) && eyes.Renderer == shape)
            return eyes.RobotEyeNormal;
        return null;
    }

    private static StandIn Dress(Transform target, Transform source, Transform root, bool mirror)
    {
        var pose = new StandIn();
        var bones = pose._bones;
        bones.Add(root, target);
        // 只反转替身的局部横轴。左右脚、头部和帽子随当前姿势一起镜像。
        var scale = root.lossyScale;
        if (mirror)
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

        var hats = mirror ? source.GetComponentInChildren<HatHolder>(true) : null;
        foreach (var shape in source.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: mirror))
        {
            if (!shape.sharedMesh || (mirror ? shape.name == "eyes_dead" : !shape.enabled))
                continue;
            var node = Bone(shape.transform).gameObject;
            if (mirror)
            {
                // 带负缩放的蒙皮会让画出的身体倒立，即使骨骼坐标正确。先在真鼠上完成蒙皮，
                // 再由普通网格做水平反射。每个部件只分配一份网格，随替身一起回收。
                var frame = new Mesh { name = "RatLab " + shape.name };
                frame.MarkDynamic();
                pose._skins.Add((shape, frame));
                node.AddComponent<MeshFilter>().sharedMesh = frame;
                var surface = node.AddComponent<MeshRenderer>();
                surface.sharedMaterials = shape.sharedMaterials;
                if (hats && hats.CurrentHat && !hats.CurrentHat.ShowEars && shape.name == "ears")
                    surface.enabled = false;
                continue;
            }
            var copy = node.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = shape.sharedMesh;
            copy.sharedMaterials = shape.sharedMaterials;
            var robot = RobotMaterial(shape);
            if (robot)
                copy.sharedMaterial = robot;
            copy.bones = shape.bones.Select(Bone).ToArray();
            copy.rootBone = Bone(shape.rootBone);
            copy.localBounds = shape.localBounds;
            copy.updateWhenOffscreen = true;
            int count = shape.sharedMesh.blendShapeCount;
            if (count > 0)
                pose._faces.Add((shape, copy, count));
        }

        if (hats && hats.CurrentHat)
            foreach (var part in hats.CurrentHat.GetComponentsInChildren<MeshRenderer>())
            {
                var node = Bone(part.transform).gameObject;
                node.AddComponent<MeshFilter>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
                node.AddComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
            }

        bones.Remove(root);
        try
        {
            pose.Follow();
        }
        catch
        {
            // 首次烘焙失败时调用方还没拿到 pose，无法替它释放已分配的网格。
            pose.Release();
            throw;
        }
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
        // Unity 6 的 useScale=true 会抵消蒙皮节点的缩放。副本保留原有层级，缩放只由它应用一次。
        foreach (var (source, frame) in _skins)
            if (source)
                source.BakeMesh(frame, useScale: true);
    }

    public void Release()
    {
        foreach (var (_, frame) in _skins)
            Object.Destroy(frame);
        _skins.Clear();
    }
}
