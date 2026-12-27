using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using HarmonyLib;
using RatLab.Advanced;
using Steamworks.Data;
using Unity.Netcode;
using UnityEngine;

// Each combination runs in a new process. Real HarmonyX patches simulated methods and no game is launched.
internal static partial class Scenarios
{
    private static readonly GameManager Game = GameManager.instance;
    private static readonly NetworkManager Net = new() { IsHost = true };
    private static CustomMessagingManager Bus => Net.CustomMessagingManager;
    private static BaseUnityPlugin _api, _multiplayer, _qol, _advanced;
    private static int _checks;

    private static RatController Runner => Game.RatControllers[0];
    private static RatController Fighter => Game.RatControllers[1];
    private static RatController Scout => Game.RatControllers[2];
    private static RatController Other => Game.RatControllers[3];
    private static ChefController Chef => Game.ChefControllers[0];

    public static int Main(string[] args)
    {
        int mask = int.Parse(args[0]);
        try
        {
            LoadCombination(mask);
            if (_qol != null)
                CheckChefRotation();
            CheckOptions();
            EnterLobby();
            if (_multiplayer != null)
                CheckCapacity();
            Game.StartRound();
            GameCanvas.instance.CurrentScreen = new GameScreen();
            Tick(1);
            CheckCage();
            if (_advanced != null)
            {
                CheckTargetedSwap();
                CheckRemoteListen();
                CheckTrick();
                CheckEscape();
                CheckLateJoin();
                CheckScout();
                CheckFlight();
                CheckLocalSpirit();
                CheckSceneEffects();
                CheckBalancedRound();
                CheckLocalListen();
                CheckStealth();
                CheckFullDeck();
                CheckRepeatSkills();
                CheckChefStyle();
            }
            else
                CheckVanilla();
            Console.WriteLine($"PASS mask {mask} (M=1, QoL=2, Advanced=4), {_checks} checks");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Require(bool ok, string name)
    {
        if (!ok)
            throw new InvalidOperationException($"{name} at t={Time.time}");
        _checks++;
    }

    private static void Invoke(object plugin, string method) =>
        plugin?.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(plugin, null);

    private static BaseUnityPlugin Load(string name)
    {
        var assembly = Assembly.LoadFrom("RatLab." + name + ".dll");
        var entry = assembly.GetTypes().Single(t => t.BaseType == typeof(BaseUnityPlugin));
        var plugin = (BaseUnityPlugin)Activator.CreateInstance(entry);
        Invoke(plugin, "Awake");
        return plugin;
    }

    private static void LoadCombination(int mask)
    {
        NetworkManager.Singleton = Net;
        _api = Load("API");
        // Masks 3 and 7 exercise both plugin load orders on the shared selection method.
        if ((mask & 1) != 0 && mask != 7)
            _multiplayer = Load("Multiplayer");
        if ((mask & 2) != 0)
            _qol = Load("QoL");
        if (mask == 7)
            _multiplayer = Load("Multiplayer");
        if ((mask & 4) != 0)
            _advanced = Load("Advanced");

        int expected = 5 + (_multiplayer != null ? 2 : 0) + (_qol != null ? 4 : 0) + (_advanced != null ? 2 : 0);
        int registrations = Harmony.GetAllPatchedMethods()
            .Where(m => m.DeclaringType.Assembly == typeof(GameManager).Assembly)
            .Select(Harmony.GetPatchInfo)
            .Sum(p => p.Prefixes.Count + p.Postfixes.Count + p.Transpilers.Count);
        Require(registrations == expected, "patch count");
        for (ulong id = 0; id < 5; id++)
            Net.ConnectedClients[id] = new object();
        for (ulong id = 0; id < 4; id++)
            Game.RatControllers.Add(new RatController(id));
        Game.ChefControllers.Add(new ChefController
        {
            OwnerClientId = 4,
            NetworkObjectId = 200,
            IsOwner = false,
            ControllingClientIdVar = new(4)
        });
        Draw();
        if (mask == 0)
            Require(!UiProbe.Visible, "API only shows nothing");
        else
        {
            Require(UiProbe.Visible && UiProbe.Notes.Count == 0, "menu initially folded");
            Draw("panel");
        }
    }

    private static void Tick(float seconds)
    {
        Time.time = seconds;
        Time.frameCount++;
        Invoke(_advanced, "Update");
    }

    private static void Draw(string click = null)
    {
        UiProbe.Notes.Clear();
        UiProbe.Click = click;
        Invoke(_api, "LateUpdate");
        Invoke(_advanced, "LateUpdate");
        UiProbe.Click = null;
    }

    private static void Request(ulong id, byte role) =>
        Bus.Inject(id, BitConverter.GetBytes(uint.Parse(Lobby.Data)).Concat(new[] { role }).ToArray());

    private static T Decode<T>(byte[] bytes) where T : unmanaged, INetworkSerializeByMemcpy
    {
        if (bytes.Length != sizeof(uint) + Marshal.SizeOf<T>())
            throw new InvalidOperationException($"Incomplete {typeof(T).Name} packet.");
        var reader = new FastBufferReader(bytes);
        reader.ReadValueSafe(out uint epoch);
        if (epoch != uint.Parse(Lobby.Data))
            throw new InvalidOperationException("Stale state packet.");
        reader.ReadValueSafe(out T frame);
        return frame;
    }

    private static Frame Last(ulong id) => Decode<Frame>(Bus.Sent.Last(m => m.Id == id).Bytes);

    private static void CheckCast(int start, EffectKind kind, PlayerController actor)
    {
        var casts = Bus.Sent.Skip(start).Where(m => m.Bytes.Length == sizeof(uint) + Marshal.SizeOf<Cast>()).ToArray();
        Require(casts.Select(m => m.Id).OrderBy(x => x).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(x => x)), "one cast per remote, none looped to host");
        Require(casts.All(m =>
        {
            var cast = Decode<Cast>(m.Bytes);
            return cast.Kind == kind && cast.Actor == actor.NetworkObjectId && cast.Start == Time.time &&
                cast.X == actor.CharacterController.transform.position.x;
        }), "every remote receives the same host cast");
    }

    private static void CheckChefRotation()
    {
        var originalChefs = Game.ChefControllers;
        var originalRats = Game.RatControllers;
        ulong[] Play()
        {
            Game.CurrentGameState.Value = GameState.InitializingGame;
            var ids = Game.SelectChefs();
            Game.ChefControllers = ids.Select(id => new ChefController
            {
                OwnerClientId = id,
                ControllingClientIdVar = new(id)
            }).ToList();
            Game.RatControllers = Net.ConnectedClientsIds.Except(ids).Select(id => new RatController(id)).ToList();
            Game.StartRound();
            Game.CurrentGameState.Value = GameState.InLobby;
            return ids.ToArray();
        }

        Require(Play().Single() == 4 && Play().Single() == 4, "rotation defaults off");
        Draw("厨师轮班");
        Require(Play().Single() == 4, "first random chef retained");
        Game.ChefClientIdVar.Value = 0;
        Require(Play().Single() == 0 && Play().Single() == 0, "manual chef can repeat");
        Game.ChefClientIdVar.Value = GameManager.CHEF_RANDOM;
        Require(Play().Single() == 1, "manual turns count toward the next random draw");

        Game.InTestModeVar.Value = true;
        Require(Game.SelectChefs().Single() == 4, "test mode unaffected");
        Game.InTestModeVar.Value = false;
        foreach (var mode in new[] { GameMode.Coop, GameMode.Party })
        {
            Game.GameModeVar.Value = mode;
            Require(Game.SelectChefs().Single() == 4, "non-versus draw unaffected");
        }
        Game.GameModeVar.Value = GameMode.Versus;
        Net.IsHost = false;
        Require(Game.SelectChefs().Single() == 4, "only host can rotate");
        Net.IsHost = true;
        Require(Game.SelectChefs().Single() == 2, "excluded draws leave history unchanged");

        Net.StopServer();
        Net.IsHost = true;
        Require(Play().Single() == 4, "rehosting clears history even with recycled IDs");
        Draw("厨师轮班");
        Require(Play().Single() == 4, "rotation off restores original draw");
        Draw("厨师轮班");
        Require(Play().Single() == 4, "reenabling starts fresh");
        Require(Play().Single() == 0, "new rotation still records each round");

        if (_multiplayer != null)
        {
            Net.StopServer();
            Net.IsHost = true;
            Draw("厨师数+");
            ulong[] first = Play();
            ulong[] second = Play();
            Require(first.SequenceEqual(new ulong[] { 4, 0 }), "normal first chef plus one multiplayer seat");
            Require(second.SequenceEqual(new ulong[] { 1, 2 }), "rotation runs after multiplayer fills both seats");
            Game.ChefClientIdVar.Value = 1;
            Require(Play().SequenceEqual(new ulong[] { 1, 0 }), "manual chef preserves the multiplayer draw");
            Game.ChefClientIdVar.Value = GameManager.CHEF_RANDOM;
            Draw("厨师数-");
        }
        Draw("厨师轮班");
        Game.ChefControllers = originalChefs;
        Game.RatControllers = originalRats;
        Game.CurrentGameState.Value = GameState.MainMenu;
    }

    private static void CheckOptions()
    {
        var steam = SteamNetworkManager.instance;
        steam.StartHost(10);
        Require(steam.accepted == (_multiplayer != null ? 16 : 10), "initial max");
        Require(Game.SelectChefs().Count == 1, "one default chef");
        if (_multiplayer != null)
        {
            Draw("厨师数+");
            var ids = Game.SelectChefs();
            Require(ids.Count == 2 && ids.Distinct().Count() == 2 && ids[0] == 4, "retain original chef");
            Game.GameModeVar.Value = GameMode.Coop;
            Require(Game.SelectChefs().Count == 1, "co-op unchanged");
            Game.GameModeVar.Value = GameMode.Versus;
            Draw("厨师数-");
        }
        if (_advanced != null)
        {
            Require(Lobby.Data == null, "default off");
            Draw("进阶对抗");
            Draw("厨师可搬空笼");
        }
        if (_qol != null)
        {
            Draw("逆风开笼");
            Draw("数独开笼");
        }
    }

    private static void EnterLobby(float seconds = 0, Job local = Job.Trickster)
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(seconds);
        if (_advanced == null)
            return;
        Request(1, (byte)Job.Fighter);
        Request(2, (byte)Job.Scout);
        Request(3, (byte)Job.Trickster);
        Request(4, (byte)Job.Fighter);
        Draw();
        Require(UiProbe.Notes.Any(s => s.Contains("5/5")), "ready 5/5");
        for (int i = 0; i < JobDraw.Roles.Length && UiProbe.Choice != (int)local; i++)
        {
            InputController.instance.f6 = true;
            Tick(seconds + .01f * (i + 1));
            Draw();
        }
        Require(UiProbe.Hud == $"lobby/Choice/{local}/5/5/True", "select local role");
    }

