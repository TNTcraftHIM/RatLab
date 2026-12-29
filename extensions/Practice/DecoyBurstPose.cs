using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 六只鼠共用同一帧的真人蒙皮。姿势源独立于六条路线，第一只撞墙后其余五只仍能跟随。
internal sealed class DecoyBurstPose
{
    private readonly Transform _model;
    private readonly StandIn _pose;
    private readonly List<(Transform Source, Transform Copy)> _nodes = new();
    private bool _drawn;

    internal DecoyBurstPose(Transform parent, RatController rat)
    {
        _model = new GameObject("RatLab · 共用鼠姿").transform;
        _model.SetParent(parent, false);
        _model.gameObject.SetActive(false);
        _pose = StandIn.Mirror(_model, rat);
        // 镜像只在根节点反转横轴。六路按各自的角度转动，保留真人左右手和帽子的朝向。
        _model.localScale = rat.AllVisuals.lossyScale;
    }

    internal void Attach(Transform target)
    {
        target.localScale = _model.localScale;
        AttachParts(_model, target);
    }

    private void AttachParts(Transform model, Transform target)
    {
        foreach (Transform source in model)
        {
            var copy = new GameObject(source.name).transform;
            copy.SetParent(target, false);
            _nodes.Add((source, copy));
            if (source.TryGetComponent<MeshFilter>(out var part))
            {
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                var surface = source.GetComponent<MeshRenderer>();
                var renderer = copy.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = surface.sharedMaterials;
                renderer.enabled = surface.enabled;
            }
            AttachParts(source, copy);
        }
    }

    internal void Draw()
    {
        // 首次布阵时 Mirror 已完成蒙皮。之后在原版表情、抬头与尾巴 IK 更新后只烘焙一份。
        if (_drawn)
            _pose.Follow();
        _drawn = true;
        foreach (var (source, copy) in _nodes)
            if (copy)
            {
                copy.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
                copy.localScale = source.localScale;
            }
    }

    internal void Release()
    {
        _pose.Release();
        _nodes.Clear();
    }
}
