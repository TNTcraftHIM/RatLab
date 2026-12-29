using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>餐厅两排桌之间留东西两条路。借原厨房开孔墙和木板，保留中间的贴地鼠洞。</summary>
internal static class DiningScreen
{
    private static GameObject _root;

    // 房主在抽纸团和面包屑前调用。客机按同一局的布局编号就地搭建。
    internal static void Build(bool east)
    {
        var scene = SceneManager.GetActiveScene();
        if (_root && _root.scene == scene)
            return;
        Clear();
        var roots = scene.GetRootGameObjects();
        Transform Find(string name, Vector3 point)
        {
            var found = Array.Find(roots, go => go.name == name &&
                (go.transform.position - point).sqrMagnitude < .0001f);
            return found ? found.transform : throw new InvalidOperationException($"Missing dining landmark {name}.");
        }

        var wall = Find("wall_with_rathole (2)", new Vector3(1, 0, -10));
        var wood = Find("plankje (4)", new Vector3(1.49f, 1.866f, -13.85f));
        _root = new GameObject("RatLab · Dining screen");
        _root.SetActive(false);
        try
        {
            // 原鼠洞在墙宽的 1/5 处。只缩短上半墙，孔口和底座单独定高。
            var facing = Quaternion.LookRotation(Vector3.up, east ? Vector3.right : Vector3.left);
            Add(wall.Find("Plane.045/Cube.240"), facing, 8.75f, .24f, 3.50f, .48f, .23f);
            Add(wall.Find("Plane.045"), facing, 8.75f, 1.68f, 3.50f, 2.40f, .23f);
            // 上半墙的原网格没有顶面，用实心原木板封顶。两端压边不留可钻的缝。
            Add(wood, Quaternion.LookRotation(Vector3.up, Vector3.back), 8.75f, 2.925f, 3.76f, .112f, .38f);
            var upright = Quaternion.LookRotation(Vector3.right, Vector3.forward);
            Add(wood, upright, 6.955f, 1.445f, .12f, 2.89f, .31f);
            Add(wood, upright, 10.545f, 1.445f, .12f, 2.89f, .31f);
            _root.SetActive(true);
            Physics.SyncTransforms();
        }
        catch
        {
            Clear();
            throw;
        }
    }

    private static void Add(Transform donor, Quaternion rotation, float x, float y, float width, float height, float depth)
    {
        if (!donor || !donor.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !donor.TryGetComponent<MeshCollider>(out var collider) || collider.sharedMesh != filter.sharedMesh ||
            collider.isTrigger || collider.convex || !collider.enabled ||
            !donor.TryGetComponent<MeshRenderer>(out var mesh) || mesh.isPartOfStaticBatch)
            throw new InvalidOperationException("Missing dining screen mesh.");

        var box = filter.sharedMesh.bounds;
        var local = Quaternion.Inverse(rotation) * new Vector3(width, height, depth);
        var scale = new Vector3(Mathf.Abs(local.x) / box.size.x, Mathf.Abs(local.y) / box.size.y,
            Mathf.Abs(local.z) / box.size.z);
        var item = new GameObject("RatLab · " + donor.name);
        item.transform.SetParent(_root.transform, false);
        item.transform.localScale = scale;
        item.transform.SetPositionAndRotation(
            new Vector3(x, y, 2.39f) - rotation * Vector3.Scale(box.center, scale), rotation);
        item.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        var renderer = item.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = mesh.sharedMaterials;
        renderer.shadowCastingMode = mesh.shadowCastingMode;
        renderer.receiveShadows = mesh.receiveShadows;
        renderer.renderingLayerMask = mesh.renderingLayerMask;
        renderer.allowOcclusionWhenDynamic = false;
        var body = item.AddComponent<MeshCollider>();
        body.sharedMesh = filter.sharedMesh;
        body.sharedMaterial = collider.sharedMaterial;
        body.contactOffset = collider.contactOffset;
    }

    internal static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
    }
}
