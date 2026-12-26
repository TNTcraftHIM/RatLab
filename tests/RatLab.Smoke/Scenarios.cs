using System;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Steamworks.Data;
using Unity.Netcode;
using UnityEngine;

// Each combination runs in a new process. Real HarmonyX patches simulated methods and no game is launched.
internal static class Scenarios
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
                CheckCounter();
                CheckTrick();
                CheckEscape();
                CheckLateJoin();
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
        if ((mask & 1) != 0)
            _multiplayer = Load("Multiplayer");
        if ((mask & 2) != 0)
            _qol = Load("QoL");
        if ((mask & 4) != 0)
            _advanced = Load("Advanced");

        int expected = 5 + (_multiplayer != null ? 2 : 0) + (_qol != null ? 3 : 0) + (_advanced != null ? 3 : 0);
        Require(Harmony.GetAllPatchedMethods().Count(m => m.DeclaringType.Assembly == typeof(GameManager).Assembly) == expected, "patch count");
        for (ulong id = 0; id < 5; id++)
            Net.ConnectedClients[id] = new object();
        for (ulong id = 0; id < 4; id++)
            Game.RatControllers.Add(new RatController(id));
        Game.ChefControllers.Add(new ChefController { OwnerClientId = 4, NetworkObjectId = 200 });
        Draw();
        if (mask == 0)
            Require(GUI.labels.Count == 0, "API only shows nothing");
    }

    private static void Tick(float seconds)
    {
        Time.time = seconds;
        Time.frameCount++;
        Invoke(_advanced, "Update");
    }

    private static void Draw(string click = null)
    {
        GUI.labels.Clear();
        GUI.click = click;
        Invoke(_api, "OnGUI");
        Invoke(_advanced, "OnGUI");
    }

    private static void Confirm(ulong id, byte role) =>
        Bus.Inject(id, BitConverter.GetBytes(uint.Parse(Lobby.Data)).Concat(new[] { role }).ToArray());

    private static byte[] Last(ulong id) => Bus.Sent.Last(m => m.Id == id).Bytes;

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
            Draw("进阶对抗OFF");
        }
        if (_qol != null)
        {
            Draw("逆风开笼OFF");
            Draw("数独开笼OFF");
        }
    }

    private static void EnterLobby()
    {
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(0);
        if (_advanced == null)
            return;
        Confirm(1, 3);
        Confirm(2, 1);
        Confirm(3, 2);
        Confirm(4, 3);
        Draw();
        Require(GUI.labels.Any(s => s.Contains("5/5")), "ready 5/5");
        if (!GUI.labels.Any(s => s.Contains("诈骗师")))
        {
            InputController.instance.f6 = true;
            Tick(.05f);
        }
        Draw();
        Require(GUI.labels.Any(s => s.Contains("诈骗师")), "select local role");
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
        }
        if (_advanced != null)
        {
            Scout.TauntServerRpc();
            Require(Last(2).Length == 60 && BitConverter.ToInt32(Last(2), 52) == 1
                && BitConverter.ToInt32(Last(4), 52) < 0, "scout info only to rats");
        }
        Runner.caged = Other.caged = false;
    }

    private static void CheckVanilla()
    {
        var pc = new Computer();
        Chef.MovementStateVar.Value = ChefMovementState.Crouching;
        Tick(2);
        pc.Update();
        Tick(7);
        pc.Update();
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Require(pc.errors == 0 && Runner.Velocity.x == 0 && Bus.Handler == null && Bus.Sent.Count == 0, "no advanced actions or protocol");
    }

    private static void CheckCounter()
    {
        var pc = new Computer();
        Chef.MovementStateVar.Value = ChefMovementState.Crouching;
        Chef.CharacterController.transform.position = new Vector3(5);
        Chef.transform.position = new Vector3(0);
        pc.Update();
        Tick(5);
        pc.Update();
        Require(pc.errors == 0, "chef physical position, not root");
        Chef.CharacterController.transform.position = new Vector3(1f);
        Chef.transform.position = new Vector3(9);
        Tick(6);
        pc.Update();
        Tick(8);
        pc.InputTextServerRpc("3");
        pc.CurrentInputVar.Value = "";
        pc.Update();
        Tick(10);
        pc.Update();
        Require(pc.errors == 0, "input interruption in the same frame");
        Tick(10.5f);
        pc.Update();
        Tick(15);
        pc.Update();
        Require(pc.errors == 1 && pc.CurrentPuzzleIndexVar.Value == 1, "rollback once");
    }

    private static void CheckTrick()
    {
        Runner.CharacterController.transform.position = new Vector3(14);
        Fighter.CharacterController.transform.position = new Vector3(25);
        UnityEngine.Object.points.AddRange(new[] { new CageSpawn(15), new CageSpawn(25), new CageSpawn(35) });
        Runner.TauntServerRpc();
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Require(Game.alerts.SequenceEqual(new[] { 35f }), "decoy avoids real players");
        Require(Math.Abs(Runner.Velocity.x - .42f * .35f * .02f) < .00001, "extra acceleration");
        Draw();
        Require(GUI.labels.Any(l => l.Contains("诈骗师") && l.Contains("1 次")), "HUD charges");
        Tick(15.4f);
        Runner.IsSprinting = false;
        Runner.PhysicsTick();
        Runner.IsSprinting = true;
        float old = Runner.Velocity.x;
        Tick(15.7f);
        Runner.PhysicsTick();
        Require(Runner.Velocity.x == old, "cancelled sprint stays cancelled after refresh");
    }

    private static void CheckEscape()
    {
        Fighter.Grab(Chef);
        Fighter.pickup.CanDropVar.Value = false;
        Tick(16);
        Fighter.TauntServerRpc();
        Require(Fighter.IsHeldByChef, "early press");
        Fighter.pickup.CanDropVar.Value = true;
        Fighter.CharacterController.transform.position = new Vector3(1.8f);
        Fighter.transform.position = new Vector3(6);
        Tick(17);
        Fighter.TauntServerRpc();
        Require(Fighter.IsHeldByChef, "physics position at cage boundary");
        Fighter.CharacterController.transform.position = new Vector3(2f);
        Fighter.transform.position = new Vector3(0);
        Tick(18);
        Fighter.TauntServerRpc();
        Require(!Fighter.IsHeldByChef && Chef.HeldRat == null, "fighter escaped");
        Fighter.pickup.DropRatAndTeleportServerRpc(new(Fighter), new(Chef));
        Require(Fighter.pickup.boxes == 0, "stale delivery");
        Other.Grab(Chef);
        Require(!Other.IsHeldByChef, "chef lockout");
        Tick(19.25f);
        Other.Grab(Chef);
        Require(Other.IsHeldByChef, "chef released on time");
    }

    private static void CheckLateJoin()
    {
        Net.ConnectedClients.Add(90, new object());
        Tick(40);
        Other.TauntServerRpc();
        Require(Game.alerts.Count == 1 && Bus.Sent.All(p => p.Id != 90), "late participant stops skills");
        Draw();
        Require(GUI.labels.Any(l => l.Contains("未启用")), "participant change notice");
        Net.Disconnect(90);
        Game.CurrentGameState.Value = GameState.InLobby;
        Tick(42);
        Confirm(1, 3);
        Confirm(2, 1);
        Confirm(4, 2);
        Game.StartRound();
        Tick(44);
        Runner.TauntServerRpc();
        Require(Game.alerts.Count == 1, "missing player stops roles");
        EnterLobby();
        Game.StartRound();
        Tick(50);
        Runner.TauntServerRpc();
        Require(Game.alerts.Count == 2, "new round restores charges");
    }
}
