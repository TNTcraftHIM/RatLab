using UnityEngine;

namespace RatLab.Advanced;

// 两侧共用一张布面网格。只在门洞中央放一个阻挡盒，不改变原门扇或门锁。
internal static class CurtainView
{
    private static GameObject _root;
    private static BoxCollider _barrier;
    private static RopeVisual _roller;
    private static Mesh _cloth;
    private static Transform _drape;
    private static byte _slot;
    private static double _retryAt;

    internal static void Tick(byte door, double until)
    {
        if (door == 0 && _slot == 0)
            return;
        var game = GameManager.instance;
        if (door is < 1 or > 4 || !game || !game.NetworkManager || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Reset();
            return;
        }
        double now = game.NetworkManager.ServerTime.Time;
        if (!(until > now && until < double.PositiveInfinity))
        {
            Reset();
            return;
        }

        byte slot = door > 2 ? (byte)(door - 2) : door;
        if (_slot != slot || door <= 2 && _barrier && _barrier.enabled)
        {
            Reset();
            _slot = slot;
        }
        // 客机收到首帧时场景原件可能尚未启用。限频重试，不能留下看不见的阻挡盒。
        if (!_root && now >= _retryAt)
        {
            _retryAt = now + .25;
            Mount(slot);
        }
        // 房主判过净空，客机收到落帘帧时仍可能有人占门。只等到原截止时刻，不推开角色。
        if (!_root || door <= 2 || _barrier.enabled || DoorCurtain.Occupied(door))
            return;
        _drape.localScale = Vector3.one;
        _barrier.enabled = true;
        Physics.SyncTransforms();
        var leaf = DoorCurtain.Leaf(door);
        if (leaf && !leaf.CloseSoundSoft.IsNull && GameCamera.instance)
            leaf.CloseSoundSoft.Play(_root.transform.position);
    }

    private static void Mount(byte slot)
    {
        if (!DoorCurtain.Geometry(slot, out var center, out var rotation, out var size))
            return;
        // 只在挂帘时借原窗帘的织物和法线贴图。卷轴沿用跳绳课的木料与金属箍做法。
        var window = GameObject.Find("/BigWindow (3)/curtain_test_3");
        var plank = GameObject.Find("/plankje (4)");
        var fabric = window && window.TryGetComponent<MeshRenderer>(out var cloth) ? cloth.sharedMaterial : null;
        var wood = plank && plank.TryGetComponent<MeshRenderer>(out var timber) ? timber.sharedMaterial : null;
        if (!fabric && !wood)
            return;

        _root = new GameObject("RatLab · Door curtain");
        _root.SetActive(false);
        _root.transform.SetPositionAndRotation(center, rotation);
        _barrier = _root.AddComponent<BoxCollider>();
        _barrier.size = size;
        // 过门只判厨鼠。幽灵和掉在门槛上的散物也不受合帘挤压。
        _barrier.excludeLayers = LayerMask.GetMask("Ghost", "Item", "ItemNoHighlight");
        _barrier.enabled = false;
        _roller = new RopeVisual(_root.transform, wood ? wood : fabric);
        _roller.Reel(0x9a4136, 0, size.x - .06f, .096f);
        for (int side = -1; side <= 1; side += 2)
        {
            float end = side * (size.x / 2 - .035f);
            _roller.Reel(0x432d2a, end, .06f, .112f);
            _roller.Reel(0xe9ad54, end, .026f, .115f);
            _roller.Reel(0xffdda1, side * size.x * .31f, .046f, .101f);
        }
        // 厨师近距离瞄准门心时看不到门楣。把卷轴放到短帘下沿，仍高于眼睛。
        const float rolled = .70f;
        var front = _roller.Bake("Roll");
        var back = RopeVisual.Copy(front, "Roll", _root.transform);
        front.localPosition = new Vector3(0, size.y / 2 - rolled, .19f);
        back.localPosition = new Vector3(0, size.y / 2 - rolled, -.19f);

        // 布面一次生成并上传。以门楣为轴展开，沿用完整网格和它的剔除边界。
        _cloth = Drape(size);
        _drape = new GameObject("Drape").transform;
        _drape.SetParent(_root.transform, false);
        _drape.localPosition = Vector3.up * (size.y / 2);
        _drape.localScale = new Vector3(1, rolled / size.y, 1);
        var paint = new MaterialPropertyBlock();
        paint.SetVector("_EmissiveColor", new Color(.065f, .012f, .006f, 1f));
        for (int side = -1; side <= 1; side += 2)
        {
            var face = new GameObject("Cloth");
            face.transform.SetParent(_drape, false);
            face.transform.localRotation = Quaternion.LookRotation(Vector3.forward * side);
            face.AddComponent<MeshFilter>().sharedMesh = _cloth;
            var renderer = face.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = fabric ? fabric : wood;
            renderer.SetPropertyBlock(paint);
            renderer.allowOcclusionWhenDynamic = false;
        }
        _root.SetActive(true);
    }

    // 门楣下的两面布贴近门心，褶谷让开闭合门板。卷轴在布面外侧。
    private static Mesh Drape(Vector3 size)
    {
        const int folds = 6, columns = folds * 8 + 1, rows = 2;
        var points = new Vector3[rows * columns];
        var uv = new Vector2[points.Length];
        var faces = new int[(rows - 1) * (columns - 1) * 6];
        int next = 0;
        for (int col = 0; col < columns; col++)
        {
            float u = (float)col / (columns - 1);
            float fold = Mathf.Cos(u * folds * 2 * Mathf.PI);
            for (int row = 0; row < rows; row++)
            {
                int i = row * columns + col;
                points[i] = new Vector3((u - .5f) * (size.x - .012f), -row * (size.y - .008f), .079f + fold * .018f);
                uv[i] = new Vector2(u * .94f, 1 - row);
                if (row == rows - 1 || col == columns - 1)
                    continue;
                faces[next++] = i;
                faces[next++] = i + columns;
                faces[next++] = i + 1;
                faces[next++] = i + 1;
                faces[next++] = i + columns;
                faces[next++] = i + columns + 1;
            }
        }
        var mesh = new Mesh { name = "RatLab · Pleats", vertices = points, uv = uv, triangles = faces };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        return mesh;
    }

    internal static void Reset()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        if (_cloth)
            Object.Destroy(_cloth);
        _roller?.Clear();
        _root = null;
        _barrier = null;
        _drape = null;
        _cloth = null;
        _roller = null;
        _slot = 0;
        _retryAt = 0;
    }
}
