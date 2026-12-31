using System.Linq;
using TMPro;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Same original fixtures as the single-player DispatchChecks. Inspect both peers and the stock replay.
    private static string CheckDispatch(GameObject[] roots, PlanElement[] plans)
    {
        bool moved = ReorderRoom == 14;
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var room = roots.SingleOrDefault(o => o.name == "RatLab · Dispatch");
        var trim = roots.SingleOrDefault(o => o.name == "RatLab · Native doorways");
        var map = Root("Minimap");
        var ink = map.Find("RatLab · Floor plan");
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        Require((int)Rooms("NativeAnnex", "Room") == 0 && (int)Rooms("NativeAnnex", "Spot") == (moved ? -1 : 0) &&
            Rooms("NativeAnnex", "_supply") == null && !GameObject.Find(HatchName) &&
            ReferenceEquals(Rooms("NativeAnnex", "_root"), room) && ReferenceEquals(Rooms("NativeDoorways", "_trim"), trim) &&
            map.GetComponentsInChildren<Transform>(true).Count(t => t.name == "RatLab · Floor plan") == (moved ? 1 : 0) &&
            (moved ? room && room.activeInHierarchy && trim && trim.activeInHierarchy && ink && ink.gameObject.activeInHierarchy :
                !room && !trim && !ink) && (paper.name == "RatLab · Floor plan") == moved,
            "dispatch shell, doors and map follow the selected layout");
        CheckGate(new(-9, 0, -7), Vector3.back, "wall_ventilation_hole (2)");
        CheckGate(new(-6, 0, -16), Vector3.right, "wall_ventilation_hole (3)");
        CheckGate(new(-6, 0, -10), Vector3.right, "wall (39)");
        bool Grille(string name)
        {
            var cover = Root(name).GetComponent<RemoveRoosterInteractable>();
            return cover && cover.IsSpawned && cover.GetComponentsInChildren<Collider>(true).Any(c => c.enabled) != moved;
        }
        var region = roots.Single(o => o.name == "InPipeRegion" && o.transform.position.x < 0);
        Require(Root("wall (39)").Find("Plane.021").gameObject.activeInHierarchy != moved &&
            Root("wall (38)").Find("Plane.021").gameObject.activeInHierarchy &&
            region.GetComponent<BoxCollider>().enabled != moved &&
            Root("pipe_90_degrees (2)").gameObject.activeInHierarchy != moved &&
            Grille("RoosterInteractable (2)") && Grille("RoosterInteractable (3)"),
            "dispatch preserves the sink wall and switches the west pipe, trigger and grilles together");

        var north = Root("stellingkast (12)");
        var south = Root("stellingkast (11)");
        var supply = Root("ItemSpawn (15)");
        var notice = Root("Plane (2)");
        var carton = Root("cardboardbox (16)");
        var hideout = Root("CardboardStack (1)").Find("cardboardbox_with_hole (3)");
        Require(new[] { north, south, supply, notice, carton, hideout }.All(t => t && t.gameObject.activeInHierarchy) &&
            Vector3.Distance(notice.up, moved ? Vector3.right : Vector3.up) < .01f &&
            (!moved || Vector3.Distance(notice.forward, Vector3.down) < .01f),
            "dispatch shelves, boxes and food safety notice are active and facing correctly");
        static bool Supported(Transform marker, Transform owner, float depth) =>
            Physics.RaycastAll(marker.position, Vector3.down, depth, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(hit => !hit.rigidbody && hit.collider.transform.IsChildOf(owner));
        for (int i = 1; i <= 5; i++)
        {
            var marker = roots.Single(o => o.name == $"FoodSpawn ({i})" && o.transform.position.x < -4);
            Require(marker.GetComponent<FoodSpawn>() && Supported(marker.transform, i < 3 ? north : south, .30f),
                $"dispatch food marker {i} supported by its original shelf");
        }
        bool winter = Game.LevelThemeVar.Value == LevelTheme.Holidays;
        var crate = Root(winter ? "ActiveForHolidays" : "InactiveForHolidays").GetComponentsInChildren<Transform>()
            .Single(t => t.name == (winter ? "gift_enterable" : "kratje (10)") && FlatDistance(t.position, supply.position) < .2f);
        Require(supply.GetComponent<ItemSpawn>().MySpawnType == ItemSpawnType.Any && Supported(supply, crate, .50f),
            $"dispatch item marker supported by {crate.name}");
        int vertices = 0;
        if (moved)
        {
            bool Solid(float y, float radius) =>
                Physics.OverlapCapsule(new(-10.18f, y, -11.60f), new(-7.55f, y, -11.60f), radius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(c => c.transform.IsChildOf(north));
            Require(!Solid(.115f, .10f) && Solid(.415f, .40f), "dispatch shelf admits a mouse but blocks a chef");
            vertices = CheckDispatchMap(quad, paper, ink, room, trim, north, south);
        }
        else
            CheckPantry(null);

        Require((bool)Advanced("LocalView", "InMatch") == (RolesOn || TasksOn) &&
            (bool)Advanced("Session", "Roles") == RolesOn, "dispatch rules match the preset on this endpoint");
        string fixtures = $" racks={Position(north.position)}/{Position(south.position)} supply={Position(supply.position)}" +
            $" boxes={Position(carton.position)}/{Position(hideout.position)} notice={Position(notice.position)} tab={vertices}";
        if (!TasksOn)
            return fixtures + (RolesOn ? $" epoch={AdvancedEpoch} placement={Placement}" : "");

        bool shelfBell = _round == 4;
        var phone = Only<PhoneInteractable>();
        // 9 stays the office cabinet for the phone and ring. Only the bell gets a separate anchor.
        var cabinet = new Vector3(-10.84f, .8415f, -6.51f);
        var expected = shelfBell ? new Vector3(-9.24f, .384f, -11.845f) : new Vector3(1.20f, 1.3985f, -7.71f);
        Require((Placement >> 3) == ComboPlan && ComboSite(1) == (shelfBell ? 9 : 7) && ComboSite(2) == (shelfBell ? 8 : 9) &&
            Vector3.Distance((Vector3)Call("Restaurant", "Place", 9), cabinet) < .01f &&
            Vector3.Distance(_bell.transform.position, expected) < .012f && _bell.IsSpawned && phone.IsSpawned &&
            Vector3.Distance(_bell.AlertTransform.position, expected) < .5f, "dispatch only redirects bell site 9");
        if (shelfBell)
        {
            var card = plans.Single(p => p.MyGoal == GameGoal.RingBell).GoalText.text;
            var brief = PlanElement.GetGoalText(GameGoal.RingBell, preferShort: true, addLocation: true);
            var location = GameGoal.RingBell.GetGoalLocation();
            Log($"DISPATCH_HINT location={location} card={card.Replace('\n', '|')} short={brief}");
            Require(Game.GoalIsActive(GameGoal.RingBell) && location == Location.BackOffice &&
                card.Contains("配货间") && brief.Contains("配货间") && !card.Contains(Location.BackOffice.TranslateEnum()) &&
                !brief.Contains(Location.BackOffice.TranslateEnum()) && Canvas.GetScreen<GameScreen>().TodoText.text.Contains(brief),
                "dispatch bell card and short list name the packing room while keeping BackOffice");
        }
        return fixtures + $" phone={Position(phone.transform.position)}";
    }

    private static int CheckDispatchMap(Transform quad, Mesh paper, Transform ink, GameObject room, GameObject trim,
        Transform north, Transform south)
    {
        var tab = TabGeometry.Capture(ink, quad);
        bool Gap(Vector3 point) => TabPaperCut(quad, paper, point);
        var frames = trim.GetComponentsInChildren<Transform>().Where(t => t.Find("Cube.330")).ToArray();
        var signs = room.GetComponentsInChildren<TextMeshPro>();
        void Door(Vector3 center, Vector3 outside, Location destination)
        {
            bool Facing(Vector3 side, string title) => signs.Any(s => s.isActiveAndEnabled && s.text == title &&
                FlatDistance(s.transform.position, center) < .6f && Vector3.Dot(s.transform.position - center, side) > 0 &&
                Vector3.Dot(s.transform.forward, side) < -.99f);
            var offset = Vector3.Cross(Vector3.up, outside) * .75f;
            Require(frames.Length == 3 && frames.Any(t => Vector3.Distance(t.position, center) < .01f) &&
                Facing(outside, "配货间") && Facing(-outside, destination.TranslateEnum()) &&
                Gap(center) && !Gap(center - offset) && !Gap(center + offset) &&
                tab.PassageClear(new Vector2(center.x, center.z), .40f),
                $"dispatch {destination} frame, facing signs and Tab opening");
        }
        Door(new(-9, 0, -7), Vector3.forward, Location.BackOffice);
        Door(new(-6, 0, -10), Vector3.right, Location.Kitchen);
        Door(new(-6, 0, -16), Vector3.right, Location.StorageRoom);
        var racks = new Bounds((north.position + south.position) * .5f, new Vector3(1, 0, 3.54f));
        var labels = ink.GetComponentsInChildren<TextMeshPro>(true);
        Require(labels.Length == 1 && labels[0].isActiveAndEnabled && labels[0].text == "配货间" &&
            FlatDistance(labels[0].transform.position, new(-9, 0, -9.2f)) < .1f &&
            tab.StyleOk && tab.MatchesQuadShape(BoundsFootprintXZ(racks), filled: true) &&
            tab.HitPoint(new Vector2(-12, -12), .01f, TabPaint.Stock) &&
            tab.HitPoint(new Vector2(-9, -17), .01f, TabPaint.Stock),
            "dispatch Tab names the room and fills both racks");
        return tab.TotalVerts;
    }
}
