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
            CheckTarotLastDraw();
        }
        finally
        {
            UiProbe.AllowSceneEffect = floor;
            Net.ServerTime.Offset = offset;
            Physics.Path = path;
            Physics.Wall = false;
        }
    }

    private static void CheckTarotLastDraw()
    {
        var saved = Cards.ToDictionary(card => card, card => Chance(card).Value);
        var initial = (TaskScene.Ritual, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast);
        GhostController Start(int angel = -1)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 0);
            ReportTaskVersions(RatLab.API.Panel.Version);
            TaskScene.Ritual = new Pentagram();
            Chance(TarotCard.Angel).Value = angel;
            StartRound(Time.time + 1, new[] { Job.Tarot, Job.Medium, Job.None, Job.None }, ChefStyle.Listen);
            var ghost = DieAndSpawn(Runner);
            Require(Last(ghost) is { Job: Job.Tarot, BoostUntil: 0 } && ghost.IsSpawned &&
                ghost.ControllingClientIdVar.Value == ghost.OwnerClientId && Last(Fighter).Job == Job.Medium,
                "a reader's first owned ghost gets the last draw alongside a living Medium");
            return ghost;
        }
        void Roll(int angel, int ticket, bool wins)
        {
            var ghost = Start(angel);
            var owner = ghost.OwnerClientId;
            ulong actor = ghost.NetworkObjectId;
            var altar = TaskScene.Ritual;
            int uses = altar.UsesLeftVar.Value, rolls = 0, sent = Bus.Sent.Count;
            // No eligible teammate corpse exists. A changed setting cannot alter this round's odds.
            Chance(TarotCard.Angel).Value = wins ? 0 : 100;
            UnityEngine.Random.Pick = (low, high) =>
            {
                if (low != 0 || high != 100)
                    return low;
                rolls++;
                return ticket;
            };
            Request(Scout.OwnerClientId, 5);
            Request(owner, 0);
            Require(rolls == 0 && ghost.IsSpawned && Last(ghost).Job == Job.Tarot,
                "a different player or a normal return cannot consume the reader's chance");
            Request(owner, 5);
            Request(owner, 5);
            UnityEngine.Random.Pick = null;
            var results = Bus.Sent.Skip(sent).Where(p => p.Bytes.Length == 39).ToArray();
            Require(rolls == 1 && results.Length == 4 && results.Select(p => p.Id).Distinct().Count() == 4 &&
                results.All(p => p.Id != Chef.OwnerClientId && p.Bytes.SequenceEqual(results[0].Bytes)) &&
                altar.UsesLeftVar.Value == uses, $"Angel={angel} ticket={ticket} rolls once, reaches only rats and spends no ritual use");
            var card = Decode<TarotResult>(results[0].Bytes);
            Require(card.Valid && card.Caster == actor && card.Target == actor && card.Reveal == TarotCard.Angel &&
                card.Card == (wins ? TarotCard.Angel : TarotCard.Fool) && (wins || card.Partner == 0),
                $"Angel={angel} ticket={ticket} resolves to the correct last card");
            Tick(Time.time + .5f);
            if (wins)
            {
                var live = Game.GetControlledPlayerControllerForClient(owner) as RatController;
                Require(live && live != Runner && live.IsSpawned && !live.IsStunnedOrDead() && !ghost.IsSpawned &&
                    live.OwnerClientId == owner && live.NetworkObjectId == card.Partner && Last(live).Job == Job.Tarot,
                    "Angel returns the reader to a new living body of the same seat and profession");
                ghost = DieAndSpawn(live);
            }
            int after = Bus.Sent.Count;
            Request(owner, 5);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost && Bus.Sent.Count == after &&
                altar.UsesLeftVar.Value == uses, "a lost draw and a second death both leave an ordinary ghost");
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            foreach (var card in Cards)
                Chance(card).Value = TarotOdds.Auto;
            Roll(TarotOdds.Auto, 1, true);
            Roll(TarotOdds.Auto, 2, false);
            Roll(0, 0, false);
            Roll(100, 99, true);
            Roll(17, 16, true);
            Roll(17, 17, false);

            var ghost = Start(100);
            var altar = TaskScene.Ritual;
            int uses = altar.UsesLeftVar.Value;
            altar.CompleteInstantInteraction(ghost);
            var revived = Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) as RatController;
            Require(revived && !ghost.IsSpawned && altar.UsesLeftVar.Value == uses - 1, "the native altar can win the revival race");
            var next = DieAndSpawn(revived);
            int sent = Bus.Sent.Count;
            Request(next.OwnerClientId, 5);
            Require(next.IsSpawned && Last(next).Job == Job.Ghost && Bus.Sent.Count == sent,
                "an unused draw cannot survive a prior altar revival");

            ghost = Start(100);
            ghost.NetworkObjectId++;
            Tick(Time.time + .5f);
            Request(ghost.OwnerClientId, 5);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost, "a replacement ghost cannot inherit a pending draw");

            ghost = Start(100);
            Net.ConnectedClients[ghost.OwnerClientId] = new object();
            Tick(Time.time + .5f);
            Request(ghost.OwnerClientId, 5);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost, "a replacement connection cannot inherit a pending draw");

            ghost = Start(100);
            var medium = DieAndSpawn(Fighter);
            Require(Last(ghost).Job == Job.Tarot && Last(medium).Job == Job.Medium,
                "both first-death actions can be live in the same round");
            var original = Runner;
            original.IsSpawned = false;
            Game.RatControllers.Remove(original);
            Request(ghost.OwnerClientId, 5);
            Require(!ghost.IsSpawned && medium.IsSpawned && Last(medium).Job == Job.Medium &&
                Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) is RatController reader &&
                Last(reader).Job == Job.Tarot, "self Angel needs no original corpse and cannot revive the other ghost");
            var donor = Fighter;
            donor.RatStateVar.Value = State.Dead;
            donor.ControllingClientIdVar.Value = 999;
            donor.CharacterController.transform.position = medium.CharacterController.transform.position + new Vector3(.5f);
            Request(medium.OwnerClientId, 5);
            Require(!medium.IsSpawned && !donor.IsSpawned &&
                Game.GetControlledPlayerControllerForClient(medium.OwnerClientId) is RatController returned &&
                Last(returned).Job == Job.Medium, "the Medium can still take the nearby corpse after self Angel");

            ShepherdRound(3, localChef: true, first: Job.Tarot);
            Recruit(Runner);
            ghost = DieAndSpawn(Runner);
            sent = Bus.Sent.Count;
            Request(ghost.OwnerClientId, 5);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost && Bus.Sent.Count == sent,
                "a recruited reader is still the Mole and cannot draw on death");

            Chance(TarotCard.Angel).Value = TarotOdds.Auto;
            CheckLivingAndLastDraw();
            CheckWildcardLastDraw();
            ghost = Start();
            AsGuest(ghost, messages =>
            {
                ghost.PossibleInteractables.Add(TaskScene.Ritual);
                InputController.instance.use = InputController.instance.taunt = true;
                Tick(Time.time + .125f);
                Require(messages.Sent.Count == 0, "a usable altar takes priority over a simultaneous Tarot F");
                ghost.PossibleInteractables.Clear();
                InputController.instance.use = false;
                InputController.instance.taunt = true;
                Tick(Time.time + .125f);
                var request = messages.Sent.Single();
                Require(request.Id == 0 && request.Channel == TestProtocol.Channel && request.Bytes.SequenceEqual(
                    System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 5 })),
                    "a guest reader sends command 5 without a nearby body or a target choice");
            });
        }
        finally
        {
            foreach (var card in saved)
                Chance(card.Key).Value = card.Value;
            (TaskScene.Ritual, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast) = initial;
        }
    }

    private static void CheckLivingAndLastDraw()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        ReportTaskVersions(RatLab.API.Panel.Version);
        StartRound(Time.time + 1, new[] { Job.Medium, Job.Tarot, Job.None }, ChefStyle.Listen);
        var reader = Fighter;
        reader.HungerAmountVar.Value = .25f;
        int shows = UiProbe.TarotShows;
        UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : low;
        var request = new TarotRequest { Caster = reader.NetworkObjectId, Target = reader.NetworkObjectId, At = Net.ServerTime.Time };
        Bus.Inject(reader.OwnerClientId, ActionPacket(request));
        UnityEngine.Random.Pick = null;
        Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Card == (byte)TarotCard.Sun &&
            reader.HungerAmountVar.Value == 1 && Last(reader).Wait == 30,
            "a living reader uses the full deck and the ordinary cooldown");
        var ghost = DieAndSpawn(reader);
        UnityEngine.Random.Pick = (low, high) => high == 100 ? 0 : low;
        Request(ghost.OwnerClientId, 5);
        UnityEngine.Random.Pick = null;
        Require(!ghost.IsSpawned && UiProbe.TarotShows == shows + 2 && UiProbe.Tarot?.Card == (byte)TarotCard.Angel &&
            Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) is RatController live && Last(live).Wait > 0,
            "first death can draw during the Sun cooldown without clearing it");
    }

    private static void CheckWildcardLastDraw()
    {
        foreach (bool borrowed in new[] { true, false })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            ReportTaskVersions(RatLab.API.Panel.Version);
            UnityEngine.Random.PickLast = true;
            StartRound(Time.time + 1, new[] { Job.Wildcard, Job.None, Job.None }, ChefStyle.Listen);
            if (!borrowed)
                Tick((float)Last(Runner).RotationAt + .125f);
            var dying = Last(Runner);
            Require(dying.Job == (borrowed ? Job.Tarot : Job.None), "the wildcard starts with the expected borrowed skill");
            Tick((float)dying.RotationAt - 1f);
            Runner.KillMeServerRpc();
            Tick(Time.time + .125f);
            Tick((float)dying.RotationAt + 2);
            UnityEngine.Random.PickLast = false;
            Game.CreateGhostRatServerRpc(0, 0, Vector3.zero);
            Tick(Time.time + .5f);
            var ghost = Game.Ghosts.Single();
            Require(Last(ghost).Job == (borrowed ? Job.Tarot : Job.Ghost),
                "a death snapshots the skill before the three-second ghost delay crosses the next rotation");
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
