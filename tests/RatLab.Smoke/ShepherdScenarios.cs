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
    private static void CheckNewChefStyles()
    {
        var options = Enum.GetValues(typeof(ChefStyle)).Cast<ChefStyle>().Where(style => style != ChefStyle.None)
            .ToDictionary(style => style, style => (ConfigEntry<bool>)_advanced.Config.Items[("Chef", style.ToString())]);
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
        Require(Last(Chef).Style == ChefStyle.Shepherd && Last(Chef).MoleOwnerPlusOne == 0 &&
            Last(Chef).Cooldown == 0 && Last(Chef).Wait == 0, "a shepherd can be drawn against two rats without a timer");

        options[ChefStyle.Shepherd].Value = false;
        options[ChefStyle.Bowler].Value = true;
        SeatPlayers(3, 3);
        EnterLobby(1304);
        var stun = (ConfigEntry<int>)_advanced.Config.Items[("Match", "ThrowStunTenths")];
        var activeStun = _advanced.GetType().GetProperty("ThrowStunTenths", BindingFlags.Static | BindingFlags.NonPublic);
        int StunTenths() => (int)activeStun.GetValue(null);
        Require(stun.Value == 35 && StunTenths() == 35, "bowler starts with a 3.5-second stun");
        if (_config != null)
        {
            const string title = "投掷击晕（秒）";
            OpenPage("进阶对抗");
            OpenPage("厨师流派");
            OpenFeature("投掷手");
            Require(UiProbe.Steps[title] == 35 && UiProbe.Scales[title] == 10 &&
                Draw(title + "+") && stun.Value == 36, "one step adds a tenth to the bowler stun");
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Notes.Contains("Bowler") && UiProbe.Buttons.Contains("Back to Chef Styles") &&
                UiProbe.Steps["Throw stun (s)"] == 36 && Draw("Throw stun (s)-") && stun.Value == 35,
                "the English bowler setting uses the same value and step");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            stun.Value = 10;
            Require(!Draw(title + "-") && UiProbe.Steps[title] == 10, "minimum bowler stun is one second");
            stun.Value = 60;
            Require(!Draw(title + "+") && UiProbe.Steps[title] == 60, "maximum bowler stun is six seconds");
            BackToPage("厨师流派");
            BackToPage("进阶对抗");
            BackToRules();
        }
        stun.Value = 42;
        StartRound(1305);
        Require(Last(Chef).Style == ChefStyle.Bowler && StunTenths() == 42,
            "the host locks the chosen 4.2-second stun when the bowler round starts");
        stun.Value = 35;
        bool NoThrowTimer() => Last(Chef).Wait == 0 && Last(Chef).Cooldown == 0;
        int before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && NoThrowTimer(), "empty hands cannot launch a projectile");
        var unrelated = new PickUpInteractable { NetworkObjectId = 1305 };
        unrelated.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Request(Chef.OwnerClientId, 0);
        Require(unrelated.HeldBy == Chef && unrelated.Drops == 0, "an unrelated pickup stays in hand");
        unrelated.Drop(Chef);
        Fighter.Grab(Chef);
        var door = new CageDoorInteractable();
        door.StartTimedInteractionServerRpc(new(Chef));
        UiProbe.Interactables = new Interactable[] { door };
        Request(Chef.OwnerClientId, 0);
        Require(door.InteractingPlayer == Chef && Chef.HeldRat == Fighter && NoThrowTimer(),
            "an active interaction prevents the throw");
        door.StopInteract(Chef);
        UiProbe.Interactables = Array.Empty<Interactable>();
        UiProbe.AllowSceneEffect = false;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && NoThrowTimer() && Chef.HeldRat == Fighter,
            "a failed release keeps the rat in hand and sends no launch");
        UiProbe.AllowSceneEffect = true;
        Request(Chef.OwnerClientId, 0);
        var launch = Effects(before, EffectKind.Bowling).Single();
        Require(!Fighter.IsHeldByChef && !Chef.HeldRat && StunTenths() == 42 &&
            NoThrowTimer() &&
            launch.Id == Fighter.OwnerClientId && launch.Cast.Actor == Fighter.NetworkObjectId &&
            launch.Cast.Yaw == 1 && launch.Cast.Start == Time.time,
            "a successful release sends only the thrown rat's owner a launch and has no cooldown");
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && !Chef.IsHoldingItem && NoThrowTimer(),
            "a repeated request with empty hands cannot launch the rat again");
        void ThrowItem(PickUpInteractable item)
        {
            item.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            int sent = Bus.Sent.Count;
            Request(Chef.OwnerClientId, 0);
            Require(!Chef.IsHoldingItem && !item.HeldBy && item.LastHeldBy == Chef && item.OwnerClientId == 0 &&
                item.IsSpawned && item.Pickups == 1 && item.Drops == 1 && NoThrowTimer() &&
                Effects(sent, EffectKind.Bowling).Length == 0,
                "the original item drops once without a rat motion packet or cooldown");
        }
        foreach (int ammo in new[] { 0, 3 })
        {
            var gun = new GunInteractable { NetworkObjectId = (ulong)(1310 + ammo) };
            gun.BulletCountVar.Value = ammo;
            var pickup = new PickUpInteractable { NetworkObjectId = gun.NetworkObjectId, Gun = gun };
            ThrowItem(pickup);
            Require(pickup.Gun == gun && gun.IsSpawned && gun.BulletCountVar.Value == ammo && gun.Shots == 0,
                "throwing an empty or loaded gun preserves the original gun and ammunition");
        }
        var meal = new RatEatable { NetworkObjectId = 1315, FoodAmount = .25f };
        meal.IsPoisonedVar.Value = true;
        var food = meal.PickupInteractable;
        food.NetworkObjectId = meal.NetworkObjectId;
        food.Food = meal;
        ThrowItem(food);
        Require(food.Food == meal && meal.IsSpawned && meal.Meals == 0 && meal.FoodAmount == .25f && meal.IsPoisonedVar.Value,
            "throwing food preserves the original uneaten portion and its poison status");
        foreach (float amount in new[] { 0f, -.1f })
        {
            meal.FoodAmount = amount;
            food.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            int drops = food.Drops;
            Request(Chef.OwnerClientId, 0);
            Require(food.HeldBy == Chef && food.Drops == drops && NoThrowTimer(),
                "a nonpositive food value does not make an item throwable");
            food.Drop(Chef);
        }
        AsGuest(Fighter, messages =>
        {
            UiProbe.LastActor = 0;
            messages.Inject(Scout.OwnerClientId, launch.Bytes);
            Require(UiProbe.LastActor == 0, "a peer cannot launch another player's rat");
            messages.Inject(0, launch.Bytes);
            Require(UiProbe.LastActor == Fighter.NetworkObjectId, "the server's launch identifies the thrown rat");
        });

        SeatPlayers(8, 0);
        EnterLobby(1306);
        Require(StunTenths() == 35, "leaving the old round clears the bowler override");
        StartRound(1307);
        Require(StunTenths() == 35, "the restored 3.5-second bowler stun applies next round");
        var poison = new RatPoison { NetworkObjectId = 1307 };
        poison.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        poison.UsesLeftVar.Value = 0;
        var input = InputController.instance;
        input.sprint = input.sprintHeld = true;
        Tick(1307.125f);
        Require(NoThrowTimer() && poison.HeldBy == Chef, "an empty poison bottle cannot start the local bowler skill");
        poison.UsesLeftVar.Value = 1;
        before = Bus.Sent.Count;
        input.sprintHeld = false;
        input.sprintEnded = true;
        Tick(1307.25f);
        Require(NoThrowTimer() && poison.HeldBy == Chef, "an invalid press cannot throw on a later release");
        input.sprint = input.sprintHeld = true;
        Tick(1307.375f);
        Tick(1308);
        Require(NoThrowTimer() && poison.HeldBy == Chef && Effects(before, EffectKind.Bowling).Length == 0,
            "holding Shift past the old delay keeps the bottle in hand without a warning or cooldown");
        GameCanvas.instance.SetScreen<PauseScreen>();
        Tick(1308.125f);
        GameCanvas.instance.SetScreen<GameScreen>();
        input.sprintHeld = false;
        input.sprintEnded = true;
        Tick(1308.25f);
        Require(NoThrowTimer() && poison.HeldBy == Chef, "pausing cancels aim without queuing a throw");
        input.sprint = input.sprintHeld = true;
        Tick(1308.375f);
        input.sprintHeld = false;
        input.sprintEnded = true;
        Tick(1308.5f);
        Require(NoThrowTimer() && !poison.HeldBy && !Chef.HeldObject && poison.UsesLeftVar.Value == 1 &&
            poison.Drops == 1 && Effects(before, EffectKind.Bowling).Length == 0,
            "releasing Shift drops the bottle once without consuming a dose, starting a timer or sending rat motion");
        foreach (var pair in previous)
            options[pair.Key].Value = pair.Value;
    }

    private static void CheckShepherd()
    {
        float delta = Time.deltaTime;
        Time.deltaTime = .5f;
        Game.CheckResults = true;
        CheckRecruitment();
        CheckMoleReplacement();
        CheckMoleReplacementInput();
        CheckMoleReplacementRace();
        CheckConvertedJobs();
        CheckMoleReports();
        CheckShepherdSwap();
        CheckMoleOutline();
        CheckMoleFood();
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
        StartRound(Time.time + 1, jobs, style);
        Require(Last(Chef).Style == style && Last(Chef).MoleOwnerPlusOne == 0, "a new round starts without a mole");
    }

    private static void Recruit(RatController rat)
    {
        rat.HungerAmountVar.Value = .05f;
        if (!rat.IsHeldByChef)
            rat.Grab(Chef);
        int drops = rat.pickup.drops;
        if (Chef.IsOwner)
        {
            InputController.instance.sprint = true;
            Tick(Time.time + .125f);
        }
        else
            Request(Chef.OwnerClientId, 0);
        var state = Last(rat);
        Require(!rat.IsHeldByChef && !Chef.HeldRat && rat.pickup.drops == drops + 1 && rat.pickup.boxes == 0,
            "conversion uses one native drop without a cage delivery");
        Require(rat.HungerAmountVar.Value == 1 && state.Job == Job.Mole && state.MoleOwnerPlusOne == rat.OwnerClientId + 1 &&
            Last(Chef).MoleOwnerPlusOne == state.MoleOwnerPlusOne && Last(Chef).Wait == 0 && Last(Chef).Cooldown == 0,
            "the recruited rat changes side and occupies the only mole slot without a timer");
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
            Request(Chef.OwnerClientId, 0);
            Require(Bus.Sent.Count == before && Last(Chef).MoleOwnerPlusOne == 0 &&
                Chef.HeldRat == Runner && Runner.pickup.drops == 0, reason);
        }
        Reject("even a forced shepherd cannot convert the sole rat");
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
        Recruit(Runner);
        Fighter.Grab(Chef);
        Request(Chef.OwnerClientId, 0);
        Require(Chef.HeldRat == Fighter && Fighter.pickup.drops == 0 && Last(Fighter).Job != Job.Mole &&
            Last(Chef).MoleOwnerPlusOne == 1, "the host can become the mole and cannot be replaced while alive");

        ShepherdRound(3, localChef: true);
        Recruit(Runner);
        Net.Disconnect(Runner.OwnerClientId);
        Fighter.Grab(Chef);
        InputController.instance.sprint = true;
        Tick(Time.time + .5f);
        Require(Chef.HeldRat == Fighter && Last(Fighter).Job != Job.Mole && Last(Chef).MoleOwnerPlusOne == Runner.OwnerClientId + 1,
            "a disconnected mole does not open a second slot");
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
        int sent = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        former.HeldByVar.OnValueChanged -= EndDuringDrop;
        Require(Bus.Sent.Count == sent && !RatLab.API.Round.Active && former.pickup.drops == 1,
            "a synchronous exit during the drop cannot publish a new identity");
        ShepherdRound(3);
        Fighter.Grab(Chef);
        var old = BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 }).ToArray();
        ShepherdRound(3);
        Fighter.Grab(Chef);
        Bus.Inject(Chef.OwnerClientId, old);
        Require(Last(Chef).MoleOwnerPlusOne == 0 && Chef.HeldRat == Fighter,
            "a command from the previous round cannot recruit the new captive");
    }

    private static void CheckMoleReplacement()
    {
        ShepherdRound(3, first: Job.Wildcard, second: Job.Fighter);
        var first = Runner;
        Recruit(first);
        GameCamera.instance.Cam.transform.eulerAngles = default;
        float reported = Time.time;
        InputController.instance.taunt = true;
        Draw();
        Require(Last(first).Wait == 30, "the first mole has an outstanding report cooldown");
        Fighter.Grab(Chef);
        void Reject(string reason)
        {
            int before = Bus.Sent.Count;
            Request(Chef.OwnerClientId, 0);
            Require(Bus.Sent.Count == before && Last(Chef).MoleOwnerPlusOne == first.OwnerClientId + 1 &&
                Chef.HeldRat == Fighter && Fighter.pickup.drops == 0, reason);
        }
        first.RatStateVar.Value = RatController.RatState.Stunned;
        Reject("a stunned mole remains the active ally");
        first.RatStateVar.Value = RatController.RatState.Normal;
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
        Reject("a failed native release preserves the old mole and the open replacement opportunity");
        Fighter.pickup.IsSpawned = true;

        Game.Ghosts.Remove(ghost);
        var revived = new RatController(0) { NetworkObjectId = 816 };
        Game.RatControllers.Add(revived);
        Reject("revival closes the opportunity before the next host update, despite the old corpse");
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.None && Last(revived).Job == Job.Mole && Last(revived).Wait == 29.25f &&
            first.RatStateVar.Subscribers == 0, "reviving before replacement restores the mole and detaches its first body");

        revived.RatStateVar.Value = RatController.RatState.Dead;
        revived.ControllingClientIdVar.Value = 999;
        revived.IsSpawned = false;
        Game.RatControllers.Remove(revived);
        Game.Ghosts.Add(ghost);
        Tick(Time.time + .125f);
        Require(Last(Chef).Cue == Cue.MoleDown, "the confirmed death survives corpse removal while the original ghost remains");
        Recruit(Fighter);
        Require(Last(Chef).Cue == Cue.None && Last(Fighter).Wait == reported + 30 - Time.time &&
            Last(ghost).MoleOwnerPlusOne == Fighter.OwnerClientId + 1 && revived.RatStateVar.Subscribers == 0,
            "the successful release transfers the one slot and remaining report cooldown without retaining a dead-body listener");
        var view = new MoleView { Actor = Fighter.NetworkObjectId, Yaw = 0, Distance = 0, Fov = 75, Aspect = 1.5f };
        int before = Bus.Sent.Count;
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(view));
        Require(Bus.Sent.Count == before, "the replacement cannot report during the inherited cooldown");
        Game.Ghosts.Remove(ghost);
        var former = new RatController(0) { NetworkObjectId = 817 };
        former.HungerAmountVar.Value = .3f;
        Game.RatControllers.Add(former);
        Fighter.HungerAmountVar.Value = .3f;
        Tick(Time.time + .5f);
        Require(Last(former).Job == Job.None && Last(former).RotationAt == 0 && Last(former).Cooldown == 0 &&
            former.HungerAmountVar.Value == .3f && Fighter.HungerAmountVar.Value == 1,
            "the former wildcard revives as an ordinary rat and only the new ally stays fed");
        Tick(reported + 30);
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(view));
        Require(Last(Fighter).Wait == 30, "the replacement can report on the original deadline");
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
        Require(Last(Runner).Job == Job.None && Game.CurrentGameResult.Value == GameResult.None,
            "the revived former ally now counts as an opponent in elimination checks");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsDead, "only the current mole can be ignored for elimination");
        CheckMoleBoard(true, Fighter.OwnerClientId, Runner);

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
            }
            messages.Inject(Scout.OwnerClientId, down);
            Press();
            Require(messages.Sent.Count == 0, "a peer cannot reopen the remote shepherd's input");
            messages.Inject(0, down);
            Press();
            Require(messages.Sent.Count == 1 && messages.Sent[0].Id == 0 && messages.Sent[0].Bytes.Length == 5,
                "the remote chef can use Shift on the host's confirmed death cue even before local body state catches up");
            messages.Inject(0, live);
            Press();
            Require(messages.Sent.Count == 1, "a fresh revival snapshot closes guest recruitment again");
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
        Request(Chef.OwnerClientId, 0);
        Fighter.HeldByVar.OnValueChanged -= ReviveOnDrop;
        Tick(Time.time + .5f);
        Require(!Chef.HeldRat && Fighter.pickup.drops == 1 && Last(Chef).Cue == Cue.None &&
            Last(Chef).MoleOwnerPlusOne == 1 && Last(Runner).Job == Job.Mole && Last(Fighter).Job == Job.None,
            "revival inside the native release callback leaves the original allegiance intact");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Recruit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Recruit(Scout);
        Runner.RatStateVar.Value = Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(Last(Runner).Job == Job.None && Last(Fighter).Job == Job.None && Last(Scout).Job == Job.Mole &&
            Game.RatControllers.All(rat => Last(rat).MoleOwnerPlusOne == Scout.OwnerClientId + 1) &&
            Runner.RatStateVar.Subscribers == 0 && Fighter.RatStateVar.Subscribers == 0 && Scout.RatStateVar.Subscribers == 1,
            "consecutive replacements leave one watched body and one shared owner, with no restored old roles");
        var watched = Scout;
        ShepherdRound(3);
        Require(watched.RatStateVar.Subscribers == 0, "a new round detaches the final death listener");
    }

    private static void CheckConvertedJobs()
    {
        foreach (var job in new[] { Job.Wildcard, Job.Fighter, Job.Scout, Job.Medium, Job.Puppeteer, Job.Strongman, Job.None })
        {
            ShepherdRound(3, first: job);
            if (job == Job.Strongman)
            {
                PickFood(Runner, 4100, .5f).CompleteInstantInteraction(Runner);
                Tick(Time.time + .125f);
                Require(Last(Runner).Energy == 50, "the strongman has a full rush payment before recruitment");
            }
            if (job == Job.Scout)
            {
                Runner.TauntServerRpc();
                Require(Last(Runner).BoostUntil > Time.time, "the scout has an active ability before recruitment");
            }
            if (job == Job.Strongman)
            {
                Runner.Grab(Chef);
                Runner.TauntServerRpc();
                Require(Last(Runner).Struggle == 1 && Last(Runner).Energy == 45,
                    "the captive strongman has one paid tug before recruitment");
            }
            Recruit(Runner);
            Tick(Time.time + 100);
            var state = Last(Runner);
            Require(state.Job == Job.Mole && state.Energy == 0 && state.Struggle == 0 && state.RotationAt == 0 &&
                state.BoostUntil == 0 && state.Wait == 0 && state.Cooldown == 30, $"recruitment clears the former {job} skill");
        }

        ShepherdRound(2, second: Job.Magician);
        Recruit(Runner);
        Runner.CharacterController.transform.position = new Vector3(.3f);
        int before = Bus.Sent.Count;
        Fighter.TauntServerRpc();
        Require(Effects(before, EffectKind.NoSwap).Single().Id == Fighter.OwnerClientId &&
            Fighter.HungerAmountVar.Value == 1 && Runner.CharacterController.transform.position.x == .3f,
            "a magician cannot swap with the chef's new ally");
        ShepherdRound(2, second: Job.Puppeteer);
        Recruit(Runner);
        Runner.CharacterController.transform.position = new Vector3(.3f);
        Fighter.TauntServerRpc();
        Require(Last(Chef).PuppetShell == 0 && Fighter.HungerAmountVar.Value == 1, "a live mole cannot be worn");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Runner.ControllingClientIdVar.Value = 999;
        Tick(Time.time + .5f);
        Fighter.TauntServerRpc();
        Require(Last(Chef).PuppetShell == 0 && Fighter.HungerAmountVar.Value == 1, "a dead mole cannot be worn either");

        ShepherdRound(3, first: Job.Puppeteer);
        Fighter.CharacterController.transform.position = new Vector3(.2f);
        Scout.CharacterController.transform.position = new Vector3(2);
        Runner.TauntServerRpc();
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
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == decoys && Last(Runner).Wait == 0, "neither old decoy input route casts after recruitment");
    }

    private static byte[] ReportPacket(MoleView view)
    {
        using var packet = new FastBufferWriter(32, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in view);
        return packet.Data;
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
        rats[6].EnteredObject = new Component();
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
            echoes.All(e => e.Id == Chef.OwnerClientId && e.Cast.Start == Time.time + 1.5),
            "only the shepherd receives Echo for each visible enemy");
        Require(Effects(before, EffectKind.MoleMark).Length == 0 && marks.Count == 2 &&
            marks.SequenceEqual(echoes.Select(e => (e.Cast.Actor, e.Cast.Start, e.Cast.X, e.Cast.Y, e.Cast.Z, 0f))),
            "the host mole gets the same two targets, coordinates and deadlines locally without broadcasting either position");
        Require(Last(Runner).Wait == 26 && Last(Runner).Cooldown == 26, "reports use the eight-rat cooldown tier");
        Fighter.CharacterController.transform.position = new Vector3(25);
        InputController.instance.taunt = true;
        Draw();
        Require(Effects(before, EffectKind.Echo).Length == 2 && Effects(before, EffectKind.Echo)[0].Cast.X == 1 &&
            marks.Count == 2 && marks[0].X == 1,
            "a retry cannot refresh the fixed positions during cooldown");
        Runner.HungerAmountVar.Value = .001f;
        Fighter.HungerAmountVar.Value = .5f;
        Tick(Time.time + .5f);
        Require(Runner.HungerAmountVar.Value == 1 && Fighter.HungerAmountVar.Value == .5f, "only the mole is kept fed");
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
        Require(Last(revived).Job == Job.Mole && Last(revived).Wait == 24 && revived.HungerAmountVar.Value == 1,
            "replacement bodies retain the mole's allegiance, feeding and remaining cooldown");
        PickFood(Runner, 4198, .5f).CompleteInstantInteraction(Runner);
        PickFood(revived, 4199, .5f).CompleteInstantInteraction(revived);
        Tick(Time.time + .125f);
        Require(Last(revived).Wait == 18.875f && Last(revived).Cooldown == 26,
            "only the host's replacement body can take five seconds off the inherited report cooldown");
        Tick(Time.time + 18.875f);
        Net.Disconnect(Chef.OwnerClientId);
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 0 && marks.Count == 2,
            "a missing shepherd cannot receive intelligence, consume a charge or trigger empty feedback");
        Net.ConnectedClients.Add(Chef.OwnerClientId, new object());
        Physics.Wall = true;
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 26 && Effects(before, EffectKind.Echo).Length == 2 && marks.Count == 3 &&
            marks[2] == (revived.NetworkObjectId, Net.ServerTime.Time + 1.5, 0f, 0f, 0f, 1f),
            "a wall behind player colliders prevents reports while the empty scan still spends cooldown");
        Physics.Wall = false;
        Tick(Time.time + 26);
        Physics.Path = Enumerable.Range(0, 16).Select(_ => new Collider { Parent = revived }).ToArray();
        InputController.instance.taunt = true;
        Draw();
        Require(Last(revived).Wait == 26 && Effects(before, EffectKind.Echo).Length == 2 && marks.Count == 4 &&
            marks[3].Yaw == 1 && Effects(before, EffectKind.MoleMark).Length == 0,
            "a saturated visibility query cannot prove a clear line of sight");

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
            Last(Runner).Wait == 22 && Effects(before, EffectKind.Echo).Length == 0,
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
            sent.Zip(echoes, (mark, echo) => mark.Bytes.Skip(8).SequenceEqual(echo.Bytes.Skip(8))).All(same => same),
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
            miss.Cast.Start == Net.ServerTime.Time + 1.5 && miss.Cast.Yaw == 1 &&
            miss.Cast.X == 0 && miss.Cast.Y == 0 && miss.Cast.Z == 0 && Effects(before, EffectKind.Echo).Length == 0 &&
            Last(Chef).BoostUntil == 0 && Last(Fighter).Wait == 30,
            "a valid empty scan sends one private miss and opens no swap");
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

    private static void CheckMoleFood()
    {
        ShepherdRound(3, localChef: true, second: Job.Strongman);
        Recruit(Runner);
        Runner.InFirstPersonVar.Value = false;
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
        Tick(start + .5f);
        Require(Last(Runner).Wait == 29.5f && Last(Fighter).Energy == 50 && Runner.HungerAmountVar.Value == 1 &&
            meal.Meals == 0, "feeding, an interrupted bite and another player's food leave the report clock alone");

        meal.StartInteract(Runner);
        meal.Advance(meal.InteractionTime);
        Tick(start + .625f);
        Require(Last(Runner).Wait == 19.375f && Last(Runner).Energy == 0 && Last(Chef).Wait == 0 &&
            meal.Meals == 1 && !Runner.HeldObject, "finishing a full bar of food at full hunger saves ten seconds");
        var snack = PickFood(Runner, 4203, .1f);
        snack.IncrementFoodEatenServerRpc(owner);
        snack.CompleteInstantInteraction(Runner);
        Tick(start + .75f);
        Require(snack.Meals == 2 && Last(Runner).Wait == 18.25f && Last(Runner).Cooldown == 30,
            "ten percent saves one second even if the native meal counter runs twice");
        PickFood(Runner, 4204, .25f).CompleteInstantInteraction(Runner);
        Tick(start + .875f);
        Require(Last(Runner).Wait == 15.625f && Last(Runner).Energy == 0 && Last(Chef).Wait == 0,
            "a quarter bar saves two and a half seconds only on the mole's report");
        PickFood(Runner, 4205, 0f).CompleteInstantInteraction(Runner);
        PickFood(Runner, 4206, -.25f).CompleteInstantInteraction(Runner);
        // No discount means no immediate frame. Wait for the ordinary 0.4-second broadcast.
        Tick(start + 1.375f);
        Require(Last(Runner).Wait == 15.125f, "empty and negative food leave the report deadline unchanged");
        Tick(start + 16.375f);
        Bus.Inject(owner, packet);
        Require(Last(Runner).Wait == .125f, "the final fraction still blocks a report");
        PickFood(Runner, 4207, .5f).CompleteInstantInteraction(Runner);
        Tick(start + 16.375f);
        Require(Last(Runner).Wait == 0, "the last bite cannot reduce the clock below zero");
        Bus.Inject(owner, packet);
        Require(Last(Runner).Wait == 30, "the next report always costs the full opening tier");
    }

    private static void CheckMoleBoard(bool won, ulong owner, RatController former = null)
    {
        Tick(Time.time + 5);
        Draw();
        Require(!RatLab.API.Round.Active && UiProbe.Hud == null, "the gameplay session has ended before scoring");
        Game.CurrentGameState.Value = GameState.ScoreScreen;
        var screen = new ScoreScreen();
        var mole = new ScoreData { ClientId = owner };
        var other = new ScoreData { ClientId = owner + 1 };
        var chef = new ScoreData { ClientId = owner, IsChefData = true };
        screen.EnterScreen();
        Require(screen.Score(mole, !won) == (won ? "bonus" : "none") &&
            screen.Score(other, !won) == (won ? "none" : "bonus") && screen.Score(chef, !won) == screen.Score(other, !won),
            "only the mole's rat row receives the chef-side victory bonus");
        Require(Game.GetNameForScoreData(mole) == "[内鬼] player" + owner &&
            Game.GetNameForScoreData(other) == "player" + (owner + 1) && Game.GetNameForScoreData(chef) == "player" + owner,
            "the scoreboard labels the mole without changing unrelated or chef rows");
        SokLoc.instance.CurrentLanguage = "English";
        Require(Game.GetNameForScoreData(mole) == "[Mole] player" + owner &&
            Game.GetNameForScoreData(chef) == "player" + owner && screen.Score(mole, !won) == (won ? "bonus" : "none"),
            "the score label switches languages without changing the player or bonus");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Require(Game.GetControlledPlayerControllerForClient(owner).MyFakePlayer.Win == won,
            "the mole's end-game animation follows the chef result");
        if (former)
        {
            var oldScore = new ScoreData { ClientId = former.OwnerClientId };
            Require(screen.Score(oldScore, !won) == (won ? "none" : "bonus") &&
                Game.GetNameForScoreData(oldScore) == "player" + former.OwnerClientId && former.MyFakePlayer.Win == !won,
                "the replaced mole receives ordinary rat-team score, name and victory pose");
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
        Game.CurrentGameState.Value = GameState.InLobby;
        GameManager.UnlockSteamAchievement("ACH_BEAT_CHEF");
        Game.UnlockHat("bow");
        Require(Game.GetNameForScoreData(mole) == "player" + owner && GameManager.Achievements.Contains("ACH_BEAT_CHEF") &&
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
            Require(request.Id == 0 && request.Channel == "ratlab.advanced.v23" && request.Bytes.Length == 32 &&
                view.Actor == recipient.NetworkObjectId && view.Distance == 0 && view.Yaw == 45 && view.Pitch == -10 &&
                view.Aspect == GameCamera.instance.Cam.aspect && view.Fov == GameCamera.instance.Cam.fieldOfView,
                "the guest sends only its own 32-byte camera request with signed pitch");
            GameCamera.instance.Cam.transform.eulerAngles = default;
            Game.EndGame(GameResult.RatsCompletedGoals);
            CheckMoleBoard(false, recipient.OwnerClientId);
        }, snapshot, messages =>
        {
            var wrong = (byte[])snapshot.Clone();
            BitConverter.GetBytes(Fighter.OwnerClientId + 1).CopyTo(wrong, sizeof(uint) + 211);
            messages.Inject(0, wrong);
            Draw();
            Require(UiProbe.LocalFrame == null && UiProbe.Hud == null,
                "a mole frame naming a different player cannot open a session");
        });
    }
}
