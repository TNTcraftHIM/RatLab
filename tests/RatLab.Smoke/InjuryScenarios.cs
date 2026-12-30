using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckNativeInjuries()
    {
        CheckStunRescue();
        CheckStunRecovery();
        CheckSwapRecovery();
        CheckGuestInjuryBeforeStun();
        CheckInjuryCleanup();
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
        Require(Decode<Cast>(injury).Yaw == 12 && Last(Fighter).TrapMeters == 12 && Last(Scout).TrapMeters == 0 &&
            help.CanBeInteractedBy(Runner) && !help.CanBeInteractedBy(Fighter) && help.InteractionTime == 1 &&
            help.InteractionKey == InteractionKey.Use && help.GetText(Runner) == "叫醒并治疗队友" &&
            help.GetStatusBarText() == "正在叫醒并治疗", "a synchronized stun offers one native hold to revive and treat");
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
        var release = KitchenCast(before, EffectKind.Trap, Fighter);
        before = Bus.Sent.Count;
        Tick(Time.time + .5f);
        Tick(Time.time + 1);
        Require(Decode<Cast>(release).Yaw == 0 && help.Revives == 1 && !help.IsTimingVar.Value &&
            Fighter.RatStateVar.Value == State.Stunned && Last(Fighter).TrapMeters == 0 &&
            Effects(before, EffectKind.Trap).Length == 0,
            "one rescue heals immediately and the owner's delayed wake cannot create another injury");
        Fighter.RatStateVar.Value = State.Normal;
        help.DelayOwnerUpdate = false;
        Tick(Time.time + .5f);
        Require(!help.CanBeInteractedBy(Runner) && Last(Fighter).TrapMeters == 0,
            "the first awake frame after rescue needs no second treatment");

        // A new stun after a true wake is a new injury. Walking before it cannot count towards it.
        Fighter.RatStateVar.Value = State.Stunned;
        Tick(Time.time + 1);
        Tick(Time.time + 1);
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        Fighter.CharacterController.transform.position.x += .5f;
        Tick(Time.time + .125f);
        Tick(Time.time + .375f);
        Require(Last(Fighter).TrapMeters == 11.5f && help.GetText(Runner) == "治疗队友" &&
            help.GetStatusBarText() == "正在治疗队友", "a natural wake keeps the injury and allows treatment");
        help.StartInteract(Runner);
        help.Advance(.5f);
        before = Bus.Sent.Count;
        Fighter.RatStateVar.Value = State.Stunned;
        help.Advance(.5f); // new stun between the host's Update and native LateUpdate
        Tick(Time.time + .5f);
        var fresh = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(Decode<Cast>(fresh).Yaw == 12 && !help.IsTimingVar.Value && help.Revives == 1 &&
            Fighter.RatStateVar.Value == State.Stunned && Last(Fighter).TrapMeters == 12,
            "a new stun resets distance and invalidates a treatment finishing in the same frame");
        Fighter.RatStateVar.Value = State.Normal;
        Tick(Time.time + .5f);
        before = Bus.Sent.Count;
        help.StartInteract(Runner);
        help.Advance(1);
        var treated = KitchenCast(before, EffectKind.Trap, Fighter);
        Tick(Time.time + .5f);
        Require(Decode<Cast>(treated).Yaw == 0 && help.Revives == 1 && Last(Fighter).TrapMeters == 0 &&
            !help.CanBeInteractedBy(Scout), "treating the awake rat does not send a second native revive");
        AsGuest(Scout, messages =>
        {
            messages.Inject(0, fresh);
            messages.Inject(0, release);
            Require(help.CanBeInteractedBy(Scout) && UiProbe.TrapMarks.Count == 0,
                "an earlier release cannot erase another guest's newer injury or mark a trap");
            messages.Inject(0, treated);
            Require(!help.CanBeInteractedBy(Scout), "the current treatment removes the guest prompt");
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
        Require(AudioProbe.Cries.Count == 2 && Last(Runner).TrapMeters == 3.5f,
            "stopping stays silent past the next deadline and preserves walking progress");
        Runner.SyncedVelocity.Value = new Vector3(4);
        Runner.moveTimer = .4f;
        for (int i = 0; i < 6; i++)
            Step();
        Require(AudioProbe.Cries.Count == 3 && Last(Runner).TrapMeters > 0, "running resumes while the injury remains");
        Step();
        Tick(Time.time + 2.125f);
        Draw();
        Require(Last(Runner).TrapMeters == 0 && AudioProbe.Cries.Count == 3 && UiProbe.TrapMarks.Count == 0,
            "exactly twelve meters heal a non-trap injury and stop further cries without a chef marker");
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
            Runner.TauntServerRpc();
            Require(host.position.x == source.x && guest.position.x == destination.x,
                "both injured rats really swap across a short gap");
            // The fixture delivers the RPC immediately. Replay old guest coordinates before the owner's teleport arrives.
            guest.position = source;
            Tick(Time.time + frame);
            Tick(Time.time + frame);
            guest.position = destination;
            Tick(Time.time + frame);
            Tick(Time.time + .5f);
            Require(Almost(Last(Runner).TrapMeters, .25f) && Almost(Last(Fighter).TrapMeters, .25f),
                "neither a local swap nor a delayed remote landing can finish the last quarter meter");
            host.position.z += .25f;
            guest.position.z += .25f;
            Tick(Time.time + .125f);
            Require(Last(Runner).TrapMeters == 0 && Last(Fighter).TrapMeters == 0,
                "the first real step after a swap finishes both injuries");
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
        Require(help.IsTimingVar.Value && help.FillAmountVar.Value == .5f && help.GetStatusBarText() == "正在治疗队友",
            "a natural wake mid-rescue keeps the same teammate's treatment progress");
        help.Advance(.5f);
        Tick(Time.time + .5f);
        Require(!help.IsTimingVar.Value && help.Revives == 0 && Last(Runner).TrapMeters == 0,
            "completing the original hold after a natural wake heals without a redundant revive");
    }
}
