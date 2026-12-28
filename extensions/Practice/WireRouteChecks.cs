using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 前两跳共用携药路线的原生移动输入，但这里鼠是空手的。最后一跳由 ApproachWall 从当前落点继续。
    private static IEnumerator CheckWireClimb(int site)
    {
        bool bar = site == Seating.BarBox;
        var rat = Exercises.Mice[0];
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        if ((!bar && site != Seating.DiningBox) || !box || !rat.CanControlCharacter() || rat.HeldObject ||
            !Room.HasArg("-ratlab-verify") || !Room.Silent || !Near(box.transform.position, Restaurant.Place(site)))
        {
            Check($"wire {site} needs the moved box and a free local rat", false);
            yield break;
        }
        // 餐厅的圆凳底面低于满跳高度，贴凳起跳会先撞底。退到空地加速起跳，越过凳沿再落座。
        var floor = bar ? new Vector3(4.16f, 0, -9.02f) : new Vector3(-3, 0, 4.82f);
        var lower = bar ? new Vector3(4.16f, .42066f, -10.04f) : new Vector3(-3, 1.0764f, 6.03f);
        var upper = bar ? new Vector3(3.02f, 1.394f, -9.95f) : new Vector3(-3.65f, 1.5407f, 7.60f);
        if (!LayoutDrills.Supported(rat, floor, box.transform) || !LayoutDrills.Supported(rat, lower, box.transform) ||
            !LayoutDrills.Supported(rat, upper, box.transform))
        {
            Check($"wire {site} support at all three starts", false);
            yield break;
        }
        int before = _failed;
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Exercises.LabelWall(6, site);
            CoffeeStart(rat, floor, LayoutDrills.Flat(lower - floor).normalized);
            yield return Delay(.24f);
            Check($"wire {site} starts on original floor", LayoutDrills.Standing(rat, floor, .06f));
            if (_failed != before)
                yield break;
            Snapshot($"wire-floor-{site}");
            yield return CoffeeLeg(bar ? "wire bar crate" : "wire dining stool", rat, null, lower, .16f, sprint: !bar);
            if (_failed != before)
                yield break;
            var eye = rat.FirstPersonCameraPosition;
            eye.rotation = Quaternion.LookRotation(LayoutDrills.Flat(upper - lower));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.12f);
            yield return CoffeeLeg(bar ? "wire bar cabinet" : "wire dining high table", rat, null, upper, .16f, sprint: bar);
            Check($"wire {site} ready to jump to the shelf without repositioning",
                !rat.IsSprinting && LayoutDrills.Standing(rat, upper, .065f));
        }
        finally
        {
            LayoutInput.Jump = false;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = false;
            DrillInput.Move = move;
        }
    }
}
