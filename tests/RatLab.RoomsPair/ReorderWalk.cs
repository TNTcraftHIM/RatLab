using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static void TrackReorderCrossing(Vector3 point)
    {
        bool west = _lane == Lane.West;
        float before = west ? _previous.x + 6 : _previous.z + 13;
        float after = west ? point.x + 6 : point.z + 13;
        if (before >= 0 && after < 0)
        {
            var crossing = Vector3.Lerp(_previous, point, before / (before - after));
            float offset = west ? crossing.z + 3.95f : crossing.x + 1;
            Require(Mathf.Abs(offset) < .18f && _crossings == 0,
                $"controlled crossing at the original {_lane} threshold");
            _crossings++;
        }
        if (_samples % 90 == 0)
            Log($"REORDER_PROGRESS lane={_lane} step={_samples} position={point:F3} axis={_walkInput}");
    }

    private static IEnumerable<Func<bool>> WalkReorder()
    {
        var door = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
            .Single(d => Vector3.Distance(d.transform.position, WestHinge) < .03f);
        Require(door.IsSpawned && door.CanBeInteractedBy(Chef) && !door.IsOpenVar.Value,
            "closed west kitchen door available to the chef");
        foreach (bool chef in new[] { true, false })
        {
            foreach (var lane in new[] { Lane.West, Lane.South })
            {
                bool west = lane == Lane.West;
                var start = west ? new Vector3(-5.05f, 0, -3.95f) : new Vector3(-1, 0, -11.65f);
                var end = west ? new Vector3(-7.70f, 0, -3.95f) : new Vector3(-1, 0, -14.35f);
                string name = chef ? "chef" : "mouse";
                bool local = chef == IsChef;
                var cc = chef ? Chef.CharacterController : Rat.CharacterController;
                if (local)
                {
                    // Only place the controlled actor at each approach. The whole crossing uses movement axes.
                    float height = chef ? cc.height * .5f - cc.center.y + .04f : .125f;
                    Driver.TeleportTo(start + Vector3.up * height, Quaternion.LookRotation(end - start));
                    GameCamera.instance.HardsetPosition();
                    Log($"REORDER_SETUP actor={name} lane={lane} method=TeleportTo at={Position(start)}");
                }
                else if (!chef && !west)
                {
                    // Once the mouse leaves the west exit, clear the chef from the south endpoint.
                    var body = Chef.CharacterController;
                    var wait = new Vector3(-7.70f, body.height * .5f - body.center.y + .04f, -3.95f);
                    yield return Until("mouse clear of west exit", () => FlatDistance(cc.transform.position, start) < .15f, 10);
                    Chef.TeleportTo(wait, Quaternion.identity);
                    Log("REORDER_SETUP actor=chef method=TeleportTo after=South");
                }
                yield return Until($"both see {name} at {lane} approach", () => LocalControl() &&
                    FlatDistance(cc.transform.position, start) < .15f && (!local || cc.isGrounded), 10);
                yield return Gate($"entry-{name}-{lane}");
                if (chef && west)
                {
                    if (local)
                        foreach (var step in UseSelected("west-door", door, () => new Vector3(-5.98f, 1.86f, -3.95f)))
                            yield return step;
                    yield return Until("west door opens fully", () => door.IsFullyOpen, 8);
                    yield return Delay(.55f);
                    Log($"REORDER_DOOR id={door.NetworkObjectId} full=True angle={door.OpenAmountVar.Value}");
                }
                if (local)
                {
                    yield return DrivePassage(lane, 14, start, end);
                    Require(_arrived && _crossings == 1 && _samples > 15 && _distance > 2.4f &&
                        _peak < .16f && _high - _low < .12f && _walkInput == Vector2.zero,
                        $"continuous {name} motion through the {lane} doorway");
                    Log($"REORDER_WALK actor={name} lane={lane} input=axis steps={_samples} " +
                        $"distance={Mm(_distance)} peak={Mm(_peak)} span={Mm(_high - _low)} crossings={_crossings}");
                }
                yield return Until($"both see {name} inside {lane}", () => LocalControl() &&
                    FlatDistance(cc.transform.position, end) < .16f, 20);
                Log($"REORDER_EXIT actor={name} lane={lane} owner={local} at={Position(cc.transform.position)}");
                yield return Gate($"exit-{name}-{lane}");
            }
        }
    }
}
