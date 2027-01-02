using System.Collections;
using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class ChefDrills
{
    // 策反后仍是厨师在抱鼠。原版放手、控制权交接都完成后，才允许来回切换。
    internal static bool CanSwitchMole => Room.MoleLesson && Room.Ready && Exercises.Mole &&
        Exercises.Mole.IsSpawned && Shepherd.Recruit == Exercises.Mole && !Exercises.MoleDown &&
        !Exercises.Mole.IsHeldByChef;

    internal static bool CanFeedMole => CanSwitchMole && Exercises.Mole.IsControlled && !Exercises.Mole.HeldObject &&
        !Exercises.Mole.IsStunnedOrDead() && !Exercises.Mole.EnteredObject;

    // 测试房不代抓。先由原版抱住鼠，再由牧羊人的正式规则裁决能否策反。
    internal static (string Goal, string Hint) ShepherdLesson(string use, string sprint)
    {
        var chef = Exercises.Chef;
        var copy = PracticeHud.Copy;
        if (Shepherd.CanRecruitHeld(chef))
            return (copy.Prompt("mole.recruit", sprint), copy[Exercises.MoleDown ? "mole.inherit" : "mole.play"]);
        if (Shepherd.CanJump(chef))
            return (PracticeHud.JumpGoal(chef, sprint), TestCatalog.Copy["shepherd.chef"]);
        if (chef.IsHoldingItem)
            return (copy.Prompt("chef.drop", use), PracticeHud.ShepherdHeldHint(chef));
        if (!Exercises.Mole || Exercises.MoleDown)
            return (TestCatalog.Copy.Prompt("shepherd.grab", use), copy["mole.awake"]);
        return (copy.Prompt("mole.follow", sprint), TestCatalog.Copy["shepherd.chef"]);
    }
}

internal static partial class RoomChecks
{
    internal static IEnumerator TestUseTap() => HubKey(Key.E);
}

internal static partial class TestRoomChecks
{
    // 从菜单进入后用实际技能键检查正式规则。切换流派时先检查上次的效果已清理。
    private static IEnumerable<object> CheckChefStyle(string id)
    {
        var chef = Exercises.Chef;
        var style = id switch
        {
            "listen" => ChefStyle.Listen,
            "warden" => ChefStyle.Scarecrow,
            "cloak-chef" => ChefStyle.Cloak,
            "hunter" => ChefStyle.Hunter,
            "gambler" => ChefStyle.Gambler,
            _ => throw new System.ArgumentOutOfRangeException(nameof(id))
        };
        var before = Jobs.State(chef);
        Require(chef.IsControlled && chef.CanControlCharacter() && !chef.IsHoldingItem && before.Style == style &&
            before.Wait == 0 && before.HuntUntil == 0 && before.Cue == Cue.None && !Cloak.Active &&
            !FieldEffects.DecoyFor(chef.NetworkObjectId) && Gamble.Idle && !BowlStage.Root && !AimFx.GambleLit(chef),
            $"{id} starts ready without the previous chef's effects");
        if (style == ChefStyle.Gambler)
            foreach (var wait in CheckEmptyGambleRing(chef))
                yield return wait;
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        var frame = Jobs.State(chef);
        if (style == ChefStyle.Gambler)
        {
            Require(AimFx.GambleLit(chef) && frame.Wait == 0 && Gamble.Idle && !BowlRound.Active && !BowlStage.Root &&
                !Exercises.CanStageGamble && !Room.TryChefSkill(),
                "release places one ring and blocks restaging or a second cast until the draw");
            bool warned = false;
            foreach (var pin in GameCanvas.instance.GetScreen<GameScreen>().AlertMessageElements)
                warned |= pin && pin.Id?.StartsWith(NativeHud.Ring, System.StringComparison.Ordinal) == true;
            Require(!warned, "the chef sees the floor ring without the rat's warning marker");
            double deadline = Time.realtimeSinceStartup + Gambler.RingSeconds + GambleRules.PrepareSeconds;
            while ((BowlRound.Phase is BowlPhase.None or BowlPhase.Preparing) && Time.realtimeSinceStartup < deadline)
                yield return null;
            var mouse = BowlRound.Rat;
            frame = Jobs.State(chef);
            double until = BowlRound.Until;
            Require(!AimFx.GambleLit(chef) && BowlRound.Phase == BowlPhase.Choosing && BowlStage.Root &&
                mouse && mouse.EnteredObject && mouse.EnteredObject == BowlProps.At(BowlRound.Answer) &&
                Gamble.CanLift(chef, BowlProps.Item(BowlRound.Answer)) && frame.Wait > Gambler.CooldownSeconds / 6f &&
                frame.Cooldown == Gambler.CooldownSeconds && until > chef.NetworkManager.ServerTime.Time,
                "the ring selects a rat, opens the bowl choice and starts cooldown on entry");
            while (BowlRound.Active && Time.realtimeSinceStartup < deadline + Gambler.Seconds)
                yield return null;
            Require(BowlRound.Result == BowlResult.Timeout && chef.NetworkManager.ServerTime.Time >= until &&
                Gamble.Idle && !mouse.EnteredObject && !AimFx.GambleLit(chef) &&
                chef.IsControlled && !chef.HeldRat && !BowlStage.Root, "an unanswered wager times out and returns both players");
            yield break;
        }
        Require(style switch
        {
            ChefStyle.Listen => frame.Cue is Cue.Windup or Cue.Listening or Cue.Heard && frame.Wait > 0,
            ChefStyle.Scarecrow => FieldEffects.DecoyFor(chef.NetworkObjectId) && frame.Wait > 0,
            ChefStyle.Cloak => Cloak.IsActive(chef) && frame.Cloak is CloakPhase.Entering or CloakPhase.Hidden,
            ChefStyle.Hunter => frame.HuntUntil > chef.NetworkManager.ServerTime.Time && frame.Wait > 0,
            _ => false
        }, $"Shift activates the selected {id} skill");
    }

