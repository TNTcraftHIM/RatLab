using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 先从储藏室绕货架东侧进前室，回程绕西侧。原路口有隔间门，需在凳子与门扇之间拐两次。
    private static readonly Vector3[] EastPath =
    {
        new(.70f, 0, -18), new(5, 0, -18), new(5, 0, -13.45f),
        new(6.91f, 0, -13.45f), new(6.91f, 0, -13.04f), new(9, 0, -13.04f)
    };

    private static IEnumerator EastChef(ChefController chef)
    {
        var loop = EastPath.Concat(new Vector3[]
        {
            new(6.91f, 0, -13.04f), new(6.91f, 0, -13.45f), new(4.95f, 0, -13.45f),
            new(4.95f, 0, -14.45f), new(3, 0, -14.45f), new(3, 0, -18), EastPath[0]
        }).ToArray();
        return ReorderWalk("east-chef", chef, loop, null, oneWay: true);
    }

    private static IEnumerator EastCarry(ChefController chef, RatController rat)
    {
        // 空手折返后在原地抓鼠。按鼠本身的轨迹看它是否从两个门洞通过，不能只验厨师到达。
        ulong id = rat.NetworkObjectId;
        var previous = rat.CharacterController.transform.position;
        int crossed = 0;
        bool Held() => rat && rat.IsSpawned && rat.NetworkObjectId == id && !rat.IsStunnedOrDead() &&
            chef.HeldRat == rat && rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef;
        bool Carrying()
        {
            if (!Held())
                return false;
            var p = rat.CharacterController.transform.position;
            var door = crossed == 0 ? NativeEastLoop.Storage : NativeEastLoop.Wash;
            if (crossed < 2 && previous.x < door.x && p.x >= door.x)
            {
                var hit = Vector3.Lerp(previous, p, (door.x - previous.x) / (p.x - previous.x));
                float gap = Vector3.Distance(p, chef.RatHoldTransform.position);
                // 1.32 米门洞的半宽还要扣除鼠身半径。旧门套即使不挡厨师也会擦过右手的鼠。
                float clearance = .66f - .10f - Mathf.Abs(hit.z - door.z);
                Check($"east rat {id} through {door:F2} at {hit:F3} grip gap={gap:F3} clearance={clearance:F3}",
                    clearance > 0 && hit.y is > 0 and < 2.4f && gap < .08f);
                crossed++;
            }
            previous = p;
            return true;
        }
        Exercises.AimAtPrint(EastPath[1] + Vector3.up * 1.45f);
        yield return ReorderWalk("east-carry", chef, EastPath, null, oneWay: true, carrying: Carrying);
        Check($"east same rat {id} in the washroom after both doors", crossed == 2 && Held() &&
            rat.CharacterController.transform.position.x > 6);
    }

    private static IEnumerator EastRat(RatController rat)
    {
        int before = _failed;
        // 在架底中心停步。进东门后直达圆凳前，两跳沿用携药路线的冲刺和刹停输入。
        var start = new Vector3(7.35f, 0, -13.45f);
        yield return ReorderWalk("east-rat", rat, new Vector3[]
        {
            EastPath[0], new(3, 0, -18), new(3, 0, -16), new(4, 0, -16), new(5, 0, -16), EastPath[2], start
        }, null, oneWay: true);
        if (_failed != before)
            yield break;
        var sink = GameObject.Find("/bathroom_sink_2").GetComponent<SinkOverflow>();
        var tap = sink.GetComponentInChildren<OpenFaucetInteractable>();
        var stool = new Vector3(7.35f, 1.11137f, -12.22f);
        var edge = new Vector3(6.56f, 1.22514f, -11.74f);
        rat.FirstPersonCameraPosition.LookAt(stool);
        GameCamera.instance.HardsetPosition();
        yield return CoffeeLeg("east stool", rat, null, stool, .155f, sprint: true);
        if (_failed != before)
            yield break;
        rat.FirstPersonCameraPosition.LookAt(edge);
        GameCamera.instance.HardsetPosition();
        yield return CoffeeLeg("east sink", rat, null, edge, .075f, sprint: true);
        if (_failed != before)
            yield break;
        foreach (var step in LayoutDrills.Aim(rat, tap, Vector3.left))
            yield return step;
        Check("east sink reached on foot and tap under native crosshair", LayoutDrills.Standing(rat, edge) &&
            LayoutDrills.Selected(rat, tap) && !sink.IsOpenVar.Value && !sink.IsCompleted);
        if (_failed != before)
            yield break;
        Snapshot("reorder-12-east-tap", width: 960, height: 540);
        yield return ReorderPress(rat, tap, "east open tap");
        Check("east real washroom sink fills for the mouse", sink.IsOpenVar.Value && sink.CompletedBy == rat &&
            sink.FillAmountVar.Value is > 0 and < 1 && sink.Water.Scale > .5f);
        if (!sink.IsOpenVar.Value)
            yield break;
        foreach (var step in LayoutDrills.Aim(rat, tap, Vector3.left))
            yield return step;
        yield return ReorderPress(rat, tap, "east close tap");
        Check("east washroom tap closes without a false completion", !sink.IsOpenVar.Value && !sink.IsCompleted);
        yield return AlleySight(rat);
    }

    private static IEnumerator EastPreview(PlayerController actor)
    {
        if (actor is RatController rat)
        {
            rat.FirstPersonCameraPosition.LookAt(new Vector3(5, .15f, -16));
            GameCamera.instance.HardsetPosition();
        }
        else
            Exercises.AimAtPrint(new Vector3(4.4f, 1.45f, -14));
        yield return Delay(.25f);
        Snapshot(actor is RatController ? "reorder-12-east-rat" : "reorder-12-east-chef", width: 960, height: 540);
    }

    // 重建和切去北廊时都在同一局，按本局真实水量核对移动后的水位，不能假定水槽仍是空的。
    private static void EastFixtures(string phase, int layout)
    {
        bool active = layout == NativeEastLoop.Layout;
        void Expect(string what, bool ok) => Check($"east {phase} {what}", ok);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var room = roots.SingleOrDefault(o => o.name == NativeEastLoop.RootName);
        Expect("new room only on the combined map", NativeReorder.WithEastLoop == active &&
            (active ? room && room.activeInHierarchy && NativeNorth.Active : !room));
        Expect("original chef marker", Near(Root("ChefSpawn").position,
            active ? new(.25f, 1.416f, -3.75f) : new(-9.887f, 1.416f, -3.924f)));
        var shelf = Root("stellingkast (8)");
        var food = roots.Single(o => o.name == "FoodSpawn (5)" && o.transform.position.x > 0).transform;
        Expect("food marker supported by the relocated shelf",
            Near(shelf.position, active ? new(4, .353f, -16) : new(1.31f, .353f, -17.98f)) &&
            Near(food.position, active ? new(3.77f, .716f, -16.323f) : new(1.08f, .716f, -18.303f)) &&
            Physics.RaycastAll(food.position, Vector3.down, .45f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(shelf)));
        var sink = Root("bathroom_sink_2").GetComponent<SinkOverflow>();
        var offset = active ? Vector3.forward * .65f : Vector3.zero;
        var start = new Vector3(6.58111f, 1.21695f, -12.52673f) + offset;
        var end = new Vector3(6.58111f, 1.36727f, -12.52673f) + offset;
        Expect("original tap, stool and water at current fill", sink && sink.IsSpawned &&
            sink.GameGoal == GameGoal.OverflowSinkToilet && sink.GetComponentInChildren<OpenFaucetInteractable>().IsSpawned &&
            Near(sink.transform.position, new Vector3(6.557f, 1.268f, -12.548f) + offset) &&
            Near(AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart"), start) &&
            Near(sink.WaterPlaneTarget.position, end) && Near(sink.WaterPlane.position, Vector3.Lerp(start, end, sink.FillAmountVar.Value)) &&
            Near(Root("kruk_round (2)").position, active ? new(7.35f, 1.058f, -12.22f) : new(7.395f, 1.058f, -10.416f)));
        bool Region(bool east) => roots.Single(o => o.name == "InPipeRegion" &&
            (o.transform.position.x > 0) == east).GetComponent<BoxCollider>().enabled;
        Expect("only the east duct and sound region give way", Region(true) != active && Region(false) &&
            Root("pipe_straight").gameObject.activeInHierarchy != active &&
            Root("pipe_straight (2)").gameObject.activeInHierarchy);
        var map = Root("Minimap");
        var storage = map.Find("Text (TMP) (2)");
        Expect("storage label clears the cage and returns on exit", storage && (active
            ? LayoutDrills.Flat(storage.position - new Vector3(-2.9f, 0, -19.75f)).magnitude < .01f
            : Mathf.Abs(storage.position.z + 17.58f) < .01f));
        if (!active || !room)
            return;
        var ink = map.Find("RatLab · Floor plan");
        var quad = map.Find("Quad");
        var panels = quad.GetComponent<MeshFilter>().sharedMesh.vertices;
        bool Gap(Vector3 center)
        {
            var p = quad.InverseTransformPoint(center);
            for (int i = 0; i < panels.Length; i += 4)
                if (p.x >= panels[i].x && p.x <= panels[i + 2].x && p.y >= panels[i].y && p.y <= panels[i + 2].y)
                    return false;
            return true;
        }
        // 两边各取门内、门外一点，检查手位高度的真实碰撞和底纸留白，排除只放宽图例的情况。
        bool Clear(Vector3 p) => !Physics.RaycastAll(p + new Vector3(-.4f, 1.705f, 0), Vector3.right,
            .8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>());
        foreach (var door in new[] { new Vector3(2, 0, -18), new Vector3(6, 0, -13.45f) })
            foreach (var side in new[] { Vector3.forward, Vector3.back })
            {
                var inside = door + side * .64f;
                var outside = door + side * .69f;
                Expect($"door edge at {door:F2} side={side.z}", Clear(inside) && !Clear(outside) &&
                    Gap(inside) && !Gap(outside));
            }
        Expect("both passages and room name on the same Tab map", ink && Gap(new(-9, 0, 3)) &&
            Gap(new(-6, 0, 4.21f)) && Gap(new(2, 0, -18)) && Gap(new(6, 0, -13.45f)) &&
            ink.GetComponentsInChildren<TextMeshPro>().Any(t => t.isActiveAndEnabled && t.text == NativeEastLoop.Name &&
                LayoutDrills.Flat(t.transform.position - new Vector3(4, 0, -14.35f)).magnitude < .01f));
        var signs = room.GetComponentsInChildren<TextMeshPro>();
        Expect("two entrances and both destinations on the door signs", signs.Count(t => t.text == NativeEastLoop.Name) == 2 &&
            signs.Any(t => t.text == Location.StorageRoom.TranslateEnum()) && signs.Any(t => t.text == Location.RestRoom.TranslateEnum()));
    }
}
