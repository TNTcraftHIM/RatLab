using System.Collections;
using System.Linq;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckAnnexRoutes(int passage = 0)
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active)
        {
            Check("annex walk needs isolated muted practice", false);
            yield break;
        }
        var old = DrillInput.Move;
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var map = roots.Single(item => item.name == "Minimap").transform;
        var quad = map.Find("Quad").GetComponent<MeshFilter>();
        var paper = quad.sharedMesh;
        var originals = roots.Where(item => item.name is "wall_ventilation_hole (2)" or "wall_ventilation_hole (3)" or
                "pipe_90_degrees (2)" or "pipe_straight (2)" or "pipe_straight (3)" or "pipe_straight (4)" or "InPipeRegion" or
                "doorframe (1)" or "doorway (9)" or "box_1 (1)" or "box_flat (1)" or "cardboardbox (16)" or "cardboardbox (17)" or
                "RoosterInteractable (2)" or "RoosterInteractable (3)" or "ActiveForHolidays" or "InactiveForHolidays")
            .SelectMany(item => item.GetComponentsInChildren<Transform>(true))
            .Where(t => t.root.name is not ("ActiveForHolidays" or "InactiveForHolidays") ||
                (Mathf.Abs(t.position.x + 5.34f) < .8f && Mathf.Abs(t.position.z + 15.4f) < .8f))
            .Select(t => (Item: t, Parent: t.parent, t.localPosition, t.localRotation, t.localScale, t.gameObject.activeSelf,
                Colliders: t.GetComponents<Collider>().Select(c => (Body: c, c.enabled)).ToArray(),
                Meshes: t.GetComponents<MeshRenderer>().Select(r => (Mesh: r, r.enabled)).ToArray())).ToArray();
        var grilles = roots.Where(g => g.name is "RoosterInteractable (2)" or "RoosterInteractable (3)")
            .Select(g => g.GetComponent<RemoveRoosterInteractable>())
            .Where(g => g && g.IsSpawned).Select(g => (Item: g, g.NetworkObjectId, Open: g.IsRemovedVar.Value)).ToArray();
        bool NetworkIntact() => grilles.Length == 2 && grilles.All(g => g.Item && g.Item.isActiveAndEnabled &&
            g.Item.IsSpawned && g.Item.NetworkObjectId == g.NetworkObjectId && g.Item.IsRemovedVar.Value == g.Open);
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var home = new Pose(bell.transform.position, bell.transform.rotation);
        var alarm = bell.AlertTransform.position;
        int rings = bell.RingTimesVar.Value;
        var before = bell.CompletedBy;
        bool Untouched() => !RoomStations.Bell && NativeAnnex.Spot == -1 && bell && bell.IsSpawned &&
            Near(bell.transform.position, home.position) && Quaternion.Angle(bell.transform.rotation, home.rotation) < .1f &&
            Near(alarm, bell.AlertTransform.position) && bell.RingTimesVar.Value == rings && bell.CompletedBy == before;
        Check("annex original vent walls are solid at the proposed door centers", AnnexGates(false));
        GameObject previous = null;
        try
        {
            DrillInput.Move = Vector2.zero;
            int initial = passage == 0 ? 0 : passage - 1;
            AnnexLab.Select(initial, 0);
            yield return Delay(.6f);
            for (int i = 0; i < (passage == 0 ? 2 : 1); i++)
            {
                if (i != 0)
                {
                    AnnexLab.Select(i, 0);
                    yield return Delay(.6f);
                }
                int index = passage == 0 ? AnnexLab.Index : passage;
                if (Room.Current != Course.Annex || AnnexLab.Index != initial + i)
                {
                    Check($"annex draw {initial + i} available (got {AnnexLab.Index}, course {Room.Current})", false);
                    yield break;
                }
                var trim = GameObject.Find("RatLab · Native doorways");
                Check($"annex {index} replaces the preceding doorways", !previous && trim);
                previous = trim;
                CheckAnnexMap(AnnexLab.Index + 1);
                yield return ManualMapNames();
                if (passage != 0)
                {
                    Check($"passage {passage} keeps the original bell and alarm", Untouched());
                    CheckPassagePieces(passage);
                }
                Check($"annex {index} both openings clear at mouse and chef height", AnnexGates(true));
                Check($"annex {index} both original grilles stay spawned without blocking the shortcut", NetworkIntact() &&
                    grilles.All(g => g.Item.GetComponentsInChildren<Collider>(true).All(c => !c.enabled) &&
                        g.Item.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled)));
                if (Exercises.Chef.IsControlled)
                {
                    AnnexLab.SwitchSide();
                    yield return Delay(.35f);
                }
                yield return WalkAnnex(index, Exercises.Mice[0]);
                yield return CheckAnnexSeams(index);
                AnnexLab.SwitchSide();
                yield return Delay(.4f);
                yield return WalkAnnex(index, Exercises.Chef);
                if (index == 3)
                    yield return WalkAnnex(index, Exercises.Chef, weave: true);
                AnnexLab.Focus();
                yield return Delay(.4f);
                var start = NativeDoorways.Store + Vector3.right * 1.45f;
                var chef = Exercises.Chef.CharacterController;
                Check($"annex {index} chef tour reaches the original storage side", chef.isGrounded &&
                    LayoutDrills.Flat(chef.bounds.center - start).magnitude < .16f);
                AnnexLab.SwitchSide();
                yield return Delay(.4f);
                Check($"annex {index} mouse keeps the selected entrance", LayoutDrills.Standing(Exercises.Mice[0], start, .16f));
                if (passage != 0)
                    Check($"passage {passage} returns without claiming the bell", Untouched());
                else
                {
                    yield return CheckAnnexJump(index == 1);
                    yield return AnnexBell(index, bell);
                }
            }
            // 实走专项各自从指定房间开始。这里从第二间继续按 G，检查跨过两类房间时的铃位与按键。
            if (passage == 0)
            {
                for (int room = 3; room <= 5; room++)
                {
                    AnnexLab.Next();
                    yield return Delay(.4f);
                    CheckAnnexMap(room);
                    yield return ManualMapNames();
                    var rat = Exercises.Mice[0];
                    var feet = rat.CharacterController.transform.position;
                    AnnexLab.Bell();
                    Check($"annex cycle reaches room {room} and Y leaves rat and native bell alone",
                        Room.Current == Course.Annex && AnnexLab.Index + 1 == room && Untouched() &&
                        !AnnexLab.Lesson.Hint.Contains("Y ") && Near(feet, rat.CharacterController.transform.position));
                }
                Room.Select(Course.Annex);
                yield return Delay(.4f);
                Check("annex retry keeps room five and original bell", AnnexLab.Index == 4 && Untouched());
                AnnexLab.Next();
                yield return Delay(.4f);
                Check("annex cycle returns to first room with a different bell seat", Room.Current == Course.Annex &&
                    AnnexLab.Index == 0 && RoomStations.Bell == bell && NativeAnnex.Spot is 1 or 2 &&
                    Near(bell.transform.position, NativeAnnex.BellPoint(0, NativeAnnex.Spot)));
                CheckAnnexMap(1);
            }
        }
        finally
        {
            DrillInput.Move = old;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.5f);
        Check("leaving annex returns the rat and removes the temporary room", Round.Active && Exercises.Mice[0].CanControlCharacter() &&
            !Exercises.Chef.IsControlled && !previous && !GameObject.Find("RatLab · Native doorways") && !GameObject.Find("RatLab · Annex"));
        Check("annex restores original vent walls and grille ownership", AnnexGates(false) && NetworkIntact());
        Check("annex restores the original Tab map", quad.sharedMesh == paper && !map.Find("RatLab · Floor plan") &&
            map.Find("Text (TMP)").gameObject.activeSelf && map.Find("Text (TMP) (2)").gameObject.activeSelf);
        Check("annex restores the original bell and alert anchor", bell && bell.IsSpawned && Near(bell.transform.position, home.position) &&
            Quaternion.Angle(bell.transform.rotation, home.rotation) < .1f && Near(alarm, bell.AlertTransform.position) &&
            bell.RingTimesVar.Value == rings && bell.CompletedBy == before);
        var changed = originals.Where(o => !o.Item || o.Item.parent != o.Parent || o.Item.localPosition != o.localPosition ||
            o.Item.localRotation != o.localRotation || o.Item.localScale != o.localScale || o.Item.gameObject.activeSelf != o.activeSelf ||
            o.Colliders.Any(part => !part.Body || part.Body.enabled != part.enabled) ||
            o.Meshes.Any(part => !part.Mesh || part.Mesh.enabled != part.enabled)).ToArray();
        Room.Trace($"Annex original parts={originals.Length} changed={changed.Length} " +
            string.Join(",", changed.Select(o => o.Item ? o.Item.name : "missing")));
        Check("annex original transforms, active states, colliders and renderers restored", originals.Length >= 30 && changed.Length == 0);

        void CheckAnnexMap(int room)
        {
            var layer = map.Find("RatLab · Floor plan");
            if (!layer || !layer.TryGetComponent<MeshRenderer>(out var ink) || !ink.enabled || quad.sharedMesh == paper)
            {
                Check($"annex {room} draws a Tab map", false);
                return;
            }
            var labels = layer.GetComponentsInChildren<TMPro.TextMeshPro>();
            var original = map.Find(room is 2 or 5 ? "Text (TMP)" : "Text (TMP) (2)");
            Check($"annex {room} distinguishes the new and original rooms", labels.Length == 2 &&
                !original.gameObject.activeSelf && labels.Any(t => t.text == AnnexNames.Original(room)) &&
                labels.Any(t => t.text == AnnexNames.Added(room) &&
                    LayoutDrills.Flat(t.transform.position - new Vector3(-10, 0, -12)).sqrMagnitude < .01f));
            var signs = GameObject.Find("RatLab · Annex/RatLab · Annex signs")?.GetComponentsInChildren<TMPro.TextMeshPro>();
            Check($"annex {room} door signs use the same names as the map",
                signs != null && labels.All(label => signs.Any(sign => sign.text == label.text)));
            var panels = quad.sharedMesh.vertices;
            bool Gap(Vector3 point)
            {
                var p = quad.transform.InverseTransformPoint(point);
                for (int i = 0; i < panels.Length; i += 4)
                    if (p.x >= panels[i].x && p.x <= panels[i + 2].x && p.y >= panels[i].y && p.y <= panels[i + 2].y)
                        return false;
                return true;
            }
            Check($"annex {room} opens both doors on the Tab map", Gap(NativeDoorways.Office) && Gap(NativeDoorways.Store));
        }
    }

    private static IEnumerator AnnexBell(int index, BellInteractable bell)
    {
        var expected = index == 0 ? new Vector3(-9.775f, .384f, -14.70f) : new Vector3(-11.855f, .452f, -9.67f);
        var rat = Exercises.Mice[0];
        Check($"annex {index} same live bell on new furniture", RoomStations.Bell == bell && bell.IsSpawned &&
            Near(bell.transform.position, expected) && bell.RingTimesVar.Value == 0 && !bell.CompletedBy &&
            Vector3.Distance(bell.AlertTransform.position, expected) < .5f);
        // 巡览捷径只核对铃本身。办公室至储藏室的实走先完成，不把此处定位计入行程。
        AnnexLab.Bell();
        yield return Delay(.5f);
        foreach (var delay in LayoutDrills.Aim(rat, bell, Vector3.left))
            yield return delay;
        bool aimed = LayoutDrills.Selected(rat, bell);
        var prompt = GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row => row &&
            row.isActiveAndEnabled && row.Enable && row.InteractText.text == bell.GetText(rat) &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(bell.InteractionKey));
        Room.Trace($"Annex bell {index} eye={rat.FirstPersonCameraPosition.position:F3} bell={bell.transform.position:F3} " +
            $"feet={rat.CharacterController.bounds.min.y:F3} aimed={aimed} prompt={prompt}");
        Check($"annex {index} bell in native list with active binding", aimed && prompt && rat.CharacterController.isGrounded);
        Snapshot($"annex-{index}-bell");
        if (!aimed)
            yield break;
        int count = bell.RingTimesVar.Value;
        bell.StartInteract(rat);
        bool waiting = !bell.CanBeInteractedBy(rat);
        yield return Delay(.68f);
        Check($"annex {index} one native ring and normal recovery", waiting && bell.CanBeInteractedBy(rat) &&
            bell.RingTimesVar.Value == count + 1 && bell.CompletedBy == rat);
    }

    private static bool AnnexGates(bool open)
    {
        bool Verify(Vector3 point, Vector3 direction)
        {
            foreach (float height in new[] { .14f, 1.25f, 2.4f })
                foreach (int side in new[] { -1, 1 })
                {
                    var start = point + Vector3.up * height - direction * (side * .57f);
                    var hits = Physics.RaycastAll(start, direction * side, 1.14f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore).Where(hit => !hit.collider.GetComponentInParent<PlayerController>()).ToArray();
                    if (open == (hits.Length == 0))
                        continue;
                    Room.Trace($"Annex gate {point} height={height:F2} side={side} expectedOpen={open} hits=" +
                        string.Join(",", hits.Select(h => h.collider.name)));
                    return false;
                }
            return true;
        }
        return Verify(NativeDoorways.Office, Vector3.back) && Verify(NativeDoorways.Store, Vector3.right);
    }

    private static IEnumerator WalkAnnex(int index, PlayerController actor, bool weave = false)
    {
        var chef = actor as ChefController;
        var rat = actor as RatController;
        string who = chef ? "chef" : "rat";
        string id = $"annex-{index}-{who}" + (weave ? "-weave" : "");
        if (!actor.CanControlCharacter() || actor.HeldObject || (chef && chef.HeldRat) ||
            (rat && (!rat.InFirstPersonVar.Value || rat.IsStunnedOrDead() || rat.IsHeldByChef)))
        {
            Check(id + " controls a free body", false);
            yield break;
        }
        var office = NativeDoorways.Office + Vector3.forward * 1.45f;
        var storage = NativeDoorways.Store + Vector3.right * 2.4f;
        var points = index == 0
            ? new[] { office, new Vector3(-9, 0, -9.2f), new Vector3(-8.55f, 0, -9.2f), new Vector3(-8.55f, 0, -16), storage }
            : new[] { office, new Vector3(-9, 0, -14), new Vector3(-7.5f, 0, -14), new Vector3(-7.5f, 0, -16), storage };
        var cc = actor.CharacterController;
        // 检查课程实际放置的角色，之后，包括折返，都只改按键和朝向。
        if (!cc.isGrounded || LayoutDrills.Flat(cc.bounds.center - points[0]).magnitude > .16f)
        {
            Check($"{id} stands on original floor at {points[0]:F3} (got {cc.bounds.center:F3})", false);
            yield break;
        }

        var tick = new WaitForFixedUpdate();
        var previous = cc.bounds.center;
        int[] outward = new int[2], inbound = new int[2];
        float low = cc.bounds.min.y, high = low, peak = 0;
        int steps = 0, air = 0, longestAir = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            bool back = pass == 1;
            int racks = 0;
            if (index >= 3)
                points = PassageWalk(index, office, storage, chef, back, weave);
            for (int leg = 1; leg < points.Length; leg++)
            {
                int i = back ? points.Length - 1 - leg : leg;
                var target = points[i];
                var start = cc.bounds.center;
                var direction = LayoutDrills.Flat(target - start).normalized;
                if (chef)
                {
                    cc.transform.rotation = Quaternion.LookRotation(direction);
                    chef.CameraPositionTransform.localRotation = Quaternion.Euler(9, 0, 0);
                }
                else
                {
                    rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
                    GameCamera.instance.HardsetPosition();
                }
                yield return Delay(.16f);
                if (leg == 1 || (!back && i == points.Length - 1) || (back && i == 0) || (!back && i == 2))
                {
                    string view = back ? leg == 1 ? "store-in" : "office-out" : leg == 1 ? "office-in" : i == 2 ? "room" : "store-out";
                    // 原生天气会让 HUD 和场景一起瞬间过曝。保留雷电效果，等同一地点恢复常态再量一次。
                    var cam = GameCamera.instance;
                    if (cam.HasThunderLight || cam.ThunderT > 0)
                    {
                        Room.Trace($"{id}-{view} waiting out thunder t={cam.ThunderT:F3} light={cam.HasThunderLight}");
                        float timeout = Time.unscaledTime + Mathf.Max(1, cam.TotalThunderDuration + .25f);
                        while ((cam.HasThunderLight || cam.ThunderT > 0) && Time.unscaledTime < timeout)
                            yield return null;
                        yield return Delay(.18f);
                    }
                    Check($"{id} {view} rendered", AnnexPicture($"{id}-{view}"));
                }
                float length = LayoutDrills.Flat(target - start).magnitude;
                int limit = Mathf.CeilToInt(length / (chef ? .035f : .016f)) + 80;
                float drag = chef ? chef.Drag : rat.Movement.Drag;
                bool arrived = false;
                float best = float.MaxValue;
                int stalled = 0;
                try
                {
                    for (int frame = 0; frame < limit; frame++)
                    {
                        var current = cc.bounds.center;
                        var delta = LayoutDrills.Flat(target - current);
                        var speed = LayoutDrills.Flat(chef ? chef.Velocity : rat.Velocity);
                        low = Mathf.Min(low, cc.bounds.min.y);
                        high = Mathf.Max(high, cc.bounds.min.y);
                        peak = Mathf.Max(peak, Vector3.Distance(current, previous));
                        air = cc.isGrounded ? 0 : air + 1;
                        longestAir = Mathf.Max(longestAir, air);
                        Record(0, NativeDoorways.Office, Vector3.back, current);
                        Record(1, NativeDoorways.Store, Vector3.right, current);
                        if (index == 3 && rat && cc.isGrounded && cc.bounds.max.y < .31f &&
                            Mathf.Abs(current.x + 9) < .15f)
                        {
                            if (Mathf.Abs(current.z + 11.02f) < .1f)
                                racks |= 1;
                            if (Mathf.Abs(current.z + 13.42f) < .1f)
                                racks |= 2;
                        }
                        previous = current;
                        if (!actor.CanControlCharacter() || actor.IsStuck || (rat && (rat.GetCurrentTeleport() || rat.IsHeldByChef)) ||
                            low < -.06f || high > .21f || peak > .17f || air > 9)
                            break;
                        if (delta.magnitude < .085f && speed.magnitude < .012f)
                        {
                            arrived = true;
                            break;
                        }
                        if (delta.magnitude + .003f < best)
                        {
                            best = delta.magnitude;
                            stalled = 0;
                        }
                        else if (++stalled > 42)
                            break;
                        var basis = chef ? cc.transform : GameCamera.instance.transform;
                        var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
                        var heading = move.normalized;
                        DrillInput.Move = move.magnitude < .035f ? Vector2.zero :
                            new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                                Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                        steps++;
                        yield return tick;
                    }
                }
                finally { DrillInput.Move = Vector2.zero; }
                yield return Delay(.20f);
                var end = cc.bounds.center;
                Room.Trace($"{id} leg={leg} return={back} from={start:F3} to={end:F3} target={target:F3} " +
                    $"feet={low:F4}..{high:F4} peakStep={peak:F4} air={longestAir} steps={steps}");
                bool ok = arrived && cc.isGrounded && LayoutDrills.Flat(end - target).magnitude < .15f;
                Check($"{id} {(back ? "return" : "outbound")} leg {leg} without clipping", ok);
                if (!ok)
                {
                    ExplainAnnexStop(id, actor, target);
                    yield break;
                }
            }
            if (index == 3 && rat)
                Check($"{id} return={back} walks under both shelves", racks == 3);
        }
        Room.Trace($"{id} outward={string.Join(",", outward)} inbound={string.Join(",", inbound)} " +
            $"steps={steps} feet={low:F4}..{high:F4} maxStep={peak:F4}");
        Check(id + " walks every opening both ways at floor level", outward[0] == 1 && inbound[0] == 1 &&
            outward[1] == 1 && inbound[1] == 1 && peak < .17f &&
            high - low < .12f && longestAir <= 9 && !actor.IsStuck);

        void Record(int gate, Vector3 center, Vector3 normal, Vector3 current)
        {
            float a = Vector3.Dot(previous - center, normal);
            float b = Vector3.Dot(current - center, normal);
            if ((a < 0) == (b < 0))
                return;
            var cross = Vector3.Lerp(previous, current, a / (a - b));
            float error = LayoutDrills.Flat(cross - center).magnitude;
            Room.Trace($"{id} gate={gate} outbound={b >= 0} crossing={cross:F3} lateral={error:F3} foot={cc.bounds.min.y:F4}");
            if (error < .25f)
                (b >= 0 ? outward : inbound)[gate]++;
        }
    }

    private static bool AnnexPicture(string label)
    {
        var pixels = Snapshot(label, true);
        int lit = 0, dark = 0, pink = 0, count = 0;
        var levels = new bool[16];
        for (int y = 140; y < 760; y += 5)
            for (int x = 220; x < 1380; x += 5)
            {
                var p = pixels[y * 1600 + x];
                int light = (p.r + 2 * p.g + p.b) / 4;
                if (light > 18)
                    lit++;
                if (light < 244)
                    dark++;
                if (p.r > 185 && p.b > 185 && p.g < 42)
                    pink++;
                levels[light / 16] = true;
                count++;
            }
        int contrast = levels.Count(present => present);
        Room.Trace($"{label} lit={lit}/{count} pink={pink} tones={contrast} thunder={GameCamera.instance.ThunderT:F3}");
        return lit > count / 10 && dark > count / 5 && pink < count / 50 && contrast >= 5;
    }

    private static void ExplainAnnexStop(string id, PlayerController actor, Vector3 goal)
    {
        var body = actor.CharacterController.bounds;
        var heading = LayoutDrills.Flat(goal - body.center).normalized;
        var hits = Physics.OverlapBox(body.center + heading * .20f, body.extents + Vector3.one * .06f,
            Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits.Where(h => !h.GetComponentInParent<PlayerController>()).Take(14))
            Room.Trace($"{id} contact={hit.transform.root.name}/{hit.transform.parent?.name}/{hit.name} " +
                $"min={hit.bounds.min:F3} max={hit.bounds.max:F3}");
        Snapshot(id + "-blocked");
    }
}
