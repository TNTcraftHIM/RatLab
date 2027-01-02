using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 独立验收。最后一次交付会按原版销毁唯一的药片，不能在常规巡览中运行。
    private static IEnumerator CheckCoffeeStations()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        if (!Room.HasArg("-ratlab-verify") || !Room.HasArg("-ratlab-coffee-check") || !Room.Silent ||
            !Round.Active || !game.InTestModeVar.Value || !game.IsHost || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Check("coffee requires isolated muted local practice", false);
            yield break;
        }
        Restaurant.Apply(0);
        var machine = Object.FindAnyObjectByType<CoffeeMachineInteractable>();
        var marker = Object.FindAnyObjectByType<SleepingPill>();
        var pill = marker ? marker.GetComponent<PickUpInteractable>() : null;
        var root = GameObject.Find("moccamaster");
        var outlet = GameObject.Find("Outlet (12)");
        var plug = GameObject.Find("PlugWithCord (2)");
        var pan = GameObject.Find("soup_pan");
        var owners = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(game, "goalToObject");
        if (!machine || !machine.IsSpawned || machine.IsCompleted || !pill || !pill.IsSpawned || pill.HeldBy ||
            !pill.IsOwner || pill.LastHeldBy is not null || !root || !plug || !outlet || !pan ||
            !owners.TryGetValue(GameGoal.SleepingPill, out var owner) || !ReferenceEquals(owner, machine))
        {
            Check("coffee native object, outlet and untouched pill", false);
            yield break;
        }
        var input = machine.transform.Find("PillCollider").GetComponent<Collider>();
        var wire = plug.GetComponentInChildren<CordMaker>().transform;
        var end = wire.GetChild(wire.childCount - 1);
        var original = new Transform[] { root.transform, outlet.transform, plug.transform, wire, end, machine.transform, pan.transform }
            .Select(t => (Item: t, Home: new Pose(t.position, t.rotation))).ToArray();
        var respawn = pill.GetComponent<RespawnIfBelowMap>();
        Vector3 Spawn() => AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos");
        var home = Spawn();
        var saved = LayoutGoals();
        var inputBefore = DrillInput.Move;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        int Plan(int station, int site) => Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n))
            .First(layout => Seating.Site(layout, station) == site);
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Layout);
            yield return Delay(.35f);
            LayoutGoals(new[] { (int)GameGoal.SleepingPill, (int)GameGoal.RingBell });
            foreach (int site in new[] { 19, 20, 21 })
            {
                int plan = Plan(7, site);
                Restaurant.Apply(plan);
                yield return Delay(.35f);
                var destination = Restaurant.Place(site);
                var delta = destination - original[0].Home.position;
                bool attached = original.Take(6).All(e => Near(e.Item.position, e.Home.position + delta) &&
                    Quaternion.Angle(e.Item.rotation, e.Home.rotation) < .1f);
                string label = Restaurant.SiteName(site);
                Room.Trace($"Coffee {site} layout={Restaurant.Layout} goal={machine.transform.position:F4} " +
                    $"root={root.transform.position:F4} outlet={outlet.transform.position:F4} end={end.position:F4}");
                Check($"coffee {site} one native owner, plug, trigger and cord", attached && Restaurant.Layout == plan &&
                    input.enabled && input.transform.IsChildOf(root.transform) &&
                    outlet.GetComponent<Electrocuter>().TriggerCollider.enabled &&
                    root.GetComponentsInChildren<MeshRenderer>().All(r => !r.forceRenderingOff) &&
                    !machine.CanBeInteractedBy(rat) && !machine.IsCompleted && ReferenceEquals(owners[machine.GameGoal], machine));
                Check($"coffee {site} in both views, pill detour only on Tab", machine.GameGoal.GetGoalLocation() == Restaurant.Room(site) &&
                    screen.TodoText.text == screen.GetGoalsText() && screen.TodoText.text.Contains(label) &&
                    screen.TodoText.text.Contains(PlanElement.GetGoalText(machine.GameGoal, true, true)) &&
                    screen.PlanParent.GetComponentsInChildren<PlanElement>(true)
                        .Any(e => e.MyGoal == GameGoal.SleepingPill && StationHint(e, e.MyGoal, plan)));
                if (site == 20)
                {
                    CoffeeStart(rat, destination + new Vector3(.0074f, -.0595f, .50f), Vector3.back);
                    yield return Delay(.28f);
                    RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
                    yield return Delay(.35f);
                    CheckScoutTarget(rat, screen);
                    var pin = screen.GetAlertWithId("ratlab-goal-" + machine.GameGoal);
                    Check("coffee scout pin follows the real interaction component", pin && Near(pin.WorldPos, machine.transform.position));
                    RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
                    yield return Delay(.25f);
                }
            }
            Restaurant.Apply(0);
            yield return Delay(.25f);
            Check("coffee returns with wiring, pot and untouched pill", original.All(e =>
                Near(e.Item.position, e.Home.position) && Quaternion.Angle(e.Item.rotation, e.Home.rotation) < .1f) &&
                Near(Spawn(), home) && Vector3.Distance(pill.transform.position, home) < .10f);

            foreach (int site in new[] { 22, 24, 23 })
            {
                int plan = Plan(8, site);
                Restaurant.Apply(plan);
                yield return Delay(.5f);
                var point = Restaurant.Place(site);
                var start = site switch
                {
                    23 => new Vector3(-11.79f, 0, -5.66f),
                    24 => new Vector3(-.82f, 0, -20.70f),
                    _ => new Vector3(34.602f, .0046f, -12.20f)
                };
                var goal = site switch
                {
                    23 => new Vector3(-11.79f, .8406f, -6.395f),
                    24 => new Vector3(-1.540f, .3827f, -20.70f),
                    _ => start
                };
                var face = site == 24 ? Vector3.left : Vector3.back;
                Check($"pill {site} resting pose and respawn", Restaurant.Layout == plan &&
                    Near(Spawn(), site == 22 ? home : point) && Vector3.Distance(pill.transform.position, point) < .10f);
                Check($"pill {site} only needs a hint outside the nest", screen.PlanParent.GetComponentsInChildren<PlanElement>(true)
                    .Any(e => e.MyGoal == GameGoal.SleepingPill && StationHint(e, e.MyGoal, plan)));
                CoffeeStart(rat, start, face);
                yield return Delay(.24f);
                if (site != 22)
                    yield return CoffeeLeg($"pill {site}", rat, null, goal, .155f, site == 24);
                foreach (var wait in LayoutDrills.Aim(rat, pill, face))
                    yield return wait;
                bool seen = CoffeeStanding(rat, goal) && LayoutDrills.Selected(rat, pill);
                Room.Trace($"Pill {site} actual={pill.transform.position:F4} eye={rat.FirstPersonCameraPosition.position:F4} selected={seen}");
                Check($"pill {site} can be picked up from the landing", seen);
                if (site == 23)
                {
                    if (!seen)
                        yield break;
                    pill.StartInteract(rat);
                    yield return Delay(.16f);
                }
            }
            Check("pickup binds both ends", rat.HeldObject == pill && pill.HeldBy == rat);
            if (rat.HeldObject != pill)
                yield break;

            foreach (int site in new[] { 21, 20 })
            {
                int plan = Plan(7, site);
                Restaurant.Apply(plan);
                Restaurant.Apply(plan);
                yield return Delay(.15f);
                Check($"coffee {site} retained pill through reshuffle", Restaurant.Layout == plan &&
                    rat.HeldObject == pill && pill.HeldBy == rat && !machine.IsCompleted);
                var target = Restaurant.Place(site) + new Vector3(.0074f, -.0595f, .50f);
                if (site == 21)
                {
                    CoffeeStart(rat, new Vector3(-3.62f, 0, -1.28f), Vector3.left);
                    yield return Delay(.24f);
                    yield return CoffeeLeg("kitchen counter", rat, pill, new Vector3(-4.51f, 1.1415f, -1.28f), .155f, sprint: true);
                    yield return CoffeeLeg("kitchen past pans", rat, pill, new Vector3(-5.24f, 1.1415f, -1.28f));
                }
                else
                {
                    CoffeeStart(rat, new Vector3(4.16f, 0, -9.12f), Vector3.back);
                    yield return Delay(.24f);
                    yield return CoffeeLeg("bar crate", rat, pill, new Vector3(4.16f, .4207f, -9.97f), .155f);
                    yield return CoffeeLeg("bar cabinet", rat, pill, new Vector3(3.19f, 1.394f, -9.97f), .285f, sprint: true);
                    yield return CoffeeLeg("bar past board", rat, pill, new Vector3(3.19f, 1.394f, target.z));
                }
                yield return CoffeeLeg($"coffee {site} approach", rat, pill, target);
                foreach (var wait in LayoutDrills.Aim(rat, machine, Vector3.back))
                    yield return wait;
                bool chosen = CoffeeStanding(rat, target) && rat.HeldObject == pill && pill.HeldBy == rat &&
                    LayoutDrills.Selected(rat, machine);
                bool prompt = screen.InteractElements.Any(row => row && row.isActiveAndEnabled && row.Enable &&
                    row.InteractText.text == machine.GetText(rat));
                Room.Trace($"Coffee {site} selected={chosen} prompt={prompt} eye={rat.FirstPersonCameraPosition.position:F3} " +
                    $"port={input.bounds.center:F3} held={rat.HeldObject?.ItemId}");
                Check($"coffee {site} live prompt after carrying to the machine", chosen && prompt);
                if (site == 20 && chosen && prompt)
                {
                    var hand = pill.transform.position;
                    string smoke = PrefabManager.instance.SmokeEatParticlesPrefab.name + "(Clone)";
                    var previous = GameObject.Find(smoke);
                    machine.StartInteract(rat);
                    // 原版在销毁药片前，同步以药片的世界坐标发出烟雾和 SmokePuff。
                    var puff = GameObject.Find(smoke);
                    Check("coffee consumes pill at the new location with native smoke", puff && puff != previous &&
                        Near(puff.transform.position, hand) && Vector3.Distance(hand, input.bounds.center) < .75f);
                    yield return Delay(.55f);
                }
            }
            Check("native coffee completed by this mouse, unique pill consumed", machine.IsCompleted &&
                game.GoalIsCompleteNow(machine.GameGoal) && machine.CompletedBy == rat &&
                !rat.HeldObject && (!pill || !pill.IsSpawned) && !Object.FindAnyObjectByType<SleepingPill>());
            int next = Plan(8, 24);
            Restaurant.Apply(next);
            Check("consumed pill does not invalidate the next layout", Restaurant.Layout == next &&
                machine.IsCompleted && !Object.FindAnyObjectByType<SleepingPill>());
        }
        finally
        {
            DrillInput.Move = inputBefore;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = false;
            LayoutInput.Jump = AnnexInput.Release = false;
            Restaurant.Apply(0);
            LayoutGoals(saved);
            Room.Select(Course.Sprint);
        }
        Check("coffee reset keeps native completion and restores all moved roots", machine.IsCompleted &&
            original.All(e => e.Item && Near(e.Item.position, e.Home.position) &&
                Quaternion.Angle(e.Item.rotation, e.Home.rotation) < .1f));
    }

    // 只把鼠布置在每条接近路线的地面起点。原版 TeleportTo 也会同步持物，之后只给移动和跳跃输入。
    private static void CoffeeStart(RatController rat, Vector3 feet, Vector3 direction)
    {
        var cc = rat.CharacterController;
        float height = cc.transform.position.y - cc.bounds.min.y;
        rat.TeleportTo(feet + Vector3.up * (height + .012f), Quaternion.LookRotation(direction));
        Physics.SyncTransforms();
    }

    private static bool CoffeeStanding(RatController rat, Vector3 feet) =>
        rat.CanControlCharacter() && rat.InFirstPersonVar.Value && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.GetCurrentTeleport() && rat.CharacterController.isGrounded &&
        LayoutDrills.Flat(rat.CharacterController.bounds.center - feet).magnitude < .085f &&
        Mathf.Abs(rat.CharacterController.bounds.min.y - feet.y) < .04f;

    private static IEnumerator CoffeeLeg(string name, RatController rat, PickUpInteractable held, Vector3 target,
        float run = 0, bool low = false, bool sprint = false)
    {
        var cc = rat.CharacterController;
        var tick = new WaitForFixedUpdate();
        var start = cc.bounds.center;
        var previous = start;
        var face = LayoutDrills.Flat(target - start).normalized;
        bool requested = false, air = false, released = false, arrived = false;
        int steps = 0;
        float peak = cc.bounds.min.y, jump = peak, maxStep = 0;
        try
        {
            DrillInput.PressSprint = DrillInput.HoldSprint = sprint;
            for (; steps < 265; steps++)
            {
                var current = cc.bounds.center;
                float y = cc.bounds.min.y;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(current, previous));
                previous = current;
                peak = Mathf.Max(peak, y);
                if (!rat.CanControlCharacter() || rat.GetCurrentTeleport() || rat.IsHeldByChef || rat.IsStunnedOrDead() ||
                    rat.HeldObject != held || (held && held.HeldBy != rat) || maxStep > .16f || y < -.08f)
                    break;
                var delta = LayoutDrills.Flat(target - current);
                var velocity = LayoutDrills.Flat(rat.Velocity);
                if (requested && !cc.isGrounded)
                {
                    LayoutInput.Jump = false;
                    air |= y - jump > .08f;
                    if (low && !released && y - jump >= .40f)
                        released = AnnexInput.Release = true;
                }
                if (air && cc.isGrounded && Mathf.Abs(y - target.y) > .045f)
                    break;
                if (cc.isGrounded && delta.magnitude < .045f && velocity.magnitude < .009f)
                {
                    arrived = true;
                    break;
                }
                if (run > 0 && !requested && cc.isGrounded && Vector3.Dot(current - start, face) >= run)
                {
                    requested = LayoutInput.Jump = true;
                    jump = y;
                    Room.Trace($"Coffee {name} takeoff={current:F4} speed={velocity.magnitude:F4} sprint={rat.IsSprinting}");
                }
                var basis = GameCamera.instance.transform;
                var desired = delta - velocity * 2.5f;
                var heading = desired.normalized;
                DrillInput.Move = desired.magnitude < .018f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                        Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                yield return tick;
            }
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
            DrillInput.PressSprint = DrillInput.HoldSprint = false;
            DrillInput.ReleaseSprint = sprint;
            LayoutInput.Jump = AnnexInput.Release = false;
        }
        yield return Delay(.17f);
        DrillInput.ReleaseSprint = false;
        Room.Trace($"Coffee {name} from={start:F3} to={cc.bounds.center:F3} goal={target:F3} steps={steps} " +
            $"peak={peak:F3} maxStep={maxStep:F3} jumped={air} released={released}");
        Check(name + " reached by normal movement", arrived && CoffeeStanding(rat, target) &&
            (run == 0 || (air && (!low || released))) && rat.HeldObject == held && (!held || held.HeldBy == rat));
    }
}
