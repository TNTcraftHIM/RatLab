using System.Collections;
using System.Linq;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckTubes()
    {
        var found = Object.FindObjectsByType<TeleportTube>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var nests = found.Where(t => t.IsNestTeleporter && t.isActiveAndEnabled && t.IsSpawned)
            .OrderBy(t => t.transform.position.x).ToArray();
        var outer = found.Where(t => !t.IsNestTeleporter).ToArray();
        var exits = nests.Select(t => t.LinkedTeleporter).ToArray();
        bool ready = nests.Length == 2 && outer.Length == 16 && outer.Count(t => t.IsSpawned) == 2 &&
            exits.All(t => t && t.IsSpawned && outer.Contains(t));
        Check("tubes original stock includes two linked exits and fourteen inactive slots", ready);
        if (!ready)
            yield break;
        var slots = outer.Select(t => (t.transform.position, t.transform.rotation, t.MyLocation,
            Target: t.TargetTransform.position, Facing: t.TargetTransform.rotation)).ToArray();
        var original = exits.Select(t => (t.transform.position, t.transform.rotation, t.MyLocation, t.NetworkObjectId,
            North: t.GetComponentInChildren<MapCircle>(true).transform.rotation)).ToArray();
        var priorMove = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Tubes);
            yield return Delay(.25f);
            Check("tubes first lesson preserves both vanilla exits", exits.Select(t => t.transform.position)
                .SequenceEqual(original.Select(p => p.position)));
            for (int turn = 1; turn <= 2; turn++)
            {
                var before = exits.Select(t => (t.transform.position, t.MyLocation)).ToArray();
                TubeLab.Next();
                yield return Delay(.22f);
                bool moved = exits.All(t => before.All(b => Vector3.Distance(t.transform.position, b.position) > .01f)) &&
                    exits.Any(t => before.All(b => t.MyLocation != b.MyLocation));
                Check($"tubes {turn} both slots replaced with at least one new room", moved);
                if (!moved)
                {
                    Room.Trace("Tube lesson " + TubeLab.Lesson);
                    yield break;
                }
                Check($"tubes {turn} distance, location and number of active exits",
                    exits[0].MyLocation != exits[1].MyLocation &&
                    LayoutDrills.Flat(exits[0].transform.position - exits[1].transform.position).magnitude >= 7f &&
                    outer.Count(t => t.IsSpawned && t.isActiveAndEnabled) == 2 &&
                    outer.Where(t => !t.IsSpawned).All(t => !t.gameObject.activeInHierarchy));
                for (int side = 0; side < 2; side++)
                {
                    if (side == 1)
                        TubeLab.Focus();
                    var nest = nests[side];
                    var exit = exits[side];
                    var name = $"tubes {turn}/{side + 1} {exit.MyLocation}";
                    Check(name + " live links, note and map direction", nest.LinkedTeleporter == exit &&
                        exit.LinkedTeleporter == nest && exit.NetworkObjectId == original[side].NetworkObjectId &&
                        nest.MyPostit && nest.MyPostit.Location == exit.MyLocation &&
                        Quaternion.Angle(exit.GetComponentInChildren<MapCircle>(true).transform.rotation,
                            original[side].North) < .1f);
                    Check(name + " exact root and landing transform from one native slot",
                        slots.Count(p => p.MyLocation == exit.MyLocation && Vector3.Distance(p.position, exit.transform.position) < .001f &&
                            Quaternion.Angle(p.rotation, exit.transform.rotation) < .1f &&
                            Vector3.Distance(p.Target, exit.TargetTransform.position) < .001f &&
                            Quaternion.Angle(p.Facing, exit.TargetTransform.rotation) < .1f) == 1);
                    if (turn == 1)
                    {
                        yield return Delay(.12f);
                        Snapshot($"tubes-{side + 1}-nest");
                        yield return WalkThroughTube(nest, name + " leaves nest");
                        yield return WalkThroughTube(exit, name + " returns to nest");
                    }
                }
            }
        }
        finally
        {
            DrillInput.Move = priorMove;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.2f);
        Check("leaving tubes restores both original objects, links, poses, labels and minimap orientation",
            Enumerable.Range(0, 2).All(i => exits[i].NetworkObjectId == original[i].NetworkObjectId &&
                nests[i].LinkedTeleporter == exits[i] && exits[i].LinkedTeleporter == nests[i] &&
                nests[i].MyPostit.Location == original[i].MyLocation && exits[i].MyLocation == original[i].MyLocation &&
                Vector3.Distance(exits[i].transform.position, original[i].position) < .001f &&
                Quaternion.Angle(exits[i].transform.rotation, original[i].rotation) < .1f &&
                Quaternion.Angle(exits[i].GetComponentInChildren<MapCircle>(true).transform.rotation, original[i].North) < .1f));
    }

    // 只转身和按向前，不能调用 UseTeleporter 或直接传到目标。到站后一帧立即停下。
    private static IEnumerator WalkThroughTube(TeleportTube entry, string name)
    {
        var rat = Exercises.Mice[0];
        var body = rat.CharacterController.transform;
        var arrival = entry.LinkedTeleporter.TargetTransform;
        var direction = LayoutDrills.Flat(entry.EndPoint.position - entry.StartPoint.position).normalized;
        var start = body.position;
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
        GameCamera.instance.HardsetPosition();
        var tick = new WaitForFixedUpdate();
        int steps = 0;
        bool arrived = false;
        try
        {
            DrillInput.Move = Vector2.up;
            while (steps++ < 75)
            {
                yield return tick;
                if (Vector3.Distance(body.position, arrival.position) < .12f)
                {
                    arrived = true;
                    break;
                }
            }
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
        }
        Room.Trace($"{name} start={start:F3} end={body.position:F3} target={arrival.position:F3} steps={steps}");
        Check(name, arrived && rat.CanControlCharacter() && Vector3.Distance(start, arrival.position) > 7f &&
            Vector3.Distance(start, entry.StartPoint.position) < .6f);
    }
}
