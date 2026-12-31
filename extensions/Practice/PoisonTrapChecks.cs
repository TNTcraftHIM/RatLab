using System.Collections;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

// 药夹自检：抹药、夹中、倒计时、自己治不了、队友治好、没人治就死。启动参数 -ratlab-poison-trap-check。
internal static partial class RoomChecks
{
    private static readonly RatLab.API.TextTable TrapWords = new(typeof(TrapSnare), "traps");

    private static int Smears()
    {
        uint decal = PrefabManager.instance.PoisonDecalPrefab.GetComponent<NetworkObject>().PrefabIdHash;
        return GameManager.instance.NetworkManager.SpawnManager.SpawnedObjects.Values.Count(o => o.PrefabIdHash == decal);
    }

    private static bool Pink(Mousetrap trap) => trap.GetComponentsInChildren<Renderer>().All(part => part.HasPropertyBlock());
    private static bool Plain(Mousetrap trap) => trap.GetComponentsInChildren<Renderer>().All(part => !part.HasPropertyBlock());

    // 提示在本帧稍早写好，正好跨过整秒时会比现在多 1。
    private static bool CountsDown(RatController rat)
    {
        int left = Mathf.CeilToInt(TrapView.PoisonLeft(rat));
        return CareHint.Injury == TrapWords.Format("trap.care-poison", left) ||
            CareHint.Injury == TrapWords.Format("trap.care-poison", left + 1);
    }

    // 准星要落在夹口上。眼睛跟着身体平滑移动，摆两次才对得准。
    private static IEnumerator AimChef(ChefController chef, Vector3 target)
    {
        for (int i = 0; i < 2; i++)
        {
            var delta = target - chef.CameraPositionTransform.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            Exercises.PlaceChef(chef.CharacterController.transform.position, flat,
                Mathf.Atan2(-delta.y, flat.magnitude) * Mathf.Rad2Deg);
            yield return Delay(.2f);
        }
    }

    // 课程开场会把准星转向落点。电脑卡顿时可能没转完，放夹前再对一次，夹子才落在够得着的地方。
    private static IEnumerator PlacePracticeTrap(ChefController chef)
    {
        var feet = chef.CharacterController.bounds.center;
        feet.y = chef.CharacterController.bounds.min.y;
        yield return AimChef(chef, feet + Vector3.right * .94f + Vector3.back * .22f);
        yield return TrapButton(InteractionKey.RightMouseButton);
        yield return Delay(.5f);
    }

    // 从拿着夹子开始：放夹、拿起药瓶、对准夹子按住左键读满。
    private static IEnumerator CoatPracticeTrap(ChefController chef, bool interrupt)
    {
        var trap = Exercises.PracticeTrap;
        var bottle = Exercises.TrapBottle;
        var place = trap.Placeable;
        Check("the lesson lays out one full bottle and a held trap, and a held trap cannot be coated",
            bottle && bottle.IsSpawned && !bottle.HeldBy && bottle.UsesLeftVar.Value == 1 && trap.Pickup.HeldBy == chef &&
            !TrapCoat.Coated(trap) && Plain(trap));
        yield return PlacePracticeTrap(chef);
        Check("an empty-handed chef sees the ordinary placed trap", !trap.Pickup.HeldBy && !place.CanBeInteractedBy(chef) &&
            place.InteractionKey == InteractionKey.RightMouseButton && place.InteractionType == InteractionType.Instant);
        bottle.StartInteract(chef);
        yield return Delay(.3f);
        yield return AimChef(chef, trap.CheckCollider.bounds.center);
        Check("holding the bottle and aiming at the trap offers the same hold as poisoning food",
            chef.HeldObject == bottle && chef.PossibleInteractables.Contains(place) && place.CanBeInteractedBy(chef) &&
            place.InteractionKey == InteractionKey.LeftMouseButton &&
            place.InteractionType == InteractionType.Status_RequireInteraction && place.InteractionTime == 3f &&
            place.GetText(chef) == TrapWords["trap.coat"]);
        if (interrupt)
        {
            yield return TrapButton(InteractionKey.LeftMouseButton);
            yield return Delay(1f);
            Check("the hold shows native progress", place.IsTimingVar.Value && place.InteractingPlayer == chef &&
                place.FillAmountVar.Value is > .2f and < .6f && place.GetStatusBarText() == TrapWords["trap.coating"]);
            yield return TrapButton(InteractionKey.LeftMouseButton, up: true);
            yield return Delay(.4f);
            Check("letting go early coats nothing and keeps the dose", !place.IsTimingVar.Value && !TrapCoat.Coated(trap) &&
                bottle.UsesLeftVar.Value == 1 && Plain(trap) && place.CanBeInteractedBy(chef));
        }
        yield return TrapButton(InteractionKey.LeftMouseButton);
        float began = Time.time;
        while (!TrapCoat.Coated(trap) && Time.time - began < 4f)
            yield return null;
        float took = Time.time - began;
        yield return TrapButton(InteractionKey.LeftMouseButton, up: true);
        yield return Delay(.3f);
        Check($"a full hold coats the trap once and spends the dose ({took:F2}s)", took is > 2.8f and < 3.3f &&
            TrapCoat.Coated(trap) && Smears() == 1 && bottle.UsesLeftVar.Value == 0 && !place.IsTimingVar.Value &&
            !trap.HasTriggeredVar.Value);
        Check("a coated trap turns pink and offers no second coat", Pink(trap) && !place.CanBeInteractedBy(chef) &&
            place.InteractionKey == InteractionKey.RightMouseButton && place.InteractionType == InteractionType.Instant);
    }

