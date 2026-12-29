using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 储藏室炉前到水槽。两季三个笼位都按厨师宽度留空，实走保留本局原抽签和朝向。
    private static readonly Vector3[] SouthWalk =
    {
        new(-4.05f, 0, -18.20f), new(-3.80f, 0, -16.30f), new(-3, 0, -14.05f),
        new(-3, 0, -11.95f), new(-3.95f, 0, -7.45f)
    };

    // 以实测门槛上方 4.5 厘米为下界，沿南北各取 1.05 米。忽略活动角色和散落道具。
    private static bool SouthBlocked(float x, float radius, float height) =>
        Physics.OverlapBox(new Vector3(x, (height + .045f) / 2, -13),
            new Vector3(radius, (height - .045f) / 2, 1.05f), Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(c => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>());

    private static void SouthFixtures(string phase, int variant)
    {
        bool active = variant == 7;
        void Expect(string label, bool ok) => Check($"south {phase} {label}", ok);
        Expect("layout", NativeReorder.WithSouth == active);
        if (variant != 0 && !active)
            return; // 中途切换的后场对调有自己的储藏室坐标。
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        float opening = active ? -3 : -1, closed = active ? -1 : -3;
        var frame = Root("doorframe (1)");
        var center = new Vector3(opening, 0, -13);
        Expect("frame and threshold", Near(frame.position, center) &&
            Near(frame.Find("Cube.330").GetComponent<MeshCollider>().bounds.center, center));
        // 冰箱底座也能挡住旧通道，另验两边的实墙和门面各自就位。
        bool Panel(string root, string part, float x, float z)
        {
            var panel = Root(root).Find(part);
            return Near(panel.position, new Vector3(x, 0, z)) && panel.GetComponent<MeshCollider>().enabled;
        }
        Expect("kitchen and storage panels", Panel("doorway (8)", "Plane.036", opening, -12) &&
            Panel("doorway (9)", "Plane.036", opening, -14) && Panel("wall (36)", "Plane.021", closed, -12) &&
            Panel("wall (40)", "Plane.021", closed, -14));
        Expect("1.08 m clear, 1.24 m blocked, old opening sealed for rats",
            !SouthBlocked(opening, .54f, 2.44f) && SouthBlocked(opening, .62f, 2.44f) &&
            SouthBlocked(closed, .12f, .24f));
        var light = Root("LightSwitch (2)").GetComponent<LightSwitchInteractable>();
        Expect("original switch", light && light.IsSpawned && light.CanBeInteractedBy(Exercises.Chef) &&
            Near(light.transform.position, new Vector3(active ? -4.109f : -2.109f, 1.6342f, -13.2f)));
        var box = Root("CardboardStack (1)").Find("cardboardbox_with_hole (3)");
        Expect("hiding box", box.GetComponent<HideInObject>() && box.GetComponent<MeshCollider>().enabled &&
            Near(box.position, active ? new Vector3(-1.7494f, 0, 1.9697f) : new Vector3(-4.1994f, 0, -8.4303f)));

        static bool Supported(Transform marker, Transform fridge, float depth) =>
            Physics.RaycastAll(marker.position, Vector3.down, depth, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(h => h.transform.IsChildOf(fridge));
        float kitchen = active ? 2.39f : 0, store = active ? 2.41f : 0;
        void Fridge(string name, float x, float z)
        {
            var fridge = Root(name);
            var doors = fridge.GetComponentsInChildren<RotatingDoorInteractable>();
            var food = fridge.GetComponentsInChildren<FoodSpawn>();
            Expect($"{name} original doors", Near(fridge.position, new Vector3(x, .265f, z)) &&
                doors.Length == 2 && doors.All(d => d.IsSpawned && d.NetworkObject.transform == fridge &&
                    d.ActuallyClosed() && d.HandleTransform.IsChildOf(d.transform)));
            Expect($"{name} food shelves", food.Length == 7 && food.All(f => Supported(f.transform, fridge, .45f)));
        }
        Fridge("Fridge", -2.703f + kitchen, -12.436f);
        Fridge("Fridge (1)", -3.922f + kitchen, -12.436f);
        Fridge("Fridge (2)", -3.004f + store, -13.568f);
        var gift = Root("ActiveForHolidays").Find("gift1 (5)");
        bool winter = GameManager.instance.LevelThemeVar.Value == LevelTheme.Holidays;
        Expect("seasonal gift", Near(gift.position, new Vector3(-3.717f + kitchen, 2.765f, -12.2704f)) &&
            gift.gameObject.activeInHierarchy == winter && (!winter || Supported(gift, Root("Fridge (1)"), .5f)));

        void Cord(string name, float dx, Vector3 start, Vector3 end)
        {
            var plug = Root(name);
            var wire = plug.GetComponentInChildren<CordMaker>().transform;
            Expect(name, Near(plug.position, start + Vector3.right * dx) &&
                Near(wire.GetChild(wire.childCount - 1).position, end + Vector3.right * dx));
        }
        Cord("ThickPlugWithCord (2)", store, new(-4.453f, .312f, -13.252f), new(-3.4715f, .4086f, -13.3215f));
        Cord("ThickPlugWithCord (3)", kitchen, new(-1.9962f, .089f, -12.524f), new(-3.705f, .3306f, -12.694f));
        Cord("ThickPlugWithCord (4)", kitchen, new(-2.066f, .089f, -12.396f), new(-2.6415f, .3299f, -12.6649f));
        Cord("Stekkerdoos (2)", kitchen, new(-2.394f, .116f, -12.598f), new(-2.0061f, .0194f, -12.6557f));
        bool Outlet(string name, Vector3 at)
        {
            var outlet = Root(name).GetComponent<Electrocuter>();
            return outlet && outlet.IsSpawned && outlet.TriggerCollider.enabled && outlet.TriggerCollider.isTrigger &&
                Near(outlet.transform.position, at);
        }
        Expect("live outlets", Outlet("Outlet (11)", new(-4.45f + store, .311f, -13.197f)) &&
            Outlet("Outlet (14)", new(-1.949f + kitchen, .35f, -12.801f)));

        var map = Root("Minimap");
        var paper = map.Find("Quad").GetComponent<MeshFilter>().sharedMesh;
        var ink = map.Find("RatLab · Floor plan");
        Expect("original map on exit", (ink != null) == active && (paper.name == "RatLab · Floor plan") == active);
        if (active && ink)
        {
            var vertices = ink.GetComponent<MeshFilter>().sharedMesh.vertices;
            Expect("map gap matches frame", vertices.Length == 8 &&
                vertices.Count(v => Mathf.Abs(v.x + 3.6f) < .001f) == 2 &&
                vertices.Count(v => Mathf.Abs(v.x + 2.4f) < .001f) == 2);
        }
    }

    private static IEnumerator SouthPreview(PlayerController actor)
    {
        if (!Room.HasArg("-ratlab-preview"))
            yield break;
        // 往返结束后回到笼西侧的第二个路点。炉前直视冰箱会被储藏室笼挡住。
        var rat = actor as RatController;
        var target = new Vector3(-2, rat ? 1.1f : 1.3f, -13);
        ReorderPosition(actor, SouthWalk[1], target - SouthWalk[1]);
        yield return Delay(.42f);
        if (rat)
        {
            rat.FirstPersonCameraPosition.LookAt(target);
            GameCamera.instance.HardsetPosition();
        }
        else
            Exercises.AimAtPrint(target);
        yield return Delay(.28f);
        string role = rat ? "rat" : "chef";
        Room.Trace($"South preview {role} eye={actor.GetCameraPosition():F3} target={target:F3}");
        Check($"south preview {role} first person", actor.IsControlled && actor.CanControlCharacter() &&
            (!rat || rat.InFirstPerson()) && !GameCamera.instance.InFreeModeOrEndOfGame);
        Snapshot($"reorder-7-south-{role}", width: 960, height: 540);
        if (!rat)
            yield break;

        var book = GameCanvas.instance.GetScreen<GameScreen>().TodoList;
        IEnumerator Settle(bool open)
        {
            bool Ready() => Mathf.Abs(book.localScale.x - (open ? 1 : 0)) < .03f;
            float deadline = Time.unscaledTime + 2f;
            do
                yield return null;
            while (!Ready() && Time.unscaledTime < deadline);
            Check($"south preview task book open={open}", Ready() && InputController.instance.GetShowTodo() == open);
        }
        bool old = LayoutInput.Book;
        try
        {
            LayoutInput.Book = true;
            yield return Settle(true);
            var map = book.Find("GameObject/Map");
            Check("south preview original task map visible", map && map.gameObject.activeInHierarchy);
            Snapshot("reorder-7-south-rat-tab", width: 1280, height: 720);
        }
        finally { LayoutInput.Book = old; }
        yield return Settle(old);
    }

    private static IEnumerator CheckSouth()
    {
        var cage = GameManager.instance.RatCage;
        var spawns = Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None);
        bool Site(Location room, float x, float z) => spawns.Any(s => s.Location == room &&
            Near(s.transform.position, new Vector3(x, 0, z)));
        Check($"south original cage draw {cage.LocationVar.Value} yaw={cage.transform.eulerAngles.y:F1}",
            spawns.Length == 3 && Site(Location.Kitchen, -2.22f, -6.8f) &&
            Site(Location.StorageRoom, -1.8117f, -16.635f) && Site(Location.MainRestaurant, 8.03f, 4.154f) &&
            spawns.Any(s => s.Location == cage.LocationVar.Value && Near(cage.transform.position, s.transform.position)));
        var rat = Exercises.Mice[0];
        yield return ReorderWalk("south-rat", rat, SouthWalk, null);
        yield return SouthPreview(rat);
        // 纸箱入口偏东一厘米。只定水平线，脚底高度、进箱和退出均由原控制器决定。
        var inside = new Vector3(-1.7394f, 0, 1.9697f);
        yield return ReorderWalk("south-box", rat, new[] { inside + Vector3.back * .8f, inside }, null);
    }

    private static IEnumerator CheckSouthChef()
    {
        var chef = Exercises.Chef;
        yield return ReorderWalk("south-chef", chef, SouthWalk, null);
        yield return SouthPreview(chef);
        // 每次只开一扇。用转动后的门板中心重新瞄准，保留原版提示、按键和 RPC。
        foreach (var (name, feet) in new[]
        {
            ("Fridge (1)", new Vector3(-3, 0, -10.5f)),
            ("Fridge", new Vector3(-.35f, 0, -10.5f)),
            ("Fridge (2)", new Vector3(-.6f, 0, -15))
        })
        {
            var fridge = GameObject.Find("/" + name).transform;
            ReorderPosition(chef, feet, fridge.position - feet);
            yield return Delay(.42f);
            foreach (var door in fridge.GetComponentsInChildren<RotatingDoorInteractable>())
                foreach (bool open in new[] { true, false })
                {
                    string label = $"south {name}/{door.name} open={open}";
                    Exercises.AimAtPrint(door.GetComponent<MeshCollider>().bounds.center);
                    yield return Delay(.25f);
                    yield return ReorderPress(chef, door, label);
                    Check(label + " rotation and clearance", door.IsOpenVar.Value == open &&
                        door.ActuallyClosed() != open && Quaternion.Angle(door.transform.localRotation,
                            Quaternion.Euler(0, 0, open ? -90 : 0)) < 1 && !SouthBlocked(-3, .54f, 2.44f));
                }
        }
    }
}