    private static IEnumerable<object> CheckEmptyGambleRing(ChefController chef)
    {
        // 只有正前方的陪练在初始圈内。放圈后让它移到其余陪练旁，收圈时应无人入场。
        var rat = Exercises.Mice[0];
        double Now() => chef.NetworkManager.ServerTime.Time;
        double earliest = Now() + Gambler.RingSeconds;
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        Require(AimFx.GambleThreatens(rat) && Jobs.State(chef).Wait == 0, "the near rat starts inside the live ring");
        rat.TeleportTo(Exercises.Mice[1].CharacterController.transform.position + Vector3.back * .42f, Quaternion.identity);
        Physics.SyncTransforms();
        Require(!AimFx.GambleThreatens(rat), "a rat outside the ring is no longer eligible for the warning");
        double limit = Time.realtimeSinceStartup + Gambler.RingSeconds + 1;
        while (Jobs.State(chef).Wait == 0 && Time.realtimeSinceStartup < limit)
            yield return null;
        float missCooldown = Gambler.CooldownSeconds / 6f;
        var frame = Jobs.State(chef);
        double closed = Now(), ready = closed + frame.Wait;
        Require(!AimFx.GambleLit(chef) && Gamble.Idle && !BowlRound.Active && !BowlStage.Root &&
            !GameObject.Find("RatLab · Away") && frame.Cooldown == Gambler.CooldownSeconds &&
            ready >= earliest + missCooldown - .01 && ready <= closed + missCooldown + .01 && !Room.TryChefSkill(),
            "an empty ring starts one sixth of the wager cooldown at closure, without an away sign");
        Exercises.StageGamble();
        Require(Jobs.State(chef).Wait > 0 && System.Math.Abs(Now() + Jobs.State(chef).Wait - ready) < .01,
            "resetting targets keeps the miss cooldown");
        yield return new WaitForSeconds(missCooldown + .1f);
        Require(Now() >= ready && Jobs.State(chef).Wait == 0, "the Gambler can try again after the miss cooldown");
    }

    private static IEnumerable<object> CheckShepherd(bool retry)
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        Require(Room.MoleLesson && chef.IsControlled && !chef.IsHoldingItem && !chef.HeldRat &&
            !Shepherd.Recruited && !Exercises.Mole && Jobs.State(chef).Style == ChefStyle.Shepherd,
            "the Shepherd starts empty-handed with no previous Mole");
        if (retry)
            yield break;

        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        Require(!Shepherd.Recruited && !chef.HeldRat && Jobs.State(chef).Wait == 0,
            "Shift without a caught rat cannot recruit or spend a cooldown");

        // 等开场视角稳定，再只转准星。抓鼠和放手都用游戏的 E 键，保留原版半秒放手限制。
        yield return new WaitForSeconds(.4f);
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        Exercises.AimAtPrint(rat.CharacterController.bounds.center);
        float until = Time.unscaledTime + 1.5f;
        while (!chef.PossibleInteractables.Contains(grip) && Time.unscaledTime < until)
            yield return null;
        Require(grip && grip.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(grip),
            "the aimed free rat is a native pickup candidate");
        yield return RoomChecks.TestUseTap();
        Require(chef.HeldRat == rat && rat.IsHeldByChef && !Shepherd.Recruited,
            "Use catches the selected rat without recruiting it");
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        Require(Shepherd.Recruit == rat && chef.HeldRat == rat && chef.IsControlled && !rat.IsControlled &&
            rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef && Jobs.State(rat).Job == Job.Mole,
            "Shift recruits that rat without breaking the grip or taking control");
        until = Time.unscaledTime + 1.5f;
        while (!grip.CanBeInteractedBy(chef) && Time.unscaledTime < until)
            yield return null;
        Require(grip.CanBeInteractedBy(chef), "the native grip permits release");
        yield return RoomChecks.TestUseTap();
        Require(!chef.HeldRat && !rat.IsHeldByChef && rat.IsControlled && !chef.IsControlled &&
            Exercises.Mole == rat && Shepherd.Recruit == rat && GameManager.instance.GetControlledPlayerController() == rat,
            "Use releases the same Mole before switching to its view");
        yield return new WaitForSeconds(.5f);
        foreach (var wait in PressRatSkill())
            yield return wait;
        yield return new WaitForSeconds(.25f);
        Require(chef.IsControlled && !rat.IsControlled && Session.LastReport.Count == 2 && Shepherd.CanJump(chef) &&
            rat.HungerAmountVar.Value == .5f && Jobs.State(rat) is { Wait: > 0, Cooldown: 45 } &&
            ChefDrills.ShepherdLesson(PracticeHud.UseKey, PracticeHud.SprintKey).Goal ==
                PracticeHud.Copy.Prompt("mole.jump", PracticeHud.SprintKey),
            "one report marks both visible rats, spends half the Mole's fullness and offers the chef a jump");
        var start = chef.CharacterController.transform.position;
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        Require(Vector3.Distance(start, chef.CharacterController.transform.position) > .45f &&
            rat.HungerAmountVar.Value == .5f && !Shepherd.CanJump(chef),
            "Sprint teleports the chef once without charging the Mole again");
    }
}