    private static IEnumerator CheckPoisonTrap()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        var help = rat.GetComponentInChildren<RatReviveInteractable>();
        int smears = Smears();
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.Select(Course.Traps);
            yield return Delay(.85f);
            var trap = Exercises.PracticeTrap;
            Check("poison practice starts clean", trap && smears == 0 && Exercises.PoisonSeconds == PoisonClock.DefaultSeconds);
            if (!trap)
                yield break;
            yield return CoatPracticeTrap(chef, interrupt: true);
            if (!TrapCoat.Coated(trap))
                yield break;

            // 放下空瓶，把抹了药的夹子捡起来再放回去，药还在。
            Exercises.TrapBottle.Drop(chef);
            yield return Delay(.6f);
            trap.Pickup.StartInteract(chef);
            yield return Delay(.4f);
            bool carried = trap.Pickup.HeldBy == chef && TrapCoat.Coated(trap);
            yield return TrapButton(InteractionKey.RightMouseButton);
            yield return Delay(.5f);
            Check("picking the trap up and placing it again keeps the coating", carried && !trap.Pickup.HeldBy &&
                !trap.HasTriggeredVar.Value && TrapCoat.Coated(trap) && Pink(trap) && Smears() == 1);

            // 夹中：平常的眩晕、扣留、受伤和警报，再加中毒。
            double caughtAt = rat.NetworkManager.ServerTime.Time;
            Exercises.TrapG();
            yield return Delay(.65f);
            float left = TrapView.PoisonLeft(rat);
            Check($"a coated catch stuns, clamps, wounds and poisons the victim only (left {left:F1}s)",
                trap.HasTriggeredVar.Value && rat.RatStateVar.Value == RatController.RatState.Stunned &&
                CaughtTrap.Target == rat && TrapSnare.Remaining(rat) == 12f && TrapSnare.Poisoned(rat) && TrapView.Poisoned(rat) &&
                left is > 43.5f and <= 45f && Exercises.Mice.Skip(1).All(r => !TrapSnare.Poisoned(r) && !TrapView.Attached(r)));
            Check("the catch uses the coating up and the chef gets only the usual trap alarm", !TrapCoat.Coated(trap) &&
                Smears() == 0 && Plain(trap) && TrapAlert(trap) && chef.IsControlled && CareHint.Injury == null);

            Exercises.TrapT();
            yield return Delay(.4f);
            left = TrapView.PoisonLeft(rat);
            Check("the countdown line and its reason are ready while the poisoned rat is still stunned in the trap", rat.IsControlled &&
                rat.IsStunnedOrDead() && CareHint.Injury == TrapWords.Format("trap.care-poison", Mathf.CeilToInt(left)) &&
                rat.GetPoisonAmount() is > 0f and < .2f && SelfCare.State(rat) == CareState.Hidden);

            // 队友拆夹，原版随后把还晕着的鼠叫醒。脱夹和醒来都不解毒。
            Exercises.TrapT();
            yield return Delay(.5f);
            Check("a teammate is first offered the usual trap removal", helper.IsControlled && help.CanBeInteractedBy(helper) &&
                help.GetText(helper) == TrapWords.Format("trap.unclip", 4f));
            yield return TrapButton(InteractionKey.Use);
            float until = Time.time + 6f;
            while ((TrapSnare.Caught(rat) || rat.IsStunnedOrDead()) && Time.time < until)
                yield return null;
            yield return TrapButton(InteractionKey.Use, up: true);
            yield return Delay(.4f);
            double now = rat.NetworkManager.ServerTime.Time;
            left = TrapView.PoisonLeft(rat);
            Check($"freeing and waking do not cure or reset the poison (left {left:F1}s)", !TrapSnare.Caught(rat) &&
                !rat.IsStunnedOrDead() && TrapSnare.Poisoned(rat) && TrapSnare.Remaining(rat) == 12f &&
                Mathf.Abs(left - (float)(45 - (now - caughtAt))) < .8f);

