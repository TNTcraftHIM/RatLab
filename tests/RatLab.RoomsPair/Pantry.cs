using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string HatchName = "RatLab · Pantry hatch";
    private static float _hatchCross;

    // 在旧房型、关闭和缺件局也从原厨房一侧检查，防止两端同时残留一个洞。
    private static void CheckPantry(GameObject annex)
    {
        bool open = Annex == 6;
        var hatch = GameObject.Find(HatchName);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        int original = 0;
        foreach (int id in new[] { 38, 39 })
        {
            var wall = roots.Single(r => r.name == $"wall ({id})" &&
                Vector3.Distance(r.transform.position, new Vector3(-5, 0, id == 38 ? -8 : -10)) < .01f);
            var panel = wall.transform.Find("Plane.021");
            var edge = wall.transform.Find("Plane.087");
            var box = edge.GetComponent<MeshFilter>().sharedMesh.bounds;
            float bottom = edge.TransformPoint(box.min).y, top = edge.TransformPoint(box.max).y;
            Require(panel.gameObject.activeInHierarchy == !open && panel.GetComponent<MeshCollider>().enabled &&
                edge.gameObject.activeInHierarchy && edge.GetComponent<MeshCollider>().enabled &&
                Mathf.Abs(bottom + .61782f) < .004f && Mathf.Abs(top - (open ? -.02f : 0)) < .004f,
                $"kitchen wall {id} and crawlspace edge match this round");
            if (panel.gameObject.activeInHierarchy)
                original++;
        }
        var meshes = hatch ? hatch.GetComponentsInChildren<MeshRenderer>() : Array.Empty<MeshRenderer>();
        Require((bool)hatch == open && (!open || hatch.transform.parent == annex.transform &&
            meshes.Length == 10 && hatch.GetComponentsInChildren<MeshCollider>().Length == 10 &&
            meshes.Count(m => m.name == "RatLab · Cube.240") == 1 && meshes.Count(m => m.name == "RatLab · Plane.045") == 1 &&
            meshes.All(m => m.enabled && !m.forceRenderingOff && m.TryGetComponent<MeshFilter>(out var f) &&
                m.TryGetComponent<MeshCollider>(out var c) && c.enabled && !c.isTrigger && f.sharedMesh &&
                c.sharedMesh == f.sharedMesh)), "only the pantry adds the shared kitchen wall");
        Require(Physics.RaycastAll(new Vector3(-5.24f, .10f, -9.60f), Vector3.up, .30f, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore).Any(h => h.collider.name == "stellingkast (12)" &&
                Mathf.Abs(h.point.y - .3233f) < .01f), "original kitchen rack above the pantry route");

        int clear = 0, walls = 0, blocks = 0;
        foreach (int sign in new[] { -1, 1 })
        {
            var direction = Vector3.right * sign;
            foreach (var (z, y) in new[] { (-9.60f, .14f), (-9.60f, .26f), (-9.60f, .60f), (-9.60f, 2.12f), (-10f, .14f) })
            {
                var from = new Vector3(sign > 0 ? -6.45f : -5.745f, y, z);
                var hits = Physics.RaycastAll(from, direction, .705f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(h => !h.collider.GetComponentInParent<PlayerController>()).ToArray();
                bool gap = open && y < .30f && z > -10;
                if (gap ? hits.Length != 0 : !hits.Any(h => open ? h.collider.transform.IsChildOf(hatch.transform) :
                    h.collider.transform.root.name == "wall (39)"))
                    throw new InvalidOperationException($"Kitchen wall z={z} y={y} side={sign}: " +
                        string.Join(",", hits.Select(h => h.collider.name)));
                if (gap)
                    clear++;
                else
                    walls++;
            }
            if (!open)
                continue;
            var cc = Chef.CharacterController;
            var start = new Vector3(-6, .02f, -9.60f) - direction * 1.05f;
            if (Physics.CapsuleCastAll(start + Vector3.up * cc.radius, start + Vector3.up * (cc.height - cc.radius),
                cc.radius, direction, 1.10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider.transform.IsChildOf(hatch.transform)))
                blocks++;
        }
        Require(blocks == (open ? 2 : 0), "chef cannot fit through the kitchen hatch");
        Log($"PANTRY_SHAPE original={original} panels={meshes.Length} clear={clear} walls={walls} chefBlocks={blocks}");
    }

    private static IEnumerable<Func<bool>> WalkPantry(Vector3[] path)
    {
        // 鼠已在储藏室。厨师走同一条路，停在门外距鼠 1.35 米处，避免两人互相推挤。
        path[path.Length - 1] = new Vector3(-4.95f, 0, -16);
        var chef = Chef.CharacterController;
        if (IsChef)
        {
            float feet = chef.height * .5f - chef.center.y;
            Chef.TeleportTo(path[0] + Vector3.up * (feet + .04f), Quaternion.LookRotation(Vector3.back));
        }
        yield return Until("both see the chef by the office", () => LocalControl() &&
            FlatDistance(chef.transform.position, path[0]) < .18f && (!IsChef || chef.isGrounded), 12);
        yield return Gate("chef-start");
        if (IsChef)
        {
            yield return DrivePassage(Lane.Doors, 30, path);
            Require(_arrived && _crossings == 2 && _samples > 100 && _distance > 13.5f &&
                _peak < .16f && _high - _low < .12f, "chef walked around the pantry through both doors");
            Log($"PANTRY_CHEF gates={_crossings} steps={_samples} distance={Mm(_distance)} peak={Mm(_peak)} span={Mm(_high - _low)}");
        }
        yield return Until("both see chef at storage", () => LocalControl() &&
            FlatDistance(chef.transform.position, path[path.Length - 1]) < .20f, 35);
        Log($"PANTRY_EXIT side=storage at={Position(chef.transform.position)}");
        yield return Gate("chef-end");

        // 从传菜间定位一次。先横穿架底，等对端看到厨房出口，再原路折返。
        var inside = new Vector3(-8.55f, 0, -9.60f);
        var kitchen = new Vector3(-3.75f, 0, -9.60f);
        var mouse = Rat.CharacterController;
        if (!IsChef)
            Rat.TeleportTo(inside + Vector3.up * .125f, Quaternion.LookRotation(Vector3.right));
        yield return Until("both see hatch start", () => LocalControl() &&
            FlatDistance(mouse.transform.position, inside) < .12f && (IsChef || mouse.isGrounded), 12);
        yield return Gate("hatch-start");
        foreach (var (side, from, to) in new[] { ("kitchen", inside, kitchen), ("pantry", kitchen, inside) })
        {
            if (!IsChef)
            {
                yield return DrivePassage(Lane.Hatch, 18, from, to);
                Require(_arrived && _crossings == 1 && _samples > 100 && _distance > 4.5f &&
                    _peak < .16f && _high - _low < .12f, "mouse walked under the kitchen rack " + side);
                Log($"PANTRY_WALK side={side} z={Mm(_hatchCross)} steps={_samples} distance={Mm(_distance)} " +
                    $"peak={Mm(_peak)} span={Mm(_high - _low)}");
            }
            yield return Until("both see hatch exit " + side, () => LocalControl() &&
                FlatDistance(mouse.transform.position, to) < .12f, 23);
            Log($"PANTRY_EXIT side={side} at={Position(mouse.transform.position)}");
            yield return Gate("hatch-" + side);
        }
    }
}
