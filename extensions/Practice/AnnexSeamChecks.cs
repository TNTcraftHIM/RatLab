using System.Collections;
using System.Linq;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 在鼠从储藏室走回原办公室后执行。原来的门线检查不会覆盖朝向与通道垂直的书柜鼠洞。
    private static IEnumerator CheckAnnexSeams(int index)
    {
        var rat = Exercises.Mice[0];
        if (!Room.HasArg("-ratlab-verify") || Room.Current != Course.Annex || !rat.CanControlCharacter())
        {
            Check("annex seam check needs a controlled practice rat", false);
            yield break;
        }
        Physics.SyncTransforms();
        CheckVentFloor(index, "office", "wall_ventilation_hole (2)", new Vector3(-9, 0, -7), Vector3.forward);
        CheckVentFloor(index, "store", "wall_ventilation_hole (3)", new Vector3(-6, 0, -16), Vector3.right);

        // 真实的拱形孔在书柜底座，两个出口分别朝西、朝东。下半沿为 0，离开东孔后仅有约 .32 的停步空间。
        var shelf = GameObject.Find("FilledBookcase (1)")?.transform.Find("bookcase/Cube.494");
        if (!shelf || !shelf.TryGetComponent<MeshCollider>(out var baseMesh) || !baseMesh.enabled)
        {
            Check("the original office bookcase is present", false);
            yield break;
        }
        var cc = rat.CharacterController;
        var bounds = baseMesh.bounds;
        const float lane = -6.5163f;
        var west = new Vector3(-9, 0, lane);
        var east = new Vector3(-6.395f, 0, lane);
        var old = DrillInput.Move;
        var step = new WaitForFixedUpdate();
        try
        {
            DrillInput.Move = Vector2.zero;
            float foot = cc.transform.position.y - cc.bounds.min.y;
            rat.TeleportTo(west + Vector3.up * (foot + .02f), Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            yield return Delay(.3f);
            Check($"annex {index} stands outside the bookcase", LayoutDrills.Standing(rat, west, .06f) &&
                cc.bounds.max.x < bounds.min.x && bounds.size.x > 1.80f);
            // 对比中心射线和鼠身半径内侧的射线。偏墙 .075 处能单独捕获旧门框挡住洞口的现象。
            int clear = 0;
            foreach (float dz in new[] { 0, -.075f, .075f })
            {
                var origin = west + new Vector3(0, .11f, dz);
                var first = Physics.RaycastAll(origin, Vector3.right, east.x - west.x, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore).Where(h => !h.collider.GetComponentInParent<PlayerController>())
                    .OrderBy(h => h.distance).FirstOrDefault();
                if (!first.collider)
                    clear++;
                else
                    Room.Trace($"Annex {index} shelf ray dz={dz:F3} first={first.collider.name} hit={first.point:F4}");
            }
            Check($"annex {index} both bookcase arches clear across the mouse body", clear == 3);
            Snapshot($"annex-{index}-arch-west");
            foreach (bool back in new[] { false, true })
            {
                var direction = back ? Vector3.left : Vector3.right;
                var goal = back ? west : east;
                rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
                GameCamera.instance.HardsetPosition();
                yield return Delay(.16f);
                if (back)
                    Snapshot($"annex-{index}-arch-east");
                var from = cc.bounds.center;
                var previous = from;
                float maxStep = 0, lateral = 0, minY = cc.bounds.min.y, maxY = minY;
                int steps = 0, inside = 0, stalled = 0;
                bool stopped = false;
                for (; steps < 210; steps++)
                {
                    var p = cc.bounds.center;
                    float remaining = Vector3.Dot(goal - p, direction);
                    float d = Vector3.Distance(previous, p);
                    maxStep = Mathf.Max(maxStep, d);
                    minY = Mathf.Min(minY, cc.bounds.min.y);
                    maxY = Mathf.Max(maxY, cc.bounds.min.y);
                    lateral = Mathf.Max(lateral, Mathf.Abs(p.z - lane));
                    if (cc.bounds.min.x > bounds.min.x && cc.bounds.max.x < bounds.max.x)
                        inside++;
                    stalled = d < .0005f ? stalled + 1 : 0;
                    previous = p;
                    if (!cc.isGrounded || rat.IsHeldByChef || rat.GetCurrentTeleport() || rat.IsStuck ||
                        maxStep > .09f || lateral > .08f || stalled > 18)
                        break;
                    if (remaining < .05f && Mathf.Abs(rat.Velocity.x) < .009f)
                    {
                        stopped = true;
                        break;
                    }
                    float coast = Vector3.Dot(rat.Velocity, direction) * rat.Movement.Drag / (1 - rat.Movement.Drag);
                    DrillInput.Move = remaining - coast > .015f ? Vector2.up : Vector2.zero;
                    yield return step;
                }
                DrillInput.Move = Vector2.zero;
                yield return Delay(.18f);
                var end = cc.bounds.center;
                Room.Trace($"Annex {index} bookcase back={back} from={from:F4} to={end:F4} steps={steps} inside={inside} " +
                    $"maxStep={maxStep:F4} lateral={lateral:F4} feet={minY:F4}..{maxY:F4} stopped={stopped}");
                bool through = stopped && inside >= 60 && maxY - minY < .045f && LayoutDrills.Standing(rat, goal, .08f) &&
                    (back ? cc.bounds.max.x < bounds.min.x : cc.bounds.min.x > bounds.max.x);
                Check($"annex {index} walks {(back ? "west" : "east")} through both bookcase arches", through);
                if (!through)
                {
                    ExplainAnnexStop($"annex-{index}-arch", rat, goal);
                    yield break;
                }
            }
        }
        finally { DrillInput.Move = old; }
    }

    private static void CheckVentFloor(int index, string id, string wall, Vector3 origin, Vector3 inward)
    {
        var floor = GameObject.Find(wall);
        var rim = floor ? floor.transform.Find("Plane.169") : null;
        if (!floor || !rim || !rim.TryGetComponent<MeshRenderer>(out var edge) ||
            !rim.TryGetComponent<MeshCollider>(out var plate))
        {
            Check($"annex {index} {id} keeps the crawlspace edge", false);
            return;
        }
        var axis = Vector3.Cross(Vector3.up, inward);
        int single = 0;
        // 避开木门槛和两侧门套，在原灰板的顶面范围内检查 15 个木地面落点。
        foreach (float depth in new[] { .12f, .15f, .18f })
            foreach (float across in new[] { -.48f, -.24f, 0, .24f, .48f })
            {
                var p = origin + inward * depth + axis * across + Vector3.up * .11f;
                var hits = Physics.RaycastAll(p, Vector3.down, .17f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)
                    .Where(hit => !hit.collider.GetComponentInParent<PlayerController>() &&
                        hit.normal.y > .95f && Mathf.Abs(hit.point.y) < .003f).ToArray();
                if (hits.Length == 1 && hits[0].collider.gameObject == floor)
                    single++;
                else
                    Room.Trace($"Annex {id} at {p:F3} ground=" + string.Join(",", hits.Select(h => h.collider.name)));
            }
        var b = edge.bounds;
        Room.Trace($"Annex {index} floor {id} top={b.max.y:F5} bottom={b.min.y:F5} " +
            $"collider={plate.bounds.max.y:F5} single={single}/15");
        Check($"annex {index} {id} wood above the edge with its original bottom", edge.enabled && plate.enabled &&
            Mathf.Abs(b.min.y + .6178224f) < .002f && Mathf.Abs(b.max.y + .02f) < .002f && single == 15);
    }
}