    private static void CheckCapacity()
    {
        Lobby.SeatLimit = 16;
        Draw("总人数-");
        Require(Lobby.SeatLimit == 15, "shrink");
        Lobby.SeatLimit = 5;
        Draw("总人数-");
        Require(Lobby.SeatLimit == 5, "do not go below attendance");
    }

    private static void CheckCage()
    {
        var door = Game.RatCage.CageDoorInteractable;
        Runner.caged = Other.caged = true;
        Require(door.InteractionTime == (_qol != null ? 3.75f : 5f), "door timing");
        var puzzle = new SudokuObject();
        puzzle.CompleteSudokuClientRpc();
        puzzle.CompleteSudokuClientRpc();
        Require(door.opens == (_qol != null ? 1 : 0), "sudoku idempotent");
        if (_qol != null)
        {
            Require(!door.IsTimingVar.Value && door.IsOpenVar.Value, "cancel timing");
            for (int i = 0; i < 48; i++)
                door.Update();
            Require(door.IsOpenVar.Value, "4.8s still open");
            for (int i = 0; i < 4; i++)
                door.Update();
            Require(!door.IsOpenVar.Value, "5.2s closed");
            puzzle.CompleteSudokuClientRpc();
            Require(!door.IsOpenVar.Value && door.opens == 1, "a replay after closing cannot reopen the cage");
        }
        Runner.caged = Other.caged = false;
        if (_advanced != null)
        {
            Scout.TauntServerRpc();
            Require(Last(2).BoostUntil > Time.time && Last(1).BoostUntil == 0 && Last(4).BoostUntil == 0,
                "no trapped rats required and no scan grant to other players");
            Require(Last(1).Job == Job.Fighter && Last(2).Job == Job.Scout && Last(3).Job == Job.Trickster
                && Last(4).Job == Job.Chef, "choice mode honors preferences only for rats");
            Require(Last(1).Layout != 0 && Last(1).Layout == Last(4).Layout, "all players receive one layout");
            Tick(1.25f);
            Scout.TauntServerRpc();
            Require(Last(2).Energy == 2.5f && Last(2).Wait > 0 && Last(2).BoostUntil <= Time.time,
                "stopping after a quarter second spends the 1.5 second minimum");
            Tick(1.3f);
            Scout.TauntServerRpc();
            Require(Last(2).BoostUntil <= Time.time, "cannot restart during cooldown");
        }
    }

