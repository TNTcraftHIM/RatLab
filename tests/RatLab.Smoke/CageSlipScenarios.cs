using System;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckCageSlip()
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var input = InputController.instance;
        var use = input.PlayerInput.actions["Interact_Use"];
        var saved = (roles.Value, tasks.Value, Game.RatCage, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect,
            use.Held, input.use, input.useEnd);
        var cage = new TrapRatInteractable();
        var door = cage.CageDoorInteractable;
        cage.transform.position = new Vector3(12);
        cage.RatTargetTransform.position = new Vector3(12, .1f);
        int rolls = 0;
        bool win = false;

        void Begin(bool withRoles = true)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            roles.Value = withRoles;
            tasks.Value = !withRoles;
            if (withRoles)
                StartRound(Time.time + 1, new[] { Job.None, Job.Fighter, Job.Scout }, ChefStyle.Listen);
            else
            {
                SendMatchReports(RatLab.API.Panel.Version);
                StartSession(Time.time + 1, Phase.Tasks);
            }
            Runner.caged = Fighter.caged = true;
            Runner.CharacterController.transform.position = Fighter.CharacterController.transform.position = cage.RatTargetTransform.position;
            rolls = 0;
        }

        void CheckExit(RatController escaped, RatController other)
        {
            // Same door-side landing as Hanged Man in CheckTarotEffects. The fixture tracks cage contact separately.
            Require(escaped.Teleports == 1 && Almost(escaped.CharacterController.transform.position.x, 10.7f) &&
                !door.IsOpenVar.Value && door.opens == 0 && other.IsInCage() && other.Teleports == 0 &&
                other.CharacterController.transform.position == cage.RatTargetTransform.position,
                "only the winning rat moves outside the locked door, without opening it or moving its cellmate");
            escaped.caged = false;
        }

        try
        {
            UiProbe.AllowSceneEffect = true;
            Game.RatCage = cage;
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low != 0 || high != 2000)
                    return null;
                rolls++;
                return win ? 1 : 0;
            };
            Begin();
            // KickInput drives the stock use key through Update and LateUpdate, without targeting a task.
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            Runner.PossibleInteractables.Add(new BellInteractable());
            KickInput(0, true);
            Runner.PossibleInteractables.Clear();
            KickInput(5, false);
            Require(rolls == 0 && string.IsNullOrEmpty(screen.StatusBarText.text),
                "an ordinary interaction takes priority and the held key cannot start a slip when that action disappears");
            KickInput(0, false, true);
            KickInput(0, true);
            KickInput(2.5f, false);
            Require(Almost(screen.StatusBar.fillAmount, .5f) && !string.IsNullOrEmpty(screen.StatusBarText.text),
                "a host rat without a special role sees half a bar after two and a half seconds");
            KickInput(0, false, true);
            Require(screen.StatusBar.fillAmount == 0 && string.IsNullOrEmpty(screen.StatusBarText.text),
                "letting go clears the unfinished hold");
            KickInput(0, true);
            KickInput(4.875f, false);
            Require(rolls == 0, "a fresh press cannot spend time from a cancelled hold");
            KickInput(.125f, false);
            Require(rolls == 1 && Runner.Teleports == 0 && !door.IsOpenVar.Value,
                "the first uninterrupted five seconds give one losing roll");
            win = true;
            KickInput(4.875f, false);
            Require(rolls == 1, "keeping use down cannot roll again before the next five seconds");
            KickInput(.125f, false);
            Require(rolls == 2, "ten seconds on the same press give exactly two rolls");
            CheckExit(Runner, Fighter);
            KickInput(0, false, true);

            var requests = CaptureCageSlip();
            Require(rolls == 2 && Fighter.Teleports == 0, "the guest never rolls or teleports locally");
            // AsGuest retires the host session. The same seat and body replay the actual payloads in a fresh round.
            void Send(byte[] request, RatController from = null)
            {
                var bytes = (byte[])request.Clone();
                BitConverter.GetBytes(_epoch).CopyTo(bytes, 0);
                Bus.Inject((from ?? Fighter).OwnerClientId, bytes);
            }

            Begin();
            Send(requests.Start, Scout);
            Tick(Time.time + 5);
            Send(requests.Try);
            Require(rolls == 0, "another seat cannot start a hold for this body");
            Send(requests.Start);
            Tick(Time.time + 4.875f);
            Send(requests.Try);
            Send(requests.Stop);
            Tick(Time.time + .125f);
            Send(requests.Try);
            Require(rolls == 0, "release cancels both an early report and a late repeat");
            Send(requests.Start);
            door.IsOpenVar.Value = true;
            door.IsOpenVar.Value = false;
            Tick(Time.time + 5);
            Send(requests.Try);
            Require(rolls == 0, "opening and relocking the door invalidates the guest's earlier press");
            Send(requests.Start);
            Fighter.RatStateVar.Value = RatController.RatState.Stunned;
            Tick(Time.time + 1);
            Fighter.RatStateVar.Value = RatController.RatState.Normal;
            Tick(Time.time + 4);
            Send(requests.Try);
            Require(rolls == 0, "waking up in the same cage does not resume the hold");

            win = false;
            Send(requests.Start);
            Tick(Time.time + 4.875f);
            Send(requests.Try);
            Require(rolls == 0, "an early guest report cannot roll before five host seconds");
            Tick(Time.time + .125f);
            Require(rolls == 1, "the host settles an early report when its own clock reaches five seconds");
            Send(requests.Try);
            Send(requests.Try);
            Require(rolls == 1 && Fighter.Teleports == 0, "duplicate reports at the deadline buy no extra rolls");
            win = true;
            Tick(Time.time + 5);
            Send(requests.Try, Scout);
            Require(rolls == 1, "elapsed time and another seat's report cannot finish the guest's next attempt");
            Send(requests.Try);
            Send(requests.Try);
            Require(rolls == 2, "the guest's second full interval is settled once");
            CheckExit(Fighter, Runner);

            Begin();
            win = false;
            KickInput(0, true);
            KickInput(2.5f, false);
            // The door opens and closes between two draws. The same press must recover without a new key-down.
            door.IsOpenVar.Value = true;
            door.IsOpenVar.Value = false;
            KickInput(2.5f, false);
            Require(rolls == 0, "relocking within a frame cancels the interrupted five-second attempt");
            KickInput(4.875f, false);
            Require(rolls == 0, "the replacement attempt needs a full five seconds");
            KickInput(.125f, false);
            Require(rolls == 1, "holding use through a same-frame relock resumes attempts without a new press");
            KickInput(0, false, true);

            Begin(withRoles: false);
            KickInput(0, true);
            Send(requests.Start);
            KickInput(5, false);
            Send(requests.Try);
            Require(rolls == 0 && Runner.Teleports == 0 && Fighter.Teleports == 0 &&
                string.IsNullOrEmpty(GameCanvas.instance.GetScreen<GameScreen>().StatusBarText.text),
                "tasks-only play offers no slip and ignores slip requests");
            KickInput(0, false, true);
        }
        finally
        {
            (roles.Value, tasks.Value, Game.RatCage, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect,
                use.Held, input.use, input.useEnd) = saved;
        }
    }

    private static (byte[] Start, byte[] Try, byte[] Stop) CaptureCageSlip()
    {
        (byte[] Start, byte[] Try, byte[] Stop) requests = default;
        var snapshot = Snapshot(Fighter);
        AsGuest(Fighter, messages =>
        {
            var sent = messages.Sent;
            KickInput(0, true);
            // The fixture has one session. Replay the real personal frame before LocalView's 1.6-second timeout.
            for (int second = 1; second <= 10; second++)
            {
                KickInput(1, false);
                Require(sent.Count == 1 + second / 5, $"a guest reports one initial press and one attempt per five seconds at {second}s");
                messages.Inject(NetworkManager.ServerClientId, snapshot);
            }
            KickInput(0, false, true);
            Require(sent.Count == 4 && sent.All(packet => packet.Id == NetworkManager.ServerClientId &&
                packet.Channel == TestProtocol.Channel && packet.Delivery == NetworkDelivery.ReliableSequenced &&
                packet.Bytes.Length == Head + sizeof(ulong) + 1 && BitConverter.ToUInt32(packet.Bytes, 0) == _epoch &&
                packet.Bytes[4] == (byte)Message.Slip && BitConverter.ToUInt64(packet.Bytes, Head) == Fighter.NetworkObjectId) &&
                sent.Select(packet => (SlipAction)packet.Bytes.Last()).SequenceEqual(new[]
                    { SlipAction.Start, SlipAction.Try, SlipAction.Try, SlipAction.Stop }),
                "a guest sends only start, two attempts and release to the host with its own body and the current epoch");
            requests = (sent[0].Bytes, sent[1].Bytes, sent[3].Bytes);
        }, snapshot);
        return requests;
    }
}
