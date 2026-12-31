using System.Collections;
using System.Linq;
using RatLab.API;
using RatLab.Rooms;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckRemix()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !GameManager.instance.InTestModeVar.Value)
        {
            Check("remix checks need isolated muted practice", false);
            yield break;
        }
        if (Room.HasArg("-ratlab-remix-views-only"))
        {
            yield return CheckRemixViews();
            yield break;
        }
        if (Room.NorthSouth)
        {
            Check("northsouth uses the same menu entry and isolated local profile", Isolation.LocalProfile &&
                TrainingRules.SelectNorthSouth(new[] { "-ratlab-practice", "-ratlab-northsouth" }) &&
                !TrainingRules.SelectNorthSouth(new[] { "-ratlab-practice", "-ratlab-remix" }) &&
                !TrainingRules.SelectNorthSouth(new[] { "-ratlab-verify", "-ratlab-northsouth" }) &&
                Room.Current == Course.Remix && NativeRemix.Layout == NativeRemix.NorthSouth &&
                NativeRemix.Spot == 0 && NativeRemix.Root && Exercises.Mice[0].IsControlled &&
                RemixLab.Title == Room.Lessons["remix.north-south"] && !Room.ShowSkills);
        }
        Room.Select(Course.Sprint);
        yield return Delay(.45f);
        var rat = Exercises.Mice[0];
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var home = new Pose(bell.transform.position, bell.transform.rotation);
        var alert = bell.AlertTransform.position;
        var owner = bell.NetworkObjectId;
        var player = bell.CompletedBy;
        int rings = bell.RingTimesVar.Value;
        float last = bell.LastRingTimeVar.Value;
        var camera = MinimapCamera.instance.GetComponent<Camera>();
        var mapHome = camera.transform.localPosition;
        float zoom = camera.orthographicSize;
        var old = DrillInput.Move;
        GameObject previous = null;
        try
        {
            DrillInput.Move = Vector2.zero;
            // 普通轮换保持 A～F。南北双厨用本课的 G 键切换两个铃位。
            bool mouseOnly = Room.HasArg("-ratlab-remix-mouse-only");
            int limit = mouseOnly || Room.NorthSouth ? 2 : NativeRemix.Layouts * 2;
            for (int index = 0; index < limit; index++)
            {
                int layout = Room.NorthSouth ? NativeRemix.NorthSouth :
                    mouseOnly ? NativeRemix.MousePassage : index % NativeRemix.Layouts;
                int spot = mouseOnly || Room.NorthSouth ? index : index / NativeRemix.Layouts;
                string label = $"remix {layout}/{spot}";
                if (index == 0 || mouseOnly)
                    RemixLab.Select(layout, spot);
                else
                    RemixLab.Next();
                yield return Delay(.65f);
                var root = NativeRemix.Root;
                bool live = !previous && root && root.activeInHierarchy && Room.Current == Course.Remix &&
                    NativeRemix.Layout == layout && NativeRemix.Spot == spot && RoomStations.Bell == bell &&
                    bell.IsSpawned && bell.NetworkObjectId == owner && Near(bell.transform.position, NativeRemix.BellPoint) &&
                    bell.RingTimesVar.Value == 0 && !bell.CompletedBy && LayoutDrills.Standing(rat, NativeRemix.StartPoint);
                Check(label + " starts at the first door with the same service bell", live);
                if (!live)
                    yield break;
                previous = root;
                CheckRemixMap(label, camera);
                if (spot == 0)
                {
                    CheckRemixStructure(label, root);
                    yield return ReorderBookView($"remix-{layout}");
                    // 连续行走先测。完成后再逐门使用巡览，不把巡览传送计入行程。
                    yield return CheckRemixRoute();
                    for (int i = 1; i <= NativeRemix.PassageCount; i++)
                    {
                        int gate = i % NativeRemix.PassageCount;
                        RemixLab.Focus();
                        var feet = NativeRemix.Door(gate) - NativeRemix.Direction(gate) * 1.35f;
                        string cameraTag = $"remix-{layout}-door-{gate}";
                        if (layout == NativeRemix.NorthSouth)
                        {
                            yield return CheckNorthSouthView(label, gate, feet, cameraTag);
                            continue;
                        }
                        yield return Delay(.40f);
                        if (gate == 3)
                            TraceRemixView(cameraTag + "-route");
                        bool at = RemixLab.Gate == gate && LayoutDrills.Standing(rat, feet);
                        bool picture = at && AnnexPicture(cameraTag);
                        Check($"{label} gate {gate} tour on solid floor with lit furnishings",
                            at && picture);
                        if (at && !picture)
                        {
                            yield return Delay(.50f);
                            TraceRemixView(cameraTag + "-route-late");
                            AnnexPicture(cameraTag + "-route-late");
                        }
                    }
                    if (layout == NativeRemix.MousePassage)
                    {
                        RemixLab.SwitchSide();
                        yield return Delay(.35f);
                        for (int i = 0; i < NativeRemix.DoorCount; i++)
                        {
                            RemixLab.Focus();
                            yield return Delay(.35f);
                            int expected = (i + 1) % NativeRemix.DoorCount;
                            var chef = Exercises.Chef.CharacterController;
                            var feet = NativeRemix.Door(expected) - NativeRemix.Direction(expected) * 1.35f;
                            Check($"remix F chef visits full doorway {expected} and skips the arch",
                                RemixLab.Gate == expected && Exercises.Chef.IsControlled && chef.isGrounded &&
                                LayoutDrills.Flat(chef.bounds.center - feet).magnitude < .16f);
                        }
                        RemixLab.SwitchSide();
                        yield return Delay(.35f);
                    }
                }
                bool office = spot == 0 || layout == NativeRemix.NorthSouth;
                yield return ApproachNativeBell(label, office, NativeRemix.Approach,
                    office ? 1.825f : .955f, NativeRemix.Origin.y);
                bool selected = LayoutDrills.Selected(rat, bell) && rat.CharacterController.isGrounded;
                bool prompt = GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row => row &&
                    row.isActiveAndEnabled && row.Enable && row.InteractText.text == bell.GetText(rat) &&
                    row.ControlText.text == InputController.instance.GetActionDisplayString(bell.InteractionKey));
                Check(label + " native bell selected with the original key prompt", selected && prompt);
                if (!selected)
                    continue;
                bell.StartInteract(rat);
                bool cooling = !bell.CanBeInteractedBy(rat);
                yield return Delay(.68f);
                Check(label + " one native ring with cooldown and actor", cooling && bell.CanBeInteractedBy(rat) &&
                    bell.RingTimesVar.Value == 1 && bell.CompletedBy == rat);
                RemixLab.Bell();
                yield return Delay(.4f);
                var target = NativeRemix.BellPoint - NativeRemix.Approach * .245f;
                Check(label + " bell shortcut lands on the same platform", LayoutDrills.Standing(rat, target));
            }
            int lastLayout = NativeRemix.Layout;
            Room.Retry();
            yield return Delay(.65f);
            Check("remix retry replaces the rooms and keeps the second bell", !previous && NativeRemix.Root &&
                NativeRemix.Layout == lastLayout && NativeRemix.Spot == 1);
            previous = NativeRemix.Root;
            CheckRemixMap("remix retry", camera);
        }
        finally
        {
            LayoutInput.Jump = AnnexInput.Release = false;
            DrillInput.Move = old;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.50f);
        Check("remix restores the restaurant map and camera", !camera.transform.parent.Find("RatLab · Floor plan") &&
            Near(camera.transform.localPosition, mapHome) && Mathf.Approximately(camera.orthographicSize, zoom));
        Check("remix exits without cloned rooms or a moved bell", !previous && !NativeRemix.Root &&
            !GameObject.Find("RatLab · Remix") && bell && bell.IsSpawned && bell.NetworkObjectId == owner &&
            Near(home.position, bell.transform.position) && Quaternion.Angle(home.rotation, bell.transform.rotation) < .1f &&
            Near(alert, bell.AlertTransform.position) && bell.RingTimesVar.Value == rings && bell.CompletedBy == player &&
            bell.LastRingTimeVar.Value == last && Round.Active && rat.CanControlCharacter() && !Exercises.Chef.IsControlled);
    }

    private static void CheckRemixMap(string label, Camera camera)
    {
        var map = camera.transform.parent;
        var layers = map.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RatLab · Floor plan").ToArray();
        if (layers.Length != 1 || !layers[0].gameObject.activeInHierarchy ||
            !layers[0].TryGetComponent<MeshFilter>(out var ink) || !ink.sharedMesh)
        {
            Check(label + " exactly one visible Tab floor plan", false);
            return;
        }
        var layer = layers[0];
        var renderer = layer.GetComponent<MeshRenderer>();
        Check(label + " Tab camera frames the current rooms", renderer && renderer.enabled &&
            LayoutDrills.Flat(camera.transform.position - renderer.bounds.center).sqrMagnitude < .01f &&
            camera.orthographicSize > renderer.bounds.extents.z && camera.orthographicSize * camera.aspect > renderer.bounds.extents.x);
        var roomNames = layer.GetComponentsInChildren<TMPro.TextMeshPro>();
        string[] keys = NativeRemix.Layout switch
        {
            3 => new[] { "rooms.map-office-nw", "rooms.map-store-ne", "rooms.map-office-se", "rooms.map-store-sw" },
            NativeRemix.NorthSouth => new[] { "rooms.map-north", "rooms.map-south", "rooms.map-office-west", "rooms.map-office-east" },
            _ => new[] { "rooms.map-west", "rooms.map-east", "rooms.store" }
        };
        Check(label + " four room labels without cage or layout title", layer.childCount == 4 && roomNames.Length == 4 &&
            keys.All(key => roomNames.Any(t => t.text == AnnexNames.Words[key])) && NativeRemix.Floors.All(room => roomNames.Any(t =>
                LayoutDrills.Flat(t.transform.position - layer.position - room.Area.center).sqrMagnitude < .01f)));
        var vertices = ink.sharedMesh.vertices;
        // 门洞两侧各留一处断口，鼠洞两端另有四笔相向的尖角。
        for (int i = 0; i < NativeRemix.PassageCount; i++)
        {
            var center = NativeRemix.Door(i);
            bool hole = i == 4 && NativeRemix.Layout == NativeRemix.MousePassage;
            int ends = vertices.Count(p => LayoutDrills.Flat(p - center).sqrMagnitude < .49f);
            Check($"{label} Tab opening {i}", ends == (hole ? 20 : 4));
        }
    }

    private static IEnumerator CheckNorthSouthView(string label, int gate, Vector3 feet, string tag)
    {
        var rat = Exercises.Mice[0];
        var camera = GameCamera.instance.Cam.transform;
        float low = float.PositiveInfinity;
        float high = float.NegativeInfinity;
        float bob = 0;
        int frames = 0;
        for (int sample = 0; sample < 2; sample++)
        {
            // 保留原来的首张判据，额外跟踪半秒。后续恢复不能抵消首张失败。
            float until = Time.time + (sample == 0 ? .40f : .50f);
            do
            {
                yield return null;
                float eye = rat.FirstPersonCameraPosition.position.y - feet.y;
                float cam = camera.position.y - feet.y;
                low = Mathf.Min(low, Mathf.Min(eye, cam));
                high = Mathf.Max(high, Mathf.Max(eye, cam));
                bob = Mathf.Max(bob, Mathf.Abs(rat.CameraBob.y));
                frames++;
            }
            while (Time.time < until);
            string key = sample == 0 ? tag : tag + "-route-late";
            TraceRemixView(key);
            bool at = RemixLab.Gate == gate && LayoutDrills.Standing(rat, feet);
            bool picture = AnnexPicture(key);
            Room.Trace($"{key} frames={frames} viewHeight={low:F4}..{high:F4} maxBob={bob:F4}");
            string caption = sample == 0 ? "tour on solid floor with lit furnishings" : "stable after another half second";
            Check($"{label} gate {gate} {caption}", at && picture && low > .02f && high < .30f);
        }
    }

    private static void CheckRemixStructure(string label, GameObject root)
    {
        var meshes = root.GetComponentsInChildren<MeshRenderer>();
        var floors = meshes.Where(m => m.name is "RatLab · floor (10)" or "RatLab · floor (9)" or "RatLab · floor_new (1)").ToArray();
        int lights = root.GetComponentsInChildren<Light>().Count(light => light.enabled);
        float expectedArea = NativeRemix.Layout == 3 ? 320 : 416;
        float area = floors.Sum(m => m.bounds.size.x * m.bounds.size.z);
        int frames = meshes.Count(m => m.name.StartsWith("RatLab · Door ", System.StringComparison.Ordinal));
        Room.Trace($"{label} geometry meshes={meshes.Length} floors={floors.Length} area={area:F3} lights={lights} frames={frames}");
        Check(label + " four original rooms and no copied network objects", meshes.Length > 900 && frames == NativeRemix.DoorCount &&
            lights >= 12 && floors.Length == 4 && Mathf.Abs(area - expectedArea) < .1f &&
            floors.All(m => m.GetComponent<MeshCollider>() && m.sharedMaterial) &&
            root.GetComponentsInChildren<NetworkObject>(true).Length == 0 &&
            root.GetComponentsInChildren<Interactable>(true).Length == 0);
        if (NativeRemix.Layout == NativeRemix.MousePassage)
        {
            var center = NativeRemix.Door(4);
            var axis = NativeRemix.Direction(4);
            var rat = Exercises.Mice[0].CharacterController;
            var chef = Exercises.Chef.CharacterController;
            foreach (float side in new[] { -1f, 1f })
            {
                var point = center - axis * (1.25f * side);
                bool Clear(float offset)
                {
                    var eye = point + Vector3.up * .11f + Vector3.forward * offset;
                    return !Physics.SphereCastAll(eye, rat.radius * rat.transform.lossyScale.x, axis * side, 2.5f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(h => h.collider.transform.IsChildOf(root.transform));
                }
                var body = point + Vector3.up * (chef.height * chef.transform.lossyScale.y * .5f);
                bool stopped = Physics.SphereCastAll(body, chef.radius * chef.transform.lossyScale.x, axis * side,
                    2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(h => h.collider.transform.IsChildOf(root.transform));
                Check($"{label} rat fits the arch from {side} and chef must go around",
                    Clear(0) && Clear(.055f) && Clear(-.055f) && !Clear(.12f) && stopped);
            }
        }
        for (int i = 0; i < NativeRemix.DoorCount; i++)
        {
            var hits = Physics.OverlapBox(NativeRemix.Door(i) + Vector3.up * 1.215f,
                new Vector3(.535f, 1.19f, 1.34f), Quaternion.LookRotation(NativeRemix.Direction(i)),
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var blockers = hits.Where(c => c.transform.IsChildOf(root.transform)).Select(c => c.name).Distinct().ToArray();
            Check($"{label} opening {i} clear both ways {string.Join(",", blockers)}", blockers.Length == 0);
        }
    }
}
