using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckSentryOptions()
    {
        const string title = "折返读条（秒）";
        const string english = "Return windup (s)";
        var windup = Skill("scarecrow.recall-windup");
        Pick("守望者");
        Require(UiProbe.Steps.Count == 4 && UiProbe.Steps[title] == 8 && UiProbe.Scales[title] == 10 &&
            Draw(title + "+") && windup.Value == 9, "the Warden pane raises the return windup by one tenth");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Tab == "Chef" && UiProbe.Pane == "Warden" &&
            UiProbe.Steps[english] == 9 && UiProbe.Scales[english] == 10 &&
            Draw(english + "-") && windup.Value == 8, "the English windup control keeps the same units and setting");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        windup.Value = 3;
        Require(!Draw(title + "-") && UiProbe.Steps[title] == 3, "the shortest windup is 0.3 s");
        windup.Value = 30;
        Require(!Draw(title + "+") && UiProbe.Steps[title] == 30, "the longest windup is 3.0 s");
        ResetEntry();
        Require(UiProbe.Pane == "守望者" && UiProbe.Steps[title] == 8 && windup.Value == 8,
            "resetting Warden restores the 0.8 s windup without leaving the pane");
    }

    private static void SentryTarget(RatController rat, float x, float y = 1.5f, float z = 0, int count = 2)
    {
        rat.VisibilityCheckPoints.Clear();
        rat.CharacterController.transform.position = new Vector3(x, y, z);
        for (int i = 0; i < count; i++)
            rat.VisibilityCheckPoints.Add(new Transform { position = new Vector3(x, y + .04f * i, z) });
    }

    private static void CheckSentry()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(7, 7);
        StartRound(Time.time + 1, new Job[7] { Job.Fighter, Job.None, Job.None, Job.None, Job.None, Job.None, Job.None },
            ChefStyle.Scarecrow);
        Require(LockedValues(Registered("Scarecrow").Key).SequenceEqual(new[] { 15, 16, 28, 8, 30 }),
            "the Warden sends duration, both speeds, return windup and the shared seven-rat cooldown");
        var rats = Game.RatControllers;
        Chef.CharacterController.transform.position = new Vector3(10);
        Chef.CharacterController.transform.forward = new Vector3(1);
        Chef.HeadTransform.position = new Vector3(10, 1);
        Chef.DefaultBodyPosition.position = new Vector3(10, 1);
        Chef.BodyTargetTransform.position = new Vector3(10, .5f);
        SentryTarget(Runner, 14, count: 1);
        SentryTarget(Fighter, 14);
        SentryTarget(Scout, 9);
        SentryTarget(Other, 20.25f);
        SentryTarget(rats[4], 11, z: 5);
        SentryTarget(rats[5], 11, y: 4);
        SentryTarget(rats[6], 14);
        rats[6].caged = true;
        int before = Bus.Sent.Count;
        float placement = Time.time;
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        var stand = KitchenCast(before, EffectKind.Scarecrow, Chef);
        Require(Decode<Cast>(stand).Yaw == 90, "the scarecrow retains its placement direction");
        Chef.CharacterController.transform.forward = new Vector3(-1);
        Chef.HeadTransform.position = new Vector3(30, 2);
        Chef.CharacterController.transform.position = new Vector3(30);
        Tick(placement + .125f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + .6d &&
            NoMark(Last(Fighter)) && Last(Chef).Cue == Cue.None && rats.Where(r => r != Fighter).All(r => Last(r).Cue == Cue.None),
            "only the free rat with two visible points in the original cone receives the fixed 0.6-second warning");
        var warning = Snapshot(Fighter);
        int signals = UiProbe.SentrySignals;
        float exposed = Time.time;
        for (int i = 1; i <= 4; i++)
            Tick(exposed + i * .125f);
        // 在截止前最后一拍遮住视线，只挡 62.5 毫秒，两端均落在实际采样点。
        Physics.CameraWallX = 12;
        Tick(exposed + .5625f);
        Require(Last(Fighter).Cue == Cue.None && UiProbe.SentrySignals == signals,
            "even the final sample before the deadline can clear exposure");
        Physics.CameraWallX = float.PositiveInfinity;
        Tick(exposed + .625f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + .6d &&
            UiProbe.SentrySignals == signals, "a single blocked sample cancels the old deadline and restarts the full warning");
        Tick(placement + 1.875f);
        Require(Last(Fighter).CueUntil == Time.time + .6d && UiProbe.SentrySignals == signals,
            "a long sampling gap cannot count as continuously watching a rat");
        Fighter.NetworkObjectId += 4000;
        Tick(placement + 2);
        Require(Last(Fighter).CueUntil == Time.time + .6d, "a replacement body cannot inherit the previous exposure");
        SentryTarget(Fighter, 9);
        SentryTarget(Runner, 13);
        Tick(placement + 2.125f);
        float first = Time.time;
        Require(Last(Fighter).Cue == Cue.None && Last(Runner).CueUntil == first + .6d,
            "switching the only visible rat updates both personal frames immediately");
        for (int step = 1; step <= 4; step++)
        {
            if (step == 2)
                SentryTarget(Scout, 15);
            Tick(first + step * .125f);
        }
        Require(Last(Runner).CueUntil == first + .6d && Last(Scout).CueUntil == first + .25d + .6d &&
            Effects(before, EffectKind.Alert).Length == 0 && UiProbe.SentrySignals == signals,
            "concurrent exposure is tracked independently without an early alarm");
        Tick(first + .6015625f);
        Require(Effects(before, EffectKind.Alert).Length == 0 && UiProbe.SentryTarget() == Runner.CharacterController.transform.position,
            "completing exposure beyond the bot's reach keeps the chase active without an alarm");
        SentryTarget(Runner, 11.8f);
        Tick(Time.time + .125f);
        var alarms = Effects(before, EffectKind.Alert);
        var holds = Effects(before, EffectKind.WardenHold);
        Require(alarms.Length == 7 && alarms.Select(m => m.Id).Distinct().Count() == 7 &&
            alarms.All(m => m.Cast.Actor == Chef.NetworkObjectId && m.Cast.Start == placement &&
                m.Cast.X == 10 && m.Cast.Y == 0 && m.Cast.Z == 0 && m.Cast.Yaw == 90) &&
            holds.Length == 7 && holds.All(m => m.Cast.Actor == Runner.NetworkObjectId && m.Cast.Start == placement) &&
            UiProbe.SentrySignals == signals + 1 && rats.All(r => Last(r).Cue == Cue.None) &&
            Last(Chef).Wait == placement + 30 - Time.time,
            "the alarm freezes the placement pose and one hold names the captured rat without altering cooldown");
        var hand = Runner.CharacterController.transform.position;
        Runner.PressTaunt();
        Require(Last(Runner) is { Job: Job.Fighter, BoostUntil: 0, Wait: 0, Struggle: 0 },
            "the suspended Brawler cannot trigger a burst or struggle against the robot");
        Runner.Velocity = new Vector3(1, -.3f);
        Runner.TapJump();
        Runner.PhysicsTick();
        Runner.Grab(Chef);
        Require(hand == Runner.AllVisuals.position && hand == Runner.CharacterController.transform.position &&
            !Runner.IsHeldByChef && !Chef.HeldRat && Runner.pickup.grabs == 0 && Runner.CanControlCharacter() &&
            Runner.Velocity == Vector3.zero && Runner.NativeJumps == 0 && !Runner.IsSprinting,
            "a distant chef cannot claim a suspended rat and the robot owns no real grip");
        for (int i = 0; i < 12; i++)
            Tick(Time.time + .125f);
        Require(Effects(before, EffectKind.Alert).Length == 7 && UiProbe.SentrySignals == signals + 1 &&
            UiProbe.Patrol == null && UiProbe.SentryTarget() == null && Effects(before, EffectKind.WardenHold).Length == 7,
            "the stopped robot cannot switch targets or repeat the warning while holding a rat");
        Chef.CharacterController.WorldExtents = new Vector3(.3f, .9f, .3f);
        Chef.CharacterController.transform.position = new Vector3(11.5f);
        var eye = Chef.CameraPositionTransform;
        eye.position = Chef.CharacterController.bounds.center;
        eye.forward = (Runner.CharacterController.bounds.center - eye.position).normalized;
        Physics.Wall = true;
        Runner.Grab(Chef);
        Physics.Wall = false;
        Require(!Chef.HeldRat && Runner.pickup.grabs == 0, "a wall blocks the handoff at close range");
        int handoff = Bus.Sent.Count;
        Runner.Grab(Chef);
        var dismissed = Effects(before, EffectKind.WardenEnd);
        Require(RefreshedAllPeers(handoff), "a manual handoff immediately refreshes each guest once");
        Require(Chef.HeldRat == Runner && Runner.IsHeldByChef && Runner.pickup.grabs == 1 &&
            !UiProbe.ChefDouble() && dismissed.Length == 7 && Last(Chef).BoostUntil == 0 && Last(Chef).Wait > 0 &&
            dismissed.All(m => m.Cast.Actor == Chef.NetworkObjectId && m.Cast.Start == placement),
            "one native grab transfers the original rat and retires the correct robot for every peer");
        Runner.PressTaunt();
        Require(Last(Runner).Struggle == 1 && Chef.HeldRat == Runner,
            "the first real struggle press works immediately after the human takes over");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Fighter.NetworkObjectId -= 4000;
        Time.time = placement + .125f;
        AsGuest(Fighter, messages =>
        {
            Require(Decode<Frame>(UiProbe.LocalFrame).Cue == Cue.Watched && NoMark(Decode<Frame>(UiProbe.LocalFrame)),
                "the guest accepts the personal exposure cue without a position");
            messages.Inject(0, stand);
            messages.Inject(Scout.OwnerClientId, alarms[0].Bytes);
            Require(UiProbe.SentrySignals == signals + 1, "a peer cannot announce a scarecrow alarm");
            messages.Inject(0, alarms.Single(m => m.Id == Fighter.OwnerClientId).Bytes);
            Require(UiProbe.SentrySignals == signals + 2, "the guest receives the server event used to switch on the red eyes");
            Runner.CharacterController.transform.position = Vector3.zero;
            messages.Inject(0, holds.Single(m => m.Id == Fighter.OwnerClientId).Bytes);
            Require(Runner.CharacterController.transform.position == hand, "the guest uses the stopped hand position");
            messages.Inject(0, dismissed.Single(m => m.Id == Fighter.OwnerClientId).Bytes);
            Require(!UiProbe.ChefDouble(), "the guest retires the robot after the real chef's pickup");
        }, warning);
        CheckSentryPatrol();
        CheckPatrolSpeeds();
        CheckSentryAtStoppingDistance();
        CheckWardenAudio();
        CheckSentryRelease();
        CheckSentryInterruptedHandoff();
    }

    private static void CheckSentryPatrol()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Chef.CharacterController.transform.forward = new Vector3(1);
        SentryTarget(Fighter, 10.5f, 0);
        PressChefSkill(4, ChefStyle.Scarecrow);
        var robot = UiProbe.ChefDouble();
        Tick(Time.time + .125f);
        Require(robot && UiProbe.SentryTarget() == null && Last(Fighter).Cue == Cue.None,
            "a rat outside the initial ten metres is not tracked");

        // Advance the patrol separately from the host's sight samples, on a level floor.
        void Walk(int steps)
        {
            for (int i = 0; i < steps; i++)
                UiProbe.Patrol(.05f);
        }

        Walk(10);
        Tick(Time.time + .125f);
        Require(Almost(robot.position.x, .8f) && UiProbe.SentryTarget() == Fighter.CharacterController.transform.position &&
            Last(Fighter).Cue == Cue.Watched, "patrolling at 1.6 m/s moves the sight origin into range");
        Walk(1);
        Require(Almost(robot.position.x, .94f), "spotting a rat changes the next step to 2.8 m/s");
        SentryTarget(Scout, 6, 0);
        Tick(Time.time + .125f);
        Require(UiProbe.SentryTarget() == Scout.CharacterController.transform.position,
            "a closer visible rat takes priority over the first rat in the roster");
        Walk(28);
        Require(Almost(robot.position.x, 6 - .9f * Chef.Bot.InteractDistance) && Chef.CharacterController.transform.position == Vector3.zero,
            "the patrol stops just inside its configured reach without moving the real chef");
        SentryTarget(Scout, 9, 0);
        Tick(Time.time + .125f);
        Walk(1);
        SentryTarget(Scout, -1, 0);
        SentryTarget(Fighter, -2, 0);
        Tick(Time.time + .125f);
        float lost = robot.position.x;
        Walk(1);
        Require(UiProbe.SentryTarget() == null && Last(Scout).Cue == Cue.None && Almost(robot.position.x - lost, .14f),
            "a lost target clears the warning immediately while the patrol takes another step toward its last sighting");
        Walk(6);
        float resumed = robot.position.x;
        Walk(1);
        Require(Almost(robot.position.x - resumed, .08f), "after losing sight the robot resumes walking");

        float wall = robot.position.x + .2f;
        Physics.CameraWallX = wall;
        Walk(24);
        Physics.CameraWallX = float.PositiveInfinity;
        Require(robot.position.x < wall && Mathf.Abs(robot.forward.z) > .99f && Mathf.Abs(robot.position.z) > .5f,
            "the upright capsule turns and walks along the wall without crossing it");
        SentryTarget(Fighter, robot.position.x, 0, robot.position.z + robot.forward.z * 4);
        Tick(Time.time + .125f);
        Require(UiProbe.SentryTarget() == Fighter.CharacterController.transform.position && Last(Fighter).Cue == Cue.Watched,
            "turning the robot also turns the sight cone independently of the chef");

        using (RatLab.API.Round.Occupy(Chef))
            Tick(Time.time + .125f);
        Require(Last(Chef).BoostUntil == 0 && UiProbe.ChefDouble() == robot && Last(Scout).Cue == Cue.None,
            "occupying the chef stops the skill while the robot stays on patrol");
        SentryTarget(Scout, robot.position.x, 0, robot.position.z + robot.forward.z * 3);
        int seen = Bus.Sent.Count;
        Tick(Time.time + .125f);
        Require(RefreshedAllPeers(seen) && Last(Scout).Cue == Cue.Watched && Last(Scout).CueUntil == Time.time + .6d,
            "the patrol still warns a newly visible rat on the first sight sample after the skill stops");
    }

    private static void CheckPatrolSpeeds()
    {
        var walk = Skill("scarecrow.patrol-speed");
        var chase = Skill("scarecrow.patrol-chase");
        foreach (var (patrol, pursuit, walkStep, chaseStep) in new[] { (5, 10, .025f, .05f), (30, 50, .15f, .25f) })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            walk.Value = patrol;
            chase.Value = pursuit;
            StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
            walk.Value = (int)walk.DefaultValue;
            chase.Value = (int)chase.DefaultValue;
            Chef.CharacterController.transform.forward = new Vector3(1);
            SentryTarget(Fighter, 11, 0);
            PressChefSkill(4, ChefStyle.Scarecrow);
            var robot = UiProbe.ChefDouble();
            Tick(Time.time + .125f);
            UiProbe.Patrol(.05f);
            Require(Almost(robot.position.x, walkStep), "the robot patrols at the opening walk speed");
            SentryTarget(Fighter, 6, 0);
            Tick(Time.time + .125f);
            UiProbe.Patrol(.05f);
            Require(Almost(robot.position.x, walkStep + chaseStep), "the next step uses the opening chase speed");
        }
    }

    private static void CheckSentryAtStoppingDistance()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Chef.CharacterController.transform.forward = new Vector3(1);
        Chef.HeadTransform.position = new Vector3(0, 2.1f);
        SentryTarget(Fighter, .9f * Chef.Bot.InteractDistance, .1f);
        int before = Bus.Sent.Count;
        int signals = UiProbe.SentrySignals;
        PressChefSkill(4, ChefStyle.Scarecrow);
        Tick(Time.time + .125f);
        float first = Time.time;
        for (int i = 1; i <= 4; i++)
        {
            UiProbe.Patrol(.05f);
            Tick(first + i * .125f);
        }
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == first + .6d &&
            UiProbe.ChefDouble().position == Vector3.zero && Effects(before, EffectKind.Alert).Length == 0,
            "at a 2.1 m eye height the stopped robot keeps sight of both low rat points within reach");
        Tick(first + .6015625f);
        Require(Last(Fighter).Cue == Cue.None && UiProbe.SentrySignals == signals + 1 &&
            Effects(before, EffectKind.Alert).Length == 4 && Effects(before, EffectKind.WardenHold).Length == 4,
            "the first sample after 0.6 seconds in reach holds the rat and alerts once even with an old preset");
    }

    private static void CheckWardenAudio()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, new[] { Job.Scout, Job.Fighter, Job.None, Job.None }, ChefStyle.Scarecrow);
        var body = Chef.CharacterController.transform;
        body.position = new Vector3(4);
        PressChefSkill(4, ChefStyle.Scarecrow);
        var robot = UiProbe.ChefDouble();
        body.position = new Vector3(12);
        Runner.PressTaunt();
        Require(Last(Runner).BoostUntil > Time.time && Game.ChefControllers.Single() == Chef &&
            Game.AllPlayerControllers.All(actor => actor.CharacterController.transform != robot),
            "an active scout's player roster contains only the real chef and no patrol actor");
        var music = new MusicPlayer { DistanceToChef = 12 };
        music.Update();
        Require(music.RatMusic is { Distance: 4, Seen: 1, Calls: 5 } && !music.Scare &&
            music.OtherSound.Distance == 12 && music.DistanceToChef == 12,
            "the nearer robot affects one proximity track without triggering the real chef's jumpscare");
        body.position = new Vector3(2);
        Require(AudioProbe.Matches(false), "the closer real chef still supplies proximity music and both native footsteps");

        AudioProbe.Clear();
        var feet = Chef.GetComponentInChildren<FootstepPlayer>(true);
        var grid = SoundOcclusionManager.instance;
        float delta = Time.deltaTime;
        Time.deltaTime = .05f;
        void Steps(float speed)
        {
            for (int i = 0; i < 20; i++)
                AudioProbe.WardenStep(Chef, robot, speed);
        }
        Steps(1.6f);
        Require(AudioProbe.Steps.Count == 2 && AudioProbe.Steps.All(step =>
            step.Sound == feet.Sound && step.Point == robot.position &&
            step.Parameters.SequenceEqual(new[] { ("Surface", 3f), ("Crouching", 0f), ("Robot", 1f) })) &&
            grid.LastPoint == robot.position && Game.LastSurfacePoint == robot.position &&
            feet.Sounds == 0 && feet.Shakes == 0 && AudioProbe.Shakes.Count == 0,
            "the two walk contacts use the robot's floor and position without replaying native callbacks or shaking the camera");
        Steps(0);
        GameSettings.Current.SfxVolume = 0;
        Steps(2.8f);
        GameSettings.Current.SfxVolume = 1;
        GameSettings.Current.MasterVolume = 0;
        Steps(2.8f);
        GameSettings.Current.MasterVolume = 1;
        grid.Cell = (-1, 0, 0);
        Steps(2.8f);
        grid.Cell = (0, SoundOcclusionManager.Length_Y, 0);
        Steps(2.8f);
        grid.Cell = default;
        Require(AudioProbe.Steps.Count == 2, "idle, muted and out-of-grid steps remain silent");
        robot.position = new Vector3(1);
        Steps(2.8f);
        Time.deltaTime = delta;
        Require(AudioProbe.Steps.Count > 2 && AudioProbe.Steps.Last().Point == robot.position &&
            AudioProbe.Matches(false, 1), "moving the robot changes both the next audible step and proximity distance");
        AudioProbe.Clear();
    }

    private static void CheckSentryRelease()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Chef.CharacterController.transform.forward = new Vector3(1);
        SentryTarget(Fighter, 1.8f, 0);
        int placed = Bus.Sent.Count;
        PressChefSkill(4, ChefStyle.Scarecrow);
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "a fresh decoy starts watching without another action");
        Fighter.Teleport = new Component();
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None, "entering a tube breaks exposure");
        Fighter.Teleport = null;
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue == Cue.None, "a stunned body cannot restart exposure");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "recovery begins a new exposure");
        Fighter.EnteredObject = new RatEnterable();
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None, "a hidden rat is removed from the watch list");
        Fighter.EnteredObject = null;
        Fighter.HideInObjectHelper.IsInObject = true;
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue == Cue.None, "the native hide helper also conceals an otherwise visible rat");
        Fighter.HideInObjectHelper.IsInObject = false;
        Tick(Time.time + .125f);
        Require(Last(Fighter).CueUntil == Time.time + .6d, "leaving cover starts at zero exposure");
        double until = Last(Fighter).CueUntil;
        var robot = UiProbe.ChefDouble();
        int before = Bus.Sent.Count;
        var food = Chef.HoldCheese(4410);
        PressChefSkill(4, ChefStyle.Scarecrow);
        for (int i = 0; i < 4; i++)
            Tick(Time.time + .125f);
        // The earlier stun also retransmits a Trap cast. Check fresh personal frames before the original deadline.
        var held = Bus.Sent.Skip(before).Where(m => Is<StateMessage>(m.Bytes)).ToArray();
        var warning = Decode<Frame>(held.Last(m => m.Id == Fighter.OwnerClientId).Bytes);
        var chef = Decode<Frame>(held.Last(m => m.Id == Chef.OwnerClientId).Bytes);
        Require(warning.Cue == Cue.Watched && warning.CueUntil == until && chef.GripLock == 0 &&
            UiProbe.ChefDouble() == robot && Effects(before, EffectKind.RecallStart).Length == 0,
            "carrying food rejects recall without interrupting sight");
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None && Effects(before, EffectKind.Alert).Length == 4 &&
            UiProbe.SentryTarget() == null && Effects(before, EffectKind.WardenHold).Length == 4 && food.HeldBy == Chef,
            "the same exposure reaches its original deadline while the chef still holds food");
        food.Drop(Chef);
        Runner.Grab(Chef);
        PressChefSkill(4, ChefStyle.Scarecrow);
        Tick(Time.time + .125f);
        Require(Runner.IsHeldByChef && UiProbe.ChefDouble() == robot && Effects(before, EffectKind.RecallStart).Length == 0,
            "a carried rat also blocks recall and leaves the patrol active");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        // Place a different mouse at the landing point, with the real chef still looking away.
        SentryTarget(Runner, robot.position.x, 0, robot.position.z);
        Chef.CharacterController.transform.position = new Vector3(20);
        Chef.CameraPositionTransform.position = new Vector3(20, 1);
        Chef.CameraPositionTransform.forward = new Vector3(1);
        int grabs = Fighter.pickup.grabs;
        int otherGrabs = Runner.pickup.grabs;
        PressChefSkill(4, ChefStyle.Scarecrow);
        Require(Last(Chef).GripLock > 0 && UiProbe.SentryTarget() == null && Effects(before, EffectKind.RecallStart).Length == 4 &&
            Effects(before, EffectKind.WardenHold).All(m => m.Cast.Actor == Fighter.NetworkObjectId),
            "empty hands recall the robot still holding the original fighter");
        Tick(Time.time + .75f);
        Require(UiProbe.ChefDouble() == robot && !Chef.HeldRat && !Fighter.IsHeldByChef && Fighter.pickup.grabs == grabs,
            "the robot keeps the fighter until the return finishes");
        int landing = Bus.Sent.Count;
        Tick(Time.time + .0625f);
        Require(RefreshedAllPeers(landing), "a return with a captive sends one state to each guest on landing");
        Require(!UiProbe.ChefDouble() && Effects(before, EffectKind.RecallLand).Length == 4 &&
            Effects(before, EffectKind.WardenEnd).Length == 0 && Chef.HeldRat == Fighter && Fighter.IsHeldByChef &&
            Fighter.HeldByVar.Value.TryGet(out ChefController holder) && holder == Chef && Fighter.pickup.grabs == grabs + 1 &&
            Runner.pickup.grabs == otherGrabs && !Runner.IsHeldByChef && Last(Chef).GripLock == 0,
            "landing transfers just the original fighter through one native pickup without another E or dismissal");
        CheckSentryOwnerReturn(placed, robot.position);
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));

        EnterLobby(Time.time + 1);
        OpenWithSkills(() => StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow), ("scarecrow.duration", 1));
        before = Bus.Sent.Count;
        PressChefSkill(4, ChefStyle.Scarecrow);
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + .6d,
            "a rat first spotted halfway through a one-second patrol would need longer than the robot has left");
        int expiry = Bus.Sent.Count;
        for (int i = 0; i < 5; i++)
            Tick(Time.time + .125f);
        Require(RefreshedAllPeers(expiry), "patrol expiry clears the warning once for each guest");
        Require(!UiProbe.ChefDouble() && Last(Fighter).Cue == Cue.None && Effects(before, EffectKind.Alert).Length == 0 &&
            Effects(before, EffectKind.WardenHold).Length == 0, "expiration cancels the pending warning without a hold");

        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        PressChefSkill(4, ChefStyle.Scarecrow);
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "a new round restores the original lifetime and begins a fresh watch");
        before = Bus.Sent.Count;
        PressChefSkill(4, ChefStyle.Scarecrow);
        Require(Last(Fighter).Cue == Cue.None && Last(Chef).GripLock > 0,
            "recall cancels the personal warning at the beginning of the windup");
        for (int i = 0; i < 11; i++)
        {
            landing = Bus.Sent.Count;
            Tick(Time.time + .125f);
            if (Effects(landing, EffectKind.RecallLand).Length != 0)
                Require(RefreshedAllPeers(landing), "a return without a captive sends one state to each guest on landing");
        }
        Require(Last(Chef).GripLock == 0 && Last(Chef).BoostUntil == 0 && Effects(before, EffectKind.Alert).Length == 0 &&
            Effects(before, EffectKind.RecallLand).Length == 4 && !Chef.HeldRat && !Fighter.IsHeldByChef,
            "returning during a warning never picks up the watched mouse");
    }

    private static void CheckSentryOwnerReturn(int placed, Vector3 destination)
    {
        byte[] Packet(EffectKind kind) => Effects(placed, kind).Single(m => m.Id == Chef.OwnerClientId).Bytes;
        var stand = Packet(EffectKind.Scarecrow);
        var alert = Packet(EffectKind.Alert);
        var hold = Packet(EffectKind.WardenHold);
        var start = Packet(EffectKind.RecallStart);
        var land = Packet(EffectKind.RecallLand);
        // Replay the native ownership changes made by the host between the two return messages.
        var mouse = Chef.HeldRat;
        var holder = Fighter.HeldByVar.Value;
        int grabs = Fighter.pickup.grabs;
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        AsGuest(Chef, messages =>
        {
            var assembly = _advanced.GetType().Assembly;
            var holding = assembly.GetType("RatLab.Advanced.Sentry", true)
                .GetProperty("Holding", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var pending = assembly.GetType("RatLab.Advanced.Recall", true).GetMethod("Pending");
            bool Holding() => (bool)holding.GetValue(null);
            bool Pending() => (bool)pending.Invoke(null, new object[] { Chef.NetworkObjectId });
            messages.Inject(0, stand);
            messages.Inject(0, alert);
            Require(!Holding() && !Pending(), "an alert alone does not offer the Warden a handoff");
            messages.Inject(0, hold);
            Draw();
            Draw();
            Require(Holding() && !Pending(), "the guest Warden keeps the manual handoff until recall starts");
            messages.Inject(0, start);
            Require(Holding() && Pending(), "the returning Warden no longer needs the manual handoff prompt");
            Chef.HeldRat = mouse;
            Fighter.HeldByVar.Value = holder;
            messages.Inject(0, land);
            messages.Inject(0, land);
            Require(!Holding() && !Pending(), "neither Warden prompt survives the completed return");
            Require(Chef.Teleports == 1 && Chef.CharacterController.transform.position == destination && !UiProbe.ChefDouble() &&
                Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Fighter.pickup.grabs == grabs && !Runner.IsHeldByChef,
                "a remote chef still lands once if native ownership arrives first and never replays the pickup");
        });
    }

    private static void CheckSentryInterruptedHandoff()
    {
        int Begin(int lifetime = 10)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            Skill("scarecrow.duration").Value = lifetime;
            StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
            Skill("scarecrow.duration").Value = 15;
            Chef.CharacterController.transform.forward = new Vector3(1);
            SentryTarget(Fighter, 1.8f, 0);
            int before = Bus.Sent.Count;
            PressChefSkill(4, ChefStyle.Scarecrow);
            for (int i = 0; i < 6; i++)
                Tick(Time.time + .125f);
            var holds = Effects(before, EffectKind.WardenHold);
            SentryTarget(Runner, .15f, 0);
            PressChefSkill(4, ChefStyle.Scarecrow);
            Require(holds.Length == 4 && holds.All(m => m.Cast.Actor == Fighter.NetworkObjectId) &&
                Effects(before, EffectKind.RecallStart).Length == 4 && !Chef.HeldRat,
                "a return starts with the fighter suspended and a second free rat beside the robot");
            return before;
        }

        void CheckReleased(int before, string reason)
        {
            Tick(Time.time + .8125f);
            Require(!UiProbe.ChefDouble() && !Chef.HeldRat && Last(Chef).BoostUntil == 0 &&
                Game.RatControllers.All(r => !r.IsHeldByChef && r.pickup.grabs == 0) &&
                Effects(before, EffectKind.RecallLand).Length == 0 && Effects(before, EffectKind.RecallBlocked).Length == 4, reason);
        }

        int before = Begin();
        var food = Chef.HoldCheese(4411);
        int interrupted = Bus.Sent.Count;
        Tick(Time.time + .125f);
        Require(RefreshedAllPeers(interrupted) && Last(Chef) is { GripLock: 0, BoostUntil: 0 } &&
            Effects(interrupted, EffectKind.RecallBlocked).Length == 4,
            "interrupting the windup before its deadline immediately refreshes each guest once");
        CheckReleased(before, "full hands interrupt return without replacing the food with either mouse");
        Require(Chef.HeldObject == food && food.HeldBy == Chef, "the chef keeps the item acquired during return");
        food.Drop(Chef);

        before = Begin();
        Fighter.NetworkObjectId += 4000;
        CheckReleased(before, "neither a replacement body nor a nearer mouse inherits an interrupted handoff");

        before = Begin();
        int thunder = UiProbe.Thunder;
        Other.PressTaunt();
        Require(UiProbe.Thunder == thunder + 1, "the shaman casts thunder while a return is pending");
        CheckReleased(before, "thunder frees the captive and the old landing cannot pick up either mouse");

        Begin(1);
        Tick(Time.time + .8125f);
        Require(!UiProbe.ChefDouble() && !Chef.HeldRat && Game.RatControllers.All(r => !r.IsHeldByChef && r.pickup.grabs == 0),
            "a one-second robot cannot hand over an expired hold when the windup outlasts it");
    }
}
