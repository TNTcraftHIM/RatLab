using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>西管口向西让一格，避开整组冰箱。保留两间房的门框、门扇、楼板和地下鼠道。</summary>
internal static class SwapWalls
{
    private static readonly List<(MeshRenderer Renderer, Material[] Original)> Walls = new();
    private static GameObject _pipe;
    private static BoxCollider _region;
    private static Vector3 _center;
    private static Vector3 _size;

    internal static void Build(NativeReorder.Plan plan)
    {
        Transform Original(string name, Vector3 point)
        {
            var item = plan.Roots.SingleOrDefault(root => root.name == name &&
                (root.transform.position - point).sqrMagnitude < .0025f);
            if (!item)
                throw new InvalidOperationException($"Missing restaurant landmark: {name} at {point}.");
            return item.transform;
        }

        var wall = Original("wall (64)", new(-11, 0, -6)).Find("Plane.021");
        var vent = Original("wall_ventilation_hole (2)", new(-9, 0, -6)).Find("Plane.058");
        var grate = Original("RoosterInteractable (3)", new(-9.546f, .368f, -6.727f));
        var store = Original("wall (60)", new(1, 0, -18)).Find("Plane.021");
        if (!wall || !store || !vent || !vent.Find("Plane.068/Plane.069") ||
            !grate.TryGetComponent<RemoveRoosterInteractable>(out var cover) ||
            !cover.NormalObject || !cover.FallenObject ||
            !cover.NormalObject.transform.IsChildOf(grate) || !cover.FallenObject.transform.IsChildOf(grate))
            throw new InvalidOperationException("Unexpected west ventilation panel or cover.");

        // 只换带踢脚线的面板。管弯随面板搬动，开闭状态和两个网罩仍由同一个原版交互控制。
        var west = Vector3.left * 2;
        plan.Move(wall, wall.position - west, Quaternion.identity);
        plan.Move(vent, vent.position + west, Quaternion.identity);
        plan.Move(grate, grate.position + west, Quaternion.identity);
        SwapFinishes(plan, wall.GetComponent<MeshRenderer>().sharedMaterial,
            store.GetComponent<MeshRenderer>().sharedMaterial);

        // 新管横跨 x = -10 到 -8，刚好连接移位的管弯和原弯头。只复用静态直管。
        var straight = Original("pipe_straight (4)", new(-7, .37f, -10));
        var region = Original("InPipeRegion", new(-8.07f, .36f, -12.27f));
        if (straight.childCount != 0 || !straight.GetComponent<MeshCollider>() ||
            !straight.GetComponent<MeshRenderer>() || straight.GetComponents<Component>().Any(c =>
                c is not (Transform or MeshFilter or MeshRenderer or MeshCollider or SurfaceData)) ||
            !region.TryGetComponent<BoxCollider>(out var box) || !box.isTrigger || !region.GetComponent<TriggerRegion>())
            throw new InvalidOperationException("Unexpected west pipe or trigger.");
        _pipe = Object.Instantiate(straight.gameObject, new Vector3(-9, .37f, -8),
            Quaternion.Euler(0, 90, 0) * straight.rotation);
        _pipe.name = "RatLab · West pipe";
        if (_pipe.scene != plan.Scene)
            SceneManager.MoveGameObjectToScene(_pipe, plan.Scene);
        var mesh = _pipe.GetComponent<MeshRenderer>();
        mesh.forceRenderingOff = false;
        mesh.allowOcclusionWhenDynamic = false;

        // 原触发盒的世界宽度来自 Transform 的缩放，只向西扩展，仍由一个区域控制管内音效。
        _region = box;
        _center = box.center;
        _size = box.size;
        var delta = region.InverseTransformVector(west);
        box.center = _center + delta * .5f;
        box.size = _size - delta;
    }

    private static void SwapFinishes(NativeReorder.Plan plan, Material office, Material storage)
    {
        if (!office || !storage || office == storage)
            throw new InvalidOperationException("Missing restaurant wall finishes.");
        // 地板和天花本来就共用材质。东北角鼠洞另有第二个材质槽，保留洞里的鼠窝表面。
        foreach (var root in plan.Roots)
        {
            var p = root.transform.position;
            bool west = p.x is > -14 and < -6 && p.z is > -7 and < 3;
            bool south = p.x is > -6 and < 2 && p.z is > -23 and < -13;
            if (!(west || south) || !(root.name.StartsWith("wall", StringComparison.Ordinal) ||
                root.name.StartsWith("corner_90_degrees", StringComparison.Ordinal) ||
                root.name.StartsWith("doorway", StringComparison.Ordinal)))
                continue;
            foreach (var panel in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (panel.sharedMaterial != (west ? office : storage))
                    continue;
                var materials = panel.sharedMaterials;
                Walls.Add((panel, (Material[])materials.Clone()));
                materials[0] = west ? storage : office;
                panel.sharedMaterials = materials;
            }
        }
    }

    internal static void Reset()
    {
        if (_pipe)
        {
            _pipe.SetActive(false);
            Object.Destroy(_pipe);
        }
        _pipe = null;
        if (_region)
        {
            _region.center = _center;
            _region.size = _size;
        }
        _region = null;
        foreach (var (panel, materials) in Walls)
            if (panel)
                panel.sharedMaterials = materials;
        Walls.Clear();
    }
}
