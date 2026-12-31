using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckClosingTime()
    {
        var entry = PracticeCatalog.Current;
        Check("closing direct lesson only", entry?.Id == "reorder-closing" && entry.ReorderChoice == 18 &&
            !PracticeCatalog.Locate(entry, out _, out _, out _));
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Root(string name) => roots.FirstOrDefault(o => o && o.name == name)?.transform;
        var root = Root(NativeClosingTime.RootName);
        var tables = root?.Find(NativeClosingTime.TableGroupName);
        var chairs = root?.Find(NativeClosingTime.ChairGroupName);
        var ramp = root?.Find(NativeClosingTime.RampGroupName);
        Check("closing kitchen and moving furniture without gravity hall", NativeReorder.WithClosingTime &&
            NativeReorder.WithOpenKitchen && NativeClosingTime.Active && !NativeReorder.WithGravityAnomaly &&
            !NativeGravityAnomaly.Active && !Root(NativeGravityAnomaly.RootName) && tables && chairs && ramp);
        if (!tables || !chairs || !ramp)
            yield break;

        Check("closing keeps the altar out of the ramp and avoids the old island bottle",
            RestaurantMap.IslandMoved && RestaurantMap.EastRamp &&
            !Seating.FitsMap(Seating.Compose(5, 0), false, RestaurantMap.IslandMoved, RestaurantMap.EastRamp) &&
            !Seating.FitsMap(Seating.Compose(6, 0), false, RestaurantMap.IslandMoved, RestaurantMap.EastRamp) &&
            !Seating.FitsMap(Seating.Compose(2, 33), false, RestaurantMap.IslandMoved, RestaurantMap.EastRamp));
        OpenKitchenFixtures(NativeClosingTime.Layout);
        MovedDiningFixtures("closing", root, Root);
        Check("closing three solid furniture groups, no extra network objects",
            new[] { tables, chairs, ramp }.All(group => group.GetComponentsInChildren<MeshRenderer>().Any(r =>
                r.enabled && !r.forceRenderingOff) && group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger)) &&
            root.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true).Length == 0);
        var donor = Root("ReadyTable (6)")?.Find("table_rectangular (3)")?.GetComponent<MeshFilter>()?.sharedMesh;
        var pair = tables.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh == donor).ToArray();
        Check("closing two opposite stock tabletops and a third at the ramp", donor && pair.Length == 2 &&
            Vector3.Dot(pair[0].transform.forward, pair[1].transform.forward) < -.99f &&
            ramp.GetComponentsInChildren<MeshFilter>().Count(f => f.sharedMesh == donor) == 1);
        ClosingFloor();
        ClosingMap(Root("Minimap"));

        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var body = chef.CharacterController;
        var center = new Vector3(8.06f, 0, 1.35f);
        Check("closing nested tables block the chef at the rat crossing",
            Physics.OverlapCapsule(center + Vector3.up * body.radius, center + Vector3.up * (body.height - body.radius),
                body.radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(c => c.transform.IsChildOf(tables)));

        // 厨师从北拱进、沿岛东侧出东拱，绕过吧台高桌，再绕搬运桌到椅架。全程只在北拱外定位。
        static Vector3 P(float x, float z) => new(x, 0, z);
        if (GameManager.instance.GetControlledPlayerController() != chef)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return ReorderWalk("closing-chef", chef, new[]
        {
            P(-2, 4.5f), P(-2, 1), P(-.55f, .5f), P(-.55f, -3.5f), P(3.15f, -3.5f),
            P(3.15f, -4.15f), P(8.25f, -4.15f), P(8.25f, -.60f), P(9.05f, -.60f), P(9.45f, .25f),
            P(9.68f, .5f), P(9.68f, 2.78f), P(6.63f, 2.78f), P(6.63f, 5.99f)
        }, chairs, lookAt: new Vector3(5.2f, 1.12f, 4.88f), oneWay: true);

        if (Room.HasArg("-ratlab-preview"))
        {
            // 实走结束后回到已通过的拐角，从侧面拍到坡脚和平台两侧的箱垛。
            var corner = P(9.68f, .5f);
            var landing = new Vector3(11.17f, 1.2f, 3.7f);
            ReorderPosition(chef, corner, landing - corner);
            yield return new WaitForFixedUpdate();
            Exercises.AimAtPrint(landing);
            yield return ReorderView("closing-ramp", chef);
            ReorderVisible("closing-ramp", ramp);
        }

        // 另走搬运坡往返。只在平台站稳后回望前厅，拍全景并核对画面确实显示了桌组。
        yield return ReorderWalk("closing-wide", chef, new[]
        {
            P(11.17f, 0), new Vector3(11.17f, .99f, 3.55f)
        }, tables, lookAt: new Vector3(6.4f, 1.1f, 1.75f), ramp: true);

        // 鼠从岛下穿到同一个东拱，沿同一条吧台通路到达长桌，直穿桌下再向右出洞。
        if (GameManager.instance.GetControlledPlayerController() != rat)
            ReorderLab.SwitchSide();
        yield return Delay(.25f);
        yield return ReorderWalk("closing-rat", rat, new[]
        {
            P(-3.35f, -2.5f), P(-.65f, -2.5f), P(-.65f, -3.5f), P(3.15f, -3.5f),
            P(3.15f, -4.15f), P(8.25f, -4.15f), P(8.25f, -.60f), P(8.06f, -.40f),
            P(8.06f, 2.78f), P(9.68f, 2.78f)
        }, tables, lookAt: new Vector3(8.06f, .65f, 1.35f), oneWay: true);
        yield return ReorderBookView("closing");
    }

    private static void ClosingFloor()
    {
        static bool StockFloor(float z, string name) => Physics.RaycastAll(new Vector3(8.06f, .22f, z),
            Vector3.down, .28f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(h => h.collider.transform.root.name == name && Mathf.Abs(h.point.y) < .02f);
        Check("closing original floors at both ends of the crossing",
            StockFloor(-.4f, "floor (8)") && StockFloor(2.78f, "floor_new"));
    }

    private static void ClosingMap(Transform map)
    {
        var ink = map?.Find("RatLab · Floor plan");
        var lines = ink?.GetComponent<MeshFilter>()?.sharedMesh;
        if (!lines)
        {
            Check("closing combined map present", false);
            return;
        }
        var vertices = lines.vertices;
        bool InkAt(float x, float z, float radius) =>
            vertices.Any(v => LayoutDrills.Flat(v - new Vector3(x, 0, z)).magnitude < radius);
        Check("closing Tab shows both the kitchen island and south alley rack",
            InkAt(-1.28f, -3.30f, .2f) && InkAt(4.39f, -16.9f, .2f));
        bool Outline(Bounds b) => b.size.x > 0 && b.size.z > 0 &&
            InkAt(b.min.x, b.min.z, .08f) && InkAt(b.max.x, b.max.z, .08f);
        Check("closing Tab shows moving tables, chair stack, loading ramp and uphill arrow",
            Outline(NativeClosingTime.TableBounds) && Outline(NativeClosingTime.ChairBounds) &&
            Outline(NativeClosingTime.RampBounds) && InkAt(11.17f, .34f, .08f) && InkAt(11.17f, 3.08f, .08f) &&
            InkAt(10.79f, 2.60f, .08f) && InkAt(11.55f, 2.60f, .08f) &&
            ink.GetComponentsInChildren<TextMeshPro>().Any(t => t.isActiveAndEnabled &&
                t.text is "打烊搬家" or "Closing Time"));
    }

    private static void ClosingRestored()
    {
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var paper = GameObject.Find("/Minimap/Quad")?.GetComponent<MeshFilter>()?.sharedMesh;
        Check("closing double reset removes moving furniture and restores the original map",
            !NativeClosingTime.Active && !NativeReorder.WithClosingTime &&
            !roots.Any(o => o && o.name == NativeClosingTime.RootName) && paper && paper.name != "RatLab · Floor plan");
        ClosingFloor();
        Room.Trace($"CLOSINGTIME CHECKS COMPLETE failures={_failed}");
    }
}
