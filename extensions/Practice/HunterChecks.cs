using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static bool TestingHunger { get; private set; }

    private static IEnumerator CheckHunters()
    {
        var previous = Session.Style;
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.StartHunters(ChefStyle.Bowler);
            yield return Delay(.7f);
            var chef = Exercises.Chef;
            var rat = Exercises.Mice[0];
            var grip = rat.GetComponentInChildren<RatPickupInteractable>();
            Check("bowler starts holding the live rat", chef.HeldRat == rat && rat.IsHeldByChef &&
                grip.CanBeInteractedBy(chef) && HunterLabel("投掷手"));
            if (chef.HeldRat == rat)
                grip.StartInteract(chef);
            Check("empty hands cannot start or spend a throw", !chef.IsHoldingItem &&
                !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef).Wait == 0);

            Room.StartHunters(ChefStyle.Bowler);
            yield return Delay(.7f);
            bool started = StartAim();
            if (started)
            {
                yield return Delay(.16f);
                Snapshot("bowler-aim");
                grip.StartInteract(chef);
                grip.StartInteract(chef);
            }
            yield return Delay(.65f);
            Check("dropping and regrabbing the same rat cancels without cost", started && !Bowling.Aiming && !EndAim() &&
                chef.HeldRat == rat && rat.IsHeldByChef && Jobs.State(chef).Wait == 0 &&
                !Exercises.Mice[1].IsStunnedOrDead());

            Room.StartHunters(ChefStyle.Bowler);
            yield return BowlingShot(PracticeBall.Live, miss: false);
            Room.Select(Course.Listening);
            yield return BowlingShot(PracticeBall.Live, miss: true);
            Room.HunterG();
            yield return BowlingShot(PracticeBall.Corpse, miss: false);
            Room.HunterG();
            yield return BowlingShot(PracticeBall.Poison, miss: true);
            Room.Select(Course.Listening);
            yield return BowlingShot(PracticeBall.Poison, miss: false);
            foreach (var kind in new[] { PracticeBall.Gun, PracticeBall.Cheese })
            {
                Room.HunterG();
                yield return BowlingShot(kind, miss: true);
                Room.Select(Course.Listening);
                yield return BowlingShot(kind, miss: false);
            }
            Room.HunterG();
            Check("G returns from cheese to a live rat", Exercises.Ball == PracticeBall.Live && chef.HeldRat == rat);
            yield return CheckShepherd();
        }
        finally
        {
            DrillInput.Move = null;
            DrillInput.PressUse = false;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = DrillInput.PressTaunt = false;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.4f);
        Check("leaving hunters clears identity, poison, stun and warning", !Shepherd.Recruited &&
            !GameObject.Find("RatLab · 保龄球") && !Exercises.Chef.IsHoldingItem &&
            Exercises.Mice[0].IsControlled && Exercises.Mice.All(r => !r.IsPoisoned && !r.IsStunnedOrDead() &&
                Jobs.State(r).MoleOwnerPlusOne == 0) && GameManager.instance.InTestModeVar.Value);
    }

    private static bool StartAim()
    {
        DrillInput.PressSprint = DrillInput.HoldSprint = true;
        bool fired = LocalView.ActionPressed();
        DrillInput.PressSprint = false;
        return !fired && Bowling.Aiming;
    }

    private static bool EndAim()
    {
        DrillInput.HoldSprint = false;
        DrillInput.ReleaseSprint = true;
        bool released = LocalView.ActionPressed();
        DrillInput.ReleaseSprint = false;
        return released && Room.TryChefSkill();
    }

    private static bool HunterShift()
    {
        DrillInput.PressSprint = true;
        bool pressed = LocalView.ActionPressed();
        DrillInput.PressSprint = false;
        return pressed && Room.TryChefSkill();
    }

    private static bool HunterLabel(string text)
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        return root && root.GetComponentsInChildren<TextMeshProUGUI>().Any(label => label.isActiveAndEnabled && label.text == text);
    }

    private static IEnumerator BowlingShot(PracticeBall kind, bool miss)
    {
        var chef = Exercises.Chef;
        var mice = Exercises.Mice;
        var ball = mice[0];
        var target = mice[1];
        bool poison = kind == PracticeBall.Poison, dead = kind == PracticeBall.Corpse;
        string sample = kind.ToString().ToLowerInvariant() + (miss ? " miss" : " hit");
        yield return Delay(.75f);
        bool reusable = kind is PracticeBall.Gun or PracticeBall.Cheese;
        var item = chef.HeldObject;
        var bottle = item as RatPoison;
        var body = item ? item.GetComponent<Rigidbody>() : null;
        var gun = item ? item.GetComponent<GunInteractable>() : null;
        var food = item ? item.GetComponent<RatEatable>() : null;
        int rounds = gun ? gun.BulletCountVar.Value : 0;
        float nutrition = food ? food.FoodAmount : 0;
        ulong itemId = item ? item.NetworkObjectId : 0;
        int uses = bottle ? bottle.UsesLeftVar.Value : 0;
        bool held = reusable ? item && item.IsSpawned && item.HeldBy == chef && body &&
            (kind == PracticeBall.Gun ? gun != null : nutrition > 0) :
            poison ? bottle && body && bottle.IsSpawned && uses > 0 && bottle.HeldBy == chef :
            chef.HeldRat == ball && ball.IsHeldByChef && (ball.RatStateVar.Value == RatController.RatState.Dead) == dead;
        Check($"{sample} starts with the intended original object", Exercises.Ball == kind && held && Bowling.Ready(chef) &&
            Jobs.State(chef) is { Style: ChefStyle.Bowler, Wait: 0, Cooldown: 0 } && !target.IsStunnedOrDead() && !target.IsPoisoned);
        if (!held)
            yield break;
        if (miss)
        {
            // 保留预先瞄准的方向，只把目标移到旁观鼠身旁。投掷仍由同一手位和准星起步。
            target.TeleportTo(mice[2].CharacterController.transform.position + Vector3.right * .3f, Quaternion.identity);
            Physics.SyncTransforms();
            yield return Delay(.14f);
        }
        Vector3 Position() => body ? body.worldCenterOfMass : ball.CharacterController.bounds.center;
        bool Attached() => item ? item.HeldBy == chef : ball.IsHeldByChef;
        double Now() => chef.NetworkManager.ServerTime.Time;
        var origin = Position();
        var goal = target.CharacterController.bounds.center;
        var eye = chef.CameraPositionTransform;
        var mode = body ? body.collisionDetectionMode : default;
        Room.Trace($"Bowl {sample} eye={eye.position:F3} forward={eye.forward:F3} hand={origin:F3} target={goal:F3} uses={uses}");
        // 手部还会随准星转动，和正式预览在同一帧读取原物的世界短边。
        var collider = reusable ? item.GetComponentInChildren<Collider>() : null;
        float itemRadius = 0;
        if (reusable)
        {
            var half = collider && !collider.isTrigger && collider.enabled ? collider.bounds.extents : Vector3.one * item.HoldRadius;
            itemRadius = Mathf.Clamp(Mathf.Min(half.x, Mathf.Min(half.y, half.z)), .025f, .12f);
        }
        bool aiming = StartAim();
        var line = GameObject.Find("RatLab · 保龄球")?.GetComponent<LineRenderer>();
        Check($"{sample} holds to preview before any spend", aiming && Attached() && line && line.enabled &&
            line.positionCount > 1 && Vector3.Distance(line.GetPosition(0), origin) < .05f &&
            line.transform.Find("落点") && line.transform.Find("范围") && Jobs.State(chef).Wait == 0);
        yield return Delay(.42f);
        Check($"{sample} holding keeps the original object and updates the arc", !LocalView.ActionPressed() &&
            Attached() && Bowling.Aiming && Jobs.State(chef).Wait == 0);
        var marker = line ? line.transform.Find("落点")?.GetComponent<LineRenderer>() : null;
        var ring = line ? line.transform.Find("范围")?.GetComponent<LineRenderer>() : null;
        Check($"{sample} tip and range are separate visible loops", marker && ring && marker != ring &&
            marker.enabled && ring.enabled && marker.loop && ring.loop && !marker.useWorldSpace && !ring.useWorldSpace);
        if (marker && ring && line.positionCount > 1)
        {
            var cam = GameCamera.instance.Cam;
            var depth = Vector3.Dot(marker.transform.position - cam.transform.position, cam.transform.forward);
            float diameter = (2 * marker.transform.localScale.x + marker.startWidth) /
                (2 * depth * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f));
            var end = line.GetPosition(line.positionCount - 1);
            // 练习场空投先碰平地，直击时用实际弧线终点与目标圆心间距独立复核接触半径。
            float expected = miss ? (poison ? .4f : reusable ? itemRadius : ball.CharacterController.bounds.extents.x) :
                Vector3.Distance(end, target.CharacterController.bounds.center);
            float radius = ring.transform.TransformVector(ring.GetPosition(0)).magnitude;
            Room.Trace($"Bowl {sample} dot={diameter:P2} depth={depth:F3} ring={radius:F3} expected={expected:F3}");
            Check($"{sample} fixed small solid tip at the center of the range", diameter is > .008f and < .013f &&
                marker.startWidth >= 2 * marker.transform.localScale.x &&
                Vector3.Distance(marker.transform.position, ring.transform.position) < .001f &&
                Vector3.Distance(marker.transform.position, end) < .021f);
            Check($"{sample} hollow ring matches the physical contact or splash", radius > 0 &&
                Mathf.Abs(radius - expected) < .002f && ring.startWidth > 0 && ring.startWidth < radius * .1f &&
                ring.endWidth == ring.startWidth && (!miss || Vector3.Dot(ring.transform.up, Vector3.up) > .99f));
        }
        Snapshot("bowl-" + kind + (miss ? "-miss" : ""));
        double start = Now();
        bool fired = EndAim();
        Check($"{sample} release commits once without cooldown", fired && Jobs.State(chef) is { Wait: 0, Cooldown: 0 } &&
            !EndAim() && !Room.TryChefSkill() && !Bowling.Aiming);
        if (!fired)
            yield break;

        // 原版先设 StunTimer 再写入 Stunned。同步读取起始秒数，避免下一个 Update 已扣一帧。
        int targetHits = 0, ballHits = 0;
        float targetStun = 0, ballStun = 0;
        void TargetChanged(RatController.RatState before, RatController.RatState after)
        {
            if (after != RatController.RatState.Stunned)
                return;
            targetHits++;
            targetStun = target.StunTimer;
        }
        void BallChanged(RatController.RatState before, RatController.RatState after)
        {
            if (after != RatController.RatState.Stunned)
                return;
            ballHits++;
            ballStun = ball.StunTimer;
        }

        // 仅观察实际同步位移，投掷的运动、碰撞和命中均由正式代码结算。
        double released = -1;
        float travel = 0, nearest = float.PositiveInfinity;
        bool bystander = false;
        float timeout = Time.realtimeSinceStartup + 4f;
        target.RatStateVar.OnValueChanged += TargetChanged;
        ball.RatStateVar.OnValueChanged += BallChanged;
        try
        {
            while (Now() < start + BowlingRules.Flight + .18 && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
                if (Attached())
                    continue;
                if (released < 0)
                    released = Now() - start;
                var point = Position();
                travel = Mathf.Max(travel, Vector3.ProjectOnPlane(point - origin, Vector3.up).magnitude);
                nearest = Mathf.Min(nearest, Vector3.Distance(point, goal));
                foreach (var rat in mice)
                    if (rat != target && (item || rat != ball))
                        bystander |= rat.IsPoisoned || rat.IsStunnedOrDead();
            }
        }
        finally
        {
            target.RatStateVar.OnValueChanged -= TargetChanged;
            ball.RatStateVar.OnValueChanged -= BallChanged;
        }
        Room.Trace($"Bowl {sample} release={released:F3} travel={travel:F3} nearest={nearest:F3} end={Position():F3} stuns={ballStun:F3}/{targetStun:F3} poison={target.IsPoisoned} uses={bottle?.UsesLeftVar.Value}");
        Check($"{sample} actual release and flight without cooldown", released >= 0 &&
            released < .25 && !chef.IsHoldingItem && !Attached() && travel > .45f &&
            !line && !marker && !ring && Jobs.State(chef) is { Wait: 0, Cooldown: 0 } && !bystander);
        if (poison)
        {
            Check($"{sample} bottle physics and charges", bottle.IsSpawned && bottle.IsOwner && !body.isKinematic &&
                body.collisionDetectionMode == mode && bottle.UsesLeftVar.Value == uses - (miss ? 0 : 1) &&
                bottle.LiquidRenderer.gameObject.activeSelf == (bottle.UsesLeftVar.Value > 0));
            Check($"{sample} original poison advances only on contact", targetHits == 0 &&
                target.IsPoisoned == !miss && (miss ? target.PoisonTimer == 0 : target.PoisonTimer > 0));
            if (miss)
            {
                bottle.StartInteract(chef);
                Check("missed bottle remains usable", bottle.HeldBy == chef && chef.HeldObject == bottle &&
                    Bowling.Ready(chef) && bottle.UsesLeftVar.Value == uses);
            }
        }
        else
        {
            float seconds = RatLab.Advanced.Plugin.ThrowStunTenths / 10f;
            Check($"{sample} victim receives the native 3.5-second default stun only on impact",
                seconds == 3.5f && !target.IsPoisoned && (miss ? targetHits == 0 : targetHits == 1 && targetStun == seconds));
            if (reusable)
            {
                Check($"{sample} leaves the original object intact and consumes nothing",
                    item && item.IsSpawned && item.NetworkObjectId == itemId && !item.HeldBy &&
                    body && !body.isKinematic && body.collisionDetectionMode == mode &&
                    (gun ? gun.BulletCountVar.Value == rounds : food && food.FoodAmount == nutrition));
                if (item && item.CanBeInteractedBy(chef))
                    item.StartInteract(chef);
                yield return Delay(.25f);
                Check($"{sample} can be picked up and aimed again with no cooldown",
                    item && chef.HeldObject == item && item.HeldBy == chef && Bowling.Ready(chef) &&
                    Jobs.State(chef) is { Wait: 0, Cooldown: 0 } && StartAim());
                DrillInput.HoldSprint = false;
                Bowling.CancelAim();
                yield break;
            }
            Check($"{sample} only a live projectile that hits is stunned",
                (dead || miss ? ballHits == 0 : ballHits == 1 && ballStun == seconds) &&
                (ball.RatStateVar.Value == RatController.RatState.Dead) == dead);
            if (!miss && !dead)
            {
                Snapshot("bowler-hit");
                yield return CheckBowlerCatch(chef, ball, target, seconds);
                float deadline = Time.time + Mathf.Max(ball.StunTimer, target.StunTimer) + .5f;
                while ((target.IsStunnedOrDead() || ball.IsStunnedOrDead()) && Time.time < deadline)
                    yield return null;
                Check("both live rats recover naturally", !target.IsStunnedOrDead() && !ball.IsStunnedOrDead());
            }
        }
    }

    private static IEnumerator CheckBowlerCatch(ChefController chef, RatController ball, RatController target, float seconds)
    {
        // 只提供向前、转头和一次原版使用键。先走近，再等到旧的两秒窗口已过才抓。
        var body = chef.CharacterController.transform;
        var start = body.position;
        float deadline = Time.time + seconds;
        float Gap() => Vector3.ProjectOnPlane(target.CharacterController.bounds.center - body.position, Vector3.up).magnitude;
        var step = new WaitForFixedUpdate();
        DrillInput.Move = Vector2.up;
        while (Time.time < deadline && Gap() > 1.2f && target.StunTimer > 0)
            yield return step;
        DrillInput.Move = Vector2.zero;
        var eye = chef.CameraPositionTransform;
        RatPickupInteractable pickup = null;
        while (Time.time < deadline && target.StunTimer > 0 && ball.StunTimer > 0)
        {
            eye.LookAt(target.CharacterController.bounds.center);
            yield return null;
            if (seconds - target.StunTimer <= 2.1f)
                continue;
            pickup = chef.PossibleInteractables.OfType<RatPickupInteractable>()
                .FirstOrDefault(p => (p.Rat == target || p.Rat == ball) && p.CanBeInteractedBy(chef));
            if (pickup)
                break;
        }
        float walked = Vector3.ProjectOnPlane(body.position - start, Vector3.up).magnitude;
        Room.Trace($"Bowl catch walked={walked:F3} gap={Gap():F3} reach={chef.MaxGrabDistance:F3} left={target.StunTimer:F3}/{ball.StunTimer:F3}");
        Check("bowler can walk into native grab range after the old two-second window",
            walked > .5f && pickup && !chef.IsHoldingItem && target.StunTimer > 0 && ball.StunTimer > 0);
        if (!pickup)
            yield break;
        DrillInput.PressUse = true;
        yield return null;
        DrillInput.PressUse = false;
        var caught = chef.HeldRat;
        Check("one Use grabs a stunned rat and the throw has no cooldown",
            caught && (caught == target || caught == ball) && caught.IsHeldByChef &&
            caught.RatStateVar.Value == RatController.RatState.Stunned && Jobs.State(chef) is { Wait: 0, Cooldown: 0 });
    }

    private static IEnumerator CheckShepherd()
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var chef = Exercises.Chef;
        var mice = Exercises.Mice;
        var mole = mice[0];
        Room.StartHunters(ChefStyle.Shepherd);
        yield return Delay(.65f);
        Check("shepherd begins with a live passenger", chef.IsControlled && chef.HeldRat == mole &&
            !Shepherd.Recruited && HunterLabel("牧羊人") && HunterLabel("策反并放走"));
        mole.StunClientRpc(1f);
        Check("stunned passenger is not recruited", !HunterShift() && !Room.TryChefSkill() &&
            !Shepherd.Recruited && chef.HeldRat == mole);
        mole.ReviveClientRpc();
        foreach (var other in mice.Skip(1))
            other.StunClientRpc(1f);
        Check("last eligible mouse cannot be recruited", !Room.TryChefSkill() && chef.HeldRat == mole &&
            !Shepherd.Recruited && Jobs.State(chef).Wait == 0);

        Room.StartHunters(ChefStyle.Shepherd);
        yield return Delay(.75f);
        ulong owner = Plugin.Seat(mole);
        int CaughtScore()
        {
            int count = 0;
            for (int i = 0; i < game.ScoreDatas.Count; i++)
                if (game.ScoreDatas[i].IsChefData)
                    count += game.ScoreDatas[i].GetValue(ScoreDataField_Chef.RatsCaught);
            return count;
        }
        int caught = CaughtScore();
        mole.HungerAmountVar.Value = .48f;
        bool recruited = HunterShift();
        Check("Shift recruits, releases both grip references and restores hunger without cage points", recruited &&
            !chef.HeldRat && !mole.IsHeldByChef && !mole.IsInCage() && CaughtScore() == caught &&
            mole.HungerAmountVar.Value == 1f && Shepherd.IsMole(owner));
        if (!recruited)
            yield break;
        yield return Delay(.75f);
        var state = Jobs.State(mole);
        Check("only the former passenger gets the mole role and personal report clock", mole == Exercises.Mole &&
            game.GetControlledPlayerController() == mole && mole.CanControlCharacter() && !chef.IsControlled &&
            state.Job == Job.Mole && state.Actor == mole.NetworkObjectId && state.MoleOwnerPlusOne == owner + 1 &&
            state.Wait == 0 && state.Cooldown == Tuning.Current.ChefCd && Jobs.State(chef).MoleOwnerPlusOne == owner + 1 &&
            mice.Skip(1).All(r => Jobs.State(r).Job != Job.Mole && !Shepherd.IsMole(Plugin.Seat(r))) &&
            HunterLabel("内鬼鼠") && !Jobs.Use(mole));
        Check("separate practice seats still share one local network connection",
            game.NetworkManagerReal.ConnectedClientsIds.Count == 1 && Plugin.Seat(chef) != owner &&
            Round.ControlledPlayer(Plugin.Seat(chef)) == chef &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r && r.OwnerClientId == chef.OwnerClientId));
        yield return CheckMoleHunger(mole, mice[1]);
        Snapshot("shepherd-mole");
        yield return CheckMoleReport(mole, chef, screen);
        if (chef.IsControlled)
            Room.HunterG();
        yield return CheckMoleFood();

        if (!chef.IsControlled)
            Room.HunterG();
        yield return Delay(.25f);
        var second = mice[1];
        var grip = second.GetComponentInChildren<RatPickupInteractable>();
        grip.StartInteract(chef);
        Check("second live passenger cannot replace the mole", chef.HeldRat == second && !HunterShift() &&
            !Room.TryChefSkill() && chef.HeldRat == second && Shepherd.IsMole(owner) && !Shepherd.CanRecruit &&
            Jobs.State(second).Job != Job.Mole);
        Room.HunterY();
        Check("chef Y with occupied hands keeps the current mole alive", !Exercises.MoleDown &&
            chef.HeldRat == second && Shepherd.IsMole(owner));
        yield return Delay(.65f);
        if (chef.HeldRat == second && grip.CanBeInteractedBy(chef))
            grip.StartInteract(chef);
        Check("chef can release the refused passenger", !chef.IsHoldingItem && !second.IsHeldByChef);
        if (chef.IsHoldingItem)
            yield break;

        double Deadline(RatController rat) => rat.NetworkManager.ServerTime.Time + Jobs.State(rat).Wait;
        double deadline = Deadline(mole);
        int round = Round.Id;
        ulong next = Plugin.Seat(second);
        Room.HunterY();
        yield return Delay(.3f);
        bool pending = Exercises.MoleDown && Exercises.Mole == mole && Shepherd.CanRecruit && Shepherd.IsMole(owner) &&
            !Shepherd.IsMole(next) && chef.HeldRat == second && second.IsHeldByChef && chef.IsControlled &&
            mole.ControllingClientIdVar.Value == Exercises.VesselSeat && Round.ControlledPlayer(owner) == mole &&
            Jobs.State(chef).Cue == Cue.MoleDown && Jobs.State(mole).Job == Job.Mole &&
            Jobs.State(second).Job == Job.None && System.Math.Abs(Deadline(mole) - deadline) < .01;
        Check("chef Y creates a real vacancy and holds a new rat without transferring the seat", pending);
        if (!pending)
            yield break;
        Exercises.ControlMole(true);
        bool stayed = game.GetControlledPlayerController() == chef && !mole.IsControlled;
        Room.HunterG();
        Room.HunterT();
        Check("neither direct control nor G or T follows the dead mole", stayed && chef.IsControlled &&
            game.GetControlledPlayerController() == chef && !mole.IsControlled && chef.HeldRat == second &&
            Round.Id == round && Exercises.MoleDown && HunterLabel("策反并放走"));

        // Recheck eligibility at Shift time, even after Y prepared a valid passenger.
        foreach (var other in mice.Skip(2))
            other.StunClientRpc(1f);
        Check("replacement still needs another free enemy at Shift", !HunterShift() &&
            chef.HeldRat == second && Shepherd.IsMole(owner) && !Shepherd.IsMole(next) &&
            System.Math.Abs(Deadline(mole) - deadline) < .01);
        yield return Delay(1.3f);
        bool replaced = HunterShift();
        Check("Shift transfers the one mole seat only after a successful release", replaced && Exercises.Mole == second &&
            Shepherd.IsMole(next) && !Shepherd.IsMole(owner) && !Shepherd.CanRecruit && !chef.HeldRat &&
            !second.IsHeldByChef && second.IsControlled && !chef.IsControlled && !mole.IsControlled &&
            mole.RatStateVar.Value == RatController.RatState.Dead && Jobs.State(mole).Job == Job.None &&
            Jobs.State(second).Job == Job.Mole && Jobs.State(chef).MoleOwnerPlusOne == next + 1 &&
            Jobs.State(chef).Cue != Cue.MoleDown && Round.Id == round && CaughtScore() == caught);
        if (!replaced)
            yield break;
        yield return Delay(.3f);
        var inherited = Jobs.State(second);
        Room.Trace($"Mole replacement {owner}->{next} deadline={deadline:F4}->{Deadline(second):F4} wait={inherited.Wait:F3}");
        Check("new mole inherits the old report deadline and cannot immediately report", inherited.Wait > 0 &&
            inherited.Cooldown == state.Cooldown && System.Math.Abs(Deadline(second) - deadline) < .01 &&
            MoleVision.TryRead(second, out var eye) && !Shepherd.Report(second, eye) && Jobs.State(chef).Wait == 0 &&
            HunterLabel("内鬼鼠"));
        Room.HunterG();
        bool watchingChef = chef.IsControlled && !second.IsControlled;
        Room.HunterG();
        yield return Delay(1.45f);
        Check("G follows only the new mole and no practice ghost steals control", watchingChef &&
            game.GetControlledPlayerController() == second && second.CanControlCharacter() && !mole.IsControlled &&
            !game.AllPlayerControllers.Any(p => p is GhostController && p.IsSpawned) &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r) && System.Math.Abs(Deadline(second) - deadline) < .01);

        Room.Select(Course.Listening);
        yield return Delay(.25f);
        Check("restarting shepherd restores the original four seats and clears replacement state",
            Round.Id != round && !Exercises.Mole && !Shepherd.Recruited && Shepherd.CanRecruit &&
            chef.IsControlled && chef.HeldRat == mole && !Exercises.MoleDown && Jobs.State(chef).Cue != Cue.MoleDown &&
            Session.LastReport.Count == 0 && mice.All(r => !r.IsStunnedOrDead() && Jobs.State(r).Job == Job.None &&
                Jobs.State(r).MoleOwnerPlusOne == 0 && Round.ControlledPlayer(Plugin.Seat(r)) == r));
        Check("a fresh shepherd run starts with a ready report", HunterShift() && Exercises.Mole == mole &&
            Jobs.State(mole).Wait == 0);
    }

    private static IEnumerator CheckMoleHunger(RatController mole, RatController other)
    {
        // 原版测试模式把所有鼠的自然扣减设为零。仅在已验证的单人副本中短暂恢复原生饥饿。
        var game = GameManager.instance;
        if (!Round.Active || !Room.HasArg("-ratlab-verify") || !game.InTestModeVar.Value)
        {
            Check("local isolation required for the hunger comparison", false);
            yield break;
        }
        float start = Time.time;
        float baseline = other.HungerAmountVar.Value;
        try
        {
            TestingHunger = true;
            game.InTestModeVar.Value = false;
            yield return Delay(.95f);
            float loss = baseline - other.HungerAmountVar.Value;
            float expected = (Time.time - start) / game.HungerTimeVar.Value;
            float moleLoss = 1f - mole.HungerAmountVar.Value;
            Room.Trace($"Mole hunger in normal play expected={expected:F6} control={loss:F6} recruit={moleLoss:F6}");
            Check("ordinary mouse loses hunger at the native rate", Round.Active && loss > 0 &&
                Mathf.Abs(loss - expected) < expected * .15f);
            Check("only the mole stays fed across native hunger ticks", moleLoss < loss / 2 &&
                moleLoss <= Time.deltaTime / game.HungerTimeVar.Value + .0001f);
        }
        finally
        {
            if (game && game.IsSpawned)
                game.InTestModeVar.Value = true;
            TestingHunger = false;
        }
    }

    private static IEnumerator CheckMoleReport(RatController mole, ChefController chef, GameScreen screen)
    {
        var mice = Exercises.Mice;
        var left = mice[1];
        var right = mice[2];
        var behind = mice[3];
        bool read = MoleVision.TryRead(mole, out var view);
        bool created = MoleVision.TryCreate(mole, view, out var sight);
        var cam = GameCamera.instance.Cam;
        Vector3 View(RatController rat) => cam.WorldToViewportPoint(rat.CharacterController.bounds.center);
        Room.Trace($"Mole eye={cam.transform.position:F3} heading={cam.transform.forward:F3} fov={view.Fov:F2} viewport={View(left):F3}/{View(right):F3}/{View(behind):F3}");
        Check("two visible mice in the real camera and one behind the observer", read && created &&
            view.Actor == mole.NetworkObjectId && VisibleRat(left) && VisibleRat(right) && View(behind).z < 0 &&
            sight.Seen(left) && sight.Seen(right) && !sight.Seen(behind));
        if (!read || !created)
            yield break;
        var wrong = view;
        wrong.Actor = left.NetworkObjectId;
        Check("another body or another sender cannot spend the report", !Shepherd.Report(mole, wrong) &&
            !Shepherd.Report(left, wrong) && Jobs.State(mole).Wait == 0 && Session.LastReport.Count == 0);

        // 同一个屏内目标，插入真实不透明碰撞面再撤走。检查原版可见点的遮挡和恢复。
        var wall = new GameObject("Practice sight blocker");
        try
        {
            var eye = mole.FirstPersonCameraPosition.position;
            var target = right.CharacterController.bounds.center;
            wall.transform.SetPositionAndRotation(Vector3.Lerp(eye, target, .68f), Quaternion.LookRotation(target - eye));
            wall.AddComponent<BoxCollider>().size = new Vector3(.48f, .55f, .04f);
            Physics.SyncTransforms();
            Check("on-screen mouse behind a solid collider is not reportable",
                Physics.Linecast(eye, target, out var hit, right.VisibilityCheckMask, QueryTriggerInteraction.Ignore) &&
                hit.collider.gameObject == wall && !sight.Seen(right) && sight.Seen(left));
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }
        Check("revealing the same mouse restores sight", sight.Seen(right));
        var points = new[] { left, right }.ToDictionary(r => r.NetworkObjectId, r => r.CharacterController.transform.position);
        double cast = chef.NetworkManager.ServerTime.Time;
        DrillInput.PressTaunt = true;
        yield return null;
        DrillInput.PressTaunt = false;
        yield return Delay(.25f);
        var reports = Session.LastReport;
        string Id(RatController rat) => $"ratlab-echo-{rat.NetworkObjectId}";
        Room.Trace($"Mole report owner={Plugin.Seat(mole)} actors={string.Join(",", reports.Select(c => c.Actor))} expected={left.NetworkObjectId},{right.NetworkObjectId} chef={chef.IsControlled} wait={Jobs.State(mole).Wait:F2}");
        Check("F queues one chef Echo per visible rat with one expiry", reports.Count == 2 &&
            reports[0].Actor != reports[1].Actor && reports[0].Start == reports[1].Start &&
            System.Math.Abs(reports[0].Start - cast - Listen.MarkerSeconds) < .2 &&
            reports.All(marker => marker.Kind == EffectKind.Echo && points.TryGetValue(marker.Actor, out var point) &&
                Vector3.Distance(point, new Vector3(marker.X, marker.Y, marker.Z)) < .05f));
        bool Marked(RatController rat)
        {
            var pin = screen.GetAlertWithId(Id(rat));
            return pin && pin.isActiveAndEnabled && pin.transform.localScale.x > .1f &&
                Vector3.Distance(pin.WorldPos, points[rat.NetworkObjectId]) < .05f;
        }
        Room.Trace($"Shepherd during report: markers={Marked(left)}/{Marked(right)} " +
            $"swap={Shepherd.CanSwap(chef)} label={HunterLabel("与内鬼换位")} reveal={Jobs.State(chef).BoostUntil:F2}");
        Check("chef sees swap during a successful report", chef.IsControlled && Shepherd.CanSwap(chef) &&
            HunterLabel("牧羊人") && HunterLabel("与内鬼换位"));
        Check("chef receives both native markers without a self or rear marker", chef.IsControlled &&
            Marked(left) && Marked(right) &&
            !screen.GetAlertWithId(Id(mole)) && !screen.GetAlertWithId(Id(behind)));
        screen.UpdateRatStats();
        Check("chef report excludes the mole without removing the physical body",
            GameManager.instance.RatCage.GetRatReport().FreeCount == 4 && screen.LatestRatReport.FreeCount == 3);
        Check("report cooldown belongs to the mole only", Jobs.State(mole).Wait > Tuning.Current.ChefCd - 1 &&
            Jobs.State(chef).Wait == 0 && !Shepherd.Report(mole, view) && reports.Count == 2);
        if (!chef.IsControlled)
            yield break;
        Snapshot("shepherd-report");
        Room.HunterG();
        yield return Delay(.2f);
        Check("switching back to the mole cannot reveal the chef markers", mole.IsControlled &&
            HunterLabel("内鬼鼠") && !screen.GetAlertWithId(Id(left)) && !screen.GetAlertWithId(Id(right)));
    }
}