    private static void CheckVanilla()
    {
        InputController.instance.sprint = true;
        Tick(2);
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Require(Runner.Velocity.x == 0 && Bus.Handler == null && Bus.Sent.Count == 0, "no advanced actions or protocol");
    }

    private static bool NoMark(Frame frame) => frame.X == 0 && frame.Y == 0 && frame.Z == 0;

    private static void CheckTargetedSwap()
    {
        int before = Bus.Sent.Count;
        UiProbe.NotifySwap(Runner.NetworkObjectId, Fighter.OwnerClientId);
        Require(Bus.Sent.Count == before + 1 && Bus.Sent[before].Id == Fighter.OwnerClientId && UiProbe.SwapNotices == 0,
            "only the selected remote sees the swap notice");
        var cast = Decode<Cast>(Bus.Sent[before].Bytes);
        Require(cast.Kind == EffectKind.Swapped && cast.Actor == Runner.NetworkObjectId, "swap notice retains the source actor");
        UiProbe.NotifySwap(Fighter.NetworkObjectId, Net.LocalClientId);
        Require(UiProbe.SwapNotices == 1 && UiProbe.LastActor == Fighter.NetworkObjectId
            && Bus.Sent.Count == before + 1, "host swap notice plays once without any remote traffic");
    }

    private static void CheckRemoteListen()
    {
        Tick(2);
        int before = Bus.Sent.Count;
        Chef.transform.position = new Vector3(20);
        Chef.CharacterController.transform.position = new Vector3(3);
        Request(4, 0);
        Chef.CharacterController.transform.position = new Vector3(10);
        Request(2, 0);
        Chef.OwnerClientId = 22;
        Request(4, 0);
        Chef.OwnerClientId = 4;
        Other.Grab(Chef);
        Request(4, 0);
        Other.pickup.DropRatServerRpc(new(Other), new(Chef));
        Require(Bus.Sent.Count == before, "safe radius, rat, wrong owner and occupied hands denied");

        Fighter.CharacterController.transform.position = new Vector3(12, 1, 1);
        Scout.CharacterController.transform.position = new Vector3(11);
        Other.CharacterController.transform.position = new Vector3(16.1f);
        Fighter.SyncedVelocity.Value = Scout.SyncedVelocity.Value = Other.SyncedVelocity.Value = new Vector3(2);
        Request(4, 0);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1 && Last(4).Wait == 30f, "remote chef spends once");
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.Windup && Last(3).Cue == Cue.None, "warn only in radius");
        Require(NoMark(Last(4)) && Last(1).CueUntil == 3, "warning time without disclosing position");

        Chef.CharacterController.transform.position = new Vector3(30);
        Scout.SyncedVelocity.Value = new Vector3(.5f, 8);
        Other.CharacterController.transform.position = new Vector3(10.1f);
        Tick(2.99f);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1, "no early reveal");
        Tick(3);
        var hit = Last(4);
        Require(hit.Cue == Cue.Heard && hit.X == 12 && hit.Y == 1 && hit.Z == 1, "listen uses original center and horizontal movement");
        Require(Last(1).Cue == Cue.Detected && Last(2).Cue == Cue.Quiet && Last(3).Cue == Cue.None, "quiet and late entrant protected");
        Require(NoMark(Last(1)) && NoMark(Last(2)) && NoMark(Last(3)), "rat messages omit detection coordinates");

        Fighter.CharacterController.transform.position = new Vector3(50);
        Tick(4);
        Require(Last(4).X == 12 && Last(4).CueUntil == 5.5, "marker is a frozen snapshot");
        Tick(5.5f);
        Require(Last(4).Cue == Cue.None && NoMark(Last(4)), "marker expires");
        Tick(15);
    }

    private static void CheckTrick()
    {
        Runner.CharacterController.transform.position = new Vector3(14);
        Fighter.CharacterController.transform.position = new Vector3(25);
        int before = Bus.Sent.Count;
        UiProbe.AllowSceneEffect = false;
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before, "obstructed decoy is rejected");
        Tick(15.1f);
        UiProbe.AllowSceneEffect = true;
        Runner.IsSprinting = false;
        Runner.HeldObject = new Component();
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before, "cannot cast while carrying");
        Runner.HeldObject = null;
        Tick(15.2f);
        Runner.TauntServerRpc();
        Runner.TauntServerRpc();
        CheckCast(before, EffectKind.Rat, Runner);
        Require(UiProbe.Decoys == 1 && UiProbe.LastActor == Runner.NetworkObjectId && Game.alerts.Count == 0,
            "one running decoy, no random alert");
        InputController.instance.sprintHeld = true;
        Runner.SprintAmountVar.Value = .3f;
        Runner.PhysicsTick();
        Require(Math.Abs(Runner.Velocity.x - .42f * .35f * .02f) < .00001, "extra acceleration");
        Require(Almost(Runner.SprintAmountVar.Value, .3f), "trickster pays no sprint cost during a boost");
        Draw();
        Require(Almost(UiProbe.Wait, 30) && Almost((float)(UiProbe.BoostUntil - Time.time), 2), "two second boost");
        Require(UiProbe.Hud == "match/Trickster/None/100" && Last(3).Wait == 0, "another trickster stays ready");
        Runner.NetworkObjectId += 1000;
        Draw();
        Require(UiProbe.Hud == null, "old actor does not inherit HUD");
        Runner.NetworkObjectId -= 1000;
        Tick(15.4f);
        InputController.instance.sprintHeld = false;
        Runner.IsSprinting = false;
        Runner.PhysicsTick();
        InputController.instance.sprintHeld = true;
        float old = Runner.Velocity.x;
        Tick(16.6f);
        Runner.PhysicsTick();
        Require(Runner.IsSprinting && Runner.Velocity.x > old, "sprint can resume inside the boost window");
        old = Runner.Velocity.x;
        Tick(17.25f);
        Runner.PhysicsTick();
        Require(Runner.Velocity.x == old, "boost ends at its original deadline");
        InputController.instance.sprintHeld = false;
    }

    private static void Struggle(RatController rat, float finish)
    {
        for (int tap = 1; tap <= 4; tap++)
        {
            Tick(finish - (4 - tap) * .2f);
            rat.TauntServerRpc();
            if (tap < 4)
                Require(rat.IsHeldByChef && Last(rat.OwnerClientId).Struggle == tap &&
                    Last(rat.OwnerClientId).Wait == 0, $"held after tap {tap}/4 with no cooldown");
        }
    }

    private static void CheckEscape()
    {
        Fighter.Grab(Chef);
        Fighter.pickup.CanDropVar.Value = false;
        Tick(17.3f);
        Fighter.TauntServerRpc();
        Require(Fighter.IsHeldByChef, "early press");
        Fighter.pickup.CanDropVar.Value = true;
        Fighter.CharacterController.transform.position = new Vector3(1.8f);
        Fighter.transform.position = new Vector3(6);
        Tick(17.4f);
        Fighter.TauntServerRpc();
        Require(Fighter.IsHeldByChef, "physics position at cage boundary");
        Fighter.CharacterController.transform.position = new Vector3(2f);
        Fighter.transform.position = new Vector3(0);
        Tick(17.6f);
        Fighter.TauntServerRpc();
        Tick(17.65f);
        Fighter.TauntServerRpc();
        Require(Last(1).Struggle == 1 && Fighter.IsHeldByChef, "too-fast tap ignored");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Tick(17.7f);
        Fighter.Grab(Chef);
        Fighter.pickup.CanDropVar.Value = false;
        Tick(18.05f);
        Fighter.pickup.CanDropVar.Value = true;
        Tick(18.25f);
        Fighter.TauntServerRpc();
        Require(Last(1).Struggle == 1, "same chef re-grab resets previous progress");
        Tick(19.5f);
        Require(Last(1).Struggle == 0 && Fighter.IsHeldByChef, "long pause resets progress");
        Struggle(Fighter, 20.5f);
        Require(!Fighter.IsHeldByChef && Chef.HeldRat == null, "fighter escaped");
        Require(Last(1).Wait == 60 && Last(4).EscapeLock == 10, "personal cooldown and target protection");
        Fighter.pickup.DropRatAndTeleportServerRpc(new(Fighter), new(Chef));
        Require(Fighter.pickup.boxes == 0, "stale delivery");
        Other.Grab(Chef);
        Require(!Other.IsHeldByChef, "chef lockout");
        Tick(21.75f);
        Other.Grab(Chef);
        Require(Other.IsHeldByChef, "chef released on time");
    }

    private static void CheckLateJoin()
    {
        Other.pickup.DropRatServerRpc(new(Other), new(Chef));
        Tick(39);
        Net.ConnectedClients.Add(90, new object());
        // NGO can dispatch the taunt before this frame's Update checks the roster.
        Other.TauntServerRpc();
        Require(UiProbe.Decoys == 1 && Last(4).Phase == Phase.Off, "late join blocks same-frame taunt");
        Tick(40);
        Other.TauntServerRpc();
        Require(UiProbe.Decoys == 1 && Bus.Sent.All(p => p.Id != 90), "late participant stops skills");
        Draw();
        Require(UiProbe.Hud == "off" && Last(4).Phase == Phase.Off, "participant change notice");
        Net.Disconnect(90);
        Game.CurrentGameState.Value = GameState.InLobby;
        Tick(42);
        Request(1, 3);
        Request(2, 1);
        Request(4, 2);
        Game.StartRound();
        Tick(44);
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == 1, "missing player stops roles");
        EnterLobby(45f);
        Game.StartRound();
        Tick(50);
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == 2, "new round clears cooldowns");
    }

    private static void CheckBalancedRound()
    {
        // Make the host a chef. Three rats all choose Fighter; the host opts into balanced assignment.
        Game.RatControllers.Remove(Runner);
        Game.ChefControllers.Add(new ChefController { OwnerClientId = 0, NetworkObjectId = 500 });
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(60);
        Draw("随机均分职业");
        for (ulong id = 1; id <= 4; id++)
            Request(id, (byte)Job.Fighter);
        Require(Last(4).Mode == Assignment.Balanced, "lobby sends balanced mode");
        InputController.instance.f6 = true;
        Tick(60.1f);
        Draw();
        Require(UiProbe.Hud == "lobby/Balanced/Trickster/5/5/True", "F6 cannot override balanced mode");
        foreach (ChefStyle style in Enum.GetValues(typeof(ChefStyle)))
        {
            Require(UiProbe.Style == (int)style && UiProbe.Choice == (int)Job.Trickster,
                "F7 cycles only chef preference during balanced assignment");
            InputController.instance.f7 = true;
            Tick(Time.time + .01f);
            Draw();
        }
        Require(UiProbe.Style == (int)ChefStyle.Listen, "F7 returns to the original style");
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(61);
        Draw();
        var roles = new[] { Last(1).Job, Last(2).Job, Last(3).Job };
        Require(roles.Distinct().Count() == 3 && roles.All(Roster.Selectable), "three rats evenly assigned");
        Require(UiProbe.Hud == "match/Chef/None/500" && Last(4).Job == Job.Chef, "chefs stay chefs");
    }

    private static void CheckLocalListen()
    {
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        var near = Game.RatControllers[0];
        var hidden = Game.RatControllers[1];
        var captive = Game.RatControllers[2];
        host.CharacterController.transform.position = new Vector3(3);
        InputController.instance.sprint = true;
        Tick(61.1f);
        Require(UiProbe.Denials == 1 && Last(4).Wait == 0, "local Shift denied by cage");

        host.CharacterController.transform.position = Chef.CharacterController.transform.position = new Vector3(30);
        near.CharacterController.transform.position = new Vector3(36);
        near.SyncedVelocity.Value = new Vector3(0, 9);
        hidden.CharacterController.transform.position = captive.CharacterController.transform.position = new Vector3(31);
        hidden.EnteredObject = new Component();
        captive.caged = true;
        InputController.instance.sprint = true;
        Tick(61.2f);
        Require(Almost(Last(4).Wait, 30) && Last(4).Sequence == 1 && Last(4).Cue == Cue.Windup, "Shift starts shared listen");
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.None && Last(3).Cue == Cue.None, "edge included, hidden and caged excluded");
        Tick(62.3f);
        Require(Last(4).Cue == Cue.Miss && Last(1).Cue == Cue.Quiet && NoMark(Last(4)), "stationary or vertical movement can foil listen");
        Tick(91);
        Request(4, 0);
        Require(Last(4).Wait > 0, "second chef cannot bypass team cooldown");
        Tick(91.25f);
        Request(4, 0);
        Require(Almost(Last(4).Wait, 30) && Last(4).Sequence == 2, "remote chef can cast after cooldown");
        near.NetworkObjectId += 1000;
        near.SyncedVelocity.Value = new Vector3(2);
        Tick(92.3f);
        Require(Last(4).Cue == Cue.Miss && Last(1).Cue == Cue.None, "new rat object did not receive the warning");

        Tick(122);
        hidden.EnteredObject = null;
        hidden.CharacterController.transform.position = new Vector3(33);
        hidden.SyncedVelocity.Value = new Vector3(2);
        InputController.instance.sprint = true;
        Tick(122.1f);
        Tick(123.2f);
        Require(Last(4).Cue == Cue.Heard && Last(4).Sequence == 3 && Last(4).Wait > 0 &&
            Last(4).X == 33 && Last(1).Cue == Cue.Quiet && Last(2).Cue == Cue.Detected,
            "third cast resolves only the nearest of two moving rats");
        Tick(155);
        Request(4, 0);
        Require(Last(4).Sequence == 4 && Last(4).Cue == Cue.Windup, "fourth listen is available");
    }

    private static void CheckChefStyle()
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(380);
        InputController.instance.f7 = true;
        Tick(380.1f);
        foreach (ulong id in Net.ConnectedClientsIds.Where(i => i != Net.LocalClientId))
            Request(id, (byte)Job.Scout);
        Request(4, (byte)((int)Job.Scout | ((int)ChefStyle.Hunt << 4)));
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Tick(381);
        Draw();
        Require(UiProbe.Style == (int)ChefStyle.Scarecrow && Last(4).Style == ChefStyle.Hunt,
            "each chef starts with their own locked preference");
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        host.CharacterController.transform.position = new Vector3(12);
        int before = Bus.Sent.Count;
        InputController.instance.sprint = true;
        Tick(382);
        CheckCast(before, EffectKind.Scarecrow, host);
        Require(UiProbe.Doubles == 1 && Last(4).Wait == 30 && Last(4).Cue == Cue.None,
            "scarecrow starts one shared cooldown without a sound pulse");
        Request(4, 0);
        Tick(383);
        Require(Last(4).Wait == 29 && Last(4).Cue == Cue.None && UiProbe.Hunts == 0,
            "another chef cannot double cast");
        Request(1, 64);
        Require(UiProbe.Moves == 0 && UiProbe.Baits == 0, "a rat cannot issue a chef item command");
        host.CharacterController.transform.position = new Vector3(1);
        host.NetworkObjectId++;
        InputController.instance.g = true;
        Tick(383.5f);
        Require(UiProbe.Moves == 0, "replacement chef cannot use G with the previous actor's frame");
        InputController.instance.g = true;
        Tick(384);
        Require(UiProbe.Moves == 1 && Last(4).Wait == 28, "G routes to cage movement independently of Shift");
        Chef.Cheese = true;
        Request(4, 64);
        Require(UiProbe.Baits == 1 && UiProbe.Moves == 1, "held cheese routes G to bait instead of cage movement");
        Chef.Cheese = false;
        Tick(412);
        Request(4, 0);
        Require(UiProbe.Hunts == 1 && UiProbe.Doubles == 1 && Last(4).Cue == Cue.None,
            "remote hunter invokes its own ability after shared cooldown");
        // Exercise the custom request independently of the vanilla taunt path.
        Chef.Cheese = true;
        Net.ConnectedClients.Add(90, new object());
        Request(4, 64);
        Require(UiProbe.Baits == 1 && Last(4).Phase == Phase.Off, "late join blocks same-frame remote G");
    }
}
