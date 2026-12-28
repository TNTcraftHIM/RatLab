using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckStrongman()
    {
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.Select(Course.Strongman);
            yield return Delay();
            var rat = Exercises.Mice[0];
            var cheese = rat.HeldObject;
            var meal = cheese ? cheese.GetComponent<RatEatable>() : null;
            bool ready = meal && meal.IsSpawned && !meal.InstantlyEat && meal.CanBeInteractedBy(rat);
            Check("default prices are 35 for a rush and 5 for a held pull",
                Tuning.Current.StrongCost == 35 && Tuning.Current.PullCost == 5);
            Check("the default chef shove is 3.5 metres", Plugin.ShoveTenths == 35);
            Check("O starts with a timed meal, full hunger and no strength", ready && rat.IsControlled &&
                rat.HungerAmountVar.Value == 1 && HunterLabel(Words.JobName(Job.Strongman)) &&
                Jobs.State(rat) is { Job: Job.Strongman, Energy: 0, Wait: 0 });
            if (!ready)
                yield break;

            // 原生右键交互由服务器读条。中断或丢弃不能获得力量，空手也要检查储备。
            meal.StartInteract(rat);
            yield return Delay(.28f);
            Check("starting to eat earns nothing", rat.GetCurrentInteractable() == meal &&
                meal.FillAmountVar.Value is > 0 and < 1 && Jobs.State(rat).Energy == 0);
            Snapshot("strongman-eating");
            meal.StopInteract(rat);
            cheese.Drop(rat);
            rat.TauntServerRpc();
            yield return Delay(.2f);
            Check("cancelled meal and empty reserve cannot start a rush", !meal.IsTimingVar.Value &&
                !rat.HeldObject && meal.IsSpawned && Jobs.State(rat) is { Energy: 0, Wait: 0 });
            cheese.StartInteract(rat);
            float charge = Mathf.Min(100, meal.FoodAmount * 100);
            meal.StartInteract(rat);
            float limit = Time.time + meal.InteractionTime + 1;
            while (meal && meal.IsSpawned && Time.time < limit)
                yield return null;
            yield return Delay(.22f);
            Room.Trace($"Strongman timed meal charge={charge:F2} reserve={Jobs.State(rat).Energy:F2}");
            Check("finishing the original meal at full hunger fills one reserve", (!meal || !meal.IsSpawned) &&
                !rat.HeldObject && rat.HungerAmountVar.Value == 1 && charge == 100 &&
                Jobs.State(rat).Energy == charge && LocalView.TryGetState(rat, out var state) && state.Energy == charge);
            Snapshot("strongman-ready");
            Exercises.StrengthG();
            yield return Delay(.15f);
            rat.TauntServerRpc();
            Check("holding a snack blocks a fully funded rush", rat.HeldObject &&
                Jobs.State(rat) is { Energy: 100, Wait: 0 });
            yield return EatStrengthCube(rat);
            Check("a second meal cannot overfill the reserve", Jobs.State(rat).Energy == 100);
            yield return CheckStrengthPush(rat);
            yield return CheckStrengthToss(rat);

            // 满储备冲两次应剩 30，吃一块加 50，再冲一次剩 45。饱食变化本身不结算力量。
            rat.ChangeHungerAmountServerRpc(-.75f);
            rat.ChangeHungerAmountServerRpc(.125f);
            Check("changing hunger without eating cannot grant strength", rat.HungerAmountVar.Value == .375f &&
                Jobs.State(rat).Energy == 30);
            Exercises.StrengthG();
            yield return Delay(.12f);
            yield return EatStrengthCube(rat);
            Check("instant food works during cooldown without resetting it", Jobs.State(rat) is { Energy: 80, Wait: > 0 });
            yield return CheckStrengthRun(rat);
            Exercises.StrengthG();
            yield return Delay(.12f);
            yield return EatStrengthCube(rat);
            Check("the outgoing round still owns its food and cooldown", Jobs.State(rat) is { Energy: 95, Wait: > 0 });
            Room.Select(Course.Strongman);
            yield return Delay(.3f);
            Check("restarting O clears the reserve, cooldown and step", !PrepCounter.Root && !Exercises.LaunchAlly &&
                Jobs.State(rat) is { Energy: 0, Wait: 0 } && rat.HeldObject);
            yield return CheckStrengthWall(rat);
            yield return CheckShoveWall(rat);
        }
        finally
        {
            DrillInput.Move = null;
            DrillInput.PressTaunt = false;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator EatStrengthCube(RatController rat)
    {
        var cube = rat.HeldObject ? rat.HeldObject.GetComponent<RatEatable>() : null;
        if (!cube || !cube.IsSpawned || !cube.InstantlyEat || !cube.CanBeInteractedBy(rat))
        {
            Check("G places an instant snack in the rat's hands", false);
            yield break;
        }
        float reserve = Jobs.State(rat).Energy, hunger = rat.HungerAmountVar.Value, amount = cube.FoodAmount;
        cube.StartInteract(rat);
        yield return Delay(.2f);
        float expected = Mathf.Min(100, reserve + amount * 100);
        Check($"one instant meal at reserve {reserve} feeds and charges once", !rat.HeldObject &&
            (!cube || !cube.IsSpawned) && rat.HungerAmountVar.Value == Mathf.Min(1, hunger + amount) &&
            Jobs.State(rat).Energy == expected && LocalView.TryGetState(rat, out var state) && state.Energy == expected);
    }

    private static IEnumerator CheckStrengthPush(RatController rat)
    {
        var chef = Exercises.Chef;
        var passenger = Exercises.Mice[2];
        var grip = passenger.GetComponentInChildren<RatPickupInteractable>();
        grip.StartInteract(chef);
        yield return Delay(.6f);
        bool Held() => chef.HeldRat == passenger && passenger.IsHeldByChef;
        Check("chef holds a live passenger before impact", Held() && !Exercises.LaunchAlly);
        var start = rat.CharacterController.transform.position;
        var target = chef.CharacterController.transform.position;
        var ahead = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        DrillInput.PressTaunt = true;
        yield return null;
        DrillInput.PressTaunt = false;
        var cast = Jobs.State(rat);
        Check("F spends 35 once and starts five seconds of cooldown", cast is { Energy: 65, Cooldown: 5 } &&
            cast.Wait > 4.75f && !Jobs.Use(rat) && Jobs.State(rat).Energy == cast.Energy);
        bool kept = Held();
        float until = Time.fixedTime + .75f;
        var step = new WaitForFixedUpdate();
        while (Time.fixedTime < until)
        {
            yield return step;
            kept &= Held() && Jobs.State(chef).GripLock == 0;
        }
        float travel = Vector3.Dot(rat.CharacterController.transform.position - start, ahead);
        var displacement = chef.CharacterController.transform.position - target;
        float push = Vector3.Dot(displacement, ahead);
        float side = Vector3.Dot(displacement, Vector3.Cross(Vector3.up, ahead));
        Room.Trace($"Strongman impact run={travel:F3} push={push:F3} side={side:F3} held={kept}");
        Check("forward contact pushes the chef 3.5 metres and keeps both grip references",
            travel is > 1.1f and < 1.75f && push is > 3.35f and < 3.62f && Mathf.Abs(side) < .08f && kept);
        Snapshot("strongman-push");
        if (Held())
            grip.StartInteract(chef);
        var next = rat.GetComponentInChildren<RatPickupInteractable>();
        if (next.CanBeInteractedBy(chef))
            next.StartInteract(chef);
        Check("a pushed chef can immediately grab the strongman", chef.HeldRat == rat && rat.IsHeldByChef);
        if (chef.HeldRat == rat)
            next.DropRatServerRpc(new(rat), new(chef));
        yield return Delay(.2f);
    }

    private static IEnumerator CheckStrengthToss(RatController rat)
    {
        Exercises.StrengthT();
        yield return Delay(.4f);
        var ally = Exercises.Mice[1];
        var chef = Exercises.Chef.CharacterController.transform;
        var chefStart = chef.position;
        var start = ally.CharacterController.transform.position;
        var ahead = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        var pending = Jobs.State(rat);
        Check("T switches targets without refreshing F", Exercises.LaunchAlly && pending is { Energy: 65, Wait: > 0 } &&
            !Jobs.Use(rat) && Jobs.State(rat).Energy == pending.Energy);
        yield return Delay(pending.Wait + .15f);
        Check("the same reserve survives cooldown", Jobs.State(rat) is { Energy: 65, Wait: 0 });
        rat.TauntServerRpc();
        // 抬头跟拍，不改变发动时的水平朝向。
        rat.FirstPersonCameraPosition.LookAt(start + ahead + Vector3.up * .8f);
        var step = new WaitForFixedUpdate();
        float high = 0, until = Time.fixedTime + 1;
        bool pictured = false;
        while (Time.fixedTime < until)
        {
            yield return step;
            high = Mathf.Max(high, ally.CharacterController.transform.position.y - start.y);
            if (!pictured && high >= .95f)
            {
                pictured = true;
                Snapshot("strongman-toss");
            }
        }
        var offset = ally.CharacterController.transform.position - start;
        float travel = Vector3.Dot(offset, ahead);
        Room.Trace($"Strongman toss peak={high:F3} distance={travel:F3} landing={offset.y:F3}");
        Check("only the free ally arcs forward without stunning", high is > .9f and < 1.2f &&
            travel is > 1.45f and < 2.15f && !ally.IsStunnedOrDead() && ally.IsGroundedOrClimbing &&
            Vector3.Distance(chefStart, chef.position) < .05f && Jobs.State(rat) is { Energy: 30, Wait: > 0 });
        if (PrepCounter.Root)
            Check("the launched ally lands on the counter", offset.y > .35f &&
                Physics.Raycast(ally.CharacterController.bounds.center, Vector3.down, out var hit, .3f,
                    LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && hit.collider.gameObject == PrepCounter.Root);
        Snapshot("strongman-landing");
    }

    private static IEnumerator CheckStrengthRun(RatController rat)
    {
        // 留出刚才那条直道，移开台阶和两名目标。空地上仍须由原版嘲讽起步并自行刹停。
        Exercises.StrengthT();
        var chef = Exercises.Chef;
        var side = Exercises.Mice[1].CharacterController.transform.position;
        side.y = chef.CharacterController.transform.position.y;
        chef.TeleportTo(side + Vector3.forward * .6f, Quaternion.identity);
        yield return Delay(Jobs.State(rat).Wait + .16f);
        var start = rat.CharacterController.transform.position;
        var ahead = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        rat.TauntServerRpc();
        yield return Delay(.35f);
        var stop = rat.CharacterController.transform.position;
        yield return Delay(.18f);
        Room.Trace($"Strongman solo delta={stop - start:F3} ahead={ahead:F3}");
        Check("an empty lane gives two metres of forward motion and no drift",
            Vector3.Distance(stop - start, ahead * 2f) < .08f &&
            Vector3.Distance(rat.CharacterController.transform.position, stop) < .025f &&
            Jobs.State(rat) is { Energy: 45, Wait: > 0 });
    }

    private static IEnumerator CheckStrengthWall(RatController rat)
    {
        if (rat.HeldObject)
            rat.HeldObject.Drop(rat);
        Exercises.StrengthG();
        yield return EatStrengthCube(rat);
        var away = Exercises.ToWall();
        if (away == Vector3.zero)
        {
            Check("strongman can reach the restaurant wall", false);
            yield break;
        }
        // 从贴墙点退开一小段，让冲锋确实起步。比较控制器与同一面原生墙体的实际间距。
        var body = rat.CharacterController;
        rat.TeleportTo(body.transform.position + away * .25f, Quaternion.LookRotation(-away));
        yield return Delay(.25f);
        var origin = body.bounds.center;
        bool wall = Physics.Raycast(origin, -away, out var hit, .5f, LayerMask.GetMask("Default", "DontPush", "Cage"),
            QueryTriggerInteraction.Ignore);
        rat.TauntServerRpc();
        yield return Delay(.4f);
        float distance = Vector3.Dot(body.bounds.center - origin, -away);
        Room.Trace($"Strongman wall distance={distance:F3} gap={hit.distance - body.bounds.extents.x:F3}");
        Check("a real wall stops a moving rush before it passes through", wall && distance > .08f &&
            Mathf.Abs(distance + body.bounds.extents.x - hit.distance) < .07f &&
            Jobs.State(rat) is { Energy: 15, Wait: > 0 });

        // 撞墙后的余额不够再冲，但被抱时仍能用 F 拉扯，且不会重新开始冲锋冷却。
        var waiting = Jobs.State(rat).Wait;
        Exercises.StrengthY();
        yield return PressPullKey();
        var pulled = Jobs.State(rat);
        Room.Trace($"Strongman held after wall reserve={pulled.Energy:F0} wait={waiting:F3}->{pulled.Wait:F3}");
        Check("a held pull costs five even when the remaining reserve cannot cover a rush",
            rat.IsHeldByChef && Exercises.Chef.HeldRat == rat && pulled is { Energy: 10, Wait: > 0 } &&
            pulled.Wait <= waiting && !Jobs.Use(rat) && Jobs.State(rat).Energy == 10);
    }

    private static IEnumerator CheckShoveWall(RatController rat)
    {
        Room.Select(Course.Strongman);
        yield return Delay(.4f);
        rat.HeldObject.Drop(rat);
        Exercises.StrengthG();
        yield return EatStrengthCube(rat);
        var chef = Exercises.Chef;
        var body = chef.CharacterController;
        var origin = body.bounds.center;
        var ahead = LayoutDrills.Flat(rat.FirstPersonCameraPosition.forward).normalized;
        var wall = new GameObject("Practice shove doorway and thin blocker");
        try
        {
            wall.transform.SetPositionAndRotation(origin + ahead * (body.bounds.extents.x + .81f), Quaternion.LookRotation(ahead));
            // 先经过比胶囊略宽的门洞，再碰 2 厘米厚的隔板。门柱不能把居中通过的厨师拦在洞口。
            foreach (float side in new[] { -1f, 1f })
            {
                var jamb = wall.AddComponent<BoxCollider>();
                jamb.center = new Vector3(side * (body.bounds.extents.x + body.skinWidth + .30f), 0, -.65f);
                jamb.size = new Vector3(.50f, 3f, .02f);
            }
            wall.AddComponent<BoxCollider>().size = new Vector3(2f, 3f, .02f);
            Physics.SyncTransforms();
            rat.TauntServerRpc();
            yield return Delay(.4f);
            var stop = body.bounds.center;
            float travel = Vector3.Dot(stop - origin, ahead);
            wall.SetActive(false);
            yield return Delay(.4f);
            Room.Trace($"Strongman thin wall travel={travel:F3} drift={Vector3.Distance(body.bounds.center, stop):F3}");
            Check("a chef passes through the doorway and stops at the thin wall without stored movement",
                travel is > .65f and <= .82f && Vector3.Distance(body.bounds.center, stop) < .025f &&
                Jobs.State(rat) is { Energy: 15, Wait: > 0 } && Jobs.State(chef).GripLock == 0);
        }
        finally
        {
            Object.Destroy(wall);
        }
    }
}
