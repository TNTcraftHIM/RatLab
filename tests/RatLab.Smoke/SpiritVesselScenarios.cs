using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckNativeRitual()
    {
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var angel = Chance(TarotCard.Angel);
        var saved = (roles.Value, tasks.Value, TaskScene.Ritual, UiProbe.AllowSceneEffect, angel.Value);
        Pentagram Start(int rats, params Job[] jobs)
        {
            SeatPlayers((ulong)rats, (ulong)rats);
            ReportTaskVersions(RatLab.API.Panel.Version);
            var altar = TaskScene.Ritual = new Pentagram();
            if (roles.Value)
                StartSession(Time.time + 1, Phase.Match, jobs.Length == 0 ? new Job[rats] : jobs, ChefStyle.Listen);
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
            Bus.Inject(Scout.OwnerClientId, DrawPacket(Scout, Net.ServerTime.Time));
            UnityEngine.Random.Pick = null;
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            roles.Value = false;
            tasks.Value = true;
            var altar = Start(3);
            var ghost = DieAndSpawn(Runner);
            Require(altar.UsesLeftVar.Value == 3 && altar.CanBeInteractedBy(ghost),
                "a tasks-only room preserves the three native uses");
            altar.CompleteInstantInteraction(ghost);
            Require(Revived(ghost) && altar.UsesLeftVar.Value == 2, "a native revival returns control and spends one use");

            roles.Value = true;
            tasks.Value = false;
            foreach (int count in new[] { 1, 2, 4, 5, 31 })
            {
                altar = Start(count);
                Require(altar.UsesLeftVar.Value == 3, $"a role room with {count} rats starts with three native uses");
            }
            Net.Disconnect(30);
            Tick(Time.time + .5f);
            Require(altar.UsesLeftVar.Value == 3, "a departure leaves the native circle untouched");

            altar = Start(5, Job.None, Job.None, Job.Tarot, Job.None, Job.None);
            var first = DieAndSpawn(Runner);
            altar.Lights[4].IsOnVar.Value = false;
            Require(!altar.CanBeInteractedBy(first) && first.IsSpawned && altar.UsesLeftVar.Value == 3,
                "a single unlit candle hides the native revive action");
            altar.Lights[4].IsOnVar.Value = true;
            int remaining = 3;
            Game.ReviveDelivery = Game.ReviveGhostRatServerRpc;
            foreach (var spirit in new[] { first, DieAndSpawn(Fighter), DieAndSpawn(Other) })
            {
                Require(altar.CanBeInteractedBy(spirit), "a lit circle is available to each of the first three ghosts");
                altar.CompleteInstantInteraction(spirit);
                remaining--;
                Require(Revived(spirit) && altar.UsesLeftVar.Value == remaining,
                    "each native revival returns a live body to its owner and spends exactly one use");
            }
            var last = DieAndSpawn(Game.RatControllers[4]);
            Require(!altar.CanBeInteractedBy(last) && last.IsSpawned && altar.UsesLeftVar.Value == 0,
                "the exhausted circle cannot offer a fourth revival");

            altar.Lights[0].IsOnVar.Value = false;
            DrawAngel();
            Require(Revived(last) && altar.UsesLeftVar.Value == 0 && Last(Scout).Wait == 30,
                "Angel still revives the remaining ghost when the circle is dark and exhausted");

            angel.Value = 100;
            altar = Start(4, Job.Medium, Job.None, Job.Tarot, Job.None);
            Runner.PressTaunt();
            ghost = Game.Ghosts.Single();
            Require(ghost.IsSpawned && !altar.CanBeInteractedBy(ghost) && altar.UsesLeftVar.Value == 3,
                "a living projection cannot spend a use or create an extra rat");
            Net.ConnectedClients.Add(90, new object());
            Game.CreateGhostRatServerRpc(90, 90, default);
            Game.CreateGhostRatServerRpc(Fighter.OwnerClientId, Fighter.OwnerClientId, default);
            Other.RatStateVar.Value = State.Dead;
            Game.CreateGhostRatServerRpc(Fighter.OwnerClientId, Other.OwnerClientId, default);
            DrawAngel();
            Require(Game.Ghosts.Count == 4 && Game.RatControllers.Count == 4 && Last(Scout).Wait == 0,
                "Angel skips a projection, spectator, ghost with a live body and ghost controlled by another seat");
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Draw();
            Require(Runner.IsControlled && !ghost.IsSpawned && altar.UsesLeftVar.Value == 3,
                "returning to a living Medium's body leaves the circle untouched");
            altar = Start(4, Job.Medium, Job.None, Job.Tarot, Job.None);
            Other.CharacterController.transform.position = new Vector3(5);
            var teammate = DieAndSpawn(Other);
            DrawAngel();
            Require(Revived(teammate) && altar.UsesLeftVar.Value == 3, "Angel never spends an available circle use");

            altar = Start(4, Job.Medium, Job.None, Job.Tarot, Job.None);
            var medium = DieAndSpawn(Runner);
            var corpse = Other;
            var donor = DieAndSpawn(corpse);
            corpse.CharacterController.transform.position = medium.CharacterController.transform.position;
            InputController.instance.taunt = true;
            Tick(Time.time + .125f);
            Draw();
            Require(Revived(medium) && !corpse.IsSpawned && donor.IsSpawned && altar.UsesLeftVar.Value == 3,
                "a dead Medium returning through a teammate's corpse preserves all three circle uses");
            donor.CharacterController.transform.position = new Vector3(5);
            DrawAngel();
            Require(Revived(donor) && Revived(medium) && altar.UsesLeftVar.Value == 3 &&
                Game.GetControlledPlayerControllerForClient(donor.OwnerClientId).CharacterController.transform.position ==
                donor.CharacterController.transform.position, "Angel revives the donor at its ghost after the Medium took its corpse");
        }
        finally
        {
            Game.ReviveDelivery = null;
            UnityEngine.Random.Pick = null;
            (roles.Value, tasks.Value, TaskScene.Ritual, UiProbe.AllowSceneEffect, angel.Value) = saved;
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
        var afterlife = type.GetMethod("CanReturnAfterDeath", flags);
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
            Runner.PressTaunt();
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

            Require(CanSee() && !(bool)afterlife.Invoke(null, new object[] { ghost }) &&
                !Eligible(Runner) && !Eligible(Fighter),
                "only the active Medium sees candidates, living projection is never afterlife, and live bodies are never corpses");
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
            CheckMoleFirstDeath();
        }
        finally
        {
            UiProbe.AllowSceneEffect = floor;
            Net.ServerTime.Offset = offset;
            Physics.Path = path;
            Physics.Wall = false;
        }
    }

    private static void CheckMoleFirstDeath()
    {
        void Handoff(Job job, bool replaceFirst)
        {
            ShepherdRound(3, second: job);
            var former = Fighter;
            // The chef's request may run before or after the mole's own death listener.
            void Replace(State previous, State current)
            {
                if (current != State.Dead)
                    return;
                Recruit(Scout);
                Require(Last(Scout).Wait == 45 && Last(Chef).BoostUntil == 0,
                    $"death closes the jump but keeps the report timer (replaceFirst={replaceFirst}, wait={Last(Scout).Wait})");
            }
            if (replaceFirst)
                former.RatStateVar.OnValueChanged += Replace;
            Recruit(former);
            if (!replaceFirst)
                former.RatStateVar.OnValueChanged += Replace;
            Scout.CharacterController.transform.position = new Vector3(0, 0, 3);
            Bus.Inject(former.OwnerClientId, ReportPacket(new MoleView { Actor = former.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
            Require(Last(former).Wait > 0 && Last(Chef).BoostUntil > Net.ServerTime.Time,
                "the outgoing mole has a report on cooldown and an open jump");
            Scout.Grab(Chef);
            var ghost = DieAndSpawn(former);
            former.RatStateVar.OnValueChanged -= Replace;
            Require(Last(Scout).Job == Job.Mole && Last(ghost).Job == Job.Ghost,
                $"a mole who dies just before a handoff cannot use the restored {job} ghost skill");

            Game.ReviveGhostRatServerRpc(new(ghost));
            Tick(Time.time + .5f);
            var revived = (RatController)Game.GetControlledPlayerControllerForClient(former.OwnerClientId);
            Require(revived != former && Last(revived).Job == job && Last(DieAndSpawn(revived)).Job == Job.Ghost,
                $"the former mole revives as {job} without another first death");
        }

        foreach (var job in new[] { Job.Medium, Job.Tarot })
        {
            Handoff(job, replaceFirst: false);
            Handoff(job, replaceFirst: true);

            ShepherdRound(3, second: job);
            Recruit(Fighter);
            Scout.Grab(Chef);
            RequestShepherd(Chef.OwnerClientId);
            Require(Last(Fighter).Job == Job.Mole && Last(DieAndSpawn(Fighter)).Job == Job.Ghost,
                $"a rejected handoff cannot restore the {job} ghost skill on death");

            ShepherdRound(3, second: job);
            Recruit(Fighter);
            Fighter.ControllingClientIdVar.Value = 999;
            var live = new RatController(Fighter.OwnerClientId);
            live.NetworkObject.SpawnWithOwnership(Fighter.OwnerClientId, true);
            Fighter.KillMeServerRpc();
            Scout.Grab(Chef);
            RequestShepherd(Chef.OwnerClientId);
            Tick(Time.time + .5f);
            Require(Last(live).Job == Job.Mole && Last(Chef).Cue == Cue.None && Last(Scout).Job != Job.Mole &&
                Last(DieAndSpawn(live)).Job == Job.Ghost,
                $"the death of a parked body cannot replace a living mole or restore the {job} ghost skill");
        }
    }

    private static void CheckTarotLastDraw()
    {
        var saved = Cards.ToDictionary(card => card, card => Chance(card).Value);
        var initial = (TaskScene.Ritual, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast);
        GhostController Start(int angel = -1, int cooldown = 30)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 0);
            ReportTaskVersions(RatLab.API.Panel.Version);
            TaskScene.Ritual = new Pentagram();
            Chance(TarotCard.Angel).Value = angel;
            OpenWithSkills(() => StartSession(Time.time + 1, Phase.Match,
                new[] { Job.Tarot, Job.Medium, Job.None, Job.None }, ChefStyle.Listen), ("tarot.cooldown", cooldown));
            var ghost = DieAndSpawn(Runner);
            Require(Last(ghost) is { Job: Job.Tarot, BoostUntil: 0, Wait: 0 } && ghost.IsSpawned &&
                ghost.ControllingClientIdVar.Value == ghost.OwnerClientId && Last(Fighter).Job == Job.Medium,
                "a reader's first owned ghost can draw immediately alongside a living Medium");
            return ghost;
        }
        void LastDraw(ulong id, double? at = null) =>
            Bus.Inject(id, PressPacket(RoleKeys.Of(Job.Tarot), at ?? Net.ServerTime.Time, default, Vector3.forward));
        void Roll(int angel, int cooldown, params (int Ticket, bool Wins)[] draws)
        {
            var ghost = Start(angel, cooldown);
            var owner = ghost.OwnerClientId;
            ulong actor = ghost.NetworkObjectId;
            var altar = TaskScene.Ritual;
            int uses = altar.UsesLeftVar.Value;
            foreach (var (ticket, wins) in draws)
            {
                int rolls = 0, sent = Bus.Sent.Count;
                // No eligible teammate corpse exists. A changed setting cannot alter this round's odds.
                Chance(TarotCard.Angel).Value = wins ? 0 : 100;
                UnityEngine.Random.Pick = (low, high) =>
                {
                    if (low != 0 || high != 100)
                        return low;
                    rolls++;
                    return ticket;
                };
                LastDraw(Scout.OwnerClientId);
                Request(owner, 0);
                Require(rolls == 0 && ghost.IsSpawned && Last(ghost).Job == Job.Tarot,
                    "a different player or a normal return cannot consume the reader's chance");
                LastDraw(owner);
                LastDraw(owner);
                UnityEngine.Random.Pick = null;
                var results = Bus.Sent.Skip(sent).Where(p => Is<TarotResult>(p.Bytes)).ToArray();
                Require(rolls == 1 && results.Length == 4 && results.Select(p => p.Id).Distinct().Count() == 4 &&
                    results.All(p => p.Id != Chef.OwnerClientId && p.Bytes.SequenceEqual(results[0].Bytes)) &&
                    altar.UsesLeftVar.Value == uses, $"Angel={angel} ticket={ticket} rolls once, reaches only rats and spends no ritual use");
                var card = Decode<TarotResult>(results[0].Bytes);
                Require(card.Valid && card.Caster == actor && card.Target == actor && card.Reveal == TarotCard.Angel &&
                    card.Card == (wins ? TarotCard.Angel : TarotCard.Fool) && (wins || card.Partner == 0),
                    $"Angel={angel} ticket={ticket} resolves to the correct ghost card");
                if (!wins)
                {
                    var waiting = Last(ghost);
                    Require(ghost.IsSpawned && waiting.Job == Job.Tarot && waiting.Wait == cooldown && waiting.Cooldown == cooldown,
                        $"Fool keeps the ghost eligible and starts the round's {cooldown}-second Tarot cooldown");
                    sent = Bus.Sent.Count;
                    Tick(Time.time + cooldown - .5f);
                    double early = Net.ServerTime.Time;
                    LastDraw(owner);
                    Require(Last(ghost).Wait == .5f, "the ghost cooldown counts down and an early press cannot restart it");
                    Tick(Time.time + .5f);
                    LastDraw(owner, early);
                    Require(ghost.IsSpawned && Last(ghost) is { Job: Job.Tarot, Wait: 0 } &&
                        !Bus.Sent.Skip(sent).Any(p => Is<TarotResult>(p.Bytes)),
                        "neither an early press nor its late delivery can draw at the deadline");
                    continue;
                }
                Tick(Time.time + .5f);
                var live = Game.GetControlledPlayerControllerForClient(owner) as RatController;
                Require(live && live != Runner && live.IsSpawned && !live.IsStunnedOrDead() && !ghost.IsSpawned &&
                    live.OwnerClientId == owner && live.NetworkObjectId == card.Partner && Last(live) is { Job: Job.Tarot, Wait: 0 } &&
                    Game.RatControllers.Count(r => r.ControllingClientIdVar.Value == owner) == 1,
                    "Angel returns the reader to one living body without imposing a living cooldown");
                ghost = DieAndSpawn(live);
                Tick(Time.time + cooldown);
                int after = Bus.Sent.Count;
                LastDraw(owner);
                Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost && Bus.Sent.Count == after &&
                    altar.UsesLeftVar.Value == uses, "a second death leaves an ordinary ghost even after another cooldown");
            }
        }
        try
        {
            UiProbe.AllowSceneEffect = true;
            foreach (var card in Cards)
                Chance(card).Value = TarotOdds.Auto;
            Roll(TarotOdds.Auto, 30, (2, false), (1, true));
            Roll(0, 30, (0, false), (0, false));
            Roll(100, 30, (99, true));
            Roll(17, 45, (17, false), (99, false), (16, true));

            var ghost = Start(100);
            var altar = TaskScene.Ritual;
            int uses = altar.UsesLeftVar.Value;
            altar.CompleteInstantInteraction(ghost);
            var revived = Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) as RatController;
            Require(revived && !ghost.IsSpawned && altar.UsesLeftVar.Value == uses - 1, "the native altar can win the revival race");
            var next = DieAndSpawn(revived);
            int sent = Bus.Sent.Count;
            LastDraw(next.OwnerClientId);
            Require(next.IsSpawned && Last(next).Job == Job.Ghost && Bus.Sent.Count == sent,
                "an unused draw cannot survive a prior altar revival");

            ghost = Start(100);
            ghost.NetworkObjectId++;
            Tick(Time.time + .5f);
            LastDraw(ghost.OwnerClientId);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost, "a replacement ghost cannot inherit a pending draw");

            ghost = Start(100);
            Net.ConnectedClients[ghost.OwnerClientId] = new object();
            Tick(Time.time + .5f);
            LastDraw(ghost.OwnerClientId);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost, "a replacement connection cannot inherit a pending draw");

            // During native revival the new rat is spawned before the old ghost leaves the control list.
            ghost = Start(100);
            Game.DeferGhostDestroy = true;
            var live = new RatController(ghost.OwnerClientId);
            live.NetworkObject.SpawnWithOwnership(ghost.OwnerClientId, true);
            Require(Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) == ghost &&
                live.ControllingClientIdVar.Value == ghost.OwnerClientId,
                "the old ghost is still first while the new rat spawns");
            sent = Bus.Sent.Count;
            LastDraw(ghost.OwnerClientId);
            Require(ghost.IsSpawned && !Bus.Sent.Skip(sent).Any(p => Is<TarotResult>(p.Bytes)) &&
                Game.RatControllers.Count(r => r.ControllingClientIdVar.Value == ghost.OwnerClientId) == 1,
                "a pending native revival blocks the last draw before it can create a second rat");
            Game.FinishGhostDestroy();

            ghost = Start(100);
            var item = new PickUpInteractable();
            item.PickupServerRpc(new(ghost), ghost.OwnerClientId);
            item.HeldByVar.OnValueChanged += (_, _) => ghost.ControllingClientIdVar.Value = Scout.OwnerClientId;
            LastDraw(ghost.OwnerClientId);
            Require(item.Drops == 1 && ghost.IsSpawned && Game.RatControllers.Count == 4,
                "a control change during the drop prevents reviving the wrong player");

            ghost = Start(100);
            var medium = DieAndSpawn(Fighter);
            Require(Last(ghost).Job == Job.Tarot && Last(medium).Job == Job.Medium,
                "both first-death actions can be live in the same round");
            Runner.NetworkObject.Despawn();
            item = new PickUpInteractable();
            item.PickupServerRpc(new(ghost), ghost.OwnerClientId);
            Require(ghost.HeldObject == item && item.HeldBy == ghost, "the reader starts the last draw carrying an item");
            LastDraw(ghost.OwnerClientId);
            Require(item.Drops == 1 && !item.HeldBy && !ghost.HeldObject &&
                !ghost.IsSpawned && medium.IsSpawned && Last(medium).Job == Job.Medium &&
                Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) is RatController reader &&
                Last(reader).Job == Job.Tarot, "self Angel drops the item and revives only its reader without the original corpse");
            var donor = Fighter;
            donor.RatStateVar.Value = State.Dead;
            donor.ControllingClientIdVar.Value = 999;
            donor.CharacterController.transform.position = medium.CharacterController.transform.position + new Vector3(.5f);
            PressMedium(medium.OwnerClientId);
            Require(!medium.IsSpawned && !donor.IsSpawned &&
                Game.GetControlledPlayerControllerForClient(medium.OwnerClientId) is RatController returned &&
                Last(returned).Job == Job.Medium, "the Medium can still take the nearby corpse after self Angel");

            ShepherdRound(3, localChef: true, first: Job.Tarot);
            Recruit(Runner);
            ghost = DieAndSpawn(Runner);
            sent = Bus.Sent.Count;
            LastDraw(ghost.OwnerClientId);
            Require(ghost.IsSpawned && Last(ghost).Job == Job.Ghost && Bus.Sent.Count == sent,
                "a recruited reader is still the Mole and cannot draw on death");

            Chance(TarotCard.Angel).Value = TarotOdds.Auto;
            CheckLivingAndLastDraw(useAltar: false);
            CheckLivingAndLastDraw(useAltar: true);
            CheckWildcardLastDraw();
            ghost = Start(0);
            LastDraw(ghost.OwnerClientId);
            var waiting = Snapshot(ghost);
            Tick(Time.time + 30);
            var ready = Snapshot(ghost);
            AsGuest(ghost, messages =>
            {
                InputController.instance.taunt = true;
                Tick(Time.time + .125f);
                Draw();
                Require(messages.Sent.Count == 0, "a guest cannot send another draw while the ghost cooldown runs");
                messages.Inject(0, ready);
                ghost.PossibleInteractables.Add(TaskScene.Ritual);
                InputController.instance.use = InputController.instance.taunt = true;
                Tick(Time.time + .125f);
                Draw();
                Require(messages.Sent.Count == 0, "a usable altar takes priority over a simultaneous Tarot F");
                ghost.PossibleInteractables.Clear();
                InputController.instance.use = false;
                InputController.instance.taunt = true;
                Tick(Time.time + .125f);
                Draw();
                var lens = GameCamera.instance.Cam.transform;
                var request = messages.Sent.Single();
                Require(request.Id == 0 && request.Channel == TestProtocol.Channel && request.Bytes.SequenceEqual(
                    PressPacket(RoleKeys.Of(Job.Tarot), ghost.NetworkManager.ServerTime.Time, lens.position, lens.forward)),
                    "a guest reader sends a Tarot press without a nearby body or a target choice");
            }, waiting);
        }
        finally
        {
            foreach (var card in saved)
                Chance(card.Key).Value = card.Value;
            (TaskScene.Ritual, UnityEngine.Random.Pick, UiProbe.AllowSceneEffect, UnityEngine.Random.PickLast) = initial;
        }
    }

    private static void CheckLivingAndLastDraw(bool useAltar)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        ReportTaskVersions(RatLab.API.Panel.Version);
        var altar = TaskScene.Ritual = new Pentagram();
        StartSession(Time.time + 1, Phase.Match, new[] { Job.Medium, Job.Tarot, Job.None }, ChefStyle.Listen);
        var reader = Fighter;
        reader.HungerAmountVar.Value = .25f;
        int shows = UiProbe.TarotShows;
        UnityEngine.Random.Pick = (low, high) => high == 100 ? TarotTicket(TarotCard.Sun) : low;
        Bus.Inject(reader.OwnerClientId, DrawPacket(reader, Net.ServerTime.Time));
        UnityEngine.Random.Pick = null;
        Require(UiProbe.TarotShows == shows + 1 && UiProbe.Tarot?.Card == (byte)TarotCard.Sun &&
            reader.HungerAmountVar.Value == 1 && Last(reader).Wait == 30,
            "a living reader uses the full deck and the ordinary cooldown");
        double readyAt = Net.ServerTime.Time + Last(reader).Wait;
        var ghost = DieAndSpawn(reader);
        Require(Last(ghost) is { Job: Job.Tarot, Wait: 0 }, "a living cooldown cannot delay the first ghost draw");
        int ticket = useAltar ? 99 : 0;
        UnityEngine.Random.Pick = (low, high) => high == 100 ? ticket : low;
        Bus.Inject(ghost.OwnerClientId, PressPacket(RoleKeys.Of(Job.Tarot), Net.ServerTime.Time, default, Vector3.forward));
        UnityEngine.Random.Pick = null;
        var expected = useAltar ? TarotCard.Fool : TarotCard.Angel;
        Require(UiProbe.TarotShows == shows + 2 && UiProbe.Tarot?.Card == (byte)expected,
            $"the reader draws {expected} during the Sun cooldown");
        if (useAltar)
        {
            Require(ghost.IsSpawned && Last(ghost).Wait == 30, "Fool starts a separate full cooldown for the ghost");
            altar.CompleteInstantInteraction(ghost);
            Tick(Time.time + .5f);
        }
        Require(!ghost.IsSpawned && altar.UsesLeftVar.Value == (useAltar ? 2 : 3) &&
            Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) is RatController live &&
            Almost(Last(live).Wait, (float)(readyAt - Net.ServerTime.Time)),
            $"revival after {expected} preserves the original Sun cooldown deadline and spends only the intended altar use");
    }

    private static void CheckWildcardLastDraw()
    {
        // The first draw takes Tarot and leaves the gap in its place, so the same pick then draws the gap.
        var pool = JobDraw.Roles.Where(job => job != Job.Wildcard && JobDraw.FitsRatCount(job, 3)).ToList();
        var tarot = JobSwitch(Job.Tarot);
        bool wasTarot = tarot.Value;
        tarot.Value = true;
        try
        {
            foreach (bool borrowed in new[] { true, false })
            {
                EnterLobby(Time.time + 1);
                SeatPlayers(3, 3);
                ReportTaskVersions(RatLab.API.Panel.Version);
                UnityEngine.Random.Pick = (low, high) => low == 0 && high == pool.Count ? pool.IndexOf(Job.Tarot) : null;
                StartSession(Time.time + 1, Phase.Match, new[] { Job.Wildcard, Job.None, Job.None }, ChefStyle.Listen);
                if (!borrowed)
                    Tick((float)Last(Runner).RotationAt + .125f);
                var dying = Last(Runner);
                Require(dying.Job == (borrowed ? Job.Tarot : Job.None), "the wildcard starts with the expected borrowed skill");
                Tick((float)dying.RotationAt - 1f);
                Runner.KillMeServerRpc();
                Tick(Time.time + .125f);
                Tick((float)dying.RotationAt + 2);
                UnityEngine.Random.Pick = null;
                Game.CreateGhostRatServerRpc(0, 0, Vector3.zero);
                Tick(Time.time + .5f);
                var ghost = Game.Ghosts.Single();
                Require(Last(ghost).Job == (borrowed ? Job.Tarot : Job.Ghost),
                    "a death snapshots the skill before the three-second ghost delay crosses the next rotation");
            }
        }
        finally
        {
            tarot.Value = wasTarot;
        }
    }

    private static void CheckDeferredMediumDeath()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new[] { Job.Medium, Job.None, Job.None }, ChefStyle.Listen);
        Runner.DeferDeath = true;
        Runner.PressTaunt();
        var ghost = Game.Ghosts.Single();
        Fighter.RatStateVar.Value = State.Dead;
        Fighter.ControllingClientIdVar.Value = 999;
        Time.time += 16;
        PressMedium(ghost.OwnerClientId);
        Require(Game.Ghosts.Count == 1 && !Runner.IsControlled && !Runner.IsStunnedOrDead(),
            "a late remote return press at the expiry deadline cannot cancel timeout death");
        Tick(Time.time);
        Request(ghost.OwnerClientId, 5);
        PressMedium(ghost.OwnerClientId);
        Require(Last(ghost).Job == Job.Ghost && !Runner.IsStunnedOrDead() && Fighter.IsSpawned,
            "expiry cannot grant the passive action before the remote owner reports the death");
        Runner.RatStateVar.Value = State.Dead;
        Tick(Time.time + .5f);
        Require(Last(ghost) is { Job: Job.Medium, BoostUntil: 0 },
            "the same ghost becomes eligible when its original body is confirmed dead");
        ghost.NetworkObjectId++;
        PressMedium(ghost.OwnerClientId);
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
        PressMedium(id);
        var vessel = Fighter;
        vessel.RatStateVar.Value = State.Dead;
        vessel.ControllingClientIdVar.Value = 999;
        vessel.CharacterController.transform.position = ghost.CharacterController.transform.position + new Vector3(.75f);
        Request(id, 0);
        Request(id, 5);
        PressMedium(Scout.OwnerClientId);
        Physics.Wall = true;
        PressMedium(id);
        Physics.Wall = false;
        Require(Bus.Sent.Count == sent && ghost.IsSpawned && vessel.IsSpawned && Last(ghost).Job == Job.Medium,
            "a self corpse, legacy command, another seat or a wall cannot spend the dead Medium's chance");
        PressMedium(id);
        var revived = (RatController)Game.GetControlledPlayerControllerForClient(id);
        Require(!ghost.IsSpawned && !vessel.IsSpawned && revived.CharacterController.transform.position ==
            vessel.CharacterController.transform.position && Last(revived).Actor == revived.NetworkObjectId,
            "the host assigns the new body to the remote ghost at the reachable foreign corpse");
        sent = Bus.Sent.Count;
        PressMedium(id);
        Game.ReviveGhostRatServerRpc(new(ghost));
        Require(Bus.Sent.Count == sent && Game.GetControlledPlayerControllerForClient(id) == revived &&
            Game.RatControllers.Count(r => r.ControllingClientIdVar.Value == id) == 1,
            "a replay or late altar action cannot duplicate the new body");

        Tick(Time.time + .5f);
        revived.PressTaunt();
        var projection = Game.Ghosts.Single();
        AsGuest(projection, messages =>
        {
            InputController.instance.taunt = true;
            Tick(Time.time + .5f);
            Draw();
            Require(messages.Sent.Single().Bytes.SequenceEqual(MediumPacket(revived.NetworkObjectId + 1)),
                "a new living projection after revival sends a Medium press targeting its body");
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
                Draw();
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
                MediumPacket(Fighter.NetworkObjectId + 1)),
                "the guest sends a Medium press targeting the eligible corpse");
        });
    }
}
