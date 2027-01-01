using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckTaskKicks()
    {
        var kick = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", "TaskKick")];
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var expanded = MatchOption("ExpandedGoals");
        var input = InputController.instance;
        var use = input.PlayerInput.actions["Interact_Use"];
        var saved = (kick.Value, roles.Value, tasks.Value, expanded.Value, Game.GoalDifficultyVar.Value,
            GunRange.Objects, use.Held, input.use, input.useEnd);
        try
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            Game.GoalDifficultyVar.Value = GoalDifficulty.Medium;
            Require(kick.DefaultValue && kick.Value, "the chef can rewind tasks by default");
            roles.Value = true;
            tasks.Value = expanded.Value = false;
            BeginServiceRound(GameGoal.OverflowSinkKitchen, GameGoal.OverflowSinkToilet, GameGoal.EmptyBeerTaps);
            var kitchen = new SinkOverflow(Location.Kitchen, 6100);
            var bathroom = new SinkOverflow(Location.RestRoom, 6101);
            kitchen.FillAmountVar.Value = bathroom.FillAmountVar.Value = .75f;
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Runner);
            Require(!kitchen.IsOpenVar.Value && kitchen.FillAmountVar.Value == .75f && kitchen.CompletedBy == Runner,
                "closing one's own tap as a rat keeps the water and the opener");
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Chef, Runner.OwnerClientId);
            Require(!kitchen.IsOpenVar.Value && kitchen.FillAmountVar.Value == .75f,
                "a mismatched sender cannot spend a chef kick through a native toggle");
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Chef);
            Require(!kitchen.IsOpenVar.Value && kitchen.FillAmountVar.Value == .375f && kitchen.CompletedBy == Runner,
                "the chef's first real close halves the water without taking credit");
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Chef);
            bathroom.Tap.Send(Runner);
            bathroom.Tap.Send(Chef);
            Require(kitchen.FillAmountVar.Value == .28125f && bathroom.FillAmountVar.Value == .375f,
                "the second close costs a quarter of current progress and each sink has its own count");

            var bar = Bar();
            var first = bar.Handles[0];
            var second = bar.Handles[1];
            bar.TimeOpenAmount = 16;
            first.Send(Runner);
            first.Send(Chef);
            Require(!first.IsOpenVar.Value && bar.TimeOpenAmount == 16, "a hidden beer goal cannot lose progress");
            roles.Value = false;
            tasks.Value = true;
            BeginServiceRound(GameGoal.EmptyBeerTaps, GameGoal.OverflowSinkKitchen, GameGoal.RingBell);
            kick.Value = false;
            first.Send(Runner);
            second.Send(Fighter);
            first.Send(Chef);
            Require(!first.IsOpenVar.Value && second.IsOpenVar.Value && bar.TimeOpenAmount == 8 && bar.CompletedBy == Fighter,
                "the live tasks-only preset keeps kicking enabled and leaves the other beer tap running");
            bar.Update();
            float flowing = bar.TimeOpenAmount;
            second.Send(Chef);
            Require(flowing > 8 && !second.IsOpenVar.Value && Almost(bar.TimeOpenAmount, flowing * .75f),
                "different handles rewind the same live beer clock and share the kick count");
            bar.TimeOpenAmount = GameDifficultySettings.Current.BeerTapOpenTime;
            first.Send(Runner);
            first.Send(Chef);
            Require(bar.TimeOpenAmount == GameDifficultySettings.Current.BeerTapOpenTime,
                "a full barrel awaiting native settlement keeps its progress");
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Chef);
            Require(kitchen.FillAmountVar.Value == .140625f, "a new round resets the water count");
            BeginServiceRound(GameGoal.RingBell, GameGoal.OverflowSinkKitchen, GameGoal.PlayTape);
            kitchen.Tap.Send(Runner);
            kitchen.Tap.Send(Chef);
            Require((Last(Chef).Features & TaskFeatures.TaskKick) == 0 && !kitchen.IsOpenVar.Value &&
                kitchen.FillAmountVar.Value == .140625f, "a disabled kick still allows the ordinary close");

            kick.Value = true;
            CheckRemoteKicks();
            SeatPlayers(3, 0);
            BeginServiceRound(GameGoal.RingBell, GameGoal.HackComputer, GameGoal.PlayTape);
            CheckLocalKick();
        }
        finally
        {
            (kick.Value, roles.Value, tasks.Value, expanded.Value, Game.GoalDifficultyVar.Value,
                GunRange.Objects, use.Held, input.use, input.useEnd) = saved;
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            Game.SetGoals();
        }
    }

    private static byte[] CheckKickSound(int sent, int played, NetworkBehaviour target)
    {
        var expected = SabotagePacket(target.NetworkObjectId + 1);
        var sounds = Bus.Sent.Skip(sent).Where(p => p.Channel == TestProtocol.Channel && p.Bytes[4] == 25).ToArray();
        var guests = Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId).OrderBy(id => id);
        Require(expected.Length == 13 && (byte)Message.SabotageSound == 25 &&
            sounds.Select(p => p.Id).OrderBy(id => id).SequenceEqual(guests) &&
            sounds.All(p => p.Bytes.SequenceEqual(expected) && p.Delivery == NetworkDelivery.ReliableSequenced),
            "one short sound message names the station for every guest and never loops back to the host");
        Require(AudioProbe.Kicks.Count == played + 1 && AudioProbe.Kicks.Last() == target.transform.position,
            "one successful kick plays once at the station on the host");
        return sounds[0].Bytes;
    }

    private static void CheckRemoteKicks()
    {
        BeginServiceRound(GameGoal.RingBell, GameGoal.HackComputer, GameGoal.PlayTape);
        var bell = new BellInteractable { NetworkObjectId = 6120 };
        bell.RingTimesVar.Value = 8;
        var hit = Obstruction(1);
        hit.Parent = bell;
        bell.transform.position = hit.bounds.center;
        Net.SpawnManager.SpawnedObjects.Add(bell.NetworkObjectId, new NetworkObject { Child = bell });
        GunRange.Objects = new[] { hit };
        byte[] RequestKick(byte previous) => ActionPacket(new KickRequest
        {
            Previous = previous,
            Target = bell.NetworkObjectId + 1,
            Z = 1
        });
        var first = RequestKick(0);
        var next = RequestKick(1);
        Require(first.Length == 26 && first[4] == 22 && Size<KickCounts>() == 8 && (byte)Message.KickCounts == 23,
            "kick requests and private counts keep their message codes and packed lengths");
        ulong owner = Chef.OwnerClientId;
        int sent = Bus.Sent.Count, played = AudioProbe.Kicks.Count;
        Bus.Inject(Fighter.OwnerClientId, first);
        Bus.Inject(owner, ActionPacket(new KickRequest { Target = bell.NetworkObjectId + 2, Z = 1 }));
        Bus.Inject(owner, next);
        Chef.CurrentInteractable = bell;
        Bus.Inject(owner, first);
        Chef.CurrentInteractable = null;
        Require(bell.RingTimesVar.Value == 8 && !Bus.Sent.Skip(sent).Any(p => Is<KickCounts>(p.Bytes)),
            "a rat, wrong station, future count or busy chef cannot spend a kick");
        GunRange.Objects = new[] { hit, Obstruction(.5f) };
        Bus.Inject(owner, first);
        Require(bell.RingTimesVar.Value == 8 && Bus.Sent.Count == sent && AudioProbe.Kicks.Count == played,
            "rejected requests and a nearer wall cause no rewind, feedback or sound");
        GunRange.Objects = new[] { hit };
        bell.RingTimesVar.Value = 11;
        Bus.Inject(owner, first);
        Require(bell.RingTimesVar.Value == 6, "the first submission uses current progress without another server timer");
        Bus.Inject(owner, first);
        var update = Bus.Sent.Skip(sent).Single(p => Is<KickCounts>(p.Bytes));
        Require(bell.RingTimesVar.Value == 6 && update.Id == owner && update.Channel == TestProtocol.Channel &&
            update.Bytes.SequenceEqual(ActionPacket(new KickCounts { Bell = 1 })),
            "replaying the previous count cannot rewind twice or send another private count");
        var sound = CheckKickSound(sent, played, bell);
        Net.SpawnManager.SpawnedObjects.Remove(bell.NetworkObjectId);
        AsGuest(Chef, messages =>
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            NetworkManager.Singleton.SpawnManager.SpawnedObjects.Add(bell.NetworkObjectId, new NetworkObject { Child = bell });
            int heard = AudioProbe.Kicks.Count;
            messages.Inject(Fighter.OwnerClientId, sound);
            messages.Inject(0, sound.Take(sound.Length - 1).ToArray());
            messages.Inject(0, sound.Concat(new byte[] { 0 }).ToArray());
            Require(AudioProbe.Kicks.Count == heard, "a peer or wrong-sized sound message cannot play the bell kick");
            messages.Inject(0, sound);
            Require(AudioProbe.Kicks.Count == heard + 1 && AudioProbe.Kicks.Last() == bell.transform.position,
                "the guest locates the bell from the host's sound message");
            messages.Inject(0, update.Bytes);
            messages.Inject(0, ActionPacket(new KickCounts()));
            bell.RingTimesVar.Value = 3;
            KickInput(0, true);
            Require(messages.Sent.Count == 0 && string.IsNullOrEmpty(screen.StatusBarText.text),
                "a stale counter cannot restore a half-progress kick on the guest");
            KickInput(0, false, true);
            bell.RingTimesVar.Value = 6;
            KickInput(0, true);
            Require(!string.IsNullOrEmpty(screen.StatusBarText.text) && messages.Sent.Count == 0,
                "starting a guest hold draws the bar locally without sending a request");
            KickInput(.25f, false, true);
            Require(string.IsNullOrEmpty(screen.StatusBarText.text) && messages.Sent.Count == 0,
                "an early release cancels the guest hold locally");
            KickInput(0, true);
            GunRange.Objects = System.Array.Empty<Collider>();
            KickInput(.125f, false);
            Require(string.IsNullOrEmpty(screen.StatusBarText.text) && messages.Sent.Count == 0,
                "aiming away cancels the guest hold locally");
            KickInput(0, false, true);
            GunRange.Objects = new[] { hit };
            KickInput(0, true);
            KickInput(.984375f, false);
            Require(screen.StatusBar.fillAmount == .984375f && messages.Sent.Count == 0,
                "no request is sent before the guest completes a full second");
            KickInput(.015625f, false);
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel && request.Bytes.SequenceEqual(next) &&
                bell.RingTimesVar.Value == 6, "the guest sends its last confirmed count and waits for the host to rewind");
            KickInput(.0625f, false);
            KickInput(0, false, true);
            Require(messages.Sent.Count == 1 && AudioProbe.Kicks.Count == heard + 1,
                "holding past completion cannot resend or play a sound before the host confirms the rewind");
        });
    }

    private static void KickInput(float delay, bool down, bool up = false)
    {
        var input = InputController.instance;
        input.use = down;
        input.useEnd = up;
        input.PlayerInput.actions["Interact_Use"].Held = !up;
        Tick(Time.time + delay);
        Draw();
    }

    private static void CheckLocalKick()
    {
        var computer = new Computer { NetworkObjectId = 6121 };
        computer.GeneratePuzzles();
        computer.Puzzles[2].InputA = 8;
        computer.CurrentPuzzleIndexVar.Value = 3;
        computer.CurrentInputVar.Value = "12";
        computer.Update();
        var hit = Obstruction(1);
        hit.Parent = computer;
        computer.transform.position = hit.bounds.center;
        Net.SpawnManager.SpawnedObjects.Add(computer.NetworkObjectId, new NetworkObject { Child = computer });
        GunRange.Objects = new[] { hit };
        int sent = Bus.Sent.Count, played = AudioProbe.Kicks.Count;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        Chef.PossibleInteractables.Add(new BellInteractable());
        KickInput(0, true);
        Require(string.IsNullOrEmpty(screen.StatusBarText.text), "an ordinary use action takes priority over a kick");
        Chef.PossibleInteractables.Clear();
        KickInput(0, false, true);
        KickInput(0, true);
        KickInput(.5f, false);
        Require(screen.StatusBar.fillAmount == .5f && !string.IsNullOrEmpty(screen.StatusBarText.text) &&
            computer.CurrentPuzzleIndexVar.Value == 3, "the host's use key fills the native bar before any rewind");
        KickInput(.25f, false, true);
        Require(screen.StatusBar.fillAmount == 0 && string.IsNullOrEmpty(screen.StatusBarText.text) &&
            computer.CurrentInputVar.Value.ToString() == "12" && AudioProbe.Kicks.Count == played,
            "releasing use cancels the hold silently and keeps the typed answer");
        KickInput(.25f, true);
        KickInput(1, false);
        Require(computer.CurrentPuzzleIndexVar.Value == 2 && computer.CurrentInputVar.Value.ToString() == "" &&
            computer.PuzzleTextVar.Value.ToString() == "8+12 = ?" && screen.StatusBar.fillAmount == 0,
            "one uninterrupted second rewinds the computer, clears old input and restores the earlier question");
        KickInput(1, false);
        KickInput(0, false, true);
        KickInput(0, true);
        Require(computer.CurrentPuzzleIndexVar.Value == 2 && string.IsNullOrEmpty(screen.StatusBarText.text),
            "a sub-unit loss never starts another hold");
        KickInput(0, false, true);
        CheckKickSound(sent, played, computer);
        Net.SpawnManager.SpawnedObjects.Remove(computer.NetworkObjectId);
    }
}
