using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool Capture => _scenario is "capture-d" or "capture-e" or "capture-f" or "capture-open" or "capture-drop";
    private static int CatchScore(bool chef)
    {
        for (int i = 0; i < Game.ScoreDatas.Count; i++)
        {
            var row = Game.ScoreDatas[i];
            if (row.IsChefData == chef && row.ClientId == (chef ? Chef.OwnerClientId : Rat.OwnerClientId))
                return chef ? row.GetValue(ScoreDataField_Chef.RatsCaught) : row.GetValue(ScoreDataField_Rat.TimesTrapped);
        }
        return -1;
    }

    private static bool Free => !Chef.HeldRat && !Rat.IsHeldByChef && !Rat.IsInCage() && !Rat.IsStunnedOrDead();
    private static bool NoGoal => Points() == 0 && Game.RestaurantRatingVar.Value == 2 &&
        _alarm.CompletionsVar.Value == 0 && _bell.RingTimesVar.Value == 0;

    private static void VerifyRestoredRestaurant()
    {
        Require(!Active && ActualRoom == 0 && Rooms("RoomsPlugin", "_sync") == null &&
            Rooms("BranchRound", "Remix") == null && Rooms("NativeRemix", "Root") == null &&
            !GameObject.Find("RatLab · Remix") && !GameObject.Find("RatLab · Remix spawns") &&
            Object.FindObjectsByType<NewAlarmInteractable>(FindObjectsSortMode.None).Single().transform.position.x < 40 &&
            Free && CatchScore(true) == 0 && CatchScore(false) == 0 && Points() == 0 &&
            !Game.RatCage.CageDoorInteractable.IsOpenVar.Value && Game.CurrentGameResult.Value == GameResult.None &&
            Game.GoalCountVar.Value == 4 && Game.RestaurantRatingVar.Value == 4 && Game.ChosenGoals.Count == 5,
            "vanilla round with original bodies, door, alarm and clean scores");
        Log("RESTORED caught=0 trapped=0 held=False door=False stars=4 cards=5");
    }

    private static IEnumerable<Func<bool>> OpenEmptyDoor()
    {
        var door = Game.RatCage.CageDoorInteractable;
        foreach (var wait in Walk("lock", false, Kitchen(3, 19), Kitchen(6.14f, 19), Kitchen(6.14f, 21)))
            yield return wait;
        Require(Free && !door.IsOpenVar.Value && door.CanBeInteractedBy(Rat), "mouse outside closed empty cage");
        yield return Gate("empty-door");
        if (!IsChef)
            foreach (var wait in UseSelected("open", door, () => door.GetComponent<Collider>().bounds.center))
                yield return wait;
        yield return Until("empty cage opened through native timer", () => door.IsOpenVar.Value, 18);
        Log("DOOR open=True empty=True");
        yield return Gate("door-open");
        yield return Until("native five second cage closure", () => !door.IsOpenVar.Value, 14);
        Require(Free && CatchScore(true) == 0 && CatchScore(false) == 0 && NoGoal, "empty door leaves scores unchanged");
        Log("DOOR open=False empty=True");
    }

    private static IEnumerable<Func<bool>> Seize(string id)
    {
        var grip = Rat.GetComponentInChildren<RatPickupInteractable>();
        Require(Free && grip && NoGoal && CatchScore(true) == 0 && CatchScore(false) == 0 &&
            !Chef.HeldObject && !Rat.HeldObject && !Chef.IsBotVar.Value &&
            Driver.IsOwner && Driver.IsControlled && Driver.CanControlCharacter(), "native pickup available " + id);
        yield return Gate("free-" + id);
        if (IsChef)
        {
            var hit = grip.GetComponentsInChildren<SphereCollider>().Single(c => c.name == "GrabSize");
            foreach (var wait in UseSelected(id, grip, () => hit.bounds.center))
                yield return wait;
        }
        yield return Until("both references and can drop " + id, () => Gripped && grip.CanDropVar.Value &&
            Vector3.Distance(Rat.CharacterController.transform.position, Chef.RatHoldTransform.position) < .65f, 12);
        Log($"GRIP id={id} chef={Chef.NetworkObjectId} mouse={Rat.NetworkObjectId} drop=True");
        yield return Gate("held-" + id);
    }

    private static IEnumerable<Func<bool>> ReleaseAndCatch()
    {
        foreach (var wait in Walk("release", true, Kitchen(13, 12.1f), Kitchen(13, 13)))
            yield return wait;
        if (IsChef)
            foreach (var wait in UseSelected("release", Rat.GetComponentInChildren<RatPickupInteractable>(),
                () => Eye.position + Vector3.back))
                yield return wait;
        yield return Until("native free drop", () => Free && (IsChef || (Rat.CanControlCharacter() &&
            Rat.CharacterController.isGrounded)) && Rat.CharacterController.transform.position.y < 1.32f, 12);
        Require(NoGoal && CatchScore(true) == 0 && CatchScore(false) == 0, "drop is not a capture");
        Log("DROP free=True caught=0 trapped=0");
        yield return Gate("free-drop");
        foreach (var wait in Walk("escape", false, Kitchen(14.4f, 12.1f), Kitchen(15.45f, 12.1f)))
            yield return wait;
        foreach (var wait in Walk("pursuit", true, Kitchen(13, 12.1f), Kitchen(14.48f, 12.1f)))
            yield return wait;
        foreach (var wait in Seize("again"))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> CaptureRound()
    {
        bool shelf = Layout == 3;
        var cage = Game.RatCage;
        var entry = cage.CageDoorInteractable;
        var face = Flat(entry.GetComponent<Collider>().bounds.center - CagePoint).normalized;
        Require(Active && NoGoal && Free && Driver.CanControlCharacter() && !entry.IsOpenVar.Value &&
            Vector3.Dot(face, Vector3.right) > .99f &&
            !Chef.IsBotVar.Value && Chef.IsOwner == IsChef && Rat.IsOwner != IsChef,
            "one controlled chef and one free human mouse");
        if (shelf)
        {
            bool open = _scenario == "capture-open";
            if (open)
                foreach (var wait in OpenEmptyDoor())
                    yield return wait;
            foreach (var wait in Walk("mouse", false, open ? Kitchen(6.14f, 19) : Kitchen(3, 19),
                Kitchen(10.55f, 19), Kitchen(10.55f, 23.7f)))
                yield return wait;
            foreach (var wait in Walk("chef", true, Kitchen(11, 19), Kitchen(10.55f, 19), Kitchen(10.55f, 22.73f)))
                yield return wait;
        }
        else
        {
            foreach (var wait in WalkMiddle())
                yield return wait;
            foreach (var wait in Walk("mouse", false, Kitchen(13, 12.1f), Kitchen(15.45f, 12.1f)))
                yield return wait;
            foreach (var wait in Walk("chef", true, Kitchen(13, 12.1f), Kitchen(14.48f, 12.1f)))
                yield return wait;
        }
        var near = shelf ? _expectedBell : AlarmRoot;
        var mouse = Rat.CharacterController.transform.position;
        float distance = FlatDistance(mouse, near);
        float gap = FlatDistance(mouse, Chef.CharacterController.transform.position);
        Require(distance < (shelf ? 1.4f : .47f) && gap is > .70f and < 1.22f, "intercept at the selected fixture");
        Log($"INTERCEPT site={(shelf ? "shelf" : "alarm")} mouseMm={Mm(distance)} gap={Mm(gap)}");
        foreach (var wait in Seize("grab"))
            yield return wait;
        if (_scenario == "capture-drop")
            foreach (var wait in ReleaseAndCatch())
                yield return wait;
        foreach (var wait in Walk("delivery", true, Delivery()))
            yield return wait;
        Require(Gripped && !entry.IsOpenVar.Value && NoGoal && cage.CanBeInteractedBy(Chef) &&
            FlatDistance(Chef.CharacterController.transform.position, CagePoint + face * 1.62f) < .20f,
            "carried to the closed cage");
        yield return Gate("at-cage");
        if (IsChef)
            foreach (var wait in UseSelected("cage", cage, () => CagePoint + face * .43f + Vector3.up * .53f))
                yield return wait;
        yield return Until("native cage placement and scores", () => !Chef.HeldRat && !Rat.IsHeldByChef &&
            Rat.IsInCage() && !entry.IsOpenVar.Value && CatchScore(true) == 1 && CatchScore(false) == 1, 12);
        Require(NoGoal && FlatDistance(Rat.CharacterController.transform.position, CagePoint) < .80f,
            "one real caging with no task credit");
        Log($"CAGED id={cage.NetworkObjectId} caught=1 trapped=1 held=False open=False goals=0 stars=2");
        yield return Until("capture victory", () => Game.CurrentGameResult.Value == GameResult.RatsCaught &&
            Game.CurrentGameState.Value == GameState.ScoreScreen && !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        Require(Active && NoGoal && CatchScore(true) == 1 && CatchScore(false) == 1 &&
            SharedGameSettings.Current.UnlockedHats.Count == 0, "chef victory without task credit or rewards");
        Log("END result=RatsCaught caught=1 trapped=1 points=0 stars=2");
    }
}
