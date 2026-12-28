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
        var old = DrillInput.Move;
        GameObject previous = null;
        try
        {
            DrillInput.Move = Vector2.zero;
            for (int index = 0; index < NativeRemix.Layouts * 2; index++)
            {
                int layout = index % NativeRemix.Layouts, spot = index / NativeRemix.Layouts;
                string label = $"remix {layout}/{spot}";
                if (index == 0)
                    RemixLab.Select(0, 0);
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
                if (spot == 0)
                {
                    CheckRemixStructure(label, root);
                    // 连续行走先测。完成后再逐门使用巡览，不把巡览传送计入行程。
                    yield return CheckRemixRoute();
                    for (int i = 1; i <= NativeRemix.DoorCount; i++)
                    {
                        int gate = i % NativeRemix.DoorCount;
                        RemixLab.Focus();
                        yield return Delay(.40f);
                        var feet = NativeRemix.Door(gate) - NativeRemix.Direction(gate) * 1.35f;
                        Check($"{label} gate {gate} tour on solid floor with lit furnishings",
                            RemixLab.Gate == gate && LayoutDrills.Standing(rat, feet) &&
                            AnnexPicture($"remix-{layout}-door-{gate}"));
                    }
                }
                bool office = spot == 0;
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
        }
        finally
        {
            LayoutInput.Jump = AnnexInput.Release = false;
            DrillInput.Move = old;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.50f);
        Check("remix exits without cloned rooms or a moved bell", !previous && !NativeRemix.Root &&
            !GameObject.Find("RatLab · Remix") && bell && bell.IsSpawned && bell.NetworkObjectId == owner &&
            Near(home.position, bell.transform.position) && Quaternion.Angle(home.rotation, bell.transform.rotation) < .1f &&
            Near(alert, bell.AlertTransform.position) && bell.RingTimesVar.Value == rings && bell.CompletedBy == player &&
            bell.LastRingTimeVar.Value == last && Round.Active && rat.CanControlCharacter() && !Exercises.Chef.IsControlled);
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
