using System;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>只借餐厅现有的静态网格、材质与灯光。根节点位于地面中心，所有尺寸和位置都相对于根。</summary>
internal static class DuelStageRoom
{
    internal static Transform Build(Transform root, bool cover = true, string prop = null)
    {
        var originals = root.gameObject.scene.GetRootGameObjects();
        Transform Find(string name)
        {
            var item = Array.Find(originals, obj => obj.name == name);
            return item ? item.transform : throw new InvalidOperationException($"Missing restaurant part: {name}.");
        }

        // 传菜间启用时会停用西墙，借同材质的东墙。楼板含地面与天花板，向墙内各延长 20 厘米。
        Shell(root, Find("floor (10)"), Find("wall (29)").Find("Plane.021"));
        if (cover)
            Cover(root, Find("barrel (1)"), Find("preptable (3)"), Find("box_big (1)"));
        Lighting(root, RestaurantMap.StoragePose(Find("floor_new (1)").position),
            Find("Lamp (6)"), Find("Lamp (13)"), Find("Point Light (2)"));
        return prop == null ? null : Find(prop);
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject("RatLab · " + name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static void Shell(Transform root, Transform floor, Transform wall)
    {
        var shell = Child(root, "Kitchen tiles");
        shell.gameObject.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Tile;
        Panel(shell, floor, Quaternion.LookRotation(Vector3.up, Vector3.back),
            Vector3.up * 2.15f, new Vector3(8.4f, 4.5f, 10.4f));
        var tiles = wall.Find("Plane.042");
        var trim = wall.Find("Cube.332");
        foreach (var normal in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
        {
            bool side = normal.x != 0;
            var face = normal * (side ? 4f : 5f);
            var along = Vector3.Cross(Vector3.up, normal);
            var upright = Quaternion.LookRotation(Vector3.up, along);
            Panel(shell, wall, upright, face + Vector3.up * 2.15f + normal * .10f,
                side ? new Vector3(.20f, 4.4f, 10.4f) : new Vector3(8, 4.4f, .20f));
            Panel(shell, tiles, Quaternion.LookRotation(-normal, along), face + Vector3.up * .86f - normal * .005f,
                side ? new Vector3(.01f, 1.56f, 10) : new Vector3(7.98f, 1.56f, .01f));
            Panel(shell, trim, upright, face + Vector3.up * .045f - normal * .02f,
                side ? new Vector3(.04f, .09f, 10) : new Vector3(7.92f, .09f, .04f));
        }
    }

    internal static Transform Cover(Transform root, Transform barrel, Transform table, Transform box)
    {
        var hoops = barrel.Find("Cylinder.193");
        if (!hoops || !barrel.TryGetComponent<MeshCollider>(out var wood) ||
            !hoops.TryGetComponent<MeshCollider>(out var bands))
            throw new InvalidOperationException("Missing restaurant barrel or hoops.");

        var cover = Child(root, "Cover");
        // 左桶立放靠前，右桶横放靠后，分别由桶底和铁箍落地。鼠从左桶背面起跑。
        var left = new Vector3(-2.07f, wood.bounds.extents.y, .78f);
        var right = new Vector3(2.1f, bands.bounds.extents.x, 1.04f);
        foreach (var part in new[] { wood, bands })
        {
            var size = part.bounds.size;
            var up = part.transform.rotation;
            Panel(cover, part.transform, up, left, size);
            Panel(cover, part.transform, Quaternion.Euler(90, 0, 0) * up, right, new Vector3(size.x, size.z, size.y));
        }

        // 桌底留 35 厘米给鼠穿行，前排箱子和桶之间留出横向路线。
        var flat = Quaternion.LookRotation(Vector3.up, Vector3.back);
        Panel(cover, table, flat, new Vector3(0, 1.05f, 1.62f), new Vector3(1.2f, .178f, 2.1f));
        Panel(cover, table.Find("Cube.146"), flat, new Vector3(0, .54f, 1.62f), new Vector3(1.11f, 1.08f, 2f));
        Panel(cover, table.Find("Cube.147"), flat, new Vector3(0, .4f, 1.62f), new Vector3(1.13f, .1f, 2.03f));
        var lid = box.Find("Cube.581");
        foreach (float x in new[] { -1.05f, 1.05f })
            foreach (float y in new[] { 0f, .591f })
            {
                Panel(cover, box, flat, new Vector3(x, y + .288f, -.94f), new Vector3(.646f, .576f, .562f));
                Panel(cover, lid, flat, new Vector3(x, y + .582f, -.94f), new Vector3(.646f, .024f, .562f));
            }
        return cover;
    }

    // 原件的轴与房间的轴平行。用网格中心定位，枪线和脚下的碰撞都取同一张网格。
    internal static void Panel(Transform parent, Transform source, Quaternion rotation, Vector3 center, Vector3 size)
    {
        if (!source || !source.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !source.TryGetComponent<MeshRenderer>(out var renderer) || renderer.isPartOfStaticBatch ||
            !source.TryGetComponent<MeshCollider>(out var collider) || collider.sharedMesh != filter.sharedMesh ||
            !collider.enabled || collider.isTrigger || collider.convex)
            throw new InvalidOperationException($"Missing duel mesh: {source}.");
        var bounds = filter.sharedMesh.bounds;
        var span = Quaternion.Inverse(rotation) * size;
        var scale = new Vector3(Mathf.Abs(span.x) / bounds.size.x, Mathf.Abs(span.y) / bounds.size.y,
            Mathf.Abs(span.z) / bounds.size.z);
        var part = Child(parent, source.name);
        part.localScale = scale;
        part.localRotation = rotation;
        part.localPosition = center - rotation * Vector3.Scale(bounds.center, scale);
        Visual(part, renderer, filter.sharedMesh);
        var solid = part.gameObject.AddComponent<MeshCollider>();
        solid.cookingOptions = collider.cookingOptions;
        solid.sharedMesh = filter.sharedMesh;
        solid.sharedMaterial = collider.sharedMaterial;
        solid.contactOffset = collider.contactOffset;
    }

    private static void Visual(Transform target, MeshRenderer source, Mesh mesh, Material bulb = null)
    {
        target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = target.gameObject.AddComponent<MeshRenderer>();
        var materials = source.sharedMaterials;
        if (bulb && materials.Length != 0)
            materials[0] = bulb;
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = source.shadowCastingMode;
        renderer.receiveShadows = source.receiveShadows;
        renderer.renderingLayerMask = source.renderingLayerMask;
        renderer.allowOcclusionWhenDynamic = false;
    }

    // 仓库开关可能恰好关闭。只复制灯具外观、光源和 HDRP 数据，沿用亮灯材质，和原开关互不影响。
    private static void Lighting(Transform root, Pose store, Transform first, Transform second, Transform fill)
    {
        // 用同一坐标系还原灯罩和光源，避开地板网格自身的旋转与缩放。
        var inverse = Quaternion.Inverse(store.rotation);
        Pose Relative(Transform item) => new(inverse * (item.position - store.position), inverse * item.rotation);

        foreach (var fixture in new[] { first, second })
        {
            if (!fixture.gameObject.activeInHierarchy)
                continue;
            var lamp = fixture.GetComponent<Lamp>();
            CopyLight(lamp.MyLight);
            foreach (var mesh in fixture.GetComponentsInChildren<MeshRenderer>())
            {
                if (mesh.isPartOfStaticBatch || !mesh.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                    continue;
                var part = Child(root, mesh.name);
                var pose = Relative(mesh.transform);
                part.SetLocalPositionAndRotation(pose.position, pose.rotation);
                part.localScale = mesh.transform.lossyScale;
                Visual(part, mesh, filter.sharedMesh, mesh == lamp.BulbRenderer ? lamp.OnMaterial : null);
            }
        }
        CopyLight(fill.GetComponent<Light>());

        void CopyLight(Light source)
        {
            if (!source || source.type is not (LightType.Point or LightType.Spot) || source.transform.childCount != 0 ||
                !source.GetComponent<HDAdditionalLightData>() || source.GetComponents<Component>().Length != 3)
                throw new InvalidOperationException("Unexpected restaurant light.");
            var pose = Relative(source.transform);
            var light = Object.Instantiate(source, root.TransformPoint(pose.position), root.rotation * pose.rotation, root);
            light.enabled = true;
            light.gameObject.SetActive(true);
        }
    }
}
