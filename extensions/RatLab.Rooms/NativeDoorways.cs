using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>把办公室与储藏室之间的原通风管换成两扇常开门。门外的房间由 NativeAnnex 负责。</summary>
internal static class NativeDoorways
{
    internal static readonly Vector3 Office = new(-9, 0, -7);
    internal static readonly Vector3 Store = new(-6, 0, -16);

    private static readonly List<(GameObject Item, bool Active)> Hidden = new();
    private static readonly List<(Collider Item, bool Enabled)> Colliders = new();
    private static readonly List<(Renderer Item, bool Enabled)> Meshes = new();
    private static readonly List<Action> Edges = new();
    private static GameObject _trim;

    public static void Open(bool pantry)
    {
        var scene = SceneManager.GetActiveScene();
        if (_trim && _trim.scene == scene)
            return;
        Restore();
        var roots = scene.GetRootGameObjects();
        Transform Original(string name, Vector3 point)
        {
            var match = roots.SingleOrDefault(item => item.name == name &&
                (item.transform.position - point).sqrMagnitude < .0025f);
            if (!match)
                throw new InvalidOperationException($"Missing restaurant landmark: {name} at {point}.");
            return match.transform;
        }

        try
        {
            var frame = Original("doorframe (1)", new Vector3(-1, 0, -13));
            var door = Original("doorway (9)", new Vector3(-1, 0, -14));
            _trim = new GameObject("RatLab · Native doorways");
            _trim.SetActive(false);

            // Plane.058 连同墙裙和管道接头一起移开，根网格保留地板、天花和地下封边。
            OpenWall(Original("wall_ventilation_hole (2)", new Vector3(-9, 0, -6)), "Plane.058", "Plane.169", Edges);
            OpenWall(Original("wall_ventilation_hole (3)", new Vector3(-5, 0, -16)), "Plane.058", "Plane.169", Edges);
            if (pantry)
            {
                // 原厨房西墙只撤下两片墙面，保留原有天花板、承重地板和架上食物。
                OpenWall(Original("wall (38)", new Vector3(-5, 0, -8)), "Plane.021", "Plane.087", Edges);
                OpenWall(Original("wall (39)", new Vector3(-5, 0, -10)), "Plane.021", "Plane.087", Edges);
            }
            Hide(Original("pipe_90_degrees (2)", new Vector3(-7, .37f, -8)));
            for (int i = 2; i <= 4; i++)
                Hide(Original($"pipe_straight ({i})", new Vector3(-7, .37f, -18 + 2 * i)));
            // 两个同名音乐触发区只处理西面这一处。
            var pipe = Original("InPipeRegion", new Vector3(-8.07f, .36f, -12.27f));
            var region = pipe.GetComponent<BoxCollider>();
            if (!region || !region.isTrigger || !pipe.GetComponent<TriggerRegion>())
                throw new InvalidOperationException("Unexpected western pipe region.");
            Colliders.Add((region, region.enabled));
            Grille(Original("RoosterInteractable (3)", new Vector3(-9.546f, .368f, -6.727f)));
            Grille(Original("RoosterInteractable (2)", new Vector3(-5.743f, .368f, -16.541f)));

#if RATLAB_PRACTICE
            if (NativeReorder.WithDispatch)
            {
                // 原门前的箱子已跟着刷物点搬走。厨房只撤货架后的单格墙，保留水槽背墙。
                OpenWall(Original("wall (39)", new(-5, 0, -10)), "Plane.021", "Plane.087", Edges);
                // 原厨房西门两面的门心相同，办公室侧朝东、厨房侧朝西。木门套仍取厨房南门。
                var west = new Vector3(-6, 0, -4);
                Entrance(_trim.transform, Office, 180, Original("doorway (10)", new(-7, 0, -4)), frame,
                    new Pose(west, Quaternion.LookRotation(Vector3.right)));
                Entrance(_trim.transform, NativeDispatch.Kitchen, 270, Original("doorway (7)", new(-5, 0, -4)), frame,
                    new Pose(west, Quaternion.LookRotation(Vector3.left)));
            }
            else
#endif
            {
                Hide(Original("box_1 (1)", new Vector3(-9.208f, .452f, -6.134f)));
                Hide(Original("box_flat (1)", new Vector3(-8.0196f, .4606f, -5.69f)));
                Hide(Original("cardboardbox (16)", new Vector3(-9.037f, -.03f, -6.029f)));
                Hide(Original("cardboardbox (17)", new Vector3(-8.078f, -.022f, -5.508f)));
                foreach (var group in roots.Where(item => item.name is "ActiveForHolidays" or "InactiveForHolidays"))
                    foreach (Transform item in group.transform)
                        if (item.name is "gift_enterable" or "kratje (6)" or "kratje (10)" &&
                            Mathf.Abs(item.position.x + 5.34f) < .1f && Mathf.Abs(item.position.z + 15.40f) < .12f)
                            Hide(item);

                Entrance(_trim.transform, Office, 180, door, frame);
            }
            Entrance(_trim.transform, Store, 270, door, frame);
            foreach (var (item, _) in Hidden)
                item.SetActive(false);
            foreach (var (item, _) in Colliders)
                item.enabled = false;
            foreach (var (item, _) in Meshes)
                item.enabled = false;
            _trim.SetActive(true);
            Physics.SyncTransforms();
        }
        catch
        {
            Restore();
            throw;
        }
    }

