using System.Collections;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 矮柜绕开厨房南门，不能按普通后场家具的半圈旋转推算盒位。
    private static void DeliveryFixtures(string phase, bool moved, StealInteractable ring)
    {
        var cabinet = GameObject.Find("/kast_laag").transform;
        var box = GameObject.Find("/ring_box").transform;
        var low = moved ? new Vector3(-3.853f, .42f, -13.423f) : new Vector3(-10.947f, .42f, -6.577f);
        var top = moved ? new Vector3(-4.1318f, .879f, -13.5638f) : new Vector3(-10.6682f, .879f, -6.4362f);
        Check($"delivery {phase} cabinet={cabinet.position:F3} box={box.position:F3} ring={ring.transform.position:F3}",
            Near(cabinet.position, low) && Near(box.position, top) && Ring() == ring && ring.IsSpawned &&
            ring.isActiveAndEnabled && ring.HoldableByRat && !ring.HeldBy && !ring.IsCompleted &&
            Vector3.Distance(ring.transform.position, box.position) < .1f);

        var map = GameObject.Find("/Minimap").transform;
        void Sign(string door, Location room, string label, bool south)
        {
            var sign = GameObject.Find(door).GetComponent<DirectionPostit>();
            var text = sign.GetComponentInChildren<TextMeshPro>().text;
            var pin = map.Find(label).GetComponent<TextMeshPro>();
            var name = room.TranslateEnum();
            float z = pin.transform.position.z;
            Check($"delivery {phase} {door} says {text}, map {pin.text} at {pin.transform.position:F2}",
                sign.Location == room && text == "label_to_location".Translate(LocParam.Create("location", name)) &&
                pin.isActiveAndEnabled && string.Equals(pin.text, name, System.StringComparison.OrdinalIgnoreCase) &&
                (south ? z is > -23 and < -13 : z is > -7 and < 3));
        }
        Sign(moved ? "/DirectionPostit (1)" : "/DirectionPostit (2)", Location.BackOffice, "Text (TMP)", moved);
        Sign(moved ? "/DirectionPostit (2)" : "/DirectionPostit (1)", Location.StorageRoom, "Text (TMP) (2)", !moved);
    }

    private static IEnumerator ReorderDelivery(RatController rat, StealInteractable ring)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
        HubFixedBook(DeliveryGoals, 0);
        Check("delivery book sends the rat to the south office and west storage room",
            pages.Length == 4 && ring.LastHeldBy is null && !rat.HeldObject &&
            GameGoal.StealRing.GetGoalLocation() == Location.BackOffice &&
            GameGoal.ChewCables.GetGoalLocation() == Location.StorageRoom &&
            pages[0].GoalText.text.Contains(Location.BackOffice.TranslateEnum()) &&
            pages[1].GoalText.text.Contains(Location.StorageRoom.TranslateEnum()));

        var feet = new Vector3(-3.91f, .8415f, -13.60f);
        ReorderPosition(rat, feet, Vector3.left);
        yield return Delay(.25f);
        foreach (var step in LayoutDrills.Aim(rat, ring, Vector3.left))
            yield return step;
        Check("delivery rat can stand on the cabinet and aim at the native ring",
            LayoutDrills.Standing(rat, feet) && LayoutDrills.Selected(rat, ring));
        yield return ReorderPress(rat, ring, "pick up ring");
        bool held = rat.HeldObject == ring && ring.HeldBy == rat;
        Check("delivery pickup alone gives no credit", held && !ring.IsCompleted && RingScore(0));
        if (!held)
            yield break;

        yield return CarryRingHome(rat, ring, "delivery");
        Check("delivery completes while the controlled rat still holds the ring", rat.IsControlled &&
            rat.HeldObject == ring && ring.HeldBy == rat && ring.IsCompleted && ring.CompletedBy == rat);
        HubFixedBook(DeliveryGoals, 1);
        yield return ReorderPress(rat, ring, "drop ring in nest");
        Check("delivery drop leaves the ring in the nest without another point",
            !rat.HeldObject && !ring.HeldBy && ring.IsCompleted && RingScore(1));
        HubFixedBook(DeliveryGoals, 1);
    }
}
