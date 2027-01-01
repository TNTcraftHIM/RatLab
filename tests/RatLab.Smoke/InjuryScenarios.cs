using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckNativeInjuries()
    {
        CheckStunRescue();
        CheckBandageHandoff();
        CheckBandageAfterStopping();
        CheckStunRecovery();
        CheckSwapRecovery();
        CheckGuestInjuryBeforeStun();
        CheckInjuryCleanup();
    }

    private static void CheckBandageAfterStopping()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        int before = Bus.Sent.Count;
        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        byte[] Notice() => Effects(before, EffectKind.Trap).Last(m => m.Id == Fighter.OwnerClientId).Bytes;
        var injury = Notice();
        void Self(byte action) => Bus.Inject(Fighter.OwnerClientId, ActionPacket(new CareRequest
        {
            Actor = Fighter.NetworkObjectId,
            Target = Fighter.NetworkObjectId,
            Start = Decode<Cast>(injury).Start,
            Action = action
        }));

        // In the trio the owner's moveTimer was zero while the host still read .1667 s.
        Fighter.moveTimer = .1667f;
        Self(CareRequest.StartAction);
        Fighter.moveTimer = 0;
        Self(CareRequest.Hold);
        Tick(Time.time + .1875f);
        Require(UiProbe.CareProgress(Fighter) == 0, "a moving start and a lone hold earn no time");
        Self(CareRequest.StartAction);
        Time.time += .0625f;
        Self(CareRequest.StartAction);
        Self(CareRequest.Hold);
        Tick(Time.time + .0625f);
        var progress = Notice();
        Require(Almost(Decode<Cast>(progress).X, .125f / 8), "only the accepted start sets the bandage clock");

        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, injury);
            var input = InputController.instance;
            var move = input.Move;
            input.Move = Vector3.zero;
            var screen = (GameScreen)GameCanvas.instance.CurrentScreen;
            var bar = screen.StatusBar;
            bool Visible() => bar.transform.parent.localScale == Vector3.one && !string.IsNullOrEmpty(screen.StatusBarText.text);
            int Count(byte action) => messages.Sent.Count(m => Is<CareRequest>(m.Bytes) && Decode<CareRequest>(m.Bytes).Action == action);
            void Key(bool held)
            {
                input.PlayerInput.actions["Interact_Use_2"].Held = input.use2Start = held;
                input.use2End = !held;
                Draw();
                input.use2Start = input.use2End = false;
            }
            Key(true);
            Require(Visible() && Count(CareRequest.StartAction) == 1, "the first stationary Q draws and sends immediately");
            // UpdateAnim clears moveTimer at 0.5 m/s. A slower coast can still exceed 1 cm before the first pulse.
            Fighter.CharacterController.transform.position.x += .015625f;
            Tick(Time.time + .0625f);
            Draw();
            Require(Visible() && Count(CareRequest.Stop) == 0, "a coasting frame must not consume the held Q");
            Tick(Time.time + .125f);
            Draw();
            Require(Visible() && bar.fillAmount == 0 && Count(CareRequest.StartAction) == 2,
                "no credit before the host accepts a fresh start on the next pulse");
            messages.Inject(0, progress);
            Tick(Time.time + .1875f);
            Draw();
            Require(Visible() && Almost(bar.fillAmount, .125f / 8) && Count(CareRequest.StartAction) == 2 && Count(CareRequest.Hold) > 0,
                "confirmed care follows the host and continues with holds only");
            Fighter.CharacterController.transform.position.x += .015625f;
            Draw();
            Tick(Time.time + .1875f);
            Draw();
            Require(!Visible() && Count(CareRequest.Stop) == 1 && Count(CareRequest.StartAction) == 2,
                "movement after confirmation still cancels without restarting on the old press");
            Key(false);
            messages.Sent.Clear();
            Key(true);
            Key(false);
            Tick(Time.time + .1875f);
            Draw();
            Require(!Visible() && Count(CareRequest.Stop) == 1 && Count(CareRequest.StartAction) == 1,
                "releasing Q while the host is still deciding leaves nothing to retry");
            Key(true);
            input.Move = Vector3.up;
            Draw();
            input.Move = Vector3.zero;
            Draw();
            Require(!Visible() && Count(CareRequest.Stop) == 2 && Count(CareRequest.StartAction) == 2,
                "new directional input interrupts a pending start even before the owner moves");
            Key(false);
            messages.Sent.Clear();
            Key(true);
            for (int i = 0; i < 5; i++)
            {
                Tick(Time.time + .15625f);
                Draw();
            }
            Require(!Visible() && Count(CareRequest.Stop) == 1 && Count(CareRequest.StartAction) == 5,
                "a resumed injury without new progress retries only inside the original timeout");
            Key(false);
            input.Move = move;
        });
    }

    // Run the stock timer through its real LateUpdate patch so E progress survives a handoff.
    private static void CareStep(RatReviveInteractable help, float seconds)
    {
        float old = Time.deltaTime;
        try
        {
            Time.deltaTime = seconds;
            Tick(Time.time + seconds);
            help.LateUpdate();
        }
        finally { Time.deltaTime = old; }
    }

    private static void CheckBandageHandoff()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var help = Fighter.Revive;
        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        double injury = UiProbe.InjuryStart(Fighter);
        void Self(byte action, double? at = null, ulong? sender = null, byte detail = 0) =>
            Bus.Inject(sender ?? Fighter.OwnerClientId, ActionPacket(new CareRequest
            {
                Actor = Fighter.NetworkObjectId,
                Target = Fighter.NetworkObjectId,
                Start = at ?? injury,
                Action = action,
                Detail = detail
            }));
        void Pulse(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                Self(CareRequest.Hold);
                Tick(Time.time + .125f);
            }
        }

        Require(injury > 0 && UiProbe.CanTreatSelf(Fighter), "a free awake injury allows Q");
        Self(CareRequest.StartAction, sender: Scout.OwnerClientId);
        Self(CareRequest.StartAction, injury - .25);
        Pulse(2);
        Require(UiProbe.CareProgress(Fighter) == 0, "a peer, stale injury or lone heartbeat cannot start Q");
        Self(CareRequest.StartAction);
        Pulse(16);
        Require(Almost(UiProbe.CareProgress(Fighter), .25f), "two seconds of Q pay one quarter of eight seconds");
        Self(CareRequest.Cue);
        Require(!UiProbe.CueDone(Fighter), "an early care result cannot consume the timing check");
        help.StartInteract(Runner);
        Require(help.IsTimingVar.Value && help.InteractingPlayer == Runner && Almost(help.FillAmountVar.Value, .25f) &&
            !UiProbe.CanTreatSelf(Fighter), "E takes over Q at the original fraction without two timers");
        Self(CareRequest.Hold);
        CareStep(help, 1f);
        Require(Almost(UiProbe.CareProgress(Fighter), .5f) && Almost(help.FillAmountVar.Value, .5f) &&
            Almost(UiProbe.CareElapsed(Fighter), .4f), "one second of E adds one quarter and only post-threshold time");
        AudioProbe.Clear();
        int before = Bus.Sent.Count;
        Self(CareRequest.Cue);
        UiProbe.RequestCare(Scout.NetworkObjectId, Fighter.NetworkObjectId, injury, CareRequest.Cue, 0);
        Require(!UiProbe.CueDone(Fighter), "a displaced self-healer and a forged sender cannot answer the helper's cue");
        UiProbe.RequestCare(Runner.NetworkObjectId, Fighter.NetworkObjectId, injury, CareRequest.Cue, 0);
        UiProbe.RequestCare(Runner.NetworkObjectId, Fighter.NetworkObjectId, injury, CareRequest.Cue, 0);
        var cries = Effects(before, EffectKind.Trap).Where(m => m.Cast.Yaw == TrapSignal.Cry).ToArray();
        Require(UiProbe.CueDone(Fighter) && Almost(UiProbe.CareProgress(Fighter), .5f) &&
            cries.Length == 3 && cries.Select(m => m.Id).Distinct().Count() == 3 &&
            cries.All(m => m.Cast.Start == injury && m.Cast.Actor == Fighter.NetworkObjectId) &&
            AudioProbe.Cries.Count == 1 && AudioProbe.Cries[0].Rat == Fighter,
            "one missed check cries from the injured body exactly once without resetting care");
        help.StopInteract(Runner);
        Self(CareRequest.StartAction);
        Pulse(8);
        Self(CareRequest.Stop);
        Require(Almost(UiProbe.CareProgress(Fighter), .625f) && UiProbe.CueDone(Fighter),
            "Q takes back the same E progress and answered cue");
        help.StartInteract(Scout);
        CareStep(help, 1.375f);
        Require(help.IsTimingVar.Value && Almost(UiProbe.CareProgress(Fighter), .96875f) &&
            DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 && UiProbe.TrapRemaining(Fighter) == 12,
            "the second helper must pay every remaining fraction");
        CareStep(help, .125f);
        Tick(Time.time + .5f);
        Require(DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 0 && !help.IsTimingVar.Value && !help.CanBeInteractedBy(Runner) &&
            AudioProbe.Cries.Count == 1, "the final E step completes the one shared treatment");

        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        Self(CareRequest.StartAction);
        Pulse(2);
        Require(UiProbe.CareProgress(Fighter) == 0, "a previous injury cannot start a fresh Q");
        injury = UiProbe.InjuryStart(Fighter);
        Self(CareRequest.StartAction);
        Pulse(8);
        Tick(Time.time + .5f);
        Pulse(1);
        Require(Almost(UiProbe.CareProgress(Fighter), .125f), "a missing heartbeat stops Q without charging inactive time");
        Self(CareRequest.StartAction);
        Fighter.CharacterController.transform.position.x += .1f;
        Pulse(1);
        Require(Almost(UiProbe.CareProgress(Fighter), .125f), "moving interrupts Q and keeps earned progress");
        Self(CareRequest.StartAction);
        Pulse(24);
        Self(CareRequest.Cue, detail: 1);
        Require(UiProbe.CueDone(Fighter) && Almost(UiProbe.CareProgress(Fighter), .5f) &&
            AudioProbe.Cries.Count == 1, "a successful new check makes no cry and awards no bonus");
        Pulse(31);
        Require(Almost(UiProbe.CareProgress(Fighter), 63f / 64) && UiProbe.TrapRemaining(Fighter) == 12,
            "Q cannot finish one heartbeat early");
        Pulse(1);
        Tick(Time.time + .5f);
        Require(DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 0 && !UiProbe.CanTreatSelf(Fighter) && !help.CanBeInteractedBy(Runner),
            "the eighth effective second of Q clears the injury");
    }

    private static void CheckStunRescue()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var help = Fighter.Revive;
        Require(!help.CanBeInteractedBy(Runner), "a healthy teammate has no rescue action");
        int before = Bus.Sent.Count;
        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        var injury = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(Decode<Cast>(injury).Yaw == 12 && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 && Last(Scout).TrapMeters == 0 &&
            help.CanBeInteractedBy(Runner) && !help.CanBeInteractedBy(Fighter) && help.InteractionTime == 1 &&
            help.InteractionKey == InteractionKey.Use && help.GetText(Runner) == "叫醒队友" &&
            help.GetStatusBarText() == "正在叫醒队友……", "a synchronized stun offers a one-second wake only");
        Runner.HeldObject = new PickUpInteractable();
        Require(!help.CanBeInteractedBy(Runner), "the rescuer needs empty hands");
        Runner.HeldObject = null;
        help.StartInteract(Runner);
        help.Advance(.5f);
        Require(help.IsTimingVar.Value && help.Revives == 0 && !help.CanBeInteractedBy(Scout),
            "a second helper cannot take over the half-filled bar");
        help.StopInteract(Runner);
        help.Advance(1);
        Require(help.Revives == 0 && help.CanBeInteractedBy(Scout) && Fighter.IsStunnedOrDead(),
            "letting go early leaves the stun and injury intact");

        // The helper and the target are both remote. The host sees the old Stunned value after the revive RPC.
        help.DelayOwnerUpdate = true;
        help.StartInteract(Scout);
        help.Advance(.5f);
        Tick(Time.time + 1);
        Require(help.IsTimingVar.Value && help.FillAmountVar.Value == .5f && help.Revives == 0,
            "the same stun survives another host tick without cancelling or inheriting progress");
        before = Bus.Sent.Count;
        help.Advance(.5f);
        Tick(Time.time + .5f);
        Tick(Time.time + 1);
        Require(help.Revives == 1 && !help.IsTimingVar.Value &&
            Fighter.RatStateVar.Value == State.Stunned && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 &&
            Effects(before, EffectKind.Trap).All(m => m.Cast.Start == Decode<Cast>(injury).Start && m.Cast.Yaw == 12),
            "a delayed owner wake retains the original injury without crediting treatment");
        Fighter.RatStateVar.Value = State.Normal;
        help.DelayOwnerUpdate = false;
        Tick(Time.time + .5f);
        Require(help.CanBeInteractedBy(Runner) && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 && help.InteractionTime == 4 &&
            UiProbe.CareProgress(Fighter) == 0, "the first awake frame offers a separate four-second treatment");
        help.StartInteract(Runner);
        before = Bus.Sent.Count;
        CareStep(help, 4f);
        var release = Effects(before, EffectKind.Trap).Single(m => m.Id == Scout.OwnerClientId && m.Cast.Yaw == 0).Bytes;
        Tick(Time.time + .5f);
        Require(!help.CanBeInteractedBy(Runner) && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 0, "only treatment removes the first injury");

        // A new stun after a true wake is a new injury. Walking before it cannot count towards it.
        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + 1);
        Tick(Time.time + 1);
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        Fighter.CharacterController.transform.position.x += .5f;
        Tick(Time.time + .125f);
        Tick(Time.time + .375f);
        Require(DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 && help.GetText(Runner) == "治疗队友（4 秒）" &&
            help.GetStatusBarText() == "正在治疗队友……", "a natural wake keeps the injury and allows treatment");
        help.StartInteract(Runner);
        CareStep(help, .5f);
        before = Bus.Sent.Count;
        Fighter.RatStateVar.Value = State.Stunned;
        help.Advance(.5f); // new stun between the host's Update and native LateUpdate
        Tick(Time.time + .5f);
        var fresh = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(Decode<Cast>(fresh).Yaw == 12 && !help.IsTimingVar.Value && help.Revives == 1 &&
            Fighter.RatStateVar.Value == State.Stunned && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12,
            "a repeat stun invalidates the active treatment without removing the injury");
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        before = Bus.Sent.Count;
        help.StartInteract(Runner);
        Require(Almost(help.FillAmountVar.Value, .125f), "the interrupted treatment keeps its earned fraction");
        CareStep(help, 3.5f);
        var treated = Effects(before, EffectKind.Trap).Single(m => m.Id == Scout.OwnerClientId && m.Cast.Yaw == 0).Bytes;
        Tick(Time.time + .5f);
        Require(Decode<Cast>(treated).Yaw == 0 && help.Revives == 1 && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 0 &&
            !help.CanBeInteractedBy(Scout), "treating the awake rat does not send a second native revive");
        AsGuest(Scout, messages =>
        {
            messages.Inject(0, fresh);
            messages.Inject(0, release);
            Require(help.CanBeInteractedBy(Scout) && UiProbe.TrapMarks.Count == 0,
                "an earlier release cannot erase another guest's newer injury or mark a trap");
            var replacement = new RatController(Fighter.OwnerClientId) { NetworkObjectId = Fighter.NetworkObjectId };
            Require(UiProbe.CanTreatSelf(Fighter) && !UiProbe.CanTreatSelf(replacement),
                "the guest's treatment follows the injured body, even when another body reuses its network ID");
            help.IsTimingVar.Value = true;
            Require(!UiProbe.CanTreatSelf(Fighter), "the cached rescue component still reads live teammate progress");
            help.IsTimingVar.Value = false;
            Require(UiProbe.CanTreatSelf(Fighter), "stopping teammate care restores the self-treatment option");
            messages.Inject(0, treated);
            Require(!help.CanBeInteractedBy(Scout) && !UiProbe.CanTreatSelf(Fighter),
                "the current treatment removes both guest prompts");
        });
    }

    private static void CheckStunRecovery()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        AudioProbe.Clear();
        int before = Bus.Sent.Count;
        var body = Runner.CharacterController.transform;
        Runner.SyncedVelocity.Value = new Vector3(4);
        Runner.moveTimer = .4f;
        Game.ShowAlertClientRpc(body.position);
        Tick(Time.time + .5f);
        Draw();
        Require(Effects(before, EffectKind.Trap).Length == 0 && AudioProbe.Cries.Count == 0,
            "a native alert and running alone do not injure a rat");
        Runner.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        var injury = KitchenCast(before, EffectKind.Trap, Runner);
        before = Bus.Sent.Count;
        body.position = new Vector3(3, 1, 2);
        Tick(Time.time + 1);
        Draw();
        Require(Effects(before, EffectKind.Trap).Length == 0, "an idle injury does not repeat every second");
        Tick(Time.time + 7);
        Draw();
        Require(injury.SequenceEqual(KitchenCast(before, EffectKind.Trap, Runner)) && Last(Runner).TrapMeters == 12 &&
            UiProbe.TrapMarks.Count == 0 && AudioProbe.Cries.Count == 0,
            "the chef sees no ground ring and hears no moving stun even after the repeat");

        Runner.RatStateVar.Value = State.Normal;
        Runner.moveTimer = .375f;
        Tick(Time.time + .125f);
        Draw();
        Runner.moveTimer = .4f;
        Runner.SyncedVelocity.Value = new Vector3(.5f, 8);
        Draw();
        Runner.SyncedVelocity.Value = new Vector3(4);
        Runner.IsGroundedVar.Value = false;
        Draw();
        Runner.IsGroundedVar.Value = true;
        Runner.caged = true;
        Draw();
        Runner.caged = false;
        Runner.Grab(Chef);
        Draw();
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Require(AudioProbe.Cries.Count == 0,
            "short movement, threshold speed, air time, the cage and being carried are silent");
        void Step()
        {
            body.position.x += .5f;
            Tick(Time.time + .125f);
            Draw();
        }
        Step();
        Require(AudioProbe.Cries.Single() == (Runner, body.position), "a continuous .4s run cries at the current body");
        for (int i = 0; i < 15; i++)
            Step();
        Require(AudioProbe.Cries.Count == 1, "repeated notices cannot reset the two-second sound interval");
        Step();
        Require(AudioProbe.Cries.Count == 2 && AudioProbe.Cries.Last() == (Runner, body.position),
            "continued movement cries again exactly two seconds later at the new position");
        Runner.moveTimer = 0;
        Runner.SyncedVelocity.Value = default;
        Tick(Time.time + 2.125f);
        Draw();
        Require(AudioProbe.Cries.Count == 2 && Last(Runner).TrapMeters == 12 && UiProbe.CareProgress(Runner) == 0,
            "stopping stays silent past the next deadline without awarding care progress");
        Runner.SyncedVelocity.Value = new Vector3(4);
        Runner.moveTimer = .4f;
        for (int i = 0; i < 6; i++)
            Step();
        Require(AudioProbe.Cries.Count == 3 && Last(Runner).TrapMeters > 0, "running resumes while the injury remains");
        Step();
        Tick(Time.time + 2.125f);
        Draw();
        Require(Last(Runner).TrapMeters == 12 && AudioProbe.Cries.Count == 4 && UiProbe.TrapMarks.Count == 0 &&
            UiProbe.CareProgress(Runner) == 0, "even twelve meters leave the injury and movement cries intact");
        Runner.SyncedVelocity.Value = default;
        Runner.moveTimer = 0;
        Fighter.CharacterController.transform.position = body.position;
        Runner.Revive.StartInteract(Fighter);
        CareStep(Runner.Revive, 4);
        Runner.SyncedVelocity.Value = new Vector3(4);
        Runner.moveTimer = .4f;
        Tick(Time.time + 2.125f);
        Draw();
        Require(Last(Runner).TrapMeters == 0 && AudioProbe.Cries.Count == 4 && UiProbe.TrapMarks.Count == 0,
            "completed care stops movement cries without a chef marker");
    }

    private static void CheckSwapRecovery()
    {
        foreach (float frame in new[] { 1f / 60, 1f / 120 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(2, 2);
            StartRound(Time.time + 1, new[] { Job.Magician, Job.None }, ChefStyle.Listen);
            var host = Runner.CharacterController.transform;
            var guest = Fighter.CharacterController.transform;
            guest.position = new Vector3(.3f);
            Runner.RatStateVar.Value = Fighter.RatStateVar.Value = State.Stunned;
            Tick(Time.time + .5f);
            Runner.RatStateVar.Value = Fighter.RatStateVar.Value = State.Normal;
            Tick(Time.time + .5f);
            for (int i = 0; i < 23; i++)
            {
                host.position.z += .5f;
                guest.position.z += .5f;
                Tick(Time.time + .125f);
            }
            host.position.z += .25f;
            guest.position.z += .25f;
            Tick(Time.time + .125f);
            var source = guest.position;
            var destination = host.position;
            Runner.PressTaunt();
            Require(host.position.x == source.x && guest.position.x == destination.x,
                "both injured rats really swap across a short gap");
            // The fixture delivers the RPC immediately. Replay old guest coordinates before the owner's teleport arrives.
            guest.position = source;
            Tick(Time.time + frame);
            Tick(Time.time + frame);
            guest.position = destination;
            Tick(Time.time + frame);
            Tick(Time.time + .5f);
            Require(Last(Runner).TrapMeters == 12 && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12,
                "neither a local swap nor a delayed remote landing can clear an injury");
            host.position.z += .25f;
            guest.position.z += .25f;
            Tick(Time.time + .125f);
            Require(Last(Runner).TrapMeters == 12 && DecodeSnapshot(Snapshot(Fighter)).TrapMeters == 12 &&
                UiProbe.CareProgress(Runner) == 0 && UiProbe.CareProgress(Fighter) == 0,
                "the first real step after a swap cannot substitute for care");
        }
    }

    private static void CheckGuestInjuryBeforeStun()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        int before = Bus.Sent.Count;
        Runner.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        var injury = Effects(before, EffectKind.Trap).Single(m => m.Id == Chef.OwnerClientId).Bytes;
        AsGuest(Chef, messages =>
        {
            // The named message can reach the chef before the owner's state and speed updates.
            Runner.RatStateVar.Value = State.Normal;
            Runner.SyncedVelocity.Value = new Vector3(3);
            Runner.moveTimer = .75f;
            AudioProbe.Clear();
            messages.Inject(0, injury);
            Draw();
            Runner.RatStateVar.Value = State.Stunned;
            Tick(Time.time + .5f);
            Draw();
            Require(AudioProbe.Cries.Count == 0 && UiProbe.TrapMarks.Count == 0,
                "the guest chef never hears pre-stun steps or sees an unrelated trap marker");
            Runner.RatStateVar.Value = State.Normal;
            Runner.moveTimer = .4f;
            Tick(Time.time + .5f);
            Draw();
            Require(AudioProbe.Cries.Count == 1, "the same guest hears running once the owner wakes");
        });
    }

    private static void CheckInjuryCleanup()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        Runner.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        var help = Runner.Revive;
        Require(Last(Runner).TrapMeters == 12 && help.CanBeInteractedBy(Scout), "a host-owned stun also creates an injury");
        help.StartInteract(Scout);
        help.Advance(.5f);
        int before = Bus.Sent.Count;
        Runner.RatStateVar.Value = State.Normal;
        Runner.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        Require(Decode<Cast>(KitchenCast(before, EffectKind.Trap, Runner)).Yaw == 12 && !help.IsTimingVar.Value &&
            help.Revives == 0 && Last(Runner).TrapMeters == 12,
            "a wake followed by another stun between host updates invalidates the old rescue");
        help.StartInteract(Scout);
        help.Advance(.5f);
        Runner.RatStateVar.Value = State.Dead;
        Tick(Time.time + .5f);
        help.Advance(1);
        Require(!help.IsTimingVar.Value && help.Revives == 0 && !help.CanBeInteractedBy(Scout) &&
            Runner.RatStateVar.Value == State.Dead && Last(Runner).TrapMeters == 0,
            "death cancels the unfinished rescue without reviving or retaining the injury");
        Runner.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        Require(!help.CanBeInteractedBy(Scout) && Last(Runner).TrapMeters == 0, "revival starts healthy");

        var oldBody = Runner;
        oldBody.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        help.StartInteract(Scout);
        Game.RatControllers[0] = new RatController(oldBody.OwnerClientId) { NetworkObjectId = 4707 };
        Tick(Time.time + .5f);
        help.Advance(1);
        Require(!help.IsTimingVar.Value && help.Revives == 0 && oldBody.RatStateVar.Subscribers == 0 &&
            Last(Runner).TrapMeters == 0 && !Runner.Revive.CanBeInteractedBy(Scout),
            "a replacement body inherits neither the injury nor the rescue, and the old body loses its listener");

        Runner.RatStateVar.Value = State.Stunned;
        Tick(Time.time + .5f);
        help = Runner.Revive;
        help.StartInteract(Scout);
        help.Advance(.5f);
        Runner.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        Require(!help.IsTimingVar.Value && help.FillAmountVar.Value == 0 && help.GetStatusBarText() == "正在治疗队友……" &&
            UiProbe.CareProgress(Runner) == 0, "a natural wake cancels the old rescue without crediting treatment");
        help.Advance(.5f);
        Require(Last(Runner).TrapMeters == 12 && help.Revives == 0, "a late rescue cannot finish the new treatment");
        help.StartInteract(Scout);
        CareStep(help, 4);
        Tick(Time.time + .5f);
        Require(!help.IsTimingVar.Value && help.Revives == 0 && Last(Runner).TrapMeters == 0,
            "only a separate treatment after a natural wake heals without a redundant revive");
    }
}