    private static void Hide(Transform item)
    {
        var piece = StaticPiece(item);
        Hidden.Add((piece, piece.activeSelf));
    }

    private static GameObject StaticPiece(Transform item)
    {
        if (!item || !item.GetComponent<Collider>() || !item.GetComponent<MeshRenderer>() ||
            item.GetComponentsInChildren<Component>(true).Any(c =>
                c is not (Transform or MeshFilter or MeshRenderer or MeshCollider or BoxCollider or SurfaceData or HideInObject)))
            throw new InvalidOperationException($"Unexpected static corridor piece: {item?.name}.");
        return item.gameObject;
    }

    // 原墙底下还有一块地下挡板。撤墙后原本被压住的灰色顶面与木地板重合。
    // 本模型局部 Z 朝上，只收短上沿 2 cm，底端保持在原位置，地下鼠道不变。
    internal static void OpenWall(Transform wall, string panel, string edgeName, List<Action> restore)
    {
        var face = StaticPiece(wall.Find(panel));
        var edge = wall.Find(edgeName);
        if (!edge || !edge.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !edge.TryGetComponent<MeshCollider>(out var collider) || collider.sharedMesh != filter.sharedMesh ||
            edge.childCount != 0 || edge.GetComponent<MonoBehaviour>())
            throw new InvalidOperationException($"Missing crawlspace edge on {wall.name}.");
        var bounds = filter.sharedMesh.bounds;
        var bottom = new Vector3(0, 0, bounds.min.z);
        var anchor = edge.TransformPoint(bottom);
        var size = edge.TransformVector(Vector3.forward * bounds.size.z);
        if (size.y is < .58f or > .65f || Mathf.Abs(size.x) + Mathf.Abs(size.z) > .005f)
            throw new InvalidOperationException($"Unexpected crawlspace orientation on {wall.name}.");
        // 北廊和西侧扩建分别回收自己的墙面与封边，建造中断也能逐片还原。
        bool active = face.activeSelf;
        var position = edge.localPosition;
        var original = edge.localScale;
        restore.Add(() =>
        {
            if (edge)
            {
                edge.localScale = original;
                edge.localPosition = position;
            }
            if (face)
                face.SetActive(active);
        });
        face.SetActive(false);
        var scale = original;
        scale.z *= (size.y - .02f) / size.y;
        edge.localScale = scale;
        edge.position += anchor - edge.TransformPoint(bottom);
    }

    // 网罩正常和翻起的子网格均保留原状态。网络根、脚本、读条、开闭变量和动画均不改。
    private static void Grille(Transform root)
    {
        var grille = root.GetComponent<RemoveRoosterInteractable>();
        if (!grille || !grille.NormalObject || !grille.FallenObject ||
            !grille.NormalObject.transform.IsChildOf(root) || !grille.FallenObject.transform.IsChildOf(root))
            throw new InvalidOperationException($"Unexpected ventilation grille: {root.name}.");
        foreach (var part in new[] { grille.NormalObject, grille.FallenObject })
        {
            foreach (var collider in part.GetComponentsInChildren<Collider>(true))
                Colliders.Add((collider, collider.enabled));
            foreach (var mesh in part.GetComponentsInChildren<Renderer>(true))
                Meshes.Add((mesh, mesh.enabled));
        }
    }

