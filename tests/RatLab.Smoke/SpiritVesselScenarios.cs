using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckRitualUses()
    {
        var scale = MatchOption("ScaleRitualUses");
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var saved = (scale.Value, roles.Value, tasks.Value, TaskScene.Ritual, UiProbe.AllowSceneEffect);
        Pentagram Start(int rats, params Job[] jobs)
        {
            SeatPlayers((ulong)rats, (ulong)rats);
            ReportTaskVersions(RatLab.API.Panel.Version);
            var altar = TaskScene.Ritual = new Pentagram();
            if (roles.Value)
                StartRound(Time.time + 1, jobs.Length == 0 ? new Job[rats] : jobs, ChefStyle.Listen);
            else
                StartSession(Time.time + 1, Phase.Tasks);
            return altar;
        }
        bool Revived(GhostController ghost) => !ghost.IsSpawned &&
            Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) is RatController rat &&
            rat.IsSpawned && !rat.IsStunnedOrDead() && rat.OwnerClientId == ghost.OwnerClientId;
        void DrawAngel()
        {
            UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Angel) : low;
            var request = new TarotRequest { Caster = Scout.NetworkObjectId, Target = Scout.NetworkObjectId, At = Net.ServerTime.Time };
            Bus.Inject(Scout.OwnerClientId, ActionPacket(request));
            UnityEngine.Random.Pick = null;
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            roles.Value = true;
            tasks.Value = false;
            Require(!scale.DefaultValue && !scale.Value, "scaling the revive circle is opt-in");
            var altar = Start(3);
            var ghost = DieAndSpawn(Runner);
            Require(altar.UsesLeftVar.Value == 3 && altar.CanBeInteractedBy(ghost),
                "a default role room preserves the three native uses");
            altar.CompleteInstantInteraction(ghost);
            Require(Revived(ghost) && altar.UsesLeftVar.Value == 2, "the default interaction still spends one native use");

            scale.Value = true;
            roles.Value = false;
            tasks.Value = true;
            altar = Start(3);
            altar.MarkAsUsedServerRpc();
            Require(altar.UsesLeftVar.Value == 2, "a tasks-only room retains the unmodified ritual despite the saved option");
            roles.Value = true;
            tasks.Value = false;
            foreach (int count in new[] { 1, 2, 4, 5, 31 })
            {
                altar = Start(count);
                Require(altar.UsesLeftVar.Value == count / 2, $"only the {count} opening rats count toward shared uses");
            }
            Net.Disconnect(30);
            Tick(Time.time + .5f);
            Require(altar.UsesLeftVar.Value == 15, "a departure cannot recalculate the opening budget");

            altar = Start(3, Job.None, Job.None, Job.Tarot);
            var first = DieAndSpawn(Runner);
            var second = DieAndSpawn(Fighter);
            scale.Value = false;
            altar.MarkAsUsedServerRpc();
            altar.Lights[4].IsOnVar.Value = false;
            Game.ReviveGhostRatServerRpc(new(first));
            Require(!altar.CanBeInteractedBy(first) && first.IsSpawned && altar.UsesLeftVar.Value == 1,
                "a lone decrement and an unlit circle cannot spend the only use, even after a preset edit");
            altar.Lights[4].IsOnVar.Value = true;
            Game.ReviveDelivery = _ => { };
            altar.CompleteInstantInteraction(first);
            Require(first.IsSpawned && altar.UsesLeftVar.Value == 1, "a failed revival does not consume the final use");
            Game.ReviveDelivery = Game.ReviveGhostRatServerRpc;
            altar.CompleteInstantInteraction(first);
            altar.CompleteInstantInteraction(second);
            Require(Revived(first) && second.IsSpawned && altar.UsesLeftVar.Value == 0 && !altar.CanBeInteractedBy(second),
                "two ghosts contesting the last use yield one successful native revival");

            altar.Lights[0].IsOnVar.Value = false;
            DrawAngel();
            Require(Revived(second) && altar.UsesLeftVar.Value == 0 && Last(Scout).Wait == 30,
                "Angel still revives the remaining ghost when the circle is dark and exhausted");

            scale.Value = true;
            altar = Start(4, Job.Medium, Job.None, Job.None, Job.None);
            Runner.TauntServerRpc();
            ghost = Game.Ghosts.Single();
            altar.CompleteInstantInteraction(ghost);
            Require(ghost.IsSpawned && !altar.CanBeInteractedBy(ghost) && altar.UsesLeftVar.Value == 2,
                "a living projection cannot spend a use or create an extra rat");
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Require(Runner.IsControlled && !ghost.IsSpawned && altar.UsesLeftVar.Value == 2,
                "returning to a living Medium's body leaves the circle untouched");
            var disconnected = DieAndSpawn(Fighter);
            Net.Disconnect(disconnected.OwnerClientId);
            altar.CompleteInstantInteraction(disconnected);
            Require(disconnected.IsSpawned && altar.UsesLeftVar.Value == 2,
                "a departed ghost cannot spend a shared use");
            var remote = DieAndSpawn(Scout);
            Game.ReviveDelivery = Game.ReviveGhostRatServerRpc;
            altar.CompleteInstantInteraction(remote);
            Require(Revived(remote) && altar.UsesLeftVar.Value == 1,
                "nested send and server execution together consume one of two uses");
            altar = Start(4, Job.Medium, Job.None, Job.Tarot, Job.None);
            Other.CharacterController.transform.position = new Vector3(5);
            var teammate = DieAndSpawn(Other);
            DrawAngel();
            Require(Revived(teammate) && altar.UsesLeftVar.Value == 2, "Angel never spends an available circle use");
            var medium = DieAndSpawn(Runner);
            var corpse = Fighter;
            corpse.RatStateVar.Value = State.Dead;
            corpse.ControllingClientIdVar.Value = 999;
            corpse.CharacterController.transform.position = medium.CharacterController.transform.position;
            InputController.instance.taunt = true;
            Tick(Time.time + .125f);
            Require(Revived(medium) && !corpse.IsSpawned && altar.UsesLeftVar.Value == 2,
                "a dead Medium returning through a teammate's corpse preserves both circle uses");
            EnterLobby(Time.time + 1);
            altar.MarkAsUsedServerRpc();
            Require(altar.UsesLeftVar.Value == 1, "leaving the round restores the native decrement on the old circle");
            scale.Value = false;
            Require(Start(4).UsesLeftVar.Value == 3, "a new unscaled room starts with the original three uses");
        }
        finally
        {
            Game.ReviveDelivery = null;
            UnityEngine.Random.Pick = null;
            (scale.Value, roles.Value, tasks.Value, TaskScene.Ritual, UiProbe.AllowSceneEffect) = saved;
        }
    }

    private static void CheckSpiritVessels()
    {
        // The Advanced assembly owns the action and the target rules. Only the native body prefabs are simulated.
        var type = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Projection", throwOnError: true);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var allowed = type.GetMethod("CanInhabit", flags);
        var visible = type.GetMethod("CanSeeVessels", flags);
        var destination = type.GetMethod("Destination", flags);
        bool floor = UiProbe.AllowSceneEffect;
        double offset = Net.ServerTime.Offset;
        var path = Physics.Path;
        try
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            StartRound(Time.time + 1, new[] { Job.Medium, Job.None, Job.None, Job.None }, ChefStyle.Listen);
            UiProbe.AllowSceneEffect = true;
            Physics.Path = System.Array.Empty<Collider>();
            Runner.TauntServerRpc();
            var ghost = Game.Ghosts.Single();
            var circle = new Pentagram();
            var pose = new RatAnimation { Rat = Runner };
            pose.LateUpdate();
            Game.ReviveGhostRatServerRpc(new(ghost));
            Require(pose.Prone && !Runner.IsStunnedOrDead() && !circle.CanBeInteractedBy(ghost) &&
                Game.GetControlledPlayerController() == ghost && Game.RatControllers.Count == 4,
                "the body looks prone during a living projection and the native altar cannot duplicate its owner");
            bool CanSee() => (bool)visible.Invoke(null, new object[] { ghost, Runner });
            bool Eligible(RatController rat) => (bool)allowed.Invoke(null, new object[] { rat, Runner, null });
            RatController Target() => (RatController)destination.Invoke(null, new object[] { ghost, Runner });

            Require(CanSee() && !Eligible(Runner) && !Eligible(Fighter),
                "only the active Medium sees candidates and live bodies are never corpses");
            Fighter.RatStateVar.Value = State.Dead;
            Require(!Eligible(Fighter), "a dead body waiting for the original owner to leave is not available");
            Fighter.ControllingClientIdVar.Value = 999;
            Fighter.CharacterController.transform.position = new Vector3(5);
            ghost.CharacterController.transform.position = new Vector3(2);
            Require(Eligible(Fighter) && Target() == null, "a distant eligible corpse is a guide, not an instant destination");
            ghost.CharacterController.transform.position = new Vector3(4.25f);
            Physics.Wall = true;
            Require(Eligible(Fighter) && Target() == null, "a wall permits the guide but blocks the action");
            Physics.Wall = false;
            Require(Target() == Fighter, "the same body is reachable at exactly 0.75 meters with clear sight");
            Physics.Path = Enumerable.Range(0, 32).Select(_ => new Collider { Parent = Scout }).ToArray();
            Physics.Wall = true;
            Require(Target() == null, "a wall behind a full set of player contacts still blocks the vessel");
            Physics.Wall = false;
            Require(Target() == Fighter, "player contacts alone cannot block an otherwise reachable vessel");
            Physics.Path = System.Array.Empty<Collider>();
            Fighter.EnteredObject = new RatEnterable();
            Require(!Eligible(Fighter) && Target() == null, "a hidden corpse is neither highlighted nor selected");
            Fighter.EnteredObject = null;
            Fighter.Teleport = new TeleportTube();
            Require(!Eligible(Fighter), "a corpse in a tube is ineligible");
            Fighter.Teleport = null;
            Fighter.TeleporterFadeProgress = .25f;
            Require(Eligible(Fighter) && Target() == Fighter,
                "outside the tube the local screen fade changes neither the guide nor the selected vessel");
            Fighter.TeleporterFadeProgress = 0;
            Fighter.DeathZone = new DeathZone();
            Require(!Eligible(Fighter), "a corpse in a death zone cannot be borrowed");
            Fighter.DeathZone = null;
            Fighter.HeldByVar.Value = new(Chef);
            Require(!Eligible(Fighter), "a held corpse cannot be borrowed");
            Fighter.HeldByVar.Value = default;
            Fighter.IsSpawned = false;
            Require(!Eligible(Fighter) && Target() == null, "a despawned corpse vanishes from both paths");
            Fighter.IsSpawned = true;

            Scout.RatStateVar.Value = State.Dead;
            Scout.ControllingClientIdVar.Value = 999;
            Scout.CharacterController.transform.position = new Vector3(3.5f);
            Require(Target() == Fighter, "equally close corpses use the lower network id");
            Scout.CharacterController.transform.position = new Vector3(4.125f);
            Require(Target() == Scout, "the closer corpse wins before the id tie-break");
            Runner.CharacterController.transform.position = new Vector3(4.75f);
            Require(Target() == Runner, "a reachable original body has priority even over the closer corpse");
            ghost.IsOwner = false;
            Require(!CanSee(), "another owner cannot borrow the Medium's guides");
            ghost.IsOwner = true;
            Net.ServerTime.Offset = offset + 16;
            Require(!CanSee(), "the last active packet cannot keep guides past the server deadline");
            Net.ServerTime.Offset = offset;
            Tick(Time.time + 16);
            Require(!CanSee() && Target() == null && Runner.RatStateVar.Value == State.Dead &&
                Last(ghost) is { Job: Job.Medium, BoostUntil: 0 } && circle.CanBeInteractedBy(ghost),
                "the first timeout ends the original projection and opens both native and corpse revival");
            Require((bool)visible.Invoke(null, new object[] { ghost, null }) &&
                (RatController)destination.Invoke(null, new object[] { ghost, null }) == Scout,
                "a dead Medium sees eligible vessels and cannot select the original dead body");
            CheckAfterlifeRequest();
            CheckDeferredMediumDeath();
        }
        finally
        {
            UiProbe.AllowSceneEffect = floor;
            Net.ServerTime.Offset = offset;
            Physics.Path = path;
            Physics.Wall = false;
        }
    }

    private static void CheckDeferredMediumDeath()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new[] { Job.Medium, Job.None, Job.None }, ChefStyle.Listen);
        Runner.DeferDeath = true;
        Runner.TauntServerRpc();
        var ghost = Game.Ghosts.Single();
        Fighter.RatStateVar.Value = State.Dead;
        Fighter.ControllingClientIdVar.Value = 999;
        Tick(Time.time + 16);
        Request(ghost.OwnerClientId, 5);
        Require(Last(ghost).Job == Job.Ghost && !Runner.IsStunnedOrDead() && Fighter.IsSpawned,
            "expiry cannot grant the passive action before the remote owner reports the death");
        Runner.RatStateVar.Value = State.Dead;
        Tick(Time.time + .5f);
        Require(Last(ghost) is { Job: Job.Medium, BoostUntil: 0 },
            "the same ghost becomes eligible when its original body is confirmed dead");
        ghost.NetworkObjectId++;
        Request(ghost.OwnerClientId, 5);
        Tick(Time.time + .5f);
        Require(Last(ghost).Job == Job.Ghost && Fighter.IsSpawned,
            "a replacement ghost cannot inherit the old body's unused return");
    }

    private static void CheckAfterlifeRequest()
    {
        GhostController Start()
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            StartRound(Time.time + 1, new[] { Job.Medium, Job.None, Job.None }, ChefStyle.Listen);
            var spirit = DieAndSpawn(Runner);
            Require(Last(spirit) is { Job: Job.Medium, BoostUntil: 0 } && Runner.ControllingClientIdVar.Value == 999,
                "the dead remote Medium receives a personal untimed frame after native control passes to the ghost");
            return spirit;
        }

        var ghost = Start();
        var id = ghost.OwnerClientId;
        int sent = Bus.Sent.Count;
        Request(id, 5);
        var vessel = Fighter;
        vessel.RatStateVar.Value = State.Dead;
        vessel.ControllingClientIdVar.Value = 999;
        vessel.CharacterController.transform.position = ghost.CharacterController.transform.position + new Vector3(.75f);
        Request(id, 0);
        Request(Scout.OwnerClientId, 5);
        Physics.Wall = true;
        Request(id, 5);
        Physics.Wall = false;
        Require(Bus.Sent.Count == sent && ghost.IsSpawned && vessel.IsSpawned && Last(ghost).Job == Job.Medium,
            "a self corpse, late normal return, another seat or a wall cannot spend the dead Medium's chance");
        Request(id, 5);
        var revived = (RatController)Game.GetControlledPlayerControllerForClient(id);
        Require(!ghost.IsSpawned && !vessel.IsSpawned && revived.CharacterController.transform.position ==
            vessel.CharacterController.transform.position && Last(revived).Actor == revived.NetworkObjectId,
            "the host assigns the new body to the remote ghost at the reachable foreign corpse");
        sent = Bus.Sent.Count;
        Request(id, 5);
        Game.ReviveGhostRatServerRpc(new(ghost));
        Require(Bus.Sent.Count == sent && Game.GetControlledPlayerControllerForClient(id) == revived &&
            Game.RatControllers.Count(r => r.ControllingClientIdVar.Value == id) == 1,
            "a replay or late altar action cannot duplicate the new body");

        Tick(Time.time + .5f);
        revived.TauntServerRpc();
        var projection = Game.Ghosts.Single();
        AsGuest(projection, messages =>
        {
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Require(messages.Sent.Single().Bytes.SequenceEqual(System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 })),
                "a new living projection after revival still sends command zero for a voluntary return");
        });

        ghost = Start();
        Fighter.RatStateVar.Value = State.Dead;
        Fighter.ControllingClientIdVar.Value = 999;
        AsGuest(ghost, messages =>
        {
            void Press()
            {
                InputController.instance.taunt = true;
                Tick(Time.time + .125f);
            }
            var altar = new Pentagram();
            ghost.PossibleInteractables.Add(altar);
            InputController.instance.use = true;
            Press();
            Physics.Wall = true;
            Press();
            Physics.Wall = false;
            Require(messages.Sent.Count == 0, "an eligible instant altar takes priority over the guest's simultaneous F press");
            altar.Lights[0].IsOnVar.Value = false;
            Physics.Wall = true;
            Press();
            Physics.Wall = false;
            Require(messages.Sent.Count == 0, "a wall still blocks the corpse when the unlit altar no longer has priority");
            Press();
            InputController.instance.use = false;
            ghost.PossibleInteractables.Clear();
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel && request.Bytes.SequenceEqual(
                System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 5 })),
                "the guest sends only this round's epoch and command 5 for an eligible corpse");
        });
    }
}
