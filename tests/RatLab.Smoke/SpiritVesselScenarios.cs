using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using UnityEngine;
using State = RatController.RatState;

internal static partial class Scenarios
{
    private static void CheckSpiritVessels()
    {
        // Invoke the real target rules in the loaded Advanced assembly. Mesh coloring and spawning need Unity.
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
            Require(!CanSee() && Target() == null && Runner.RatStateVar.Value == State.Dead,
                "timing out leaves an ordinary ghost with no guided destination");
        }
        finally
        {
            UiProbe.AllowSceneEffect = floor;
            Net.ServerTime.Offset = offset;
            Physics.Path = path;
            Physics.Wall = false;
        }
    }
}
