using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static void PantryFixtures(string phase, int variant)
    {
        bool active = variant is 5 or 10;
        var supply = GameObject.Find("/ItemSpawn (15)");
        var parts = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        bool Present(string name, int expected)
        {
            var items = parts.Where(t => t.name == name).ToArray();
            return items.Length == expected && items.All(t => t.gameObject.activeInHierarchy);
        }
        Check($"pantry {phase} single annex and single map", NativeAnnex.Room == (active ? 6 : 0) &&
            NativeReorder.WithPantry == active && Present("RatLab · Annex", active ? 1 : 0) &&
            Present("RatLab · Native doorways", active ? 1 : 0) && Present("RatLab · Pantry hatch", active ? 1 : 0) &&
            Present("RatLab · Floor plan", variant == 0 ? 0 : 1) && Present("RatLab · Map label", active ? 2 : 0));
        Check($"pantry {phase} supply", supply && Near(supply.transform.position, active
            ? new Vector3(-.65f, .3f, -18.95f) : new Vector3(-5.34f, 1.074f, -15.34f)));
        Check($"pantry {phase} office and storage gates", AnnexGates(active));
        bool Blocked(float z, float y = .11f) => Physics.OverlapCapsule(new Vector3(-6.45f, y, z),
            new Vector3(-5.55f, y, z), .1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(c => !c.attachedRigidbody);
        Check($"pantry {phase} hatch clear only on axis at rat height",
            Blocked(-9.60f) != active && Blocked(-9.72f) && Blocked(-9.60f, 1.25f));
        if (active)
            Check($"pantry {phase} original storage in task list",
                PlanElement.GetGoalText(GameGoal.ChewCables, true, true).Contains(AnnexNames.Original(6)));
        if (variant == 10)
            CircuitFloorPlan(phase);
    }

    private static void CircuitFloorPlan(string phase)
    {
        var map = GameObject.Find("/Minimap").transform;
        var layer = map.Find("RatLab · Floor plan");
        if (!layer || !layer.TryGetComponent<MeshFilter>(out var ink) || !ink.sharedMesh)
        {
            Check($"circuit {phase} visible floor plan", false);
            return;
        }
        var labels = layer.GetComponentsInChildren<TMPro.TextMeshPro>();
        bool Label(string text, float x, float z) => labels.Any(t => t.isActiveAndEnabled && t.text == text &&
            LayoutDrills.Flat(t.transform.position - new Vector3(x, 0, z)).sqrMagnitude < .01f);
        Check($"circuit {phase} pantry and original storage labelled on the same map",
            labels.Length == 2 && Label(AnnexNames.Added(6), -10, -12) && Label(AnnexNames.Original(6), -2.3f, -19.75f) &&
            !map.Find("Text (TMP) (2)").gameObject.activeSelf);
        // 两处鼠洞各有四笔尖角，北廊另有四段墙，传菜间另有两段外墙。
        var lines = ink.sharedMesh.vertices;
        int Around(float x, float z) => lines.Count(v => LayoutDrills.Flat(v - new Vector3(x, 0, z)).sqrMagnitude < .09f);
        Check($"circuit {phase} both routes and rat holes on one layer", layer.GetComponent<MeshRenderer>().enabled &&
            lines.Length == 56 && lines.Count(v => v.z > 0) == 32 && Around(-6.4f, 3) == 8 && Around(-6, -9.6f) == 8);

        // 旧墙线烘在底纸上。只数墨线会漏掉新路仍被旧墙画断的情况。
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh.vertices;
        bool Gap(float x, float z)
        {
            var p = quad.InverseTransformPoint(new Vector3(x, 0, z));
            for (int i = 0; i < paper.Length; i += 4)
                if (p.x >= paper[i].x && p.x <= paper[i + 2].x && p.y >= paper[i].y && p.y <= paper[i + 2].y)
                    return false;
            return true;
        }
        Check($"circuit {phase} original paper cut at four doors and both rat holes", paper.Length > 4 &&
            Gap(-9, 3) && Gap(-6, 4.21f) && Gap(-6.40f, 3) && Gap(-6, 3.4f) &&
            Gap(-9, -7) && Gap(-6, -16) && Gap(-6, -9.60f) && !Gap(-6, -10));
    }

    private static IEnumerator CircuitPantryWalk(PlayerController actor)
    {
        // 传菜间保留备货间的双门与走道。直接复用往返检查，逐步记录实际穿过两处门心的次数。
        ReorderPosition(actor, NativeDoorways.Office + Vector3.forward * 1.45f, Vector3.back);
        yield return Delay(.42f);
        yield return WalkAnnex(0, actor);
        if (actor is RatController)
            yield return ReorderWalk("pantry-hatch", actor, new[]
            {
                new Vector3(-8.55f, 0, -9.60f), new Vector3(-6, 0, -9.60f), new Vector3(-3.75f, 0, -9.60f)
            }, null);
    }
}
