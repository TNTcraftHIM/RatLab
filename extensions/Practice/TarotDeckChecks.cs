using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static readonly TarotCard[] TarotDeck =
    {
        TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown, TarotCard.Tower,
        TarotCard.HangedMan, TarotCard.Fool, TarotCard.Lovers, TarotCard.Death, TarotCard.Devil,
        TarotCard.World, TarotCard.Magician, TarotCard.Star, TarotCard.Hierophant, TarotCard.Angel
    };

    private static void CheckTarotOrder()
    {
        Check("zero is random and the fifteen choices keep their wire indices",
            (int)TarotCard.None == 0 && System.Enum.GetValues(typeof(TarotCard)).Length == TarotDeck.Length + 1 &&
            TarotDeck.Select((card, i) => (int)card == i + 1).All(ok => ok));
        // 检查每个票号，不用小样本频率来判断边界是否偏了一位。
        var common = TarotDeck.Where(c => c is not (TarotCard.Hierophant or TarotCard.World or
            TarotCard.Death or TarotCard.Fool or TarotCard.Angel)).ToArray();
        bool Covers(int ticket)
        {
            var expected = ticket switch
            {
                0 => TarotCard.Hierophant,
                1 => TarotCard.World,
                < 4 => TarotCard.Death,
                < 8 => TarotCard.Fool,
                < 10 => TarotCard.Angel,
                _ => common[(ticket - 10) / 9]
            };
            int calls = 0;
            var card = TarotRules.Draw(count => ++calls == 1 && count == 100 ? ticket : 0);
            return calls == 1 && card == expected && TarotRules.CardAt(ticket) == expected;
        }
        Check("one draw uses the correct 1/1/2/4/2/9 percent intervals for all 100 tickets", Enumerable.Range(0, 100).All(Covers));
        var faces = TarotDeck.Where(c => c != TarotCard.Fool).ToArray();
        Check("Fool samples every other face exactly once across fourteen choices",
            Enumerable.Range(0, 14).All(i => TarotRules.Reveal(TarotCard.Fool, n => n == 14 ? i : 0) == faces[i]));
    }

    private static IEnumerator CheckTarotDeck(TextTable copy, HashSet<TarotCard> complete, bool deckOnly = false)
    {
        Room.Select(Course.Tarot);
        yield return Delay(.5f);
        Check("opening a new lesson restores random draws", Exercises.SelectedTarot == TarotCard.None);
        // 第一个场景用选牌，重复同牌用 R 和 Y 换场。保留上面七种牌的真实随机入口。
        var selected = new[] { TarotCard.HangedMan, TarotCard.Devil, TarotCard.World,
            TarotCard.Magician, TarotCard.Star, TarotCard.Hierophant, TarotCard.Angel, TarotCard.Death };
        foreach (var card in selected)
        {
            if (_failed != 0)
                yield break;
            Exercises.SelectTarot(card);
            yield return CheckSelectedTarot(copy, card, alternate: false);
            if (_failed != 0)
                yield break;
            complete.Add(card);
            if (card is TarotCard.HangedMan or TarotCard.Hierophant or TarotCard.Death)
            {
                Room.Retry();
                yield return CheckSelectedTarot(copy, card, alternate: true);
            }
        }
        Room.Select(Course.Sprint);
        yield return Delay(.45f);
        Room.Trace($"Tarot deck completed={string.Join(",", TarotDeck.Where(complete.Contains))}");
        Check(deckOnly ? "all eight new cards were tested including Angel without a ghost" :
            "all fifteen cards were tested including Angel without a ghost",
            complete.SetEquals(deckOnly ? selected : TarotDeck));
        Check("leaving clears selection, card and cooldown", !TarotPanel && Exercises.SelectedTarot == TarotCard.None &&
            Room.Current == Course.Sprint && Exercises.CurrentJob != Job.Tarot && Jobs.State(Exercises.Mice[0]).Wait == 0);
    }

    private static IEnumerator CheckSelectedTarot(TextTable copy, TarotCard card, bool alternate)
    {
        yield return Delay(.55f);
        TarotProbe.Clear();
        var game = GameManager.instance;
        var mice = Exercises.Mice;
        var caster = mice[0];
        var chef = Exercises.Chef;
        var door = Exercises.Door;
        bool self = card is TarotCard.Magician or TarotCard.Star or TarotCard.Devil or TarotCard.World ||
            card == TarotCard.Death && alternate;
        var target = self ? caster : mice[1];
        var expected = card == TarotCard.Angel || card == TarotCard.Hierophant && alternate ? TarotCard.Fool : card;
        uint epoch = Session.Epoch;
        double Now() => game.NetworkManager.ServerTime.Time;
        Check($"{card} selection starts a fresh round with a live reader and no previous reading",
            Exercises.SelectedTarot == card && Room.Current == Course.Tarot && caster.IsControlled && !TarotPanel &&
            Jobs.State(caster) is { Job: Job.Tarot, Wait: 0 } && mice.All(r => !r.IsStunnedOrDead() && !r.HeldObject));
        if (_failed != 0)
            yield break;
        if (alternate && card != TarotCard.Death)
            Room.Assist(Key.Y);
        if (self)
            Room.Assist(Key.G);
        yield return Delay(.45f);
        if (card == TarotCard.Hierophant && alternate)
        {
            // 只检查空笼会漏掉“笼外替别人开门”的回归。让第三只陪练真正入笼，再从外面给第二只抽。
            var passenger = mice[2];
            Check("Y moves both the reader and recipient outside the closed cage", Exercises.Trapped == 0 &&
                !caster.IsInCage() && !target.IsInCage() && !door.IsOpenVar.Value);
            passenger.GetComponentInChildren<RatPickupInteractable>(true).PickUpRatServerRpc(new(passenger), new(chef));
            yield return Delay(.6f);
            Check("the chef holds only the bystander for an ordinary delivery", chef.HeldRat == passenger && passenger.IsHeldByChef);
            if (_failed != 0)
                yield break;
            game.RatCage.StartInteract(chef);
            yield return Delay(.5f);
        }
        var altar = Object.FindAnyObjectByType<Pentagram>();
        if (card == TarotCard.Death && self)
        {
            Check("self Death starts without an existing ghost and with the original altar", altar && altar.IsSpawned &&
                AfterlifeGhostCount() == 0);
            if (_failed != 0)
                yield break;
            yield return AfterlifeAltar(altar, caster);
        }

        yield return WaitForTarotRoom();
        var active = game.GetCurrentGoals().ToArray();
        int rating = game.RestaurantRatingVar.Value;
        int Score()
        {
            for (int i = 0; i < game.ScoreDatas.Count; i++)
            {
                var row = game.ScoreDatas[i];
                if (!row.IsChefData && row.ClientId == target.OwnerClientId)
                    return row.GetValue(ScoreDataField_Rat.GoalsCompleted);
            }
            return -1;
        }
        int score = Score();
        bool prepared = card switch
        {
            TarotCard.HangedMan => caster.IsInCage() == alternate && target.IsInCage() == alternate &&
                Exercises.Trapped == (alternate ? 2 : 0),
            TarotCard.Hierophant => Exercises.Trapped == (alternate ? 1 : 2) &&
                caster.IsInCage() != alternate && target.IsInCage() != alternate && mice[2].IsInCage() == alternate,
            TarotCard.World => active.Length == 2 && active.All(g => !game.GoalCompleted(g)) && rating > 1 && score >= 0,
            TarotCard.Angel => AfterlifeGhostCount() == 0 && game.RatControllers.Count == 4,
            _ => true
        };
        Room.Trace($"Tarot stage card={card} alternate={alternate} epoch={epoch} aim={Tarot.Aim(caster)?.NetworkObjectId} " +
            $"target={target.NetworkObjectId} trapped={Exercises.Trapped} stars={rating} goals={string.Join(",", active)}");
        Check($"{card} starts with the intended recipient and real scene conditions",
            prepared && !door.IsOpenVar.Value && !chef.HeldRat && Tarot.Aim(caster) == target && Session.Epoch == epoch);
        if (_failed != 0)
            yield break;

        // 原随机入口本会抽出另一张牌，避免选牌未生效仍偶然通过。两张传送牌与恋人共用第二次抽人。
        bool paired = card is TarotCard.Magician or TarotCard.Star;
        var plan = paired ? TarotSeed(TarotCard.Lovers, caster, mice[2]) : TarotSeed(TarotCard.Sun, target);
        Check($"{card} has a reproducible independent random stream", plan.Seed > 0 && (!paired || mice.All(Tarot.CanMove)));
        if (_failed != 0)
            yield break;
        Vector3 At(PlayerController r) => r.CharacterController.transform.position;
        var places = mice.ToDictionary(r => r, At);
        var hunger = mice.Select(r => r.HungerAmountVar.Value).ToArray();
        bool Near(RatController r, Transform eye, float reach) =>
            Vector3.Distance(eye.position, r.CharacterController.bounds.center) <= reach + .08f &&
            !Physics.Linecast(eye.position, r.CharacterController.bounds.center, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
        double start = Now();
        TarotProbe.Seed = plan.Seed;
        yield return HubKey(Key.F);
        TarotProbe.Seed = 0;
        var result = TarotProbe.Result;
        double dealt = result.Until - Tarot.RevealSeconds;
        bool Once() => Session.Epoch == epoch && TarotProbe.Draws == 1 && TarotProbe.Results == 1 &&
            result.Valid && result.Caster == caster.NetworkObjectId && result.Target == target.NetworkObjectId &&
            result.Card == expected && result.Reveal == card && TarotProbe.Result.Equals(result) &&
            dealt >= start - .01 && dealt <= Now() + .01 &&
            System.Math.Abs(Now() + Jobs.State(caster).Wait - dealt - 30) < .05;
        Room.Trace($"Tarot selected={card} seed={plan.Seed} result={result.Card} reveal={result.Reveal} " +
            $"target={result.Target} draw={TarotProbe.Draws}/{TarotProbe.Results} wait={Jobs.State(caster).Wait:F2}");
        Check($"{card} F produces one result and spends one cooldown", Once());
        if (_failed != 0)
            yield break;
        yield return Delay(.55f);
        if (expected == TarotCard.Fool)
        {
            Check($"{card} first shows its original face without claiming an unavailable effect",
                TarotFace(card, true, target, copy) && !door.IsOpenVar.Value);
            TarotPicture(card == TarotCard.Angel ? "angel-no-ghost" : "hierophant-outside");
        }
        yield return Delay(.75f);
        bool Still(RatController r) => Vector3.Distance(At(r), places[r]) < .12f;
        bool OneGoal()
        {
            // 原版测试模式中 GoalIsActive 无条件为真。核对原先揭晓的两项在完成表和新清单上的实际去留。
            var pending = game.GetCurrentGoals();
            return rating - game.RestaurantRatingVar.Value == 1 && Score() == score + 1 &&
                active.Count(game.GoalCompleted) == 1 && active.All(g => pending.Contains(g) != game.GoalCompleted(g));
        }
        bool Effect() => card switch
        {
            TarotCard.HangedMan => !door.IsOpenVar.Value && Exercises.Trapped == 1 && !chef.HeldRat &&
                caster.IsInCage() == alternate && target.IsInCage() != alternate && !target.IsHeldByChef,
            // 原版 IsInCage 只取身体位置，开门不会瞬移在原地站着的鼠。核对实际门扇和两个乘客。
            TarotCard.Hierophant => alternate ? !door.IsOpenVar.Value && Exercises.Trapped == 1 && mice[2].IsInCage() :
                door.IsOpenVar.Value && Quaternion.Angle(door.DoorTransform.localRotation, Quaternion.Euler(door.OpenAngle)) < 3 &&
                !caster.IsHeldByChef && !target.IsHeldByChef && !caster.IsStunnedOrDead() && !target.IsStunnedOrDead(),
            TarotCard.World => OneGoal(),
            TarotCard.Angel => AfterlifeGhostCount() == 0 && game.RatControllers.Count == 4 &&
                mice.All(r => r && r.IsSpawned && !r.IsStunnedOrDead() && Still(r)) && TarotProbe.Woken.Count == 0,
            TarotCard.Death => target.RatStateVar.Value == RatController.RatState.Dead &&
                mice.All(r => r == target || !r.IsStunnedOrDead()),
            TarotCard.Devil => !Still(target) && Near(target, chef.CameraPositionTransform, chef.MaxGrabDistance) &&
                mice.Skip(1).All(Still),
            TarotCard.Magician => Vector3.Distance(At(target), places[plan.Partner]) < .12f &&
                Vector3.Distance(At(plan.Partner), places[target]) < .12f && mice.All(r => r == target || r == plan.Partner || Still(r)),
            TarotCard.Star => !Still(target) && mice.Skip(1).All(Still) &&
                Near(target, plan.Partner.FirstPersonCameraPosition, plan.Partner.MaxInteractDistance),
            _ => false
        };
        Room.Trace($"Tarot applied={card} target={places[target]:F2}->{At(target):F2} partner={plan.Partner?.NetworkObjectId} " +
            $"chef={At(chef):F2} state={target.RatStateVar.Value} open={door.IsOpenVar.Value} trapped={Exercises.Trapped} " +
            $"stars={rating}->{game.RestaurantRatingVar.Value} goals={score}->{Score()}");
        Check($"{card} real effect on the expected bodies, door or revealed task", Effect() &&
            (card == TarotCard.Death || mice.Select(r => r.HungerAmountVar.Value).SequenceEqual(hunger)));
        Check($"{card} the final artwork and effect match the resolved result", TarotFace(expected, false, target, copy));
        TarotPicture(card.ToString().ToLowerInvariant() + (alternate ? "-alternate" : ""));
        yield return HubKey(Key.F);
        Check($"{card} another F cannot repeat or reverse the effect", Once() && Effect());
        if (card == TarotCard.Death && self && _failed == 0)
            yield return CheckTarotRevival(caster, altar, epoch);
    }

    private static IEnumerator CheckTarotRevival(RatController dead, Pentagram altar, uint epoch)
    {
        var game = GameManager.instance;
        ulong owner = dead.OwnerClientId;
        float end = Time.unscaledTime + 5;
        while (game.GetControlledPlayerController() is not GhostController && Time.unscaledTime < end)
            yield return null;
        var ghost = game.GetControlledPlayerController() as GhostController;
        Check("Death produces one native ghost for the dead reader", ghost && ghost.IsControlled &&
            ghost.OwnerClientId == owner && AfterlifeGhostCount() == 1 && Projection.IsCorpse(dead) && !Projection.Active);
        if (_failed != 0)
            yield break;
        MoveGhost(ghost, altar.transform.position + Vector3.up * .18f);
        yield return Delay(.25f);
        Check("the real altar accepts the dead reader's ghost", altar.CanBeInteractedBy(ghost));
        if (_failed != 0)
            yield break;
        int uses = altar.UsesLeftVar.Value;
        altar.StartInteract(ghost);
        yield return Delay(.5f);
        var live = game.GetControlledPlayerController() as RatController;
        Check("the altar spends one use and revives the same owner on a new body without changing the lesson",
            live && live.IsSpawned && live != dead && live == Exercises.Mice[0] && live.IsControlled && live.OwnerClientId == owner &&
            game.GetControlledPlayerControllerForClient(owner) == live && !live.IsStunnedOrDead() && AfterlifeGhostCount() == 0 &&
            altar.UsesLeftVar.Value == uses - 1 && Session.Epoch == epoch && Jobs.State(live).Job == Job.Tarot);
        TarotPicture("death-revived");
    }
}
