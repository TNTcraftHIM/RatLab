using System.Collections.Generic;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static GameObject _previousTour;

    // 只读菜单已经建好的餐厅。两侧都打射线，避免把单面网格的背面当作通口。
    private static IEnumerable<object> CheckAnnex(string id, bool retry)
    {
        int room = id switch
        {
            "annex-stock" => 1,
            "annex-office" => 2,
            "sorting" => 3,
            "storage-turn" => 4,
            "office-turn" => 5,
            "pantry" => 6,
            _ => 0
        };
        int screen = id switch { "screen-west" => 2, "screen-east" => 3, _ => 0 };
        var annex = GameObject.Find("RatLab · Annex");
        var divider = GameObject.Find("RatLab · Dining screen");
        var hatch = GameObject.Find("RatLab · Pantry hatch");
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var map = GameObject.Find("/Minimap").GetComponentsInChildren<Transform>(true);
        Require(!_previousTour && Room.Current == Course.Annex && AnnexTour.Current == AnnexTour.Entry(room, screen) &&
            AnnexTour.Current.Matches() && !NativeReorder.Active && NativeAnnex.Room == room &&
            (bool)annex == (room != 0) && (bool)divider == (screen != 0) && (bool)hatch == (room == 6) &&
            (bool)GameObject.Find("RatLab · Native doorways") == (room != 0) &&
            map.Count(t => t.name == "RatLab · Floor plan" && t.gameObject.activeInHierarchy) == 1,
            $"{id} rebuilt one restaurant overlay, retry={retry}");
        _previousTour = annex ? annex : divider;
        Require(!RoomStations.Bell && bell && bell.IsSpawned && bell.RingTimesVar.Value == 0 &&
            Vector3.Distance(bell.transform.position, new Vector3(-1.429f, 1.299f, 2.898f)) < .02f &&
            Vector3.Distance(GameObject.Find("/BigTable").transform.position, new Vector3(13.264f, .629f, -5.970f)) < .025f &&
            Vector3.Distance(GameObject.Find("/ReadyTable (6)").transform.position, new Vector3(7.805f, 1.13f, 7.4f)) < .025f,
            $"{id} keeps the original kitchen bell, banquet and window table");

        static bool Solid(Vector3 point, Vector3 axis) =>
            Physics.RaycastAll(point - axis * .42f, axis, .84f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(h => !h.collider.GetComponentInParent<PlayerController>());
        foreach (int sign in new[] { -1, 1 })
        {
            if (room != 0)
            {
                Require(NativeAnnex.Spot == -1 &&
                    !Solid(NativeDoorways.Office + Vector3.up * 1.25f, Vector3.forward * sign) &&
                    !Solid(NativeDoorways.Store + Vector3.up * 1.25f, Vector3.right * sign),
                    $"{id} has two open doorways side={sign}");
                if (room == 6)
                    Require(!Solid(new(-6, .14f, -9.60f), Vector3.right * sign) &&
                        Solid(new(-6, 1.25f, -9.60f), Vector3.right * sign), $"pantry mouse opening side={sign}");
            }
            else
            {
                float gap = screen == 3 ? 9.80f : 7.70f;
                float wall = screen == 3 ? 7.70f : 9.80f;
                Require(!Solid(new(gap, .14f, 2.39f), Vector3.forward * sign) &&
                    Solid(new(wall, .14f, 2.39f), Vector3.forward * sign) &&
                    Solid(new(gap, 1.25f, 2.39f), Vector3.forward * sign), $"{id} hole only at x={gap:F2} side={sign}");
            }
        }
        var rat = Exercises.Mice[0];
        var before = rat.CharacterController.transform.position;
        Room.Assist(Key.T);
        yield return null;
        Require(rat.IsControlled && LayoutDrills.Flat(rat.CharacterController.transform.position - before).magnitude > .85f,
            $"{id} second approach on T");
        Room.Assist(Key.V);
        yield return null;
        Require(Exercises.Chef.IsControlled && AnnexTour.Current.Matches(), $"{id} chef can roam");
        Room.Assist(Key.V);
        yield return null;
        Require(rat.IsControlled && AnnexTour.Current.Matches(), $"{id} mouse can roam");
    }
}
