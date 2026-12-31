using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void PressHunter(ulong id) =>
        Bus.Inject(id, PressPacket(RoleKeys.Of(ChefStyle.Hunter), Time.time, default, Vector3.forward));

    private static void PressHunterShift()
    {
        InputController.instance.sprint = true;
        Draw();
        InputController.instance.sprint = false;
    }

    private static void CheckHunter()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(8, 0);
        var options = JobDraw.Styles.ToDictionary(style => style, StyleOption);
        var previous = options.ToDictionary(pair => pair.Key, pair => pair.Value.Value);
        foreach (var pair in options)
            pair.Value.Value = pair.Key == ChefStyle.Hunter;
        StartRound(Time.time + 1);
        foreach (var pair in previous)
            options[pair.Key].Value = pair.Value;
        Require(Last(Chef).Style == ChefStyle.Hunter && Last(Chef).Cooldown == 29 &&
            Last(Chef).HuntUntil == 0 && Last(Runner).HuntTier == 0, "the host can select only the Hunter with eight rats");
        var carried = Chef.HoldCheese(4201);
        InputController.instance.sprint = true;
        Tick(Time.time + .125f);
        Draw();
        Require(Last(Chef).Wait == 0 && Last(Runner).HuntUntil == 0, "the local hunter cannot begin while holding an item");
        carried.Drop(Chef);

        var rats = Game.RatControllers;
        foreach (var rat in rats.Take(4))
            rat.caged = true;
        var free = rats[5];
        AudioProbe.Clear();
        Tick(Time.time + .5f);
        Require(Last(Chef) is { HuntUntil: 0, HuntTier: 4, Wait: 0 } &&
            rats.All(r => Last(r).HuntTier == 0 && Last(r).HuntUntil == 0) &&
            UiProbe.TrailSeconds == 0 && AudioProbe.Matches(false) && AudioProbe.Chimes.Count == 0,
            "only the idle hunter sees the four-prisoner preview without tracks, silence or an alert");
        float oldDelta = Time.deltaTime;
        float oldHunger = Game.HungerTimeVar.Value;
        Time.deltaTime = .25f;
        Game.HungerTimeVar.Value = 10;
        float start = Time.time + .25f;
        Time.time = start;
        PressHunterShift();
        Tick(start);
        Draw();
        var active = Snapshot(free);
        Require(AudioProbe.Chimes.Count == 1, "entering a silent hunt after the preview still rings once");
        Require(Last(Chef).Wait == 24 && Last(Chef).Cooldown == 29 && Last(Chef).HuntUntil == start + 20 && Last(Chef).HuntTier == 4 &&
            UiProbe.TrailSeconds == 8 && active[At<Frame>(nameof(Frame.HuntTier))] == 4 &&
            rats.All(rat => Last(rat).HuntTier == 4 && Last(rat).HuntUntil == start + 20),
            "the twenty-second hunt reports four actual prisoners to both sides with the capped trail window");
        // No native Update ran here. Only the extra fraction of the normal .25 / 10 hunger expense is present.
        Require(Almost(free.HungerAmountVar.Value, .98875f) && Runner.HungerAmountVar.Value == 1,
            "four prisoners add only forty-five percent of native hunger drain outside the cage");
        Chef.PhysicsTick();
        Require(Chef.WalkDuringStep == 1 && Chef.CrouchDuringStep == .5f, "active hunt alone never grants speed");
        UiProbe.Following = true;
        Draw();
        Chef.PhysicsTick();
        Require(Almost(Chef.WalkDuringStep, 1.4f) && Almost(Chef.CrouchDuringStep, .7f) &&
            Chef.Acceleration == 1 && Chef.CrouchAcceleration == .5f, "following fresh prints grants forty percent only inside the step");
        free.Grab(Chef);
        Chef.PhysicsTick();
        Require(Chef.HeldRat == free && Almost(Chef.WalkDuringStep, 1.25f),
            "any free rat can be grabbed and the ordinary carry bonus takes over without stacking");
        free.pickup.DropRatServerRpc(new(free), new(Chef));
        Runner.caged = false;
        float beforeRescue = free.HungerAmountVar.Value;
        Tick(start + .125f);
        Draw();
        Chef.PhysicsTick();
        Require(Last(Chef).HuntTier == 3 && Last(free).HuntTier == 3 && Last(free).HuntUntil == start + 20 &&
            Almost(beforeRescue - free.HungerAmountVar.Value, .01125f) && Almost(Chef.WalkDuringStep, 1.4f) &&
            UiProbe.TrailSeconds == 8, "a four-to-three rescue updates the live count without reducing capped bonuses");
        var three = Snapshot(free);
        Fighter.caged = false;
        Tick(start + .1875f);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntTier == 2 && UiProbe.TrailSeconds == 7.5f && Almost(Chef.WalkDuringStep, 1.4f),
            "two prisoners add half a second of tracking without another speed increase");
        var two = Snapshot(free);
        Scout.RatStateVar.Value = RatController.RatState.Dead;
        Tick(start + .25f);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntTier == 1 && UiProbe.TrailSeconds == 7 && Almost(Chef.WalkDuringStep, 1.4f),
            "one prisoner still grants the full fifteen additional points while following");
        Other.caged = false;
        float hunger = free.HungerAmountVar.Value;
        Tick(start + .5f);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntTier == 0 && free.HungerAmountVar.Value == hunger && Last(Chef).HuntUntil == start + 20 &&
            UiProbe.TrailSeconds == 4 && Almost(Chef.WalkDuringStep, 1.25f),
            "no remaining live prisoners means no pressure while the hunt itself continues");
        Tick(start + 19.875f);
        Require(Last(free).HuntUntil == start + 20, "the original hunt is still live just before its deadline");
        Tick(start + 20);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntUntil == 0 && Last(Chef).Wait == 4 && UiProbe.TrailSeconds == 0 && Chef.WalkDuringStep == 1,
            "the exact deadline clears trails and acceleration without refunding cooldown");
        Time.deltaTime = oldDelta;
        Game.HungerTimeVar.Value = oldHunger;
        UiProbe.Following = false;

        // The discounted cooldown ends between snapshots. Exercise the actual Shift edge.
        Tick(start + 23.875f);
        Require(Last(Chef).Wait == .125f, "the last snapshot still has a fraction of cooldown left");
        int denied = UiProbe.Denials;
        InputController.instance.sprint = true;
        Tick(start + 23.9375f);
        Draw();
        Require(UiProbe.Denials == denied + 1 && Last(Runner).HuntUntil == 0, "an early press stays blocked");
        InputController.instance.sprint = true;
        Tick(start + 24);
        Draw();
        Require(Last(Runner).HuntUntil == start + 44 && Last(Chef).Wait == 29,
            "Shift at the cooldown deadline starts a new hunt without waiting for a ready snapshot");

        Time.time = start;
        AudioProbe.Clear();
        AsGuest(free, messages =>
        {
            float Step(bool sprint = true)
            {
                free.SprintAmountVar.Value = .5f;
                free.IsSprinting = sprint;
                free.PhysicsTick();
                return free.SprintAmountVar.Value;
            }
            Require(Almost(Step(), .4942f) && Almost(Step(false), .504f),
                "the guest receives four prisoners but pays at most forty-five percent extra on actual spend");
            Require(AudioProbe.Matches(true) && AudioProbe.Chimes.Count == 0,
                "joining during a silent hunt suppresses footsteps and proximity without replaying an old bell");
            messages.Inject(0, two);
            Draw();
            Require(AudioProbe.Matches(false) && AudioProbe.Chimes.Count == 1,
                "dropping below three prisoners restores sound and plays one bell");
            messages.Inject(0, three);
            Draw();
            messages.Inject(0, active);
            Draw();
            Require(AudioProbe.Matches(true) && AudioProbe.Chimes.Count == 2,
                "entering tier three plays one bell and a fourth prisoner does not replay it");
            free.caged = true;
            Require(Almost(Step(), .496f), "a caged owner stops paying extra before the next server frame");
            free.caged = false;
            Tick(start + 2);
            Draw();
            Require(Almost(Step(), .496f) && AudioProbe.Matches(false) && AudioProbe.Chimes.Count == 2,
                "lost snapshots clear pressure and sound suppression without replaying old cues");
            messages.Inject(0, active);
            Require(Almost(Step(), .4942f), "a fresh host frame restores pressure during the original window");
            Tick(start + 20);
            messages.Inject(0, active);
            Require(Almost(Step(), .496f), "a late frame cannot extend pressure past its server deadline");
        }, active);
        AudioProbe.Clear();
        CheckRemoteHunt();
        CheckHuntExceptions();
        CheckHuntReports();
        CheckHuntReportSettings();
        CheckGuestAnalysis();
    }

    private static void HuntFrame(RatController source, bool use = false, bool shift = false, bool drawFirst = false)
    {
        // The engine supplies one input edge and the print resolved by the camera on this frame.
        UiProbe.AimedPrint = source;
        var input = InputController.instance;
        input.use = use;
        input.sprint = shift;
        Tick(Time.time);
        if (drawFirst)
            Draw();
        Chef.Interact();
        if (!drawFirst)
            Draw();
        input.use = input.sprint = false;
        UiProbe.AimedPrint = null;
    }

    private static void AnalyzePrint(RatController source)
    {
        HuntFrame(source);
        HuntFrame(source, use: true);
    }

    private static void CheckHuntReports()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 0);
        Skill(nameof(Tuning.EchoTenths)).Value = 5;
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        Skill(nameof(Tuning.EchoTenths)).Value = Tuning.Defaults.EchoTenths;
        int reports = UiProbe.HuntMarks.Count, analyses = UiProbe.Analyses;
        float start = Time.time;
        HuntFrame(Runner, shift: true);
        Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed &&
            UiProbe.HuntMarks.Count == reports && Last(Chef).HuntUntil == start + 20,
            "the opening Shift starts a hunt without analyzing the print already in view");
        int sent = Bus.Sent.Count;
        UiProbe.Following = true;
        HuntFrame(Runner);
        HuntFrame(Runner, shift: true);
        UiProbe.Following = false;
        Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker &&
            Last(Chef).HuntUntil == start + 20, "following a print and pressing Shift again cannot analyze or recast");
        HuntFrame(null, use: true);
        Require(!UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker,
            "Use cannot confirm a print that just disappeared");
        HuntFrame(Runner, use: true);
        Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker,
            "Use does not consume a print before its prompt was shown");
        HuntFrame(Fighter, use: true);
        Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker,
            "an intersecting trail cannot silently switch the prompted rat on the Use frame");

        var action = new EmergencyInteractable();
        action.IsActivatedVar.Value = true;
        int processed = Chef.ProcessedTargets;
        Chef.PossibleInteractables.Add(action);
        HuntFrame(Fighter, use: true);
        Require(!UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && action.CanBeInteractedBy(Chef) &&
            Chef.PossibleInteractables.Contains(action) && Chef.ProcessedTargets == processed + 1,
            "a native Use candidate is processed normally and suppresses analysis");
        Chef.PossibleInteractables.Remove(action);
        HuntFrame(Fighter);
        Chef.CurrentInteractable = action;
        HuntFrame(Fighter, use: true);
        Require(!UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && Chef.GetCurrentInteractable() == action,
            "an interaction already in progress still has priority after its candidate disappears");
        Chef.CurrentInteractable = null;

        var held = Chef.HoldCheese(4203);
        AnalyzePrint(Runner);
        Require(!UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed, "full hands suppress the print prompt and Use");
        held.Drop(Chef);
        HuntFrame(Runner);
        Runner.caged = true;
        HuntFrame(Runner, use: true);
        Runner.caged = false;
        Require(UiProbe.Analyses == analyses && !UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed &&
            UiProbe.HuntMarks.Count == reports, "caging a rat between prompt and Use invalidates its print");

        float found = start + .25f;
        void At(float elapsed)
        {
            Tick(found + elapsed);
            Draw();
        }
        var point = Fighter.CharacterController.transform;
        void CheckPoint(int number, Vector3 expected)
        {
            var mark = UiProbe.HuntMarks.Last();
            Require(UiProbe.HuntMarks.Count == reports + number && UiProbe.HuntMarker && mark.Actor == Fighter.NetworkObjectId &&
                mark.Point == expected && mark.Until == found + (number - 1) * 3 + 1.5,
                $"report {number} samples the original rat's current body for 1.5 seconds regardless of echo settings");
        }
        Tick(found);
        Runner.CharacterController.transform.position = new Vector3(.1f);
        var first = point.position = new Vector3(8, 1, -2);
        var alternate = new Placeable();
        Chef.PossibleInteractables.Add(alternate);
        AnalyzePrint(Fighter);
        Chef.PossibleInteractables.Remove(alternate);
        Require(UiProbe.AnalysisUsed && !UiProbe.AnalysisAvailable && UiProbe.Analyses == analyses + 1,
            "a right-click action leaves Use available for one analysis and then the prompt clears");
        CheckPoint(1, first);
        point.position = new Vector3(10, 2, -4);
        At(1.375f);
        AnalyzePrint(Runner);
        CheckPoint(1, first);
        At(1.5f);
        Require(!UiProbe.HuntMarker && UiProbe.AnalysisUsed, "the first fixed marker expires without reopening analysis");
        At(2.9375f);
        Require(!UiProbe.HuntMarker && UiProbe.HuntMarks.Count == reports + 1, "no early second sample");
        At(3);
        CheckPoint(2, point.position);
        point.position = new Vector3(-5, 3, 12);
        At(4.5f);
        Require(!UiProbe.HuntMarker && UiProbe.AnalysisUsed, "the second marker expires on the same fixed schedule");
        At(5.9375f);
        Require(!UiProbe.HuntMarker && UiProbe.HuntMarks.Count == reports + 2, "no early third sample");
        At(6);
        CheckPoint(3, point.position);
        At(7.5f);
        Require(!UiProbe.HuntMarker && UiProbe.AnalysisUsed, "the last marker expires without granting another target");
        At(9);
        AnalyzePrint(Runner);
        Require(!UiProbe.HuntMarker && UiProbe.AnalysisUsed && UiProbe.Analyses == analyses + 1 &&
            UiProbe.HuntMarks.Count == reports + 3 && Last(Chef).HuntUntil == start + 20 &&
            Last(Chef).Wait == 20.75f && Bus.Sent.Skip(sent).All(m => Is<StateMessage>(m.Bytes) && NoMark(Decode<Frame>(m.Bytes))),
            "one target per hunt, three reports, no cooldown extension, casts or coordinates sent to rats");

        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        PressHunterShift();
        AnalyzePrint(Runner);
        Require(UiProbe.AnalysisUsed && UiProbe.HuntMarker && UiProbe.Analyses == analyses + 2,
            "a new round grants a fresh analysis even if the previous hunt had time left");
        Runner.NetworkObjectId++;
        Tick(Time.time + .125f);
        Draw();
        Runner.NetworkObjectId--;
        Require(!UiProbe.HuntMarker, "replacing the target body clears its marker immediately");
        Tick(Time.time + 3);
        AnalyzePrint(Scout);
        Require(UiProbe.AnalysisUsed && UiProbe.HuntMarks.Count == reports + 4 && !UiProbe.HuntMarker,
            "restoring the old body number or choosing another print cannot revive a spent analysis");

        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        PressHunterShift();
        found = Time.time;
        AnalyzePrint(Runner);
        Runner.Teleport = new TeleportTube();
        At(3);
        Runner.Teleport = null;
        At(3.125f);
        Require(UiProbe.AnalysisUsed && !UiProbe.HuntMarker && UiProbe.HuntMarks.Count == reports + 5,
            "being inside a tube skips that sample even if the rat leaves inside its window");
        Runner.TeleporterFadeProgress = 1;
        At(6);
        Runner.TeleporterFadeProgress = 0;
        Require(UiProbe.HuntMarker && UiProbe.HuntMarks.Count == reports + 6 &&
            UiProbe.HuntMarks.Last().Actor == Runner.NetworkObjectId && UiProbe.HuntMarks.Last().Until == found + 7.5,
            "the last report tracks the same body outside the tube regardless of its local screen fade");
    }

    private static void CheckHuntReportSettings()
    {
        foreach (bool overlapping in new[] { true, false })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 0);
            OpenWithSkills(() => StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter),
                ("hunter.interval", overlapping ? 10 : 50),
                ("hunter.marker", overlapping ? 30 : 5));
            PressHunterShift();
            int reports = UiProbe.HuntMarks.Count;
            float start = Time.time;
            void At(float elapsed)
            {
                Tick(start + elapsed);
                Draw();
            }
            AnalyzePrint(Runner);
            var first = UiProbe.HuntMarker;
            Require(first && UiProbe.HuntMarks.Last().Until == start + (overlapping ? 3 : .5),
                "the first analysis marker uses the opening duration");
            var second = Runner.CharacterController.transform.position = new Vector3(7, 1, 4);
            if (overlapping)
            {
                At(.9375f);
                Require(UiProbe.HuntMarker == first, "a long marker stays in place until the next sample");
                At(1);
                var replacement = UiProbe.HuntMarker;
                Require(replacement && replacement != first && UiProbe.HuntMarks.Last().Point == second &&
                    UiProbe.HuntMarks.Last().Until == start + 4, "the next hit replaces a marker that still has time left");
                Runner.EnteredObject = new RatEnterable();
                At(2);
                Runner.EnteredObject = null;
                At(3.9375f);
                Require(UiProbe.HuntMarker == replacement && UiProbe.HuntMarks.Count == reports + 2,
                    "a missed third sample leaves the previous hit visible for its original duration");
                At(4);
                Require(!UiProbe.HuntMarker, "a missed sample cannot extend the earlier marker");
            }
            else
            {
                At(.5f);
                Require(!UiProbe.HuntMarker, "a half-second marker expires at the configured boundary");
                At(4.9375f);
                Require(UiProbe.HuntMarks.Count == reports + 1, "the long interval delays the second sample");
                At(5);
                Require(UiProbe.HuntMarker && UiProbe.HuntMarks.Last().Point == second &&
                    UiProbe.HuntMarks.Last().Until == start + 5.5, "the second hit uses both custom timing values");
                At(10);
                Require(UiProbe.HuntMarker && UiProbe.HuntMarks.Count == reports + 3 &&
                    UiProbe.HuntMarks.Last().Until == start + 10.5, "the third sample remains anchored to analysis start");
            }
        }
    }

    private static void CheckGuestAnalysis()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        PressHunter(4);
        var active = Snapshot(Chef);
        int reports = UiProbe.HuntMarks.Count;
        AsGuest(Chef, messages =>
        {
            HuntFrame(Fighter);
            HuntFrame(Fighter, shift: true);
            Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker &&
                messages.Sent.Count == 0, "a guest's second Shift cannot analyze or send another hunt request");
            HuntFrame(null, use: true);
            // The chef's native LateUpdate can also run after the plugin draws.
            HuntFrame(Fighter, use: true, drawFirst: true);
            HuntFrame(Fighter);
            Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker,
                "a same-frame prompt cannot consume Use even when the plugin draws first");
            HuntFrame(Fighter, use: true, drawFirst: true);
            Tick(Time.time);
            HuntFrame(Fighter);
            Require(UiProbe.AnalysisAvailable && !UiProbe.AnalysisUsed && !UiProbe.HuntMarker,
                "skipping a draw discards the stale interaction edge");
            HuntFrame(Fighter, use: true, drawFirst: true);
            HuntFrame(Fighter);
            Require(UiProbe.AnalysisUsed && UiProbe.HuntMarker && UiProbe.HuntMarks.Last().Actor == Fighter.NetworkObjectId &&
                messages.Sent.Count == 0, "a guest can retry and analyze locally without sending a command to the host");
            Tick(Time.time + 1.75f);
            Draw();
            Require(UiProbe.Hud == null && !UiProbe.HuntMarker, "lost snapshots remove the guest's hunt display");
            messages.Inject(0, active);
            AnalyzePrint(Runner);
            Require(UiProbe.AnalysisUsed && UiProbe.HuntMarks.Count == reports + 1 && !UiProbe.HuntMarker &&
                messages.Sent.Count == 0, "rejoining the same hunt cannot grant a second analysis");
        }, active);
    }

    private static void CheckHuntExceptions()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, new[] { Job.Fighter, Job.None, Job.None, Job.None }, ChefStyle.Hunter);
        Scout.caged = Other.caged = true;
        Runner.PressTaunt();
        PressHunter(4);
        Require(Last(Chef).Wait == 24 && Last(Chef).Cooldown == 30,
            "two prisoners discount the opening hunt while preserving the four-second gap");
        float delta = Time.deltaTime;
        float hungerTime = Game.HungerTimeVar.Value;
        Time.deltaTime = .25f;
        Game.HungerTimeVar.Value = 10;
        Runner.SprintAmountVar.Value = .5f;
        Runner.IsSprinting = true;
        Runner.PhysicsTick();
        Tick(Time.time + .25f);
        Require(Last(Runner).HuntTier == 2 && Last(Runner).BoostUntil > Time.time &&
            Runner.SprintAmountVar.Value == .5f && Almost(Runner.HungerAmountVar.Value, .9925f),
            "a boosted fighter under two-tier pressure pays only the extra hunger drain");
        Runner.Grab(Chef);
        Tick(Time.time + .25f);
        Require(Runner.IsHeldByChef && Almost(Runner.HungerAmountVar.Value, .985f) &&
            Scout.HungerAmountVar.Value == 1 && Other.HungerAmountVar.Value == 1,
            "a held rat still pays the extra hunger drain while both caged rats remain exempt");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .25f);
        Require(Almost(Runner.HungerAmountVar.Value, .985f), "a dead body receives no additional hunger drain");
        Time.deltaTime = delta;
        Game.HungerTimeVar.Value = hungerTime;
    }

    private static void CheckRemoteHunt()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        Skill("hunter.time").Value = 2;
        Skill("hunter.pressure").Value = 20;
        Skill("hunter.speed").Value = 60;
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        Skill("hunter.time").Value = 20;
        Skill("hunter.pressure").Value = 15;
        Skill("hunter.speed").Value = 25;
        Fighter.caged = true;
        Tick(Time.time + .5f);
        var preview = Snapshot(Chef);
        Require(Decode<Frame>(preview) is { HuntUntil: 0, HuntTier: 1, Wait: 0 } &&
            Game.RatControllers.All(rat => Last(rat).HuntTier == 0),
            "the host sends a private idle preview even when the hunter is remote");
        var food = Chef.HoldCheese(4202);
        int before = Bus.Sent.Count;
        PressHunter(4);
        food.Drop(Chef);
        Require(Bus.Sent.Count == before, "the host rejects a full-handed remote hunter command");
        float start = Time.time;
        PressHunter(4);
        PressHunter(4);
        Require(Last(Chef).Wait == 30 && Last(Chef).BoostUntil == start + 2 && Last(Runner).HuntUntil == start + 2 &&
            Last(Runner).HuntTier == 1, "one remote command locks the opening duration and starts one cooldown");
        Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .5f;
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .4952f), "the host rat uses the twenty-percent opening pressure setting");
        var active = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            Require(Decode<Frame>(UiProbe.LocalFrame) is { HuntUntil: 0, HuntTier: 1 } && UiProbe.TrailSeconds == 0,
                "a guest hunter accepts a preview without starting a hunt");
            messages.Inject(0, active);
            UiProbe.Following = true;
            Draw();
            Chef.PhysicsTick();
            Require(Almost(Chef.WalkDuringStep, 1.75f), "the remote hunter receives the configured speed plus one prisoner");
            Tick(start + 1);
            AnalyzePrint(Runner);
            Require(UiProbe.HuntMarker && UiProbe.HuntMarks.Last().Until == start + 2 && messages.Sent.Count == 0,
                "a guest's last marker cannot extend a short host-configured hunt");
            Tick(start + 2);
            Draw();
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 1 && !UiProbe.HuntMarker,
                "without a closing packet the server deadline still ends guest acceleration and reporting");
            UiProbe.Following = false;
        }, preview);
        EnterLobby(Time.time + 1);
        SeatPlayers(12, 12);
        StartRound(Time.time + 1, new Job[12], ChefStyle.Hunter);
        PressHunter(12);
        Require(Last(Chef).Wait == 23 && Last(Runner).HuntUntil == Time.time + 20 &&
            Locked("hunter.pressure") == 15, "the large room uses its own cooldown and restored hunt defaults");
        StartRound(Time.time + 1, new Job[12], ChefStyle.Hunter);
        Require(Last(Chef).Wait == 0 && Last(Chef).HuntUntil == 0 && Last(Runner).HuntTier == 0 && UiProbe.TrailSeconds == 0,
            "restarting a live hunt clears its timer and view");
        EnterLobby(Time.time + 1);
        SeatPlayers(31, 31);
        StartRound(Time.time + 1, new Job[31], ChefStyle.Hunter);
        foreach (var rat in Game.RatControllers.Skip(1))
            rat.caged = true;
        PressHunter(31);
        Runner.SprintAmountVar.Value = .5f;
        Runner.IsSprinting = true;
        Runner.PhysicsTick();
        Require(Last(Chef).HuntTier == 30 && Last(Chef).Wait == 22 && Last(Runner).HuntTier == 30 &&
            Almost(Runner.SprintAmountVar.Value, .4942f),
            "thirty prisoners reach both peers while the remaining free rat pays the same forty-five percent");
        Runner.caged = true;
        Tick(Time.time + .125f);
        Require(Last(Runner).HuntTier == 31 && Snapshot(Chef)[At<Frame>(nameof(Frame.HuntTier))] == 31,
            "the host counts and serializes all thirty-one living prisoners");
    }
}
