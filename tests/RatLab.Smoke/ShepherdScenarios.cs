using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static byte[] ShepherdPacket()
    {
        var cam = GameCamera.instance.Cam.transform;
        return PressPacket(RoleKeys.Of(ChefStyle.Shepherd), Net.ServerTime.Time, cam.position, cam.forward);
    }

    private static void RequestShepherd(ulong id) => Bus.Inject(id, ShepherdPacket());

    private static void CheckShepherdDraw()
    {
        var options = JobDraw.Styles.ToDictionary(style => style, StyleOption);
        var previous = options.ToDictionary(pair => pair.Key, pair => pair.Value.Value);
        foreach (var pair in options)
            pair.Value.Value = pair.Key == ChefStyle.Shepherd;
        SeatPlayers(1, 1);
        EnterLobby(1300);
        StartRound(1301);
        Require(Last(Chef).Style == ChefStyle.None, "the only enabled shepherd style is excluded against a single rat");
        SeatPlayers(2, 2);
        EnterLobby(1302);
        StartRound(1303);
        Require(Last(Chef).Style == ChefStyle.None, "two rats still exclude the only enabled Shepherd style");
        SeatPlayers(3, 3);
        EnterLobby(1304);
        StartRound(1305);
        Require(Last(Chef).Style == ChefStyle.Shepherd && Last(Chef).MoleOwnerPlusOne == 0 &&
            Last(Chef).Wait == 0, "three rats admit Shepherd to the opening draw without a timer");

        // The minimum applies to the opening pool. A later departure leaves two valid targets.
        var opening = Snapshot(Chef);
        var departing = Scout;
        Net.Disconnect(departing.OwnerClientId);
        Game.RatControllers.Remove(departing);
        Tick(Time.time + .5f);
        Require(Game.RatControllers.Count == 2 && Snapshot(Chef) != opening && Last(Chef).Style == ChefStyle.Shepherd,
            "the next broadcast keeps the drawn Shepherd after the third rat leaves");
        Recruit(Runner);
        Require(Last(Chef).Style == ChefStyle.Shepherd && Last(Runner).Job == Job.Mole && Last(Fighter).Job != Job.Mole,
            "after the third rat leaves, the drawn Shepherd can still recruit and release one of two remaining rats");

        foreach (var pair in previous)
            options[pair.Key].Value = pair.Value;
    }

    private static void CheckShepherd()
    {
        float delta = Time.deltaTime;
        Time.deltaTime = .5f;
        Game.CheckResults = true;
        CheckRecruitment();
        CheckPracticeOwnerGuard();
        CheckLiveMoleHandoff();
        CheckMoleReplacement();
        CheckMoleReplacementInput();
        CheckMoleReplacementRace();
        CheckConvertedJobs();
        CheckMoleInjury();
        CheckMoleReports();
        CheckShepherdJump();
        CheckMoleOutline();
        CheckMoleFood();
        CheckMoleTuning();
        CheckMoleResults();
        CheckMoleGuest();
        Game.CheckResults = false;
        Game.CurrentGameResult.Value = GameResult.None;
        Game.SetGoals();
        Time.deltaTime = delta;
        Physics.Path = Array.Empty<Collider>();
    }

    private static void ShepherdRound(int rats, bool localChef = false, ChefStyle style = ChefStyle.Shepherd,
        Job first = Job.Fighter, Job second = Job.None, Job third = Job.None)
    {
        Game.CurrentGameResult.Value = GameResult.None;
        EnterLobby(Time.time + 1);
        SeatPlayers((ulong)rats, localChef ? 0UL : (ulong)rats);
        Game.SetGoals(GameGoal.RingBell, GameGoal.PlayTape);
        Game.Hats.Clear();
        GameManager.Achievements.Clear();
        Game.AllCaught = 0;
        Game.RatCage.CageDoorInteractable.IsOpenVar.Value = false;
        Physics.Wall = false;
        Physics.Path = Array.Empty<Collider>();
        var jobs = new Job[rats];
        jobs[0] = first;
        if (rats > 1)
            jobs[1] = second;
        if (rats > 2)
            jobs[2] = third;
        foreach (var rat in Game.RatControllers)
        {
            rat.InFirstPersonVar.Value = true;
            rat.VisibilityCheckPoints.Add(rat.CharacterController.transform);
        }
        // These scoring cases end by ringing the bell. The normal pool can replace it with the ovens.
        var expanded = MatchOption("ExpandedGoals");
        bool saved = expanded.Value;
        try
        {
            expanded.Value = false;
            StartRound(Time.time + 1, jobs, style);
        }
        finally
        {
            expanded.Value = saved;
        }
        Require(Game.ChosenGoalsContains(GameGoal.RingBell) && Game.RestaurantRatingVar.Value == 1,
            "the Shepherd fixture keeps its one-star bell objective");
        Require(Last(Chef).Style == style && Last(Chef).MoleOwnerPlusOne == 0, "a new round starts without a mole");
    }

    private static void Recruit(RatController rat)
    {
        RecruitHeld(rat);
        ReleaseMole(rat);
    }

    private static void ReleaseMole(RatController rat)
    {
        int drops = rat.pickup.drops;
        Require(Chef.HeldRat == rat && rat.pickup.CanBeInteractedBy(Chef), "native release is available to the actual holder");
        rat.pickup.DropRatServerRpc(new(rat), new(Chef));
        Require(!rat.IsHeldByChef && !Chef.HeldRat && rat.pickup.drops == drops + 1 && rat.pickup.boxes == 0,
            "the separate native release drops the mole once without a cage delivery");
    }

    private static void RecruitHeld(RatController rat)
    {
        float hunger = rat.HungerAmountVar.Value;
        var position = rat.CharacterController.transform.position;
        if (!rat.IsHeldByChef)
            rat.Grab(Chef);
        int drops = rat.pickup.drops;
        bool canDrop = rat.pickup.CanDropVar.Value;
        if (Chef.IsOwner)
        {
            InputController.instance.sprint = true;
            Tick(Time.time + .125f);
            Invoke(_advanced, "LateUpdate");
            InputController.instance.sprint = false;
        }
        else
            RequestShepherd(Chef.OwnerClientId);
        var state = Last(rat);
        Require(rat.IsHeldByChef && Chef.HeldRat == rat && rat.HeldByVar.Value.TryGet(out ChefController holder) &&
            holder == Chef && rat.pickup.drops == drops && rat.pickup.boxes == 0 && rat.pickup.CanDropVar.Value == canDrop,
            "Shift preserves the original two-way grip and native release timer without a drop or cage delivery");
        Require(rat.HungerAmountVar.Value == hunger && rat.CharacterController.transform.position == position &&
            state.Job == Job.Mole && state.MoleOwnerPlusOne == rat.OwnerClientId + 1 &&
            Last(Chef).MoleOwnerPlusOne == state.MoleOwnerPlusOne && Last(Chef).Wait == 0,
            "the sole recruit changes allegiance in place without filling hunger or charging the chef");
    }

    private static void CheckMoleOutline()
    {
        // 直接调用成品的可见性判断。测试进程自己的 Frame 与加载器中的同名结构是两个类型。
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var assembly = _advanced.GetType().Assembly;
        var visible = assembly.GetType("RatLab.Advanced.MoleVision").GetMethod("VisibleMole", flags);
        var state = assembly.GetType("RatLab.Advanced.LocalView").GetField("_state", flags);
        RatController Target(bool throughWalls = false)
        {
            object[] args = { Chef, state.GetValue(null), false };
            var target = (RatController)visible.Invoke(null, args);
            Require((bool)args[2] == throughWalls, "only the active report deadline selects the live silhouette");
            return target;
        }
        var rig = GameCamera.instance;
        var old = rig.Cam;
        rig.Cam = new Camera { aspect = 1, fieldOfView = 60f };
        var eye = rig.Cam.transform;
        eye.position = new Vector3(3, 1, 5);
        eye.rotation = Quaternion.Euler(0, 90, 0);
        var point = eye.position + new Vector3(2);
        try
        {
            ShepherdRound(3, localChef: true);
            Require(!Target(), "no outline before recruitment");
            Recruit(Runner);
            Runner.CharacterController.transform.position = point;
            Fighter.CharacterController.transform.position = point;
            int sent = Bus.Sent.Count, echoes = UiProbe.Echoes;
            Require(Target() == Runner, "the local shepherd sees only the current mole from the live camera");
            eye.rotation = default;
            Require(!Target(), "turning the actual camera away removes the outline");
            eye.rotation = Quaternion.Euler(0, 90, 0);
            Runner.CharacterController.transform.position = point + new Vector3(0, 1.5f);
            Require(!Target(), "a mole ahead of the camera but outside the vertical FOV is hidden");
            Runner.CharacterController.transform.position = point;
            rig.InFreeModeOrEndOfGame = true;
            Require(!Target(), "free cameras have no mole outline");
            rig.InFreeModeOrEndOfGame = false;
            Physics.Path = new[] { new Collider { Parent = Chef }, new Collider { Parent = Runner } };
            Physics.Wall = true;
            Require(!Target(), "a wall still blocks a ray containing player colliders");
            Physics.Wall = false;
            Require(Target() == Runner, "the visible ally returns after the obstruction moves");
            Runner.HideInObjectHelper.IsInObject = true;
            Require(!Target(), "hidden allies cannot be outlined");
            Runner.HideInObjectHelper.IsInObject = false;
            Runner.ControllingClientIdVar.Value = 999;
            Require(!Target(), "a body parked during a handover is not the current mole");
            Runner.ControllingClientIdVar.Value = Runner.OwnerClientId;
            Runner.RatStateVar.Value = RatController.RatState.Dead;
            Require(!Target() && sent == Bus.Sent.Count && echoes == UiProbe.Echoes,
                "death clears the outline without sending positions or consuming reports");
            Tick(Time.time + .125f);
            Recruit(Fighter);
            Runner.RatStateVar.Value = RatController.RatState.Normal;
            Require(Target() == Fighter, "replacement transfers the outline even after the former ally revives");

            ShepherdRound(3);
            Recruit(Runner);
            Runner.CharacterController.transform.position = point;
            Require(!Target(), "the mole cannot see the shepherd-only outline");
            var plain = Snapshot(Chef);
            Runner.FirstPersonCameraPosition.position = point;
            Fighter.CharacterController.transform.position = point + new Vector3(0, 0, 2);
            InputController.instance.taunt = true;
            Draw();
            var active = Snapshot(Chef);
            Require(Decode<Frame>(active).BoostUntil == Net.ServerTime.Time + 3 && !Target(),
                "a hit opens the live silhouette only in the shepherd's server frame");
            AsGuest(Chef, messages =>
            {
                Require(Target() == Runner, "a guest shepherd sees the host mole with owner id zero");
                Physics.Wall = true;
                Require(!Target(), "the guest also checks local occlusion");
                // 只推进房主时钟，模拟同一份延迟到达的个人帧。本地收包时间不能延长窗口。
                var clock = NetworkManager.Singleton.ServerTime;
                clock.Offset = .65;
                messages.Inject(0, active);
                Require(Target(true) == Runner, "the shepherd sees the current reporting mole through a wall");
                Runner.CharacterController.transform.position = point + new Vector3(0, 0, 2);
                clock.Offset = 2.99;
                Require(Target(true) == Runner, "the silhouette follows the living body until just before the deadline");
                Runner.RatStateVar.Value = RatController.RatState.Dead;
                Require(!Target(), "a dead ally is never shown during the reveal window");
                Runner.RatStateVar.Value = RatController.RatState.Normal;
                clock.Offset = 3;
                Require(!Target(), "the solid wall hides the mole again at exactly three seconds");
                Physics.Wall = false;
                Runner.CharacterController.transform.position = point;
                Require(Target() == Runner, "ordinary line-of-sight highlighting returns without another packet");
                clock.Offset = 0;
                messages.Inject(0, plain);
                Physics.Wall = true;
                Require(!Target() && messages.Sent.Count == 0, "a withdrawn deadline clears the reveal without network traffic");
            }, plain);
            Require(!Target(), "closing the session drops the ally target");
        }
        finally
        {
            rig.Cam = old;
            rig.InFreeModeOrEndOfGame = false;
            Physics.Path = Array.Empty<Collider>();
            Physics.Wall = false;
        }
    }

    private static void CheckRecruitment()
    {
        ShepherdRound(1);
        Runner.Grab(Chef);
        void Reject(string reason)
        {
            int before = Bus.Sent.Count;
            RequestShepherd(Chef.OwnerClientId);
            Require(Refusals(before) >= 0 && Last(Chef).MoleOwnerPlusOne == 0 &&
                Chef.HeldRat == Runner && Runner.pickup.drops == 0, reason);
        }
        Reject("even a forced shepherd cannot convert the sole rat");
        // Assign the style explicitly to test the current opponent and grip checks independently of the draw.
        ShepherdRound(2);
        Runner.Grab(Chef);
        foreach (var state in new[] { RatController.RatState.Dead, RatController.RatState.Stunned })
        {
            Fighter.RatStateVar.Value = state;
            Reject("a dead or stunned sole teammate cannot enable recruitment");
        }
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.caged = true;
        Reject("the last uncaged rat cannot be converted");
        Fighter.caged = false;
        Net.Disconnect(Fighter.OwnerClientId);
        Reject("a disconnected body is not a teammate");
        Net.ConnectedClients[Fighter.OwnerClientId] = new object();
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Reject("a corpse cannot be recruited");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Runner.ControllingClientIdVar.Value = 999;
        Reject("an unoccupied body cannot be recruited");
        Runner.ControllingClientIdVar.Value = Runner.OwnerClientId;
        Runner.HeldByVar.Value = default;
        Reject("a one-sided grip cannot consume the conversion");
        Runner.HeldByVar.Value = new(Chef);
        Runner.HungerAmountVar.Value = .05f;
        Runner.pickup.CanDropVar.Value = false;
        RecruitHeld(Runner);
        Require(!Runner.pickup.CanBeInteractedBy(Chef), "recruitment cannot bypass the native release delay");
        Runner.pickup.CanDropVar.Value = true;
        ReleaseMole(Runner);
        Runner.Grab(Chef);
        RequestShepherd(Chef.OwnerClientId);
        Require(Chef.HeldRat == Runner && Runner.pickup.drops == 1 && Last(Chef).MoleOwnerPlusOne == 1,
            "holding the same mole cannot recruit it again");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Fighter.HungerAmountVar.Value = .375f;
        Recruit(Fighter);
        Require(Last(Runner).Job == Job.Fighter && Last(Fighter).Job == Job.Mole && Runner.HungerAmountVar.Value == .05f,
            "a healthy former mole counts as the remaining opponent in a two-rat handoff");

        ShepherdRound(3, localChef: true);
        Recruit(Runner);
        Runner.CharacterController.transform.position = Vector3.zero;
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 3);
        Physics.Path = new[] { new Collider { Parent = Runner }, new Collider { Parent = Fighter } };
        float reported = Time.time;
        Bus.Inject(Runner.OwnerClientId, ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
        Require(Last(Runner).Wait == 30 && Last(Chef).BoostUntil == reported + 3,
            "the mole starts a real report cooldown and jump window before disconnecting");
        Tick(Time.time + .5f);
        Require(Almost(Last(Runner).Wait, 29.5f), "the report cooldown is genuinely ticking before disconnect");
        Net.Disconnect(Runner.OwnerClientId);
        // A late death transition on a disconnecting body must not be mistaken for an in-round death that clears the report clock.
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Require(Last(Chef).Cue == Cue.None && Last(Chef).BoostUntil == 0,
            "disconnecting the mole closes any open jump without emitting a death cue");
        Fighter.Grab(Chef);
        InputController.instance.sprint = true;
        Tick(Time.time + .125f);
        Invoke(_advanced, "LateUpdate");
        InputController.instance.sprint = false;
        Require(Chef.HeldRat == Fighter && Last(Fighter).Job == Job.Mole && Last(Chef).MoleOwnerPlusOne == Fighter.OwnerClientId + 1 &&
            Almost(Last(Fighter).Wait, reported + 30 - Time.time) && Last(Fighter).Wait > 20 &&
            Last(Chef).Wait == 0 && Last(Chef).Cue == Cue.None && Runner.RatStateVar.Subscribers == 0,
            "a disconnected old mole allows a live replacement while preserving the remaining report cooldown");

        // Remote (guest) Shepherd can also replace a disconnected Mole, while a still-connected bodyless Mole remains rejected.
        ShepherdRound(3, localChef: false);
        Recruit(Fighter);
        Fighter.CharacterController.transform.position = Vector3.zero;
        Scout.CharacterController.transform.position = new Vector3(0, 0, 3);
        Physics.Path = new[] { new Collider { Parent = Fighter }, new Collider { Parent = Scout } };
        float guestReported = Time.time;
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(new MoleView { Actor = Fighter.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
        Require(Last(Fighter).Wait == 30, "the second mole starts a report cooldown before disconnecting");
        Tick(Time.time + 3.5f);
        Scout.Grab(Chef);
        Fighter.ControllingClientIdVar.Value = 999;
        int beforeBodyless = Bus.Sent.Count;
        RequestShepherd(Chef.OwnerClientId);
        Require(Bus.Sent.Count == beforeBodyless && Last(Chef).MoleOwnerPlusOne == Fighter.OwnerClientId + 1 &&
            Last(Scout).Job != Job.Mole,
            "a connected mole that temporarily has no controlled body still blocks replacement");
        Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;
        Net.Disconnect(Fighter.OwnerClientId);
        Tick(Time.time + .5f);
        RequestShepherd(Chef.OwnerClientId);
        Require(Chef.HeldRat == Scout && Last(Scout).Job == Job.Mole && Last(Chef).MoleOwnerPlusOne == Scout.OwnerClientId + 1 &&
            Almost(Last(Scout).Wait, guestReported + 30 - Time.time) && Last(Chef).Cue == Cue.None,
            "a remote shepherd replaces a disconnected mole while preserving the remaining report cooldown");
        ShepherdRound(2, style: ChefStyle.Listen);
        Runner.Grab(Chef);
        Reject("an ordinary chef cannot recruit a captive");

        ShepherdRound(3);
        var former = Runner;
        former.Grab(Chef);
        void EndDuringDrop(NetworkBehaviourReference previous, NetworkBehaviourReference current)
        {
            if (!current.TryGet(out ChefController _))
                Game.CurrentGameState.Value = GameState.InLobby;
        }
        former.HeldByVar.OnValueChanged += EndDuringDrop;
        RecruitHeld(former);
        Require(RatLab.API.Round.Active, "recruitment does not invoke any native drop callbacks");
        int sent = Bus.Sent.Count;
        ReleaseMole(former);
        former.HeldByVar.OnValueChanged -= EndDuringDrop;
        Require(Bus.Sent.Count == sent && !RatLab.API.Round.Active && former.pickup.drops == 1,
            "a synchronous exit on manual release never republishes an old identity");
        ShepherdRound(3);
        Fighter.Grab(Chef);
        var old = ShepherdPacket();
        ShepherdRound(3);
        Fighter.Grab(Chef);
        Bus.Inject(Chef.OwnerClientId, old);
        Require(Last(Chef).MoleOwnerPlusOne == 0 && Chef.HeldRat == Fighter,
            "a command from the previous round cannot recruit the new captive");
    }

    private static void CheckPracticeOwnerGuard()
    {
        ShepherdRound(3, localChef: true);
        Recruit(Runner);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var shepherd = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Shepherd");
        var owner = shepherd.GetField("_owner", flags);
        var change = shepherd.GetMethod("CanChangeOwner", flags);
        var savedOwner = owner.GetValue(null);
        bool savedPractice = Game.InTestModeVar.Value;
        try
        {
            Game.InTestModeVar.Value = true;
            owner.SetValue(null, (ulong?)999UL);
            Require(!(bool)change.Invoke(null, null),
                "practice virtual owner ids never qualify as a disconnected replacement");
        }
        finally
        {
            owner.SetValue(null, savedOwner);
            Game.InTestModeVar.Value = savedPractice;
        }
    }

    private static void CheckLiveMoleHandoff()
    {
        ShepherdRound(3, localChef: true, first: Job.Fighter, second: Job.Scout);
        float cast = Time.time;
        Runner.PressTaunt();
        Require(Last(Runner).Wait == 45, "the original fighter spends its own ability before recruitment");
        RecruitHeld(Runner);
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 3);
        Scout.CharacterController.transform.position = new Vector3(0, 0, -3);
        var report = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f });
        int held = Bus.Sent.Count;
        Bus.Inject(Runner.OwnerClientId, report);
        Require(Bus.Sent.Count == held && Last(Runner).Wait == 0 && Last(Chef).BoostUntil == 0 && Chef.HeldRat == Runner,
            "the held mole cannot spend a valid report or open a jump before release");
        ReleaseMole(Runner);
        float reported = Time.time;
        Bus.Inject(Runner.OwnerClientId, report);
        Require(Last(Runner).Wait == 30 && Last(Chef).BoostUntil == reported + 3,
            "the incumbent has a report deadline and an outstanding jump");
        void Approach(float factor)
        {
            var input = InputController.instance;
            var move = input.Move;
            input.Move = new Vector3(0, 1);
            Chef.CharacterController.velocity = Vector3.forward * 2;
            Chef.PhysicsTick();
            input.Move = move;
            Require(Almost(Chef.WalkDuringStep, Chef.Acceleration * factor),
                $"approaching the same point gives ×{factor} acceleration across a live handoff");
        }
        Approach(1.25f);
        Tick(Time.time + .5f);
        Fighter.PressTaunt();
        Require(Last(Fighter).BoostUntil > Time.time, "the replacement has an active scout reserve");
        Recruit(Fighter);
        Approach(1);
        var former = Last(Runner);
        Require(former.Job == Job.Fighter && former.Cooldown == 45 && former.Wait == cast + 45 - Time.time &&
            Last(Fighter).Wait == reported + 30 - Time.time && Last(Chef).BoostUntil == 0 &&
            Runner.RatStateVar.Subscribers == 0 && Fighter.RatStateVar.Subscribers == 1,
            "a live handoff restores the fighter's clock, transfers the report cooldown and cancels the old jump");
        int sent = Bus.Sent.Count;
        PressShift();
        Bus.Inject(Runner.OwnerClientId, report);
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(new MoleView { Actor = Fighter.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
        Require(Bus.Sent.Count == sent && Chef.Teleports == 0, "neither the old jump nor a fresh report can be spent after handoff");
        Tick(Time.time + 9);
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Recruit(Scout);
        var restored = Last(Fighter);
        Require(restored.Job == Job.Scout && restored.BoostUntil == 0 && restored.Energy is > 2.5f and < 4f &&
            Last(Scout).Wait == reported + 30 - Time.time && Last(Chef).Cue == Cue.None,
            "a stunned incumbent can be replaced and recovers the original scout reserve over elapsed time");
    }

    private static void CheckMoleReplacement()
    {
        ShepherdRound(3, first: Job.Wildcard, second: Job.Fighter);
        var first = Runner;
        var original = Last(first);
        Recruit(first);
        Scout.CharacterController.transform.position = new Vector3(0, 0, 4);
        GameCamera.instance.Cam.transform.eulerAngles = default;
        InputController.instance.taunt = true;
        Draw();
        Require(Last(first).Wait == 30, "the first mole has an outstanding report cooldown");
        Tick(Time.time + 3.5f);
        Fighter.Grab(Chef);
        void Reject(string reason)
        {
            int before = Bus.Sent.Count;
            RequestShepherd(Chef.OwnerClientId);
            Require(Refusals(before) >= 0 && Last(Chef).MoleOwnerPlusOne == first.OwnerClientId + 1 &&
                Chef.HeldRat == Fighter && Fighter.pickup.drops == 0, reason);
        }
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Reject("the new recruit must be awake");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        first.IsSpawned = false;
        Reject("a missing body during replacement is not proof of death");
        first.IsSpawned = true;
        var ghost = new GhostController { OwnerClientId = 0, ControllingClientIdVar = new(0), NetworkObjectId = 814 };
        first.ControllingClientIdVar.Value = 999;
        Game.Ghosts.Add(ghost);
        var stale = new RatController(0) { ControllingClientIdVar = new(999), NetworkObjectId = 815 };
        stale.RatStateVar.Value = RatController.RatState.Dead;
        Game.RatControllers.Add(stale);
        Tick(Time.time + .5f);
        Reject("a ghost, a parked living body and a stale corpse do not establish the current mole's death");
        Game.RatControllers.Remove(stale);
        first.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.MoleDown && Last(ghost).Job == Job.Ghost && Last(ghost).MoleOwnerPlusOne == 1 &&
            Last(Scout).Cue != Cue.MoleDown && Last(Fighter).Cue != Cue.MoleDown,
            "confirmed death privately notifies the shepherd while the ghost retains its team");
        Scout.caged = true;
        Reject("the replacement cannot be the only remaining free rat");
        Scout.caged = false;
        Scout.Teleport = new Component();
        Reject("a teammate in a tube cannot authorize a replacement");
        Scout.Teleport = null;
        Fighter.pickup.IsSpawned = false;
        Reject("a missing native pickup preserves the old mole and the open replacement opportunity");
        Fighter.pickup.IsSpawned = true;

        Game.Ghosts.Remove(ghost);
        var revived = new RatController(0) { NetworkObjectId = 816 };
        revived.InFirstPersonVar.Value = true;
        Game.RatControllers.Add(revived);
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.None && Last(revived).Job == Job.Mole && Last(revived).Wait == 0 &&
            first.RatStateVar.Subscribers == 0, "revival keeps the allegiance and a fresh report after confirmed death");
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 30, "the revived mole can immediately spend the fresh report");

        revived.RatStateVar.Value = RatController.RatState.Dead;
        revived.ControllingClientIdVar.Value = 999;
        revived.IsSpawned = false;
        Game.RatControllers.Remove(revived);
        Game.Ghosts.Add(ghost);
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.MoleDown, "the confirmed death survives corpse removal while the original ghost remains");
        Recruit(Fighter);
        Require(Last(Chef).Cue == Cue.None && Last(Fighter).Wait == 0 &&
            Last(ghost).MoleOwnerPlusOne == Fighter.OwnerClientId + 1 && revived.RatStateVar.Subscribers == 0,
            "the second confirmed death clears the spent report and the old body listener");
        var view = new MoleView { Actor = Fighter.NetworkObjectId, Yaw = 0, Distance = 0, Fov = 75, Aspect = 1.5f };
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(view));
        Require(Last(Fighter).Wait == 30, "the successor can report immediately after a real death");
        Game.Ghosts.Remove(ghost);
        var former = new RatController(0) { NetworkObjectId = 817 };
        former.HungerAmountVar.Value = .3f;
        Game.RatControllers.Add(former);
        Fighter.HungerAmountVar.Value = .3f;
        Tick(Time.time + .5f);
        Require(Last(former).Job == original.Job && original.RotationAt > Time.time &&
            Last(former).RotationAt == original.RotationAt && Last(former).Cooldown == original.Cooldown &&
            former.HungerAmountVar.Value == .3f && Fighter.HungerAmountVar.Value == .3f,
            "the former wildcard returns with its original slot, rotation deadline and independent hunger");
        Game.SettleGoals(GameGoal.RingBell);
        CheckMoleBoard(false, Fighter.OwnerClientId, former);
    }

    private static void CheckMoleReplacementInput()
    {
        ShepherdRound(3, localChef: true);
        Recruit(Runner);
        Fighter.Grab(Chef);
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.MoleDown, "a dead body still under its owner also permits replacement");
        Recruit(Fighter);
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Scout.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Game.SettleGoals();
        Require(Last(Runner).Job == Job.Fighter && Game.CurrentGameResult.Value == GameResult.None,
            "the revived former ally regains its original fighter role and counts as an opponent");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsDead, "only the current mole can be ignored for elimination");
        CheckMoleBoard(true, Fighter.OwnerClientId, Runner, soleSurvivor: true);

        ShepherdRound(3);
        Recruit(Runner);
        Fighter.Grab(Chef);
        byte[] occupied = Snapshot(Chef);
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .125f);
        byte[] down = Snapshot(Chef);
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .125f);
        byte[] live = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            void Press()
            {
                InputController.instance.sprint = true;
                Tick(Time.time + .0625f);
                Invoke(_advanced, "LateUpdate");
                InputController.instance.sprint = false;
            }
            Fighter.RatStateVar.Value = RatController.RatState.Stunned;
            messages.Inject(Scout.OwnerClientId, down);
            Press();
            Require(messages.Sent.Count == 0, "a peer cannot authorize recruiting a stunned captive");
            Fighter.RatStateVar.Value = RatController.RatState.Normal;
            messages.Inject(0, down);
            Press();
            Require(messages.Sent.Count == 1 && messages.Sent[0].Id == 0 && Is<PressMessage>(messages.Sent[0].Bytes) &&
                Decode<PressMessage>(messages.Sent[0].Bytes).Role == RoleKeys.Of(ChefStyle.Shepherd),
                "the remote chef can use Shift on the host's confirmed death cue even before local body state catches up");
            messages.Inject(0, live);
            Press();
            Require(messages.Sent.Count == 2 && Is<PressMessage>(messages.Sent[1].Bytes) &&
                Decode<PressMessage>(messages.Sent[1].Bytes).Role == RoleKeys.Of(ChefStyle.Shepherd),
                "the same Shift request can replace a living mole after revival");
        }, occupied);
    }

    private static void CheckMoleReplacementRace()
    {
        ShepherdRound(4);
        Recruit(Runner);
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .125f);
        Fighter.Grab(Chef);
        void ReviveOnDrop(NetworkBehaviourReference previous, NetworkBehaviourReference current)
        {
            if (!current.TryGet(out ChefController _))
                Runner.RatStateVar.Value = RatController.RatState.Normal;
        }
        Fighter.HeldByVar.OnValueChanged += ReviveOnDrop;
        RecruitHeld(Fighter);
        Require(Runner.RatStateVar.Value == RatController.RatState.Dead && Last(Fighter).Job == Job.Mole,
            "the new mole is recruited before the original passenger is released");
        ReleaseMole(Fighter);
        Fighter.HeldByVar.OnValueChanged -= ReviveOnDrop;
        Tick(Time.time + .5f);
        Require(!Chef.HeldRat && Fighter.pickup.drops == 1 && Last(Chef).Cue == Cue.None &&
            Last(Chef).MoleOwnerPlusOne == Fighter.OwnerClientId + 1 && Last(Runner).Job == Job.Fighter && Last(Fighter).Job == Job.Mole,
            "revival inside the separate native release callback cannot undo the completed handoff");
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Recruit(Scout);
        Runner.RatStateVar.Value = Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(Last(Runner).Job == Job.Fighter && Last(Fighter).Job == Job.None && Last(Scout).Job == Job.Mole &&
            Game.RatControllers.All(rat => Last(rat).MoleOwnerPlusOne == Scout.OwnerClientId + 1) &&
            Runner.RatStateVar.Subscribers == 0 && Fighter.RatStateVar.Subscribers == 0 && Scout.RatStateVar.Subscribers == 1,
            "consecutive handoffs keep one watched body and restore both prior roles");
        var watched = Scout;
        ShepherdRound(3);
        Require(watched.RatStateVar.Subscribers == 0, "a new round detaches the final death listener");
    }

    private static void CheckConvertedJobs()
    {
        foreach (var job in new[] { Job.Wildcard, Job.Fighter, Job.Scout, Job.Medium, Job.Puppeteer, Job.None })
        {
            ShepherdRound(3, first: job);
            if (job == Job.Scout)
            {
                Runner.PressTaunt();
                Require(Last(Runner).BoostUntil > Time.time, "the scout has an active ability before recruitment");
            }
            if (job == Job.Fighter)
            {
                Runner.Grab(Chef);
                Runner.PressTaunt();
                Require(Last(Runner).Struggle == 1 && Last(Runner).Wait == 0,
                    "the captive fighter has started an escape before recruitment");
            }
            Recruit(Runner);
            Tick(Time.time + 100);
            var state = Last(Runner);
            Require(state.Job == Job.Mole && state.Energy == 0 && state.Struggle == 0 && state.RotationAt == 0 &&
                state.BoostUntil == 0 && state.Wait == 0 && state.Cooldown == 30, $"recruitment suspends the former {job} skill");
            Recruit(Fighter);
            Tick(Time.time + .5f);
            var restored = Last(Runner);
            Require(job == Job.Wildcard ? restored.RotationAt > Net.ServerTime.Time && restored.Job != Job.Mole :
                restored.Job == job && restored.Struggle == 0 && restored.RotationAt == 0,
                $"changing recruits returns the former {job} to its original slot");
        }

        ShepherdRound(2, second: Job.Magician);
        Recruit(Runner);
        Runner.CharacterController.transform.position = new Vector3(.3f);
        int before = Bus.Sent.Count;
        Fighter.PressTaunt();
        Require(Effects(before, EffectKind.NoSwap).Length == 0 && Effects(before, EffectKind.Swapping).Single().Id == Fighter.OwnerClientId &&
            Almost(Fighter.HungerAmountVar.Value, .85f) && Last(Fighter).Wait == 20 && Last(Runner).Job == Job.Mole &&
            Runner.CharacterController.transform.position == Vector3.zero && Fighter.CharacterController.transform.position.x == .3f,
            "a magician exchanges positions with the only other rat even when it is the mole");
        foreach (var condition in new[] { RatController.RatState.Normal, RatController.RatState.Stunned, RatController.RatState.Dead })
        {
            ShepherdRound(2, second: Job.Puppeteer);
            Recruit(Runner);
            Runner.CharacterController.transform.position = new Vector3(.3f);
            Runner.RatStateVar.Value = condition;
            if (condition == RatController.RatState.Dead)
                Runner.ControllingClientIdVar.Value = 999;
            Fighter.PressPuppet(Runner.NetworkObject);
            Require(Last(Chef).PuppetShell == Runner.NetworkObjectId && Last(Fighter).PuppetActor == Fighter.NetworkObjectId &&
                Last(Fighter).Wait == 20 && Runner.RatStateVar.Value == condition && Almost(Fighter.HungerAmountVar.Value, .95f),
                $"puppetry accepts the {condition} mole under the same conditions as an ordinary rat");
        }

        ShepherdRound(3, first: Job.Puppeteer);
        Fighter.CharacterController.transform.position = new Vector3(.2f);
        Scout.CharacterController.transform.position = new Vector3(2);
        Runner.PressPuppet(Fighter.NetworkObject);
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId, "the puppet is active before the redirected catch");
        Runner.Grab(Chef);
        Require(Chef.HeldRat == Fighter, "the shepherd really holds the outer rat");
        Recruit(Fighter);
        Require(Last(Chef).PuppetActor == 0 && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 20,
            "the outer rat changes side and the old actor keeps the cooldown");

        ShepherdRound(3, localChef: true, first: Job.Trickster);
        Recruit(Runner);
        int decoys = UiProbe.Decoys;
        UiProbe.AllowSceneEffect = true;
        Bus.Inject(Runner.OwnerClientId, AimedRequest(45));
        Runner.PressTaunt();
        Require(UiProbe.Decoys == decoys && Last(Runner).Wait == 0, "neither old decoy input route casts after recruitment");
    }

    private static byte[] ReportPacket(MoleView view) => ActionPacket(view);

    private static void CheckMoleInjury()
    {
        ShepherdRound(3);
        Recruit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        Require(Last(Fighter) is { Job: Job.Mole, TrapMeters: 12 } && Fighter.Revive.CanBeInteractedBy(Runner),
            "a stunned mole is injured and can receive the ordinary teammate rescue");
        Fighter.Revive.StartInteract(Runner);
        Fighter.Revive.Advance(1);
        Tick(Time.time + .5f);
        Require(Fighter.Revive.Revives == 1 && !Fighter.IsStunnedOrDead() && Last(Fighter) is { Job: Job.Mole, TrapMeters: 12 },
            "one normal rescue wakes the mole while preserving the injury and side");
    }

    private static void CheckMoleReports()
    {
        ShepherdRound(8);
        Recruit(Runner);
        var marks = UiProbe.MoleMarks;
        marks.Clear();
        var rats = Game.RatControllers;
        for (int i = 1; i < rats.Count; i++)
            rats[i].CharacterController.transform.position = new Vector3(i, 0, 6);
        rats[3].CharacterController.transform.position = new Vector3(0, 0, -6);
        rats[4].CharacterController.transform.position = new Vector3(0, 7, 6);
        rats[5].caged = true;
        rats[6].EnteredObject = new RatEnterable();
        rats[7].RatStateVar.Value = RatController.RatState.Dead;
        Fighter.VisibilityCheckPoints.Add(Fighter.CharacterController.transform);
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Last(Runner).Wait == 0 && Effects(before, EffectKind.Echo).Length == 0 && marks.Count == 0,
            "native F cannot duplicate a camera report");
        GameCamera.instance.Cam.transform.eulerAngles = default;
        Physics.Path = new[] { new Collider { Parent = Runner }, new Collider { Parent = Fighter } };
        InputController.instance.taunt = true;
        Draw();
        var echoes = Effects(before, EffectKind.Echo);
        Require(echoes.Length == 2 && echoes[0].Cast.X == 1 && echoes[1].Cast.X == 2 &&
            echoes.All(e => e.Id == Chef.OwnerClientId && e.Cast.Start == Time.time + 3),
            "only the shepherd receives Echo for each visible enemy");
        Require(Effects(before, EffectKind.MoleMark).Length == 0 && marks.Count == 2 &&
            marks.SequenceEqual(echoes.Select(e => (e.Cast.Actor, e.Cast.Start, e.Cast.X, e.Cast.Y, e.Cast.Z, 0f))),
            "the host mole gets the same two targets, coordinates and deadlines locally without broadcasting either position");
        Require(Last(Runner).Wait == 29 && Last(Runner).Cooldown == 29, "reports use the interpolated eight-rat cooldown");
        Fighter.CharacterController.transform.position = new Vector3(25);
        InputController.instance.taunt = true;
        Draw();
        Require(Effects(before, EffectKind.Echo).Length == 2 && Effects(before, EffectKind.Echo)[0].Cast.X == 1 &&
            marks.Count == 2 && marks[0].X == 1,
            "a retry cannot refresh the fixed positions during cooldown");
        Runner.HungerAmountVar.Value = .001f;
        Fighter.HungerAmountVar.Value = .5f;
        Tick(Time.time + .5f);
        Require(Runner.HungerAmountVar.Value == .001f && Fighter.HungerAmountVar.Value == .5f,
            "the mole and its teammate keep their current hunger after a report");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Runner.ControllingClientIdVar.Value = 999;
        var ghost = new GhostController { OwnerClientId = 0, ControllingClientIdVar = new(0), NetworkObjectId = 800 };
        Game.Ghosts.Add(ghost);
        Tick(Time.time + 1);
        Require(Last(ghost).Job == Job.Ghost && Last(ghost).MoleOwnerPlusOne == 1, "a dead mole retains its side as a ghost");
        var revived = new RatController(0) { NetworkObjectId = 804 };
        revived.InFirstPersonVar.Value = true;
        revived.HungerAmountVar.Value = .1f;
        rats.Add(revived);
        Game.Ghosts.Remove(ghost);
        Tick(Time.time + .5f);
        Require(Last(revived).Job == Job.Mole && Last(revived).Wait == 0 && revived.HungerAmountVar.Value == .1f,
            "the revived body keeps its allegiance and hunger and can immediately report");
        Physics.Wall = true;
        InputController.instance.taunt = true;
        Draw();
        Physics.Wall = false;
        Require(Last(revived).Wait == 0 && marks.Count == 3 && marks[2].Yaw == 1,
            "an empty view gives private empty feedback without spending report cooldown");
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 29 && marks.Count == 4 && marks[3].Yaw == 0 && Effects(before, EffectKind.Echo).Length == 3,
            "the revived mole can immediately report again after an empty view");
        PickFood(Runner, 4198, .5f).CompleteInstantInteraction(Runner);
        PickFood(revived, 4199, 1f).CompleteInstantInteraction(revived);
        Tick(Time.time + .125f);
        Require(Last(revived).Wait == 14.375f && Last(revived).Cooldown == 29,
            "only the current body can halve the remaining report cooldown");
        Tick(Time.time + 14.375f);
        Net.Disconnect(Chef.OwnerClientId);
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 0 && marks.Count == 4,
            "a missing shepherd cannot receive intelligence, consume a charge or trigger empty feedback");
        Net.ConnectedClients.Add(Chef.OwnerClientId, new object());
        Physics.Wall = true;
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 0 && Effects(before, EffectKind.Echo).Length == 3 && marks.Count == 5 &&
            marks[4] == (revived.NetworkObjectId, Net.ServerTime.Time + 3, 0f, 0f, 0f, 1f),
            "a wall behind player colliders prevents reports while the empty scan costs no cooldown");
        Physics.Wall = false;
        Physics.Path = Enumerable.Range(0, 16).Select(_ => new Collider { Parent = revived }).ToArray();
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 0 && Effects(before, EffectKind.Echo).Length == 3 && marks.Count == 6 &&
            marks[5].Yaw == 1 && Effects(before, EffectKind.MoleMark).Length == 0,
            "a saturated visibility query cannot prove a clear line of sight and costs no cooldown");

        marks.Clear();
        ShepherdRound(12, localChef: true);
        Recruit(Runner);
        Runner.InFirstPersonVar.Value = false;
        Fighter.CharacterController.transform.position = new Vector3(2);
        foreach (var rat in rats.Skip(2))
            rat.CharacterController.transform.position = new Vector3(-7);
        var view = new MoleView { Actor = Runner.NetworkObjectId, Yaw = 90, Distance = 4, Fov = 43, Aspect = 2 };
        int local = UiProbe.Echoes;
        before = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(view));
        foreach (float distance in new[] { float.NaN, float.PositiveInfinity, -1f, 0f, 14f })
        {
            var wrong = view;
            wrong.Distance = distance;
            Bus.Inject(Runner.OwnerClientId, ReportPacket(wrong));
        }
        var stale = view;
        stale.Actor = 804;
        Bus.Inject(Runner.OwnerClientId, ReportPacket(stale));
        Runner.caged = true;
        Bus.Inject(Runner.OwnerClientId, ReportPacket(view));
        Runner.caged = false;
        Physics.Wall = true;
        Bus.Inject(Runner.OwnerClientId, ReportPacket(view));
        Physics.Wall = false;
        Require(UiProbe.Echoes == local && Last(Runner).Wait == 0 && Bus.Sent.Count == before,
            "peer input, invalid orbit, previous body, cage and an obstructed camera all cost nothing");
        Bus.Inject(Runner.OwnerClientId, ReportPacket(view));
        Bus.Inject(Runner.OwnerClientId, ReportPacket(view));
        Require(UiProbe.Echoes == local + 1 && UiProbe.EchoActor == Fighter.NetworkObjectId && UiProbe.EchoX == 2 &&
            Last(Runner).Wait == 23 && Effects(before, EffectKind.Echo).Length == 0,
            "a remote third-person report reaches the local chef once without broadcasting the position");
        var personal = Effects(before, EffectKind.MoleMark).Single();
        Require(marks.Count == 0 && personal.Id == Runner.OwnerClientId && personal.Cast.Actor == UiProbe.EchoActor &&
            personal.Cast.X == UiProbe.EchoX && personal.Cast.Start == UiProbe.EchoUntil && personal.Cast.Yaw == 0,
            "the chef never receives the remote mole's separate result");

        // A bystander hosts the round. Both private recipients are remote.
        ShepherdRound(4);
        Recruit(Fighter);
        Fighter.FirstPersonCameraPosition.position = Vector3.zero;
        Runner.CharacterController.transform.position = new Vector3(-1, .25f, 5);
        Scout.CharacterController.transform.position = new Vector3(1, -.5f, 6);
        Other.CharacterController.transform.position = new Vector3(0, 0, -4);
        var report = ReportPacket(new MoleView { Actor = Fighter.NetworkObjectId, Fov = 60, Aspect = 1.5f });
        before = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, report);
        var sent = Effects(before, EffectKind.MoleMark);
        echoes = Effects(before, EffectKind.Echo);
        Require(marks.Count == 0 && UiProbe.Echoes == local + 1 && sent.Length == 2 && echoes.Length == 2 &&
            sent.All(mark => mark.Id == Fighter.OwnerClientId) && echoes.All(e => e.Id == Chef.OwnerClientId) &&
            sent.Zip(echoes, (mark, echo) => mark.Bytes.Skip(At<Cast>(nameof(Cast.Actor))).SequenceEqual(echo.Bytes.Skip(At<Cast>(nameof(Cast.Actor))))).All(same => same),
            "both remote recipients get identical report payloads except for the effect code and neither bystander gets a copy");
        var active = Snapshot(Fighter);
        float reported = Time.time;
        Tick(reported + 30);
        Physics.Wall = true;
        before = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, report);
        Physics.Wall = false;
        var miss = Effects(before, EffectKind.MoleMark).Single();
        Require(miss.Id == Fighter.OwnerClientId && miss.Cast.Actor == Fighter.NetworkObjectId &&
            miss.Cast.Start == Net.ServerTime.Time + 3 && miss.Cast.Yaw == 1 &&
            miss.Cast.X == 0 && miss.Cast.Y == 0 && miss.Cast.Z == 0 && Effects(before, EffectKind.Echo).Length == 0 &&
            Last(Chef).BoostUntil == 0 && Last(Fighter).Wait == 0,
            "a valid empty scan sends one private miss without opening a jump or charging cooldown");
        Time.time = reported;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(Other.OwnerClientId, sent[0].Bytes);
            Require(marks.Count == 0, "another client cannot inject a report result");
            foreach (var mark in sent)
                messages.Inject(0, mark.Bytes);
            Require(marks.Count == 2 && marks[0].Actor == Runner.NetworkObjectId && marks[1].Actor == Scout.NetworkObjectId &&
                UiProbe.Echoes == local + 1, "the reporting guest receives personal marks without entering the chef Echo route");
            Tick(reported + 30);
            messages.Inject(0, miss.Bytes);
            Require(marks.Count == 3 && marks[2].Yaw == 1 && UiProbe.Echoes == local + 1,
                "the reporting guest also receives the private empty result once");
        }, active);
        marks.Clear();
    }

    private static RatEatable PickFood(RatController rat, ulong id, float amount, bool instant = true)
    {
        var meal = new RatEatable { NetworkObjectId = id, InstantlyEat = instant, FoodAmount = amount };
        meal.PickupInteractable.NetworkObjectId = id;
        meal.PickupInteractable.Food = meal;
        meal.PickupInteractable.transform.position = rat.CharacterController.transform.position;
        meal.PickupInteractable.PickupServerRpc(new(rat), rat.OwnerClientId);
        meal.PickupInteractable.Update();
        return meal;
    }

    private static void CheckMoleFood()
    {
        ShepherdRound(3, localChef: true, second: Job.None);
        Recruit(Runner);
        Runner.InFirstPersonVar.Value = false;
        Fighter.CharacterController.transform.position = new Vector3(2);
        Scout.CharacterController.transform.position = new Vector3(-7);
        ulong owner = Runner.OwnerClientId;
        var packet = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Yaw = 90, Distance = 4, Fov = 43, Aspect = 2 });
        PickFood(Runner, 4200, .5f).CompleteInstantInteraction(Runner);
        Bus.Inject(owner, packet);
        Require(Last(Runner).Wait == 30, "food before the first report cannot bank a discount");
        float start = Time.time;
        var other = PickFood(Fighter, 4201, .5f);
        other.IncrementFoodEatenServerRpc(owner);
        other.CompleteInstantInteraction(Fighter);
        Runner.HungerAmountVar.Value = .25f;
        var meal = PickFood(Runner, 4202, 1f, false);
        meal.StartInteract(Runner);
        meal.Advance(1.25f);
        meal.StopInteract(Runner);
        Tick(start + 10f);
        Require(Last(Runner).Wait == 20f && other.Meals == 2 && !Fighter.HeldObject && Runner.HungerAmountVar.Value == .25f &&
            meal.Meals == 0, "feeding, an interrupted bite and another player's food leave the report clock alone");

        // 剩余 20 秒时吃 40% 面包 -> 减 20%，剩 16 秒；重复计分 RPC 去重，只生效一次。
        meal.PickupInteractable.Drop(Runner);
        var bread = PickFood(Runner, 4203, .4f);
        bread.IncrementFoodEatenServerRpc(owner);
        bread.CompleteInstantInteraction(Runner);
        Tick(start + 10f);
        Require(bread.Meals == 2 && Almost(Last(Runner).Wait, 16f) && Last(Runner).Cooldown == 30,
            "forty percent food cuts a fifth of the remaining cooldown even if the native meal counter runs twice");

        // 等到剩 8 秒，吃 50% 小奶酪 -> 剩 6 秒，再吃 10% 薯条 -> 剩 5.7 秒。
        Tick(start + 18f);
        PickFood(Runner, 4204, .5f).CompleteInstantInteraction(Runner);
        Tick(start + 18f);
        Require(Almost(Last(Runner).Wait, 6f) && Last(Runner).Energy == 0 && Last(Chef).Wait == 0,
            "half food cuts a quarter of eight remaining seconds");
        PickFood(Runner, 4205, .1f).CompleteInstantInteraction(Runner);
        Tick(start + 18f);
        Require(Almost(Last(Runner).Wait, 5.7f), "ten percent food cuts a twentieth of six remaining seconds");

        PickFood(Runner, 4206, 0f).CompleteInstantInteraction(Runner);
        PickFood(Runner, 4207, -.25f).CompleteInstantInteraction(Runner);
        // No discount means no immediate frame. Wait for the ordinary 0.4-second broadcast.
        Tick(start + 18.5f);
        Require(Almost(Last(Runner).Wait, 5.2f), "empty and negative food leave the report deadline unchanged");
        Bus.Inject(owner, packet);
        Require(Almost(Last(Runner).Wait, 5.2f), "remaining cooldown still blocks a report");

        // 读条吃完一份 100% 食物，剩余冷却减半，并正常回复饱食度。
        meal.PickupInteractable.PickupServerRpc(new(Runner), owner);
        meal.PickupInteractable.Update();
        meal.StartInteract(Runner);
        meal.Advance(meal.InteractionTime);
        Tick(start + 18.5f);
        Require(Almost(Last(Runner).Wait, 2.6f) && Last(Runner).Energy == 0 && Last(Chef).Wait == 0 &&
            meal.Meals == 1 && !Runner.HeldObject && Runner.HungerAmountVar.Value == 1,
            "finishing a full meal restores hunger and halves the remaining report cooldown");

        Tick(start + 21.5f);
        Bus.Inject(owner, packet);
        Require(Last(Runner).Wait == 30, "the next report always costs the full opening tier");
        // 满腹再吃，仍按食物本身的 FoodAmount 减一半的比例。剩 20 秒吃 40% 面包 -> 16 秒，吃整个番茄 -> 减半。
        Tick(start + 31.5f);
        PickFood(Runner, 4208, .4f).CompleteInstantInteraction(Runner);
        Tick(start + 31.5f);
        Require(Runner.HungerAmountVar.Value == 1 && Almost(Last(Runner).Wait, 16f),
            "eating while already full still cuts the cooldown by half of the food amount");
        PickFood(Runner, 4209, 1f).CompleteInstantInteraction(Runner);
        Tick(start + 31.5f);
        Require(Almost(Last(Runner).Wait, 8f), "a whole meal on a full stomach still halves the remaining cooldown");
    }

    private static void CheckMoleTuning()
    {
        Require(Registered("Shepherd").Numbers.Select(n => n.Key).SequenceEqual(new[] { "swap", "boost" }),
            "Shepherd exposes only teleport window and approach boost sliders without a food slider");
        var echo = Skill("listen.marker");
        foreach (int tenths in new[] { 100, 5 })
        {
            echo.Value = tenths;
            ShepherdRound(3, localChef: true);
            echo.Value = echo.DefaultValue;
            Recruit(Runner);
            Runner.InFirstPersonVar.Value = false;
            Fighter.CharacterController.transform.position = new Vector3(2);
            Scout.CharacterController.transform.position = new Vector3(-7);
            var view = new MoleView { Actor = Runner.NetworkObjectId, Yaw = 90, Distance = 4, Fov = 43, Aspect = 2 };
            int before = Bus.Sent.Count;
            Bus.Inject(Runner.OwnerClientId, ReportPacket(view));
            var mark = Effects(before, EffectKind.MoleMark).Single().Cast;
            Require(mark.Actor == Fighter.NetworkObjectId && mark.Start == Net.ServerTime.Time + Math.Max(3, tenths / 10d) &&
                UiProbe.EchoUntil == mark.Start && Last(Chef).BoostUntil == Net.ServerTime.Time + 3,
                "both markers cover the three-second jump window and honor longer marker settings");
            PickFood(Runner, 4210, .25f).CompleteInstantInteraction(Runner);
            Tick(Time.time + .125f);
            Require(Almost(Last(Runner).Wait, 30 * .875f - .125f) && Last(Runner).Cooldown == 30,
                "a quarter bar cuts an eighth of the remaining report cooldown");
        }
    }

    private static void CheckMoleSubtitle(GameResult result, bool soleSurvivor, ScoreScreen board = null)
    {
        var hud = GameCanvas.instance.GetScreen<GameScreen>();
        string language = SokLoc.instance.CurrentLanguage;
        foreach (var (locale, replacement) in new[]
        {
            ("Chinese (Simplified)", "鼠队全灭，内鬼存活"),
            ("English", "Only the Mole survived."),
            ("German", null),
            ("Chinese (Traditional)", null)
        })
        {
            SokLoc.instance.CurrentLanguage = locale;
            if (board == null)
                hud.ShowGameEndMessage(result);
            else
                board.Refresh();
            string expected = soleSurvivor && replacement != null ? replacement : result.TranslateEnum();
            string actual = (board?.GameEndSubtitle ?? hud.GameEndSubtitle).text;
            Require(actual == expected, $"{locale} {(board == null ? "end message" : "scoreboard")} for {result}: expected '{expected}', got '{actual}'");
        }
        SokLoc.instance.CurrentLanguage = language;
    }

    private static void CheckMoleBoard(bool won, ulong owner, RatController former = null, bool soleSurvivor = false)
    {
        CheckMoleSubtitle(Game.CurrentGameResult.Value, soleSurvivor);
        Tick(Time.time + 5);
        Draw();
        Require(!RatLab.API.Round.Active && UiProbe.Hud == null && Game.CurrentGameState.Subscribers == 1,
            "only the Mole result listener remains after gameplay ends");
        Game.CurrentGameState.Value = GameState.ScoreScreen;
        var screen = new ScoreScreen();
        var mole = new ScoreData { ClientId = owner };
        var other = new ScoreData { ClientId = owner + 1 };
        var chef = new ScoreData { ClientId = owner, IsChefData = true };
        Game.ScoreDatas.Clear();
        Game.ScoreDatas.AddRange(new[] { other, mole, chef, new ScoreData { ClientId = owner + 2 } });
        Require(UiProbe.MoleBoard == null, "the results screen starts without a Mole table");
        screen.EnterScreen();
        CheckMoleSubtitle(Game.CurrentGameResult.Value, soleSurvivor, screen);
        Require(UiProbe.MoleBoard == 1, "the Mole's own rat row, not the chef row, moves to its table");
        Game.ScoreDatas.RemoveAt(3);
        screen.EnterScreen();
        Require(UiProbe.MoleBoard == 0, "opening the results screen again rebuilds the single Mole table");
        Require(screen.Score(mole, !won) == (won ? "bonus" : "none") &&
            screen.Score(other, !won) == (won ? "none" : "bonus") && screen.Score(chef, !won) == screen.Score(other, !won),
            "only the mole's rat row receives the chef-side victory bonus");
        Require(Game.GetControlledPlayerControllerForClient(owner).MyFakePlayer.Win == won,
            "the mole's end-game animation follows the chef result");
        if (former)
        {
            var oldScore = new ScoreData { ClientId = former.OwnerClientId };
            Require(screen.Score(oldScore, !won) == (won ? "none" : "bonus") &&
                former.MyFakePlayer.Win == !won, "the replaced mole receives ordinary rat-team score and victory pose");
        }
        if (!won)
        {
            GameManager.UnlockSteamAchievement("ACH_BEAT_CHEF");
            GameManager.UnlockSteamAchievement("ACH_BEAT_ROBOT");
            Game.UnlockHat("bow");
            GameManager.UnlockSteamAchievement("ACH_DARKMAGIC");
            Game.UnlockHat("wizard");
            if (NetworkManager.Singleton.LocalClientId == owner)
                Require(GameManager.Achievements.SequenceEqual(new[] { "ACH_DARKMAGIC" }) &&
                    Game.Hats.SequenceEqual(new[] { "wizard" }), "a losing mole retains only unrelated rewards");
            else
                Require(GameManager.Achievements.SequenceEqual(new[] { "ACH_BEAT_CHEF", "ACH_BEAT_ROBOT", "ACH_DARKMAGIC" }) &&
                    Game.Hats.SequenceEqual(new[] { "bow", "wizard" }), "a replaced mole regains the rat-team rewards");
        }
        // Replay only after checking the real scoring path, so this call cannot supply a missing identity.
        var result = _advanced.GetType().Assembly.GetType("RatLab.Advanced.MoleResult", throwOnError: true);
        result.GetMethod("Finish", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { owner });
        Require(Game.CurrentGameState.Subscribers == 1 && UiProbe.MoleBoard == 0 && screen.Score(mole, !won) == (won ? "bonus" : "none"),
            "a repeated finish retains the same identity and a single scoreboard listener");
        if (former && won)
        {
            result.GetMethod("Clear", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Require(Game.CurrentGameState.Subscribers == 0 && UiProbe.MoleBoard == null && screen.Score(mole, !won) == "none",
                "clearing an open scoreboard drops the current Mole identity and its listener immediately");
        }
        Game.CurrentGameState.Value = GameState.InLobby;
        CheckMoleSubtitle(Game.CurrentGameResult.Value, false, screen);
        GameManager.UnlockSteamAchievement("ACH_BEAT_CHEF");
        Game.UnlockHat("bow");
        Require(Game.CurrentGameState.Subscribers == 0 && UiProbe.MoleBoard == null &&
            GameManager.Achievements.Contains("ACH_BEAT_CHEF") &&
            Game.Hats.Contains("bow"), "the lobby forgets the old result and restores ordinary rewards");
    }

    private static void CheckMoleResults()
    {
        ShepherdRound(3);
        Recruit(Runner);
        Fighter.caged = true;
        Scout.RatStateVar.Value = RatController.RatState.Dead;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        screen.UpdateRatStats();
        Require(screen.LatestRatReport.CaughtCount == 1 && screen.LatestRatReport.DeadCount == 1 &&
            screen.LatestRatReport.FreeCount == 0, "the chef report excludes a free mole");
        Runner.caged = true;
        screen.UpdateRatStats();
        Require(screen.LatestRatReport.CaughtCount == 1 && Game.RatCage.GetRatReport().CaughtCount == 2,
            "the visible count excludes the ally while the cage remains occupied");
        Runner.caged = false;
        for (int i = 0; i < 3; i++)
            Game.SettleGoals();
        Require(Game.AllCaught == 1.5f && Game.CurrentGameResult.Value == GameResult.None,
            "the original two-second cage threshold still applies");
        Game.RatCage.CageDoorInteractable.IsOpenVar.Value = true;
        Game.SettleGoals();
        Require(Game.AllCaught == 0, "opening the cage cancels the timer");
        Game.RatCage.CageDoorInteractable.IsOpenVar.Value = false;
        for (int i = 0; i < 4; i++)
            Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsCaught, "a free mole does not prevent capture victory");
        CheckMoleBoard(true, 0);

        ShepherdRound(2);
        Recruit(Runner);
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsDead, "a living ally cannot prevent elimination victory");
        CheckMoleBoard(true, 0, soleSurvivor: true);
        ShepherdRound(2);
        Recruit(Runner);
        Runner.RatStateVar.Value = Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        Require(Game.GetControlledPlayerControllerForClient(0) == Runner && Game.CurrentGameResult.Value == GameResult.RatsDead,
            "the Mole can be dead before the ghost takes control");
        CheckMoleBoard(true, 0);
        ShepherdRound(2);
        Recruit(Runner);
        Net.Disconnect(Fighter.OwnerClientId);
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsDead, "a departed final opponent cannot block victory");
        ShepherdRound(2);
        Recruit(Runner);
        Game.SettleGoals(GameGoal.RingBell);
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Game.RestaurantRatingVar.Value == 0,
            "the last native star can still win for the opponents");
        CheckMoleBoard(false, 0);
        ShepherdRound(2);
        Recruit(Runner);
        Game.ChefControllers.Clear();
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.ChefsDead, "chef departure still wins for the rats");
        CheckMoleBoard(false, 0);

        ShepherdRound(2, style: ChefStyle.Listen);
        Fighter.caged = true;
        for (int i = 0; i < 5; i++)
            Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.None && Game.AllCaught == 0,
            "a free ordinary rat still prevents cage victory");
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.None, "a free ordinary rat still prevents elimination victory");
        Game.SettleGoals(GameGoal.PlayTape);
        GameManager.UnlockSteamAchievement("ACH_BEAT_CHEF");
        Game.UnlockHat("bow");
        Require(GameManager.Achievements.Count == 1 && Game.Hats.Count == 1, "ordinary rat victory rewards are preserved");
        Game.CurrentGameState.Value = GameState.ScoreScreen;
        Game.ScoreDatas.Clear();
        Game.ScoreDatas.Add(new ScoreData { ClientId = Runner.OwnerClientId });
        new ScoreScreen().EnterScreen();
        Require(UiProbe.MoleBoard == null, "a round without a Mole keeps the native results screen");
        ShepherdRound(2, style: ChefStyle.Listen);
        Runner.RatStateVar.Value = Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        CheckMoleSubtitle(GameResult.RatsDead, false);
        Game.CurrentGameState.Value = GameState.ScoreScreen;
        CheckMoleSubtitle(GameResult.RatsDead, false, new ScoreScreen());
        ShepherdRound(3);
        Recruit(Fighter);
        Game.SettleGoals(GameGoal.RingBell);
        GameManager.UnlockSteamAchievement("ACH_BEAT_CHEF");
        Game.UnlockHat("bow");
        Require(GameManager.Achievements.Count == 1 && Game.Hats.Count == 1, "a teammate's conversion cannot suppress local rewards");
        ShepherdRound(3);
        Recruit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Fighter.ControllingClientIdVar.Value = 999;
        Game.Ghosts.Add(new GhostController
        {
            OwnerClientId = Fighter.OwnerClientId,
            ControllingClientIdVar = new(Fighter.OwnerClientId),
            NetworkObjectId = 800
        });
        Runner.RatStateVar.Value = Scout.RatStateVar.Value = RatController.RatState.Dead;
        screen = GameCanvas.instance.GetScreen<GameScreen>();
        screen.UpdateRatStats();
        Require(screen.LatestRatReport.DeadCount == 2 && Game.RatCage.GetRatReport().DeadCount == 3,
            "a dead ally is excluded only from the visible enemy report");
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsDead, "the mole retains its side even after death");
        CheckMoleBoard(true, Fighter.OwnerClientId);
    }

    private static void CheckMoleGuest()
    {
        ShepherdRound(2, localChef: true);
        Recruit(Runner);
        AsGuest(Runner, _ =>
        {
            Fighter.RatStateVar.Value = RatController.RatState.Dead;
            // The native end RPC can arrive before either network variable has changed on the guest.
            CheckMoleSubtitle(GameResult.RatsDead, true);
            Game.EndGame(GameResult.RatsDead);
            CheckMoleBoard(true, Runner.OwnerClientId, soleSurvivor: true);
        });
        ShepherdRound(3, localChef: true);
        Recruit(Runner);
        var recipient = Runner;
        var snapshot = Snapshot(recipient);
        AsGuest(recipient, messages =>
        {
            var state = Decode<Frame>(UiProbe.LocalFrame);
            Require(state.Job == Job.Mole && state.MoleOwnerPlusOne == recipient.OwnerClientId + 1,
                "the guest receives a real personal mole frame");
            GameCamera.instance.Cam.transform.eulerAngles = new Vector3(350, 45);
            InputController.instance.taunt = true;
            Draw();
            var request = messages.Sent.Single();
            var view = Decode<MoleView>(request.Bytes);
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel &&
                view.Actor == recipient.NetworkObjectId && view.Distance == 0 && view.Yaw == 45 && view.Pitch == -10 &&
                view.Aspect == GameCamera.instance.Cam.aspect && view.Fov == GameCamera.instance.Cam.fieldOfView,
                "the guest sends only its own camera request with signed pitch");
            GameCamera.instance.Cam.transform.eulerAngles = default;
            Game.EndGame(GameResult.RatsCompletedGoals);
            CheckMoleBoard(false, recipient.OwnerClientId);
        }, snapshot, messages =>
        {
            var wrong = (byte[])snapshot.Clone();
            BitConverter.GetBytes(Fighter.OwnerClientId + 1).CopyTo(wrong, At<Frame>(nameof(Frame.MoleOwnerPlusOne)));
            messages.Inject(0, wrong);
            Draw();
            Require(UiProbe.LocalFrame == null && UiProbe.Hud == null,
                "a mole frame naming a different player cannot open a session");
        });
    }
}
