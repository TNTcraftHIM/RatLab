using System.Collections;
using System.Linq;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// 独立验收。保留 Quayside 的 CheckDrawing，双旗标时才从 RoomChecks 调这个方法。
internal static partial class RoomChecks
{
    private static IEnumerator CheckTwinLocks()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.HasArg("-ratlab-branch-check") ||
            !Room.Silent || !Round.Active || RoomsGeometry.Root)
        {
            Check("Twin Locks needs an isolated verification round and both drawing and branch checks", false);
            yield break;
        }
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var cage = GameManager.instance.RatCage;
        var home = cage.transform.position;
        var oldMove = DrillInput.Move;
        bool oldMap = BranchLab.ShowMap;
        try
        {
            DrillInput.Move = Vector2.zero;
            BranchLab.ShowMap = true;
            Room.Select(Course.Branch);
            yield return Delay(.45f);
            var generated = BranchLab.Plan;
            bool loaded = BranchLab.LoadDrawing();
            Check("Twin Locks loaded by the actual practice importer", loaded);
            if (!loaded)
            {
                Check("failed import preserves the previous map", generated != null &&
                    ReferenceEquals(generated, BranchLab.Plan));
                yield break;
            }
            yield return Delay(.65f);
            var plan = BranchLab.Plan;
            bool expected = plan != null && plan.LayoutName == "Practice" && plan.Bell == 4 && plan.Valve == 22 &&
                string.Concat(plan.Rooms.Select(i => (char)('A' + i))) == "AABCCCABBDDEFGGGDEFFHHHE" &&
                plan.Edges.Count(e => e.Kind == RoomKind.Door) == 13 &&
                plan.Edges.Where(e => e.Kind == RoomKind.Hole).Select(e => (e.A, e.B))
                    .SequenceEqual(new[] { (4, 10), (8, 14), (16, 22) }) &&
                RoomStations.Bell && RoomStations.Sink && RoomStations.Tap && RoomsGeometry.Root;
            Check("Twin Locks loaded the authored grid and live stations", expected);
            if (!expected)
                yield break;
            CheckBranchGeometry(plan, RoomsGeometry.Root, rat.CharacterController, chef.CharacterController);
            Check("Twin Locks spawn renders", BranchPicture(RoomsGeometry.Root, "twin-locks-spawn"));
            yield return BranchBook(plan, GameCanvas.instance.GetScreen<GameScreen>());
            for (int trial = 0; trial < 2; ++trial)
            {
                if (trial == 1)
                {
                    Room.Select(Course.Branch);
                    yield return Delay(.65f);
                    Check("R keeps the imported layout and resets the stations", ReferenceEquals(plan, BranchLab.Plan) &&
                        RoomStations.Bell.RingTimesVar.Value == 0 && !RoomStations.Sink.IsOpenVar.Value);
                }
                // 第一轮走 A2–E2–E1，按铃后原路离开并连穿两闸。第二轮从鼠窝穿 C2–C3 到水槽。
                int before = _failed;
                if (trial == 0)
                {
                    yield return BranchRoute(plan, true);
                    if (_failed == before)
                        yield return UseBranchStation(true, true);
                }
                else
                    Check("second path starts from the nest", LayoutDrills.Standing(rat,
                        BranchCell(RoomPlan.Nest), .22f));
                var path = trial == 0 ? new[] { 4, 10, 16, 22 } : new[] { 7, 8, 14, 15, 21, 22 };
                foreach (int cell in path)
                {
                    if (_failed != before)
                        break;
                    yield return BranchMove(BranchCell(cell), false, "Twin Locks " + (char)('A' + cell % 6) + (1 + cell / 6));
                }
                if (_failed != before)
                    continue;
                var station = BranchCell(plan.Valve);
                yield return BranchMove(station + Vector3.left * 1.28f, false, "Twin Locks stool approach");
                if (_failed == before)
                    yield return BranchMove(station + new Vector3(-1.28f, .667f, -1.12f), true, "Twin Locks stool");
                if (_failed == before)
                    yield return BranchMove(station + new Vector3(-.49f, 1.3984f, -1.18f), true, "Twin Locks counter");
                if (_failed == before)
                    yield return BranchMove(station + new Vector3(.02f, 1.3994f, -1.44f), false, "Twin Locks tap");
                if (_failed == before)
                    yield return UseBranchStation(false, true);
            }
            BranchLab.SwitchSide();
            yield return Delay(.5f);
            Check("Twin Locks chef controls at F3", chef.CanControlCharacter() && BranchMapAt(chef, RoomPlan.Cage));
            if (chef.CanControlCharacter())
            {
                yield return BranchDelivery(plan, chef, cage);
                if (chef.HeldRat)
                {
                    var held = chef.HeldRat;
                    held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(chef));
                    yield return Delay(.25f);
                }
                yield return BranchChefPass(plan, RoomKind.Door);
                yield return BranchChefPass(plan, RoomKind.Hole);
                BranchLab.SwitchSide();
                yield return Delay(.2f);
            }
            BranchLab.Next();
            yield return Delay(.6f);
            Check("G restores generator after Twin Locks", BranchLab.Plan != null && BranchLab.Plan != plan &&
                BranchLab.Plan.LayoutName == string.Empty && Exercises.Trapped == 0);
        }
        finally
        {
            LayoutInput.Jump = LayoutInput.Book = false;
            BranchAlerts.Use = null;
            BranchLab.ShowMap = oldMap;
            DrillInput.Move = oldMove;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.5f);
        Check("Twin Locks cleanup removes the scene and restores the cage", !RoomsGeometry.Root &&
            !RoomStations.Bell && !RoomStations.Tap && !RoomStations.Sink && Near(cage.transform.position, home));
    }
}
