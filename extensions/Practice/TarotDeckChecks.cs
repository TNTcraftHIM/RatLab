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
        bool Covers(int ticket)
        {
            var expected = ticket switch
            {
                < 2 => TarotCard.Hierophant,
                < 4 => TarotCard.Death,
                < 8 => TarotCard.Fool,
                < 10 => TarotCard.Angel,
                < 12 => TarotCard.World,
                < 18 => TarotCard.Sun,
                < 24 => TarotCard.Moon,
                < 36 => TarotCard.WheelUp,
                < 46 => TarotCard.WheelDown,
                < 49 => TarotCard.Tower,
                < 57 => TarotCard.HangedMan,
                < 69 => TarotCard.Lovers,
                < 72 => TarotCard.Devil,
                < 88 => TarotCard.Magician,
                _ => TarotCard.Star
            };
            int calls = 0;
            var card = TarotRules.Draw(count => ++calls == 1 && count == 100 ? ticket : 0);
            return calls == 1 && card == expected && TarotRules.CardAt(ticket) == expected;
        }
        Check("all 100 opening tickets map to the fifteen v53 default intervals",
            Enumerable.Range(0, 100).All(Covers));
        var faces = TarotDeck.Where(c => c != TarotCard.Fool).ToArray();
        Check("Fool samples every other face exactly once across fourteen choices",
            Enumerable.Range(0, 14).All(i => TarotRules.Reveal(TarotCard.Fool, n => n == 14 ? i : 0) == faces[i]));
    }

    private static IEnumerator CheckTarotDeck(TextTable copy, HashSet<TarotCard> complete, bool deckOnly = false)
    {
        Room.Select(Course.Tarot);
        yield return Delay(.5f);
        Check("opening a new lesson restores random draws", Exercises.SelectedTarot == TarotCard.None);
        foreach (var unavailable in new[] { TarotCard.Hierophant, TarotCard.Angel })
        {
            Room.Retry();
            yield return Delay(.5f);
            TarotProbe.Clear();
            var caster = Exercises.Mice[0];
            var target = Exercises.Mice[1];
            var seed = TarotSeed(unavailable, target).Seed;
            Check($"random {unavailable} has no valid effect in the fresh room", seed > 0 &&
                Exercises.SelectedTarot == TarotCard.None && Exercises.Trapped == 0 &&
                AfterlifeGhostCount() == 0 && Tarot.Aim(caster) == target);
            if (_failed != 0)
                yield break;
            TarotProbe.Seed = seed;
            yield return HubKey(Key.F);
            TarotProbe.Seed = 0;
            var dealt = TarotProbe.Result;
            Check($"random {unavailable} gives one usable replacement without a false face",
                TarotProbe.Draws == 1 && TarotProbe.Results == 1 && dealt.Valid && dealt.Reveal == dealt.Card &&
                dealt.Card == TarotCard.Sun &&
                dealt.Target == target.NetworkObjectId && Jobs.State(caster).Wait > 0);
        }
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
            if (card == TarotCard.Hierophant && _failed == 0)
            {
                Room.Retry();
                yield return CheckSelectedTarot(copy, card, alternate: true, emptyCage: true);
            }
        }
        if (_failed == 0)
            yield return CheckTarotLast(copy);
        Room.Select(Course.Sprint);
        yield return Delay(.45f);
        Room.Trace($"Tarot deck completed={string.Join(",", TarotDeck.Where(complete.Contains))}");
        Check(deckOnly ? "all eight new cards were tested including Angel without a ghost" :
            "all fifteen cards were tested including Angel without a ghost",
            complete.SetEquals(deckOnly ? selected : TarotDeck));
        Check("leaving clears selection, card and cooldown", !TarotPanel && Exercises.SelectedTarot == TarotCard.None &&
            Room.Current == Course.Sprint && Exercises.CurrentJob != Job.Tarot && Jobs.State(Exercises.Mice[0]).Wait == 0);
    }

    private static IEnumerator CheckSelectedTarot(TextTable copy, TarotCard card, bool alternate, bool emptyCage = false)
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
        uint epoch = Session.Epoch;
        double Now() => game.NetworkManager.ServerTime.Time;
        Check($"{card} selection starts a fresh round with a live reader and no previous reading",
            Exercises.SelectedTarot == card && Room.Current == Course.Tarot && caster.IsControlled && !TarotPanel &&
            Jobs.State(caster) is { Job: Job.Tarot, Wait: 0 } && mice.All(r => !r.IsStunnedOrDead() && !r.HeldObject));
        if (_failed != 0)
            yield break;
        var standby = mice[2].CharacterController.transform.position;
        if (alternate && card != TarotCard.Death)
            Room.Assist(Key.Y);
        if (self)
            Room.Assist(Key.G);
        yield return Delay(.45f);
        if (card == TarotCard.Hierophant && alternate)
        {
            var passenger = mice[2];
            Check("Y stages a live prisoner while both the reader and recipient stand outside", Exercises.Trapped == 1 &&
                passenger.IsInCage() && !passenger.IsStunnedOrDead() && !caster.IsInCage() && !target.IsInCage() &&
                !door.IsOpenVar.Value && !chef.HeldRat);
            if (_failed != 0)
                yield break;
            if (emptyCage)
            {
                // 两次都从笼外抽，只改变笼中是否还关着第三只鼠。
                passenger.TeleportTo(standby, passenger.FirstPersonCameraPosition.rotation);
                Physics.SyncTransforms();
                yield return Delay(.35f);
            }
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
            TarotCard.Hierophant => Exercises.Trapped == (emptyCage ? 0 : alternate ? 1 : 2) &&
                caster.IsInCage() != alternate && target.IsInCage() != alternate &&
                mice[2].IsInCage() == (alternate && !emptyCage) &&
                HubLabel("Action") == PracticeHud.Copy[emptyCage ? "tarot.empty" : "tarot.open"],
            TarotCard.World => active.Length == 2 && active.All(g => !game.GoalCompleted(g)) && rating > 1 && score >= 0,
            TarotCard.Angel => AfterlifeGhostCount() == 0 && game.RatControllers.Count == 4,
            _ => true
        };
        Room.Trace($"Tarot stage card={card} alternate={alternate} epoch={epoch} aim={Tarot.Aim(caster)?.NetworkObjectId} " +
            $"target={target.NetworkObjectId} trapped={Exercises.Trapped} stars={rating} goals={string.Join(",", active)}");
        Check($"{card} starts with the intended recipient and real scene conditions",
            prepared && !door.IsOpenVar.Value && !chef.HeldRat && Session.Epoch == epoch &&
            (self ? Tarot.Aim(caster) == caster : TarotOnAlly(caster, target)));
        if (_failed != 0)
            yield break;

        // 指定牌不消耗初抽随机数，两张传送牌的第一次随机调用就选搭档。
        bool paired = card is TarotCard.Magician or TarotCard.Star;
        var plan = paired ? TarotSeed(card, caster, mice[2], selected: true) : TarotSeed(TarotCard.Sun, target);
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
        if (card == TarotCard.Angel || emptyCage)
        {
            yield return Delay(.55f);
            Check($"{card} without a target keeps the selection, shows the reason and spends no cooldown",
                TarotProbe.Draws == 1 && TarotProbe.Results == 0 && !TarotPanel && Exercises.SelectedTarot == card &&
                Session.Epoch == epoch && Jobs.State(caster).Wait == 0 && !door.IsOpenVar.Value &&
                Exercises.Trapped == 0 && AfterlifeGhostCount() == 0 && TarotProbe.Woken.Count == 0 &&
                HubLabel("Action") == PracticeHud.Copy[emptyCage ? "tarot.empty" : "tarot.angel"] &&
                mice.All(r => r && r.IsSpawned && !r.IsStunnedOrDead() && Vector3.Distance(At(r), places[r]) < .12f) &&
                mice.Select(r => r.HungerAmountVar.Value).SequenceEqual(hunger));
            TarotPicture(emptyCage ? "hierophant-empty" : "angel-no-ghost");
            yield break;
        }
        var result = TarotProbe.Result;
        double dealt = result.Until - Tarot.RevealSeconds;
        ulong partner = paired ? plan.Partner.NetworkObjectId : 0;
        bool Once() => Session.Epoch == epoch && TarotProbe.Draws == 1 && TarotProbe.Results == 1 &&
            result.Valid && result.Caster == caster.NetworkObjectId && result.Target == target.NetworkObjectId &&
            result.Card == card && result.Reveal == card && result.Partner == partner && result.ShareDelta == 0 &&
            TarotProbe.Result.Equals(result) &&
            dealt >= start - .01 && dealt <= Now() + .01 &&
            System.Math.Abs(Now() + Jobs.State(caster).Wait - dealt - 30) < .05;
        Room.Trace($"Tarot selected={card} seed={plan.Seed} result={result.Card} reveal={result.Reveal} " +
            $"target={result.Target} draw={TarotProbe.Draws}/{TarotProbe.Results} wait={Jobs.State(caster).Wait:F2}");
        Check($"{card} F produces one result and spends one cooldown", Once());
        if (_failed != 0)
            yield break;
        yield return Delay(1.3f);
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
            // 原版开门不会瞬移笼里的鼠。两侧都核对门扇和原来的乘客。
            TarotCard.Hierophant => Exercises.Trapped == (alternate ? 1 : 2) && mice[2].IsInCage() == alternate &&
                door.IsOpenVar.Value && Quaternion.Angle(door.DoorTransform.localRotation, Quaternion.Euler(door.OpenAngle)) < 3 &&
                HubLabel("Action") == PracticeHud.Copy["tarot.opened"] &&
                !caster.IsHeldByChef && !target.IsHeldByChef && !caster.IsStunnedOrDead() && !target.IsStunnedOrDead(),
            TarotCard.World => OneGoal(),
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
        Check($"{card} the final artwork and effect match the resolved result", TarotFace(card, false, target, copy));
        TarotPicture(card.ToString().ToLowerInvariant() + (alternate ? "-alternate" : ""));
        if (card == TarotCard.Death && self)
        {
            // 首死幽灵可以马上翻牌。法阵这一路不按 F，另在 CheckTarotLast 验证自救。
            if (_failed == 0)
                yield return CheckTarotRevival(caster, altar, epoch, copy);
            yield break;
        }
        yield return HubKey(Key.F);
        Check($"{card} another F cannot repeat or reverse the effect", Once() && Effect());
    }

    private static IEnumerator CheckTarotRevival(RatController dead, Pentagram altar, uint epoch, TextTable copy)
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
        Check("the real altar accepts the dead reader's ghost before any revival draw",
            altar.CanBeInteractedBy(ghost) && Room.Afterlife && TarotProbe.LastDraws == 0 &&
            Jobs.State(ghost) is { Job: Job.Tarot, Wait: 0 });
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
        if (_failed != 0)
            yield break;

        // 复活来自上面的原版法阵。这里只给本机送一张显示样例，不能算作天使实际复活了玩家。
        var reader = Exercises.Mice[1];
        var sample = new TarotResult
        {
            Caster = reader.NetworkObjectId,
            Target = reader.NetworkObjectId,
            Card = TarotCard.Angel,
            Reveal = TarotCard.Angel,
            Partner = live.NetworkObjectId
        };
        var originalName = live.UserNameVar.Value;
        int draws = TarotProbe.Draws;
        try
        {
            live.UserNameVar.Value = "Dove";
            yield return WaitForTarotRoom();
            sample.Until = game.NetworkManager.ServerTime.Time + Tarot.RevealSeconds;
            Session.SendTarot(owner, sample);
            yield return Delay(.85f);
            Room.Trace($"Tarot Angel display-only sample after native altar revival, viewer={live.NetworkObjectId}");
            Check("Angel display sample names the new altar body without a second revival",
                TarotProbe.Result.Equals(sample) && TarotProbe.Draws == draws && sample.Partner != dead.NetworkObjectId &&
                altar.UsesLeftVar.Value == uses - 1 && live.IsControlled && game.GetControlledPlayerController() == live &&
                TarotFace(TarotCard.Angel, false, reader, copy));
        }
        finally { live.UserNameVar.Value = originalName; }
        if (_failed == 0)
            yield return CheckSpentTarot(live, altar, "altar");
    }
}
