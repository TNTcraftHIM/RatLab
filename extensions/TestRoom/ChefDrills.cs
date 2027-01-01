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
            return Exercises.Mole && !Exercises.MoleDown
                ? (copy.Prompt("mole.replace", sprint), copy["mole.inherit"])
                : (copy.Prompt("mole.recruit", sprint), copy["mole.play"]);
        if (Shepherd.CanJump(chef))
            return (chef.GetCurrentInteractable() ? NativeHud.Text["blocked.busy"] : copy.Prompt("mole.jump", sprint),
                TestCatalog.Copy["shepherd.chef"]);
        if (chef.IsHoldingItem)
            return (copy.Prompt("chef.drop", use), copy[chef.HeldRat && chef.HeldRat == Shepherd.Recruit ? "mole.play" : "mole.awake"]);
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
    // 从菜单进入后只按一次技能键，检查正式规则产生的结果。切换流派时先检查上次的效果已清理。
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
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        var frame = Jobs.State(chef);
        if (style == ChefStyle.Gambler)
        {
            Require(AimFx.GambleLit(chef) && frame.Wait == 0 && Gamble.Idle && !BowlRound.Active && !BowlStage.Root &&
                !Exercises.CanStageGamble && !Room.TryChefSkill(),
                "Shift lights the warning ring without spending cooldown, restaging or casting twice");
            double deadline = Time.realtimeSinceStartup + Gambler.RingSeconds + GambleRules.PrepareSeconds;
            while ((BowlRound.Phase is BowlPhase.None or BowlPhase.Preparing) && Time.realtimeSinceStartup < deadline)
                yield return null;
            var mouse = BowlRound.Rat;
            frame = Jobs.State(chef);
            double until = BowlRound.Until;
            Require(!AimFx.GambleLit(chef) && BowlRound.Phase == BowlPhase.Choosing && BowlStage.Root &&
                mouse && mouse.EnteredObject && mouse.EnteredObject == BowlProps.At(BowlRound.Answer) &&
                Gamble.CanLift(chef, BowlProps.Item(BowlRound.Answer)) && frame.Wait > 0 &&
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
    }
}