            // 自己包扎被拒绝：本机不给起手，直接向房主请求也不推进。
            Exercises.TrapT();
            Exercises.TrapT();
            yield return Delay(.5f);
            ulong id = rat.NetworkObjectId;
            Session.RequestCare(id, id, TrapView.InjuryStart(rat), CareRequest.StartAction, 0);
            yield return Delay(.5f);
            Check("a poisoned rat cannot bandage itself and is told to find a teammate", rat.IsControlled &&
                !TrapSnare.CanTreatSelf(rat) && SelfCare.State(rat) == CareState.Hidden && !SelfCare.Active &&
                TrapSnare.CareProgress(rat) == 0 &&
                CountsDown(rat) &&
                CareHint.Injury.Contains("队友"));

            // 队友治疗 4 秒，毒和伤一起好。
            Exercises.TrapT();
            yield return Delay(.5f);
            helper.FirstPersonCameraPosition.LookAt(rat.CharacterController.bounds.center);
            yield return Delay(.2f);
            Check("the teammate's usual four-second treatment is labelled as the cure", help.CanBeInteractedBy(helper) &&
                help.InteractionTime == 4f && help.GetText(helper) == TrapWords.Format("trap.cure-action", 4f));
            yield return TrapButton(InteractionKey.Use);
            float treated = Time.time;
            while (TrapView.Attached(rat) && Time.time - treated < 6f)
                yield return null;
            float cure = Time.time - treated;
            yield return TrapButton(InteractionKey.Use, up: true);
            yield return Delay(.4f);
            Check($"one treatment clears poison and wound together ({cure:F2}s)", cure is > 3.7f and < 4.6f &&
                !TrapSnare.Poisoned(rat) && !TrapView.Poisoned(rat) && TrapSnare.Remaining(rat) == 0 &&
                rat.GetPoisonAmount() == 0 && rat.RatStateVar.Value == RatController.RatState.Normal);

            // 纸团之类的东西把夹子压弹，药一样用掉，没有鼠中毒。
            Room.Select(Course.Traps);
            yield return Delay(.85f);
            trap = Exercises.PracticeTrap;
            yield return CoatPracticeTrap(chef, interrupt: false);
            var mouth = trap.CheckCollider.bounds;
            var decoy = Object.Instantiate(PrefabManager.instance.PoisonBottlePrefab, mouth.center, Quaternion.identity);
            decoy.NetworkObject.Spawn(destroyWithScene: true);
            decoy.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
            Physics.SyncTransforms();
            var shape = decoy.GetComponentsInChildren<Collider>().First(c => !c.isTrigger && c.attachedRigidbody);
            decoy.transform.position += mouth.center - shape.bounds.center;
            Physics.SyncTransforms();
            yield return Delay(.4f);
            Check("a loose item springs the trap and wastes the coating without poisoning anyone",
                trap.HasTriggeredVar.Value && !TrapCoat.Coated(trap) && Smears() == 0 && Plain(trap) &&
                Exercises.Mice.All(r => !TrapSnare.Poisoned(r) && !r.IsStunnedOrDead()));
            decoy.NetworkObject.Despawn();

            // 没人来治。把毒发时间调到最短的 20 秒，从夹中算起到点就死。
            Exercises.PoisonSeconds = PoisonClock.Range.Min;
            Room.Select(Course.Traps);
            yield return Delay(.85f);
            trap = Exercises.PracticeTrap;
            yield return CoatPracticeTrap(chef, interrupt: false);
            caughtAt = rat.NetworkManager.ServerTime.Time;
            Exercises.TrapG();
            yield return Delay(.65f);
            Check("the host's shorter timer applies to the next catch", TrapSnare.Poisoned(rat) &&
                TrapView.PoisonLeft(rat) is > 18.5f and <= 20f);
            Exercises.TrapT();
            until = Time.time + 24f;
            while (rat.RatStateVar.Value != RatController.RatState.Dead && Time.time < until)
                yield return null;
            double died = rat.NetworkManager.ServerTime.Time - caughtAt;
            yield return Delay(.5f);
            Check($"with no treatment the rat dies when the timer runs out ({died:F2}s after the catch)",
                rat.RatStateVar.Value == RatController.RatState.Dead && died is > 19.8 and < 21.2 &&
                !TrapSnare.Poisoned(rat) && !TrapView.Attached(rat) && rat.GetPoisonAmount() == 0 && CareHint.Injury == null &&
                Exercises.Mice.Skip(1).All(r => r.RatStateVar.Value == RatController.RatState.Normal));
        }
        finally
        {
            Exercises.PoisonSeconds = PoisonClock.DefaultSeconds;
            TrapProbe.Down = TrapProbe.Up = null;
            DrillInput.Move = null;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.45f);
        Check("leaving the lesson removes the bottle, the smear and the tint", !Exercises.PracticeTrap &&
            !Exercises.TrapBottle && Smears() == 0 && Exercises.Mice.All(r => !TrapSnare.Poisoned(r) && !TrapView.Attached(r)));
    }
}