    internal static void Entrance(Transform parent, Vector3 center, float yaw, Transform donor, Transform frame,
        Pose? panelDoor = null)
    {
        var turn = Quaternion.Euler(0, yaw, 0);
        Transform Copy(Transform source)
        {
            if (!source || !source.GetComponent<MeshRenderer>() || !source.GetComponent<MeshCollider>() ||
                source.GetComponentsInChildren<Component>(true).Any(c =>
                    c is not (Transform or MeshFilter or MeshRenderer or MeshCollider)))
                throw new InvalidOperationException($"Unsafe or missing doorway trim: {source?.name}.");
            var rotation = turn;
            var anchor = frame.position;
            if (source != frame && panelDoor is Pose panel)
            {
                anchor = panel.position;
                rotation *= Quaternion.Inverse(panel.rotation);
            }
            var point = center + rotation * (source.position - anchor);
            var copy = Object.Instantiate(source.gameObject, point, rotation * source.rotation, parent);
            copy.transform.localScale = source.lossyScale;
            foreach (var mesh in copy.GetComponentsInChildren<MeshRenderer>(true))
            {
                mesh.forceRenderingOff = false;
                mesh.allowOcclusionWhenDynamic = false;
            }
            return copy.transform;
        }

        Copy(donor.Find("Plane.036"));
        Copy(donor.Find("Cube.102"));
        var jamb = Copy(frame);
        bool shallow = center == Office;
#if RATLAB_PRACTICE
        if (center == NativeNorth.Office)
        {
            // 北廊的两侧都是新墙面。反面也要补木墙和踢脚线，门套与门槛只放一套。
            var original = turn;
            turn *= Quaternion.Euler(0, 180, 0);
            Copy(donor.Find("Plane.036"));
            Copy(donor.Find("Cube.102"));
            turn = original;
            shallow = true;
        }
#endif
        // 办公室的拱洞属于书架底座。门套局部 X 为进深，原来伸出 45.5 cm 会穿进洞口。
        // 收到 20.5 cm，仍包住厚 20 cm 的两侧墙片。门洞净宽和书架本身保持原样。
        if (shallow)
            jamb.localScale = Vector3.Scale(jamb.localScale, new Vector3(.45f, 1, 1));
        var sill = jamb.Find("Cube.330");
        if (!sill || !sill.GetComponent<MeshCollider>())
            throw new InvalidOperationException("Missing wooden threshold.");
        // 让木门槛倒角的最低点也高出地板约 5 mm，承重板与地板齐平。
        sill.position -= Vector3.up * .029f;
        sill.GetComponent<MeshCollider>().enabled = false;
        var bridge = new GameObject("Flush threshold");
        bridge.transform.SetParent(parent, false);
        bridge.transform.SetPositionAndRotation(center - Vector3.up * .05f, turn);
        bridge.AddComponent<BoxCollider>().size = new Vector3(1.2f, .1f, .18f);
    }

    public static void Restore()
    {
        if (!_trim && Hidden.Count == 0 && Colliders.Count == 0 && Meshes.Count == 0 && Edges.Count == 0)
            return;
        if (_trim)
        {
            _trim.SetActive(false);
            Object.Destroy(_trim);
        }
        _trim = null;
        foreach (var (item, active) in Hidden)
            if (item)
                item.SetActive(active);
        foreach (var (item, enabled) in Colliders)
            if (item)
                item.enabled = enabled;
        foreach (var (item, enabled) in Meshes)
            if (item)
                item.enabled = enabled;
        foreach (var restore in Edges)
            restore();
        Hidden.Clear();
        Colliders.Clear();
        Meshes.Clear();
        Edges.Clear();
        Physics.SyncTransforms();
    }
}
