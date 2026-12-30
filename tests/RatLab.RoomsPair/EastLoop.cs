using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string EastRoomName = "洗杯后廊";
    private static readonly Vector3 EastEdge = new(6.56f, 1.22514f, -11.74f);

    // The existing 1.705 m clearance rays pass above the tile. Check the actual trim at foot
    // and eye height, independently of the minimap, and compare against the original materials.
    private static void CheckPassageTrim(Func<string, Transform> root, GameObject east, GameObject north)
    {
        Physics.SyncTransforms();
        var stall = root("doorway (11)");
        var tile = stall.Find("Plane.036/Plane.050");
        var skirt = stall.Find("Cube.102");
        var nativeDoor = root("WorkingDoor (2)");
        var leaf = nativeDoor.Find("door_inside/Cube.320").GetComponent<BigRotatingDoorInteractable>();
        Require(leaf && leaf.IsSpawned && leaf.GetComponent<MeshCollider>().enabled &&
            nativeDoor.Find("doorframe").GetComponent<MeshCollider>().enabled &&
            tile.gameObject.activeInHierarchy == !east && skirt.gameObject.activeInHierarchy == !east &&
            tile.GetComponent<MeshCollider>().enabled && skirt.GetComponent<MeshCollider>().enabled,
            "wash stall keeps its original door and restores both trim pieces on the stock map");
        if (!east)
            return;

        static RaycastHit[] Trace(Vector3 start, Vector3 direction, float distance) =>
            Physics.RaycastAll(start, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(hit => !hit.rigidbody && !hit.collider.GetComponentInParent<PlayerController>())
                .OrderBy(hit => hit.distance).ToArray();

        static bool Surface(RaycastHit hit, GameObject room, Transform original) =>
            hit.collider is MeshCollider solid && solid.transform.IsChildOf(room.transform) &&
            solid.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh && solid.sharedMesh == mesh.sharedMesh &&
            solid.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled && !renderer.forceRenderingOff &&
            renderer.sharedMaterial && renderer.sharedMaterial == original.GetComponent<MeshRenderer>().sharedMaterial;

        var jamb = root("doorframe (1)");
        foreach (float y in new[] { .046f, 1.43f })
        {
            // Both wood posts must be in front of the ceramic and baseboard, not just beside them.
            foreach (float z in new[] { -14.20f, -12.70f })
            {
                var hits = Trace(new Vector3(6.6f, y, z), Vector3.left, .7f);
                Require(hits.Length > 0 && Surface(hits[0], east, jamb) &&
                    hits[0].collider.GetComponent<MeshFilter>().sharedMesh == jamb.GetComponent<MeshFilter>().sharedMesh &&
                    hits[0].point.x > 6.25f, $"wash entrance wood covers trim y={y:F3} z={z:F2}");
            }

            // The old resize pushed the left strip to x=6.4802 or 6.5125. A real door may be
            // open or closed; only its moving leaf and hardware are allowed inside the opening.
            var mouth = Trace(new Vector3(y < .1f ? 6.49f : 6.45f, y, -14.45f), Vector3.back, .68f);
            var finish = Trace(new Vector3(7.90f, y, -14.45f), Vector3.back, .46f);
            Require(mouth.All(hit => hit.collider.transform.IsChildOf(leaf.transform)) &&
                (leaf.IsOpenVar.Value || mouth.Any(hit => hit.collider.transform == leaf.transform)) &&
                finish.Length > 0 && Surface(finish[0], east, y < .1f ? skirt : tile),
                $"wash stall has a clear opening and finished east edge y={y:F3}");
        }

        var wallpaper = root("wall (46)").Find("Plane.021");
        var wood = root("plankje (4)");
        foreach (float y in new[] { .14f, 1.48f, 2.55f })
        {
            var wall = Trace(new Vector3(-6.32f, y, 4.55f), Vector3.forward, .36f);
            var cap = Trace(new Vector3(-6.10f, y, 4.55f), Vector3.forward, .36f);
            // Approach the actual post from the middle of the doorway. The two seam samples
            // straddle its western edge by 3 mm. One crosses the wood bevel, not the flat face.
            var post = Trace(new Vector3(-6, y, 4.21f), Vector3.forward, .74f);
            var end = Trace(new Vector3(-6.203f, y, 4.21f), Vector3.forward, .74f);
            var bevel = Trace(new Vector3(-6.197f, y, 4.21f), Vector3.forward, .74f);
            // Keep every hit. A nearest-hit test cannot distinguish two coplanar faces.
            Require(wall.Length == 1 && cap.Length == 1 && Surface(wall[0], north, wallpaper) &&
                Surface(cap[0], north, wood) && Mathf.Abs(wall[0].point.z - 4.8f) < .002f &&
                Mathf.Abs(cap[0].point.z - 4.8f) < .002f &&
                post.Length == 1 && post[0].collider == cap[0].collider && Mathf.Abs(post[0].distance - .59f) < .002f &&
                end.Length == 1 && end[0].collider == wall[0].collider && Mathf.Abs(end[0].distance - .59f) < .002f &&
                bevel.Length == 1 && bevel[0].collider == cap[0].collider &&
                Mathf.Abs(bevel[0].distance - .61248f) < .002f &&
                Mathf.Abs(wall[0].collider.bounds.max.x - cap[0].collider.bounds.min.x) < .002f,
                $"north wallpaper meets one wood panel without overlap y={y:F2}");
        }
    }

    // Reuse the independent landmarks from NorthChecks and EastLoopChecks on each network peer.
    private static string CheckEastLoop(GameObject[] roots, NetworkBehaviour[] native)
    {
        bool active = ReorderRoom == 15;
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var north = roots.SingleOrDefault(o => o.name == "RatLab · North passage");
        var east = roots.SingleOrDefault(o => o.name == "RatLab · East loop");
        Require((bool)Rooms("NativeNorth", "Active") == active && (bool)Rooms("NativeReorder", "WithNorth") == active &&
            !(bool)Rooms("NativeReorder", "WithPantry") && !GameObject.Find(HatchName) && !GameObject.Find("RatLab · Dispatch") &&
            (int)Rooms("NativeAnnex", "Room") == 0 && (int)Rooms("NativeAnnex", "Spot") == (active ? -1 : 0) &&
            ReferenceEquals(east, Rooms("NativeAnnex", "_root")) &&
            (active ? north && north.activeInHierarchy && east && east.activeInHierarchy : !north && !east),
            "east and north passages share the original restaurant");
        CheckPassageTrim(Root, east, north);
        var spawn = Root("ChefSpawn");
        var point = active ? new Vector3(.25f, 1.416f, -3.75f) : new Vector3(-9.887f, 1.416f, -3.924f);
        Require(spawn.GetComponent<ChefSpawn>() && Vector3.Distance(spawn.position, point) < .01f &&
            FlatDistance(Chef.CharacterController.transform.position, point) < .5f,
            "the local and replicated chef start at the expected kitchen or office marker");

        bool Pipe(bool right) => roots.Single(o => o.name == "InPipeRegion" &&
            (o.transform.position.x > 0) == right).GetComponent<BoxCollider>().enabled;
        bool Grille(string name)
        {
            var cover = Root(name).GetComponent<RemoveRoosterInteractable>();
            return cover && cover.IsSpawned && cover.GetComponentsInChildren<Collider>(true).Any(c => c.enabled);
        }
        bool west = Pipe(false) && Root("pipe_90_degrees (2)").gameObject.activeInHierarchy &&
            Root("pipe_straight (2)").gameObject.activeInHierarchy && Root("wall_ventilation_hole (2)").Find("Plane.058").gameObject.activeInHierarchy &&
            Root("wall_ventilation_hole (3)").Find("Plane.058").gameObject.activeInHierarchy &&
            Grille("RoosterInteractable (2)") && Grille("RoosterInteractable (3)");
        Require(west && Pipe(true) != active && Root("pipe_straight").gameObject.activeInHierarchy != active &&
            Root("pipe_straight (1)").gameObject.activeInHierarchy != active && Grille("RoosterInteractable") != active &&
            Grille("RoosterInteractable (1)") != active, "only the eastern duct, sound region and grilles give way");

        var book = Only<BookInteractable>();
        var moving = Root("MovingBookcase");
        var destination = Root("BookCaseTarget");
        Require(book.IsSpawned && !book.IsOpenVar.Value && book.BookCaseTransform == moving && book.BookCaseTarget == destination &&
            moving.GetComponents<BoxCollider>().Count(c => c.enabled) == (active ? 1 : 0) &&
            Vector3.Distance(moving.position, active ? new(-5.62f, 1.400215f, 5.89f) : new(-5.61f, 1.451f, 5.89f)) < .01f &&
            Vector3.Distance(Root("radiator").position, active ? new(-9.76f, .61f, 4.59f) : new(-8.98f, .61f, 2.59f)) < .01f,
            "north passage keeps the original book, moving case and radiator");
        static bool Block(float x, float z, float dx, float dz) =>
            Physics.OverlapBox(new(x, 1.24f, z), new(dx, 1.18f, dz), Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>());
        // A nonconvex MeshCollider reports surface intersections. At z=4.91 the test box sat
        // inside the post and only detected the old wallpaper cutting through its middle.
        bool office = Block(-9, 3, .54f, .40f), front = Block(-6, 4.21f, .40f, .54f);
        bool westPost = Block(-9.8f, 3, .04f, .20f), eastPost = Block(-8.2f, 3, .04f, .20f);
        bool south = Block(-6, 3.51f, .20f, .04f), northPost = Block(-6, active ? 4.80f : 4.91f, .20f, .04f);
        Log($"passage blocked office={office} front={front} west={westPost} east={eastPost} south={south} north={northPost}");
        Require(office != active && front != active && westPost && eastPost && south && northPost,
            "north gates open and close between solid posts");

        var shelf = Root("stellingkast (8)");
        var food = roots.Single(o => o.name == "FoodSpawn (5)" && o.transform.position.x > 0).transform;
        var gift = Root("ActiveForHolidays").GetComponentsInChildren<Transform>(true).Single(t => t.name == "gift1_open (1)" &&
            Vector3.Distance(t.position, active ? new(3.946f, 2.852f, -16.2994f) : new(1.256f, 2.852f, -18.2794f)) < .01f);
        Require(gift.parent.gameObject.activeInHierarchy == (Game.LevelThemeVar.Value == LevelTheme.Holidays) &&
            food.GetComponent<FoodSpawn>() && Physics.RaycastAll(food.position, Vector3.down, .45f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(hit => hit.collider.transform.IsChildOf(shelf)),
            "east shelf supports its food and the holiday stock follows the original theme");

        var basin = Root("bathroom_sink_2").GetComponent<SinkOverflow>();
        var tap = basin.GetComponentInChildren<OpenFaucetInteractable>();
        var water = (Vector3)Read(basin, "waterPlaneStart");
        var offset = active ? Vector3.forward * .65f : Vector3.zero;
        Require(basin.IsSpawned && tap && tap.IsSpawned && basin.Location == Location.RestRoom &&
            basin.GameGoal == GameGoal.OverflowSinkToilet && !basin.IsOpenVar.Value && !basin.IsCompleted &&
            !native.Any(o => o.NetworkObjectId == basin.NetworkObjectId || o.NetworkObjectId == tap.NetworkObjectId) &&
            Vector3.Distance(water, new Vector3(6.58111f, 1.21695f, -12.52673f) + offset) < .01f &&
            Vector3.Distance(basin.WaterPlaneTarget.position, new Vector3(6.58111f, 1.36727f, -12.52673f) + offset) < .01f &&
            WaterAligned(basin), "east washroom retains the real sink, tap and water anchors");
        var map = Root("Minimap");
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var ink = map.Find("RatLab · Floor plan");
        var storage = map.Find("Text (TMP) (2)");
        Require(map.GetComponentsInChildren<Transform>().Count(t => t.name == "RatLab · Floor plan") == (active ? 1 : 0) &&
            (paper.name == "RatLab · Floor plan") == active && (bool)ink == active && storage &&
            (active ? FlatDistance(storage.position, new(-2.9f, 0, -19.75f)) < .01f : Mathf.Abs(storage.position.z + 17.58f) < .01f),
            "east Tab overlay and storage label match the selected layout");

        var panels = active ? paper.vertices : Array.Empty<Vector3>();
        bool Gap(Vector3 p)
        {
            var local = quad.InverseTransformPoint(p);
            for (int i = 0; i < panels.Length; i += 4)
                if (local.x >= panels[i].x && local.x <= panels[i + 2].x && local.y >= panels[i].y && local.y <= panels[i + 2].y)
                    return false;
            return true;
        }
        static bool Clear(Vector3 p) =>
            !Physics.RaycastAll(p + new Vector3(-.4f, 1.705f, 0), Vector3.right, .8f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>());
        foreach (var door in new[] { new Vector3(2, 0, -18), new Vector3(6, 0, -13.45f) })
        {
            Require(Clear(door) == active, $"east physical doorway at {door:F2}");
            if (!active)
                continue;
            foreach (var direction in new[] { Vector3.forward, Vector3.back })
            {
                var inside = door + direction * .64f;
                var outside = door + direction * .69f;
                Require(Clear(inside) && !Clear(outside) && Gap(inside) && !Gap(outside),
                    $"east opening and Tab edge coincide at {inside:F2}");
            }
        }
        int signs = 0;
        if (active)
        {
            var names = east.GetComponentsInChildren<TextMeshPro>().Where(t => t.isActiveAndEnabled).Select(t => t.text).ToArray();
            signs = names.Length;
            Require(names.Count(n => n == EastRoomName) == 2 && names.Contains(Location.StorageRoom.TranslateEnum()) &&
                names.Contains(Location.RestRoom.TranslateEnum()) && Gap(new(-9, 0, 3)) && Gap(new(-6, 0, 4.21f)) &&
                Gap(new(2, 0, -18)) && Gap(new(6, 0, -13.45f)) &&
                ink.GetComponentsInChildren<TextMeshPro>().Any(t => t.isActiveAndEnabled && t.text == EastRoomName &&
                    FlatDistance(t.transform.position, new(4, 0, -13.85f)) < .01f),
                "both corridors and their real destinations appear on the same Tab map");
        }
        Log($"EAST_SHAPE menu={(active ? 16 : 0)} north={(bool)north} east={(bool)east} west={west} " +
            $"openings={(active ? 4 : 0)} signs={signs} label={(active ? EastRoomName : "-")}");
        return $" spawn={Position(spawn.position)} shelf={Position(shelf.position)} food={Position(food.position)}" +
            $" basin={Position(basin.transform.position)} stool={Position(Root("kruk_round (2)").position)} water={Position(water)}" +
            $" book={Position(destination.position)} tapIds={basin.NetworkObjectId},{tap.NetworkObjectId} tab={(ink ? ink.GetComponent<MeshFilter>().sharedMesh.vertexCount : 0)}";
    }

    private static bool WaterAligned(SinkOverflow basin) =>
        Vector3.Distance(basin.WaterPlane.position, Vector3.Lerp((Vector3)Read(basin, "waterPlaneStart"),
            basin.WaterPlaneTarget.position, basin.FillAmountVar.Value)) < .01f;

    private static IEnumerable<Func<bool>> UseEastSink()
    {
        var basin = GameObject.Find("/bathroom_sink_2").GetComponent<SinkOverflow>();
        var tap = basin.GetComponentInChildren<OpenFaucetInteractable>();
        Require(Game.GoalIsActive(basin.GameGoal) && !basin.IsOpenVar.Value && !basin.IsCompleted && basin.FillAmountVar.Value == 0,
            "native washroom task starts open for play with an empty basin");
        if (!IsChef)
        {
            Rat.TeleportTo(EastEdge + Vector3.up * .125f, Quaternion.LookRotation(Vector3.left));
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            yield return Delay(.45f);
            Require(Rat.CharacterController.isGrounded && FlatDistance(Rat.CharacterController.bounds.center, EastEdge) < .13f &&
                Mathf.Abs(Rat.CharacterController.bounds.min.y - EastEdge.y) < .035f,
                "mouse staged on the relocated sink rim");
        }
        yield return Gate("east-ready");
        foreach (bool open in new[] { true, false })
        {
            string stage = open ? "open" : "close";
            if (!IsChef)
            {
                foreach (var step in AimEastTap(tap))
                    yield return step;
                Log($"EAST_USE stage={stage} actor={Rat.NetworkObjectId}");
                _target = tap;
                yield return Until("native Use on washroom tap", () => !_target, 3);
            }
            yield return Until("replicated tap " + stage, () => basin.IsOpenVar.Value == open &&
                basin.FillAmountVar.Value is > 0 and < 1 && WaterAligned(basin) && (open ? basin.Water.Scale > .5f : basin.Water.Scale < .2f), 6);
            Require(!basin.IsCompleted && !Game.GoalCompleted(basin.GameGoal) && (!Host || basin.CompletedBy == Rat) &&
                Game.GoalIsActive(basin.GameGoal) && Points() == 0, "east tap toggled without unintended credit");
            Log(FormattableString.Invariant($"EAST_TAP stage={stage} sink={basin.NetworkObjectId} tap={tap.NetworkObjectId} mouse={Rat.NetworkObjectId} fill={basin.FillAmountVar.Value:F5} completed={basin.IsCompleted}"));
            yield return Gate("east-" + stage);
        }
    }

    // Use the actual aim query. Set the view only, never write the native candidate list or the water amount.
    private static IEnumerable<Func<bool>> AimEastTap(OpenFaucetInteractable tap)
    {
        var eye = Rat.FirstPersonCameraPosition;
        foreach (var part in tap.GetComponentsInChildren<Collider>().Where(c => c.enabled))
            foreach (float height in new[] { .5f, .12f, .24f, .07f, .38f, .63f, .80f, .93f })
                foreach (float side in new[] { 0f, -.50f, .50f, -.83f, .83f })
                {
                    var bounds = part.bounds;
                    var point = bounds.center + new Vector3(0, bounds.size.y * (height - .5f), bounds.extents.z * side);
                    var direction = (point - eye.position).normalized;
                    var hit = Physics.RaycastAll(eye.position, direction, Rat.MaxInteractDistance).OrderBy(h => h.distance)
                        .Select(h => h.collider).FirstOrDefault(c => !c.GetComponentInParent<RatController>() &&
                            (!c.isTrigger || c.GetComponentInParent<Interactable>()));
                    if (Vector3.Dot(direction, Vector3.left) < .15f || !hit || hit.GetComponentInParent<Interactable>() != tap)
                        continue;
                    eye.rotation = Quaternion.LookRotation(direction);
                    yield return Delay(.10f);
                    if (tap.CanBeInteractedBy(Rat) && Rat.PossibleInteractables.Contains(tap))
                        yield break;
                }
        throw new InvalidOperationException($"Original tap not selected from {eye.position:F3} at {tap.transform.position:F3}");
    }
}
