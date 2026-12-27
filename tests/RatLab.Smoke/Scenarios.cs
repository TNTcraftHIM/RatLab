using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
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
    private static BaseUnityPlugin _api, _config, _qol, _advanced;
    private static int _checks;
    private static uint _epoch;
    private const int FrameBytes = 188;

    private static RatController Runner => Game.RatControllers[0];
    private static RatController Fighter => Game.RatControllers[1];
    private static RatController Scout => Game.RatControllers[2];
    private static RatController Other => Game.RatControllers[3];
    private static ChefController Chef => Game.ChefControllers[0];
    private static readonly Job[] OpeningDrill = { Job.Trickster, Job.Fighter, Job.Scout, Job.Shaman };

    public static int Main(string[] args)
    {
        int mask = int.Parse(args[0]);
        try
        {
            LoadCombination(mask);
            if (_qol != null && _config != null)
                CheckChefRotation();
            CheckOptions();
            EnterLobby();
            if (_qol != null && _config != null)
                CheckCapacity();
            SteamNetworkManager.instance.CurrentLobby = null;
            StartRound(1, OpeningDrill, ChefStyle.Listen);
            CheckCage();
            CheckReservedSign();
            if (_advanced != null)
            {
                CheckTargetedSwap();
                CheckRemoteListen();
                CheckTrick();
                CheckEscape();
                CheckLateJoin();
                CheckFighterSprint();
                CheckScout();
                CheckFlight();
                CheckLocalSpirit();
                CheckSceneEffects();
                CheckTeamDraw();
                CheckLocalListen();
                CheckStealth();
                CheckEscapeSprint();
                CheckSpiritRecharge();
                CheckFullDeck();
                CheckPersonalTimers();
                CheckChefStyle();
                Net.Disconnect(90);
                if (_config != null)
                    CheckFilteredRoles();
                CheckRoomLimits();
                CheckSkillSettings();
                CheckScarecrowReturn();
                CheckRotatingJobs();
                CheckDirectRestart();
                CheckProjectedWildcard();
                CheckKitchenSkills();
                CheckQuickCarry();
            }
            else
                CheckVanilla();
            if (_qol != null)
                CheckRescueScope();
            if (_config != null)
            {
                Invoke(_config, "OnDestroy");
                Game.CurrentGameState.Value = GameState.InLobby;
                GameCanvas.instance.SetScreen<GameScreen>();
                PressF8();
                Require(!UiProbe.Visible && !UiProbe.LobbyNote && UiProbe.LobbyNoteClears == 1 && !RatLab.API.Panel.OpenSettings(),
                    "removing Config also unregisters its entry points");
            }
            Console.WriteLine($"PASS mask {mask} (Config=1, QoL=2, Advanced=4), {_checks} checks");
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
        var manifest = entry.CustomAttributes.Single(a => a.AttributeType == typeof(BepInPlugin));
        Require((string)manifest.ConstructorArguments[2].Value == RatLab.API.Panel.Version, $"{name} matches the API plugin version");
        var plugin = (BaseUnityPlugin)Activator.CreateInstance(entry);
        Invoke(plugin, "Awake");
        return plugin;
    }

    private static void LoadCombination(int mask)
    {
        NetworkManager.Singleton = Net;
        _api = Load("API");
        // Exercise settings registration both before and after gameplay plugins load.
        if ((mask & 1) != 0 && mask != 7)
            _config = Load("Config");
        if ((mask & 2) != 0)
            _qol = Load("QoL");
        if ((mask & 4) != 0)
            _advanced = Load("Advanced");
        if (mask == 7)
            _config = Load("Config");

        int expected = 5 + (_qol != null ? 8 : 0) + (_advanced != null ? 7 : 0);
        int registrations = Harmony.GetAllPatchedMethods()
            .Where(m => m.DeclaringType.Assembly == typeof(GameManager).Assembly)
            .Select(Harmony.GetPatchInfo)
            .Sum(p => p.Prefixes.Count + p.Postfixes.Count + p.Transpilers.Count);
        Require(registrations == expected, "patch count");
        if (_advanced != null)
        {
            Require(sizeof(uint) + Marshal.SizeOf<Frame>() == FrameBytes && Marshal.OffsetOf<Frame>(nameof(Frame.Ovens)).ToInt32() == 136 &&
                Marshal.OffsetOf<Frame>(nameof(Frame.RotationAt)).ToInt32() == 140 &&
                Marshal.SizeOf<Tuning>() == 35 && Marshal.OffsetOf<Frame>(nameof(Frame.Tuning)).ToInt32() == 148 &&
                Marshal.OffsetOf<Tuning>(nameof(Tuning.BowlCd)).ToInt32() == 33 &&
                Marshal.OffsetOf<Tuning>(nameof(Tuning.SpringCd)).ToInt32() == 34 &&
                Marshal.OffsetOf<Frame>(nameof(Frame.CarryBoost)).ToInt32() == 183,
                "v12 appends two cooldowns after the original 33 skill settings");
            Require((int)Job.Bowl == 10 && (int)Job.Spring == 11 && (int)Job.Wildcard == 12 &&
                (int)ChefStyle.Listen == 0 && (int)ChefStyle.Scarecrow == 1 && (int)ChefStyle.Hunt == 2 &&
                (int)ChefStyle.Dash == 3 && (int)ChefStyle.Ticket == 4 && (int)ChefStyle.None == 5 &&
                (int)Phase.Off == 0 && (int)Phase.Match == 1 &&
                Marshal.SizeOf<Cast>() == 36 && (int)EffectKind.Echo == 8 && (int)EffectKind.RecallStart == 9 &&
                (int)EffectKind.RecallLand == 10 && (int)EffectKind.RecallBlocked == 11 &&
                (int)EffectKind.Dash == 12 && (int)EffectKind.Ticket == 13 && (int)EffectKind.Torn == 14 &&
                (int)EffectKind.Springboard == 15, "v12 role and effect codes keep the cast layout");
        }
        SeatPlayers(4, 4);
        CheckPanelAccess(_config != null && (_qol != null || _advanced != null));
    }

    private static void SeatPlayers(ulong ratCount, ulong chefId)
    {
        foreach (ulong id in Net.ConnectedClientsIds.Where(id => id > ratCount).ToArray())
            Net.Disconnect(id);
        Game.Ghosts.Clear();
        Game.RatControllers.Clear();
        Game.ChefControllers.Clear();
        for (ulong id = 0; id <= ratCount; id++)
        {
            if (!Net.ConnectedClients.ContainsKey(id))
                Net.ConnectedClients.Add(id, new object());
            if (id != chefId)
                Game.RatControllers.Add(new RatController(id));
        }
        Game.ChefControllers.Add(new ChefController
        {
            OwnerClientId = chefId,
            NetworkObjectId = chefId == 0 ? 500UL : 200UL,
            IsOwner = chefId == Net.LocalClientId,
            ControllingClientIdVar = new(chefId)
        });
    }

    private static void PressF8()
    {
        InputController.instance.f8 = true;
        Draw();
        InputController.instance.f8 = false;
    }

    private static void CheckPanelAccess(bool hasOptions)
    {
        var canvas = GameCanvas.instance;
        PressF8();
        Require(canvas.CurrentScreen is StartScreen && UiProbe.Visible == hasOptions && !UiProbe.Expanded,
            "title screen offers folded rules when settings are available");
        Require(Draw("panel") == hasOptions && UiProbe.Expanded == hasOptions, "title controls follow installed options");

        var steam = SteamNetworkManager.instance;
        steam.StartHost(10);
        Require(steam.accepted == (_qol != null ? 16 : 10), "initial max");
        Game.CurrentGameState.Value = GameState.InLobby;
        canvas.SetScreen<GameScreen>();
        Net.IsHost = false;
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.LobbyNote && !RatLab.API.Panel.OpenSettings(),
            "neither F8 nor the room shortcut opens guest settings");
        canvas.SetScreen<LobbySettingsScreen>();
        Draw();
        Require(!UiProbe.Visible, "a guest on the settings screen cannot edit rules");
        Net.IsHost = true;
        Draw();
        Require(UiProbe.Visible == hasOptions && !UiProbe.Expanded && UiProbe.Toggles.Count == 0,
            "ordinary lobby settings open folded only when there are options");
        canvas.SetScreen<GameScreen>();
        Draw();
        Require(!UiProbe.Visible && UiProbe.LobbyNote == hasOptions, "only eligible hosts get the lobby shortcut");
        canvas.TransitionScreen.InTransition = true;
        PressF8();
        Require(canvas.CurrentScreen is GameScreen, "F8 respects an active screen transition");
        canvas.TransitionScreen.InTransition = false;
        PressF8();
        if (!hasOptions)
        {
            Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !RatLab.API.Panel.OpenSettings(),
                "no shortcut without a settings menu");
            return;
        }
        Require(canvas.CurrentScreen is LobbySettingsScreen && UiProbe.Visible && UiProbe.Expanded && !UiProbe.LobbyNote,
            "F8 opens expanded host rules");
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.Expanded, "F8 closes host rules");
        Require(Draw("lobby note") && canvas.CurrentScreen is LobbySettingsScreen && !UiProbe.Visible,
            "the room shortcut opens host settings during the draw callback");
        Draw();
        Require(UiProbe.Visible && UiProbe.Expanded, "the shortcut still expands rules on the next frame");
    }

    private static void Tick(float seconds)
    {
        Time.time = seconds;
        Time.frameCount++;
        Invoke(_advanced, "Update");
    }

    private static bool Draw(string click = null)
    {
        UiProbe.LocalFrame = null;
        UiProbe.Click = click;
        Invoke(_api, "LateUpdate");
        Invoke(_advanced, "LateUpdate");
        bool pressed = click != null && UiProbe.Click == null;
        UiProbe.Click = null;
        return pressed;
    }

    private static void Request(ulong id, byte command) =>
        Bus.Inject(id, BitConverter.GetBytes(_epoch).Concat(new[] { command }).ToArray());

    private static byte[] DecoyRequest(float yaw) =>
        BitConverter.GetBytes(_epoch).Concat(BitConverter.GetBytes(yaw)).ToArray();

    private static T Decode<T>(byte[] bytes) where T : unmanaged, INetworkSerializeByMemcpy
    {
        if (bytes.Length != sizeof(uint) + Marshal.SizeOf<T>())
            throw new InvalidOperationException($"Incomplete {typeof(T).Name} packet.");
        var reader = new FastBufferReader(bytes);
        reader.ReadValueSafe(out uint epoch);
        if (epoch != _epoch)
            throw new InvalidOperationException("Stale state packet.");
        reader.ReadValueSafe(out T frame);
        return frame;
    }

    private static Frame Last(ulong id)
    {
        if (id != Net.LocalClientId)
            return Decode<Frame>(Bus.Sent.Last(m => m.Id == id).Bytes);
        Draw();
        return Decode<Frame>(UiProbe.LocalFrame ?? throw new InvalidOperationException("No local match frame."));
    }
    private static Frame Last(PlayerController actor) => Last(actor.OwnerClientId);

    private static byte[] CheckWindow(int start, EffectKind kind, ulong actor, double until)
    {
        var casts = Effects(start, kind).Where(m => m.Cast.Actor == actor).ToArray();
        Require(casts.Select(m => m.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(id => id)) && casts.All(m => m.Cast.Start == until),
            $"every client receives exactly one {kind} deadline for object {actor}");
        return casts.Single(message => message.Id == 4).Bytes;
    }

    private static void CheckClientWindow(byte[] begin, byte[] end, Func<bool> active)
    {
        Net.IsHost = false;
        Net.LocalClientId = 4;
        Bus.Inject(1, begin);
        Require(!active(), "a peer cannot turn on a remote effect");
        Bus.Inject(NetworkManager.ServerClientId, begin);
        Require(active(), "the server's effect reaches the client");
        Bus.Inject(NetworkManager.ServerClientId, end);
        Require(!active(), "the server can clear an effect before its deadline");
        Net.LocalClientId = 0;
        Net.IsHost = true;
    }

    private static void CheckCast(int start, EffectKind kind, PlayerController actor, float yaw = 0)
    {
        var casts = Bus.Sent.Skip(start).Where(m => m.Bytes.Length == sizeof(uint) + Marshal.SizeOf<Cast>()).ToArray();
        Require(casts.Select(m => m.Id).OrderBy(x => x).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(x => x)), "one cast per remote, none looped to host");
        Require(casts.All(m =>
        {
            var cast = Decode<Cast>(m.Bytes);
            float offset = kind == EffectKind.Rat ? .16f : 0;
            var point = actor.CharacterController.transform.position;
            return cast.Kind == kind && cast.Actor == actor.NetworkObjectId && cast.Start == Time.time &&
                cast.Yaw == yaw && Almost(cast.X, point.x + offset * (float)Math.Cos(yaw * Math.PI / 180)) &&
                Almost(cast.Z, point.z - offset * (float)Math.Sin(yaw * Math.PI / 180));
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

        Draw("厨师轮班");
        Game.ChefControllers = originalChefs;
        Game.RatControllers = originalRats;
        Game.CurrentGameState.Value = GameState.InLobby;
    }

    private static void CheckOptions()
    {
        Require(Game.SelectChefs().Count == 1, "one default chef");
        if (_config == null)
        {
            // Without a menu the gameplay plugins still honor their own BepInEx settings.
            Tick(0);
            Require(Bus.Sent.Count == 0 && !Draw("进阶对抗"), "the lobby sends no traffic without the menu");
            if (_qol != null)
            {
                ((ConfigEntry<bool>)_qol.Config.Items[("Cage", "Rescue")]).Value = true;
                ((ConfigEntry<bool>)_qol.Config.Items[("Cage", "Sudoku")]).Value = true;
            }
            if (_advanced != null)
            {
                ((ConfigEntry<bool>)_advanced.Config.Items[("Match", "Enabled")]).Value = true;
                ((ConfigEntry<bool>)_advanced.Config.Items[("Match", "MoveEmptyCage")]).Value = true;
            }
            return;
        }
        if (_qol != null)
        {
            Require(!Draw("厨师数+") && !UiProbe.Steps.ContainsKey("厨师数") && !_qol.Config.Items.ContainsKey(("Room", "Chefs")) &&
                Game.SelectChefs().Single() == 4, "QoL retains the original single chef with no extra seats");
            Game.GameModeVar.Value = GameMode.Coop;
            Require(Game.SelectChefs().Count == 1, "co-op unchanged");
            Game.GameModeVar.Value = GameMode.Versus;
        }
        if (_advanced != null)
        {
            Require(!Draw("老鼠职业") && !UiProbe.Toggles["进阶对抗"],
                "advanced defaults off and hides its pages");
            Require(Draw("进阶对抗") && !Draw("厨师可搬空笼"), "secondary settings stay off the home page");
            OpenPage("地图与任务");
            Require(UiProbe.Toggles["随机任务点"] && UiProbe.Toggles["随机复活法阵"] && !UiProbe.Toggles["额外任务"],
                "only the original map shuffles default on");
            Draw("panel");
            Draw("panel");
            Require(UiProbe.Toggles["进阶对抗"] && !UiProbe.Toggles.ContainsKey("额外任务"), "folding exits a page");
            OpenPage("厨师流派");
            Require(UiProbe.Toggles.Count == 8 && UiProbe.Toggles["大房抱鼠加速"] && !UiProbe.Toggles["厨师可搬空笼"] && UiProbe.Toggles["屏息"] &&
                UiProbe.Toggles["敲锅听声"] && UiProbe.Toggles["稻草人"] && UiProbe.Toggles["追猎"] &&
                UiProbe.Toggles["飞扑"] && UiProbe.Toggles["小票封条"], "all five chef styles default on");
            Require(Draw("厨师可搬空笼"), "host can enable cage movement");
            BackToRules();
            OpenPage("老鼠职业");
            Require(UiProbe.Toggles["溜碗鼠"] && UiProbe.Toggles["跳板鼠"] && UiProbe.Steps["技能鼠上限"] == 3,
                "both new jobs are enabled without increasing the default cap");
            Game.GameModeVar.Value = GameMode.Coop;
            Require(!Draw("萨满") && !UiProbe.Toggles.ContainsKey("进阶对抗"), "co-op cannot edit a stale versus page");
            Game.GameModeVar.Value = GameMode.Versus;
            Draw();
            if (!UiProbe.Expanded)
                Draw("panel");
            Require(UiProbe.Toggles["进阶对抗"], "returning to versus redraws the room rules");
        }
        if (_qol != null)
        {
            Draw("逆风开笼");
            Draw("数独开笼");
        }
    }

    private static void OpenPage(string title)
    {
        Require(Draw(title) && !UiProbe.Notes.Contains(title), $"open {title} from room rules");
        Draw();
        Require(UiProbe.Notes.Contains(title) && !UiProbe.Toggles.ContainsKey("进阶对抗") &&
            !UiProbe.Toggles.ContainsKey("厨师轮班"), $"only {title} draws on the next frame");
    }

    private static void BackToRules()
    {
        Require(Draw("返回房间规则"), "leave the current page");
        Draw();
    }

    private static void EnterLobby(float seconds = 0)
    {
        int sent = Bus.Sent.Count;
        Game.CurrentGameState.Value = GameState.InLobby;
        GameCanvas.instance.CurrentScreen = new LobbySettingsScreen();
        Tick(seconds);
        if (_advanced == null)
            return;
        Draw();
        if (_config != null && !UiProbe.Expanded)
            Draw("panel");
        Require(Bus.Sent.Count == sent && UiProbe.Hud == null && UiProbe.Notes.All(note => !note.Contains("确认")),
            "the lobby has no handshake, attendance HUD or confirmation prompt");
    }

    private static void AssignDrill(Job[] rats, params ChefStyle[] chefs) =>
        UiProbe.AssignDrill(Array.ConvertAll(rats, job => (int)job), Array.ConvertAll(chefs, style => (int)style));

    private static void StartRound(float time, Job[] drill = null, params ChefStyle[] chefs)
    {
        int sent = Bus.Sent.Count;
        Game.StartRound();
        GameCanvas.instance.CurrentScreen = new GameScreen();
        if (_advanced != null && drill != null)
            AssignDrill(drill, chefs);
        Tick(time);
        if (_advanced == null)
            return;
        var packets = Bus.Sent.Skip(sent).Where(m => m.Bytes.Length == FrameBytes).ToArray();
        Require(packets.Length > 0 && packets.All(packet => packet.Channel == "ratlab.advanced.v12"),
            "the host starts v12 without lobby replies or Steam metadata");
        _epoch = BitConverter.ToUInt32(packets[0].Bytes, 0);
        Require(_epoch != 0 && packets.All(packet => Decode<Frame>(packet.Bytes).Phase == Phase.Match),
            "every opening snapshot carries the host's nonzero match epoch");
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
        var canvas = GameCanvas.instance;
        RatLab.API.Panel.Notify("one notice");
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.LobbyNote && !RatLab.API.Panel.OpenSettings(),
            "no rules during a match");
        var toast = UiProbe.Toast;
        Require(toast?.MessageText.text == "one notice" && !toast.MessageText.richText && !toast.PlaySoundOnDestroy && toast.Timer == 6,
            "API notifications work with or without Config");
        canvas.SetScreen<PauseScreen>();
        PressF8();
        Require(canvas.CurrentScreen is PauseScreen && !UiProbe.Visible && UiProbe.Toast == toast,
            "pause neither changes rules nor replays a notice");
        canvas.SetScreen<GameScreen>();
        var door = Game.RatCage.CageDoorInteractable;
        Runner.caged = Other.caged = true;
        Require(door.CanBeInteractedBy(Fighter) && !door.CanBeInteractedBy(Runner) && door.GetText(Fighter) == "Open cage",
            "an uncaged rat retains the original rescue prompt");
        door.StartInteract(Fighter);
        Require(door.GetStatusBarText() == "Opening cage", "rat rescue keeps the ordinary progress label");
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
        door.StopInteract(Fighter);
        door.StartInteract(Fighter);
        int opens = door.opens;
        door.Advance(door.InteractionTime);
        Require(door.IsOpenVar.Value && door.opens == opens + 1 && !door.IsTimingVar.Value && UiProbe.Moves == 0,
            "rat rescue completes through the original door handler");
        door.IsOpenVar.Value = false;
        Runner.caged = Other.caged = false;
        if (_advanced != null)
        {
            Scout.TauntServerRpc();
            Scout.TauntClientRpc();
            Require(Scout.TauntCalls == 2 && Last(2).BoostUntil == 5, "a second client RPC stage cannot toggle the scan off");
            Require(Last(2).BoostUntil > Time.time && Last(1).BoostUntil == 0 && Last(4).BoostUntil == 0,
                "no trapped rats required and no scan grant to other players");
            Require(Last(1).Job == Job.Fighter && Last(2).Job == Job.Scout && Last(3).Job == Job.Shaman
                && Last(4).Job == Job.Chef, "each actor receives its own role");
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

    private static void CheckReservedSign()
    {
        var first = new PlayerController { OwnerClientId = 1 };
        var second = new PlayerController { OwnerClientId = 2 };
        var ring = new StealInteractable { GameGoal = GameGoal.StealRing };
        ring.PickupServerRpc(new(first), 1);
        ring.PickupServerRpc(new(second), 2);
        ring.HardSetPosition();
        ring.DropServerRpc(new(first));
        Require(ring.Pickups == 2 && ring.Alignments == 1 && ring.Drops == 1, "other stolen objects retain vanilla behavior");
        second.HeldObject = null;
        var sign = new StealInteractable { GameGoal = GameGoal.StealReservedSign };
        sign.PickupServerRpc(new(first), 1);
        sign.PickupServerRpc(new(second), 2);
        if (_qol == null)
        {
            Require(sign.Pickups == 2 && sign.HeldBy == second, "without QoL the original pickup still runs");
            return;
        }
        Require(sign.Pickups == 1 && sign.HeldBy == first && first.HeldObject == sign && !second.HeldObject &&
            sign.OwnerClientId == 1, "only one player wins a simultaneous reserved sign pickup");
        sign.DropServerRpc(new(second));
        first.AlignDuringTeleport();
        Require(sign.Drops == 0 && first.ControllerEnabled && sign.Alignments == 1, "a foreign drop cannot break teleport alignment");
        sign.DropServerRpc(new(first));
        sign.PickupServerRpc(new(second), 1);
        Require(!sign.HeldBy && !second.HeldObject, "a mismatched owner cannot claim the sign");
        sign.PickupServerRpc(new(second), 2);
        sign.DropServerRpc(new(first));
        Require(sign.Drops == 1 && sign.HeldBy == second && second.HeldObject == sign && sign.OwnerClientId == 2,
            "a stale drop cannot clear a newly acquired sign");
        second.HeldObject = ring;
        sign.DropServerRpc(new(second));
        sign.HardSetPosition();
        Require(second.HeldObject == ring && sign.Drops == 1 && sign.Alignments == 1,
            "a one-sided link cannot drop a different object or align the sign");
        sign.HeldByVar.Value = default;
        sign.PickupServerRpc(new(second), 2);
        Require(second.HeldObject == ring && !sign.HeldBy, "occupied hands cannot acquire the sign");
        first.HeldObject = sign;
        first.AlignDuringTeleport();
        Net.IsHost = false;
        second.HeldObject = sign;
        second.AlignDuringTeleport();
        sign.PickupServerRpc(new(first), 1);
        sign.DropServerRpc(new(first));
        Net.IsHost = true;
        Require(first.ControllerEnabled && second.ControllerEnabled && sign.Alignments == 1 && sign.Sends == 2,
            "both endpoints finish a teleport without a synced holder and client RPCs still reach the transport");
    }

    private static void CheckQuickCarry()
    {
        var enabled = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", "QuickCarry")];
        enabled.Value = true;
        SeatPlayers(12, 4);
        EnterLobby(910);
        StartRound(911);
        Require(Last(Chef).CarryBoost == 35 && Last(Fighter).CarryBoost == 0, "only the chef receives the carry bonus");
        enabled.Value = false;
        Net.Disconnect(12);
        Game.RatControllers.RemoveAll(r => r.OwnerClientId == 12);
        Tick(912);
        Require(Last(Chef).CarryBoost == 35, "a setting edit and departure cannot change the opening tier");
        EnterLobby(913);
        StartRound(914);
        Require(Last(Chef).CarryBoost == 0, "the host can disable faster carrying without disabling other skills");
        enabled.Value = true;
        SeatPlayers(7, 0);
        EnterLobby(915);
        StartRound(916);
        Require(Last(Chef).CarryBoost == 15, "the local chef receives the seven-rat tier after changing seats");
    }

    private static void CheckDirectRestart()
    {
        // InitializeWorld can precede the next Update. No lobby poll to clear the previous epoch.
        var enabled = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "Enabled")];
        enabled.Value = false;
        uint previous = _epoch;
        int sent = Bus.Sent.Count;
        Game.StartRound();
        Tick(801);
        Request(Chef.OwnerClientId, 0);
        Draw();
        Require(Bus.Sent.Count == sent && UiProbe.Hud == null,
            "a new vanilla round cannot retain the previous advanced HUD, commands or broadcasts");
        enabled.Value = true;
        StartRound(802, new[] { Job.Scout, Job.Fighter }, ChefStyle.Listen);
        sent = Bus.Sent.Count;
        Bus.Inject(Chef.OwnerClientId, BitConverter.GetBytes(previous).Concat(new byte[] { 0 }).ToArray());
        Require(_epoch != previous && Bus.Sent.Count == sent, "re-enabling advanced rejects the old chef command");
        Request(Chef.OwnerClientId, 0);
        Require(Last(Chef).Cue == Cue.Windup, "the new chef command is accepted");
    }

    private static void CheckRescueScope()
    {
        SeatPlayers(4, 4);
        Runner.caged = Other.caged = true;
        var door = Game.RatCage.CageDoorInteractable;
        foreach (bool guest in new[] { true, false })
        {
            Net.IsHost = !guest;
            Game.GameModeVar.Value = guest ? GameMode.Versus : GameMode.Coop;
            Game.StartRound();
            door.StartInteract(Fighter);
            Require(door.InteractionTime == 5, "previous host rescue timing cannot leak into guest or co-op rounds");
            new SudokuObject().CompleteSudokuClientRpc();
            Require(!door.IsOpenVar.Value && door.IsTimingVar.Value, "previous host Sudoku cannot open a later guest or co-op cage");
            door.StopInteract(Fighter);
        }
        Game.GameModeVar.Value = GameMode.Versus;
        Runner.caged = Other.caged = false;
    }

    private static void CheckVanilla()
    {
        InputController.instance.sprint = true;
        Tick(2);
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Require(Runner.TauntCalls == 1, "the original taunt still runs without Advanced");
        Require(Runner.Velocity.x == 0 && Bus.Handler == null && Bus.Sent.Count == 0, "no advanced actions or protocol");
    }

    private static bool NoMark(Frame frame) => frame.X == 0 && frame.Y == 0 && frame.Z == 0;

    private static (ulong Id, byte[] Bytes, Cast Cast)[] Effects(int start, EffectKind kind) =>
        Bus.Sent.Skip(start).Where(m => m.Bytes.Length == sizeof(uint) + Marshal.SizeOf<Cast>())
            .Select(m => (m.Id, m.Bytes, Cast: Decode<Cast>(m.Bytes))).Where(m => m.Cast.Kind == kind).ToArray();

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
        Chef.CharacterController.transform.position = new Vector3(1);
        Bus.Inject(4, BitConverter.GetBytes(_epoch));
        Request(2, 0);
        Chef.OwnerClientId = 22;
        Request(4, 0);
        Chef.OwnerClientId = 4;
        Other.Grab(Chef);
        Request(4, 0);
        Other.pickup.DropRatServerRpc(new(Other), new(Chef));
        Require(Bus.Sent.Count == before, "obsolete four-byte packet, rat, wrong owner and occupied hands denied");

        // A new rat is not in the opening roster, but still participates in the global scan.
        var guest = new RatController(90);
        Net.ConnectedClients.Add(90, new object());
        Game.RatControllers.Add(guest);
        Runner.CharacterController.transform.position = new Vector3(102);
        Runner.SyncedVelocity.Value = new Vector3(2);
        Fighter.CharacterController.transform.position = new Vector3(12, 1, 1);
        Scout.CharacterController.transform.position = new Vector3(11);
        Other.CharacterController.transform.position = new Vector3(-100, 2, -3);
        Fighter.SyncedVelocity.Value = Scout.SyncedVelocity.Value = Other.SyncedVelocity.Value = new Vector3(2);
        Request(4, 0);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1 && Last(4).Wait == 30f,
            "an empty-handed remote chef can listen beside the cage");
        Draw();
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.Windup && Last(3).Cue == Cue.Windup &&
            UiProbe.Hud == "match/Trickster/Windup/100", "all free rats receive the warning across the map");
        Require(Last(guest).Job == Job.None && Last(guest).Cue == Cue.Windup && Last(guest).CueUntil == Last(4).CueUntil,
            "an unassigned late arrival receives the same warning without gaining a skill");
        Require(NoMark(Last(4)) && Almost((float)Last(1).CueUntil, 3.8f), "a 1.8 second warning discloses no position");

        Chef.CharacterController.transform.position = new Vector3(30);
        Scout.SyncedVelocity.Value = new Vector3(.5f, 8);
        Tick(3.79f);
        Require(Last(4).Cue == Cue.Windup && Last(4).Sequence == 1 && Effects(before, EffectKind.Echo).Length == 0,
            "no early reveal in either packet type");
        Tick(3.8f);
        Draw();
        var hit = Last(4);
        Require(hit.Cue == Cue.Heard && hit.X == 102 && Almost((float)hit.CueUntil, 5.3f),
            "the first moving rat occupies the listener's frame for 1.5 seconds");
        Require(UiProbe.Hud == "match/Trickster/Detected/100" && Last(1).Cue == Cue.Detected &&
            Last(2).Cue == Cue.Quiet && Last(3).Cue == Cue.Detected, "all moving rats are detected above the horizontal threshold");
        Require(Last(guest).Cue == Cue.Quiet && NoMark(Last(guest)), "a stationary late arrival gets only personal feedback");
        Game.RatControllers.Remove(guest);
        Net.Disconnect(90);
        Require(NoMark(Last(1)) && NoMark(Last(2)) && NoMark(Last(3)), "rat messages omit detection coordinates");
        var echoes = Effects(before, EffectKind.Echo);
        Require(echoes.Length == 2 && echoes.All(e => e.Id == 4 && e.Cast.Start == hit.CueUntil) && UiProbe.Echoes == 0,
            "each additional snapshot goes only to the listening chef and shares the original deadline");
        Require(echoes.Any(e => e.Cast.Actor == Fighter.NetworkObjectId && e.Cast.X == 12 && e.Cast.Y == 1 && e.Cast.Z == 1) &&
            echoes.Any(e => e.Cast.Actor == Other.NetworkObjectId && e.Cast.X == -100 && e.Cast.Y == 2 && e.Cast.Z == -3),
            "secondary markers retain each target's identity and fixed coordinates");
        Net.IsHost = false;
        Net.LocalClientId = 4;
        Bus.Inject(1, echoes[0].Bytes);
        Require(UiProbe.Echoes == 0, "a peer cannot send a listen marker");
        Bus.Inject(NetworkManager.ServerClientId, echoes[0].Bytes);
        Require(UiProbe.Echoes == 1 && UiProbe.EchoActor == echoes[0].Cast.Actor && UiProbe.EchoUntil == hit.CueUntil,
            "the server's extra marker reaches the receiving client");
        Net.LocalClientId = 0;
        Net.IsHost = true;
        Runner.CharacterController.transform.position = new Vector3(0);
        Runner.SyncedVelocity.Value = default;
        Fighter.CharacterController.transform.position = new Vector3(50);
        Tick(5.29f);
        Require(Last(4).X == 102 && Last(4).CueUntil == hit.CueUntil && Effects(before, EffectKind.Echo).Length == 2,
            "moving after the reveal does not refresh markers");
        Tick(5.8f);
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
        Runner.HeldObject = new PickUpInteractable();
        Runner.TauntServerRpc();
        Require(UiProbe.Decoys == 0 && Bus.Sent.Count == before, "cannot cast while carrying");
        Runner.HeldObject = null;
        Tick(15.2f);
        Runner.caged = true;
        Runner.TauntServerRpc();
        Runner.TauntServerRpc();
        CheckCast(before, EffectKind.Rat, Runner);
        var start = UiProbe.Reflect(14, 0, 0);
        var turn = UiProbe.Reflect(14.5f, 1, 35);
        Require(Almost(start.X, 14.32f) && Almost(turn.X, 13.82f) && turn.Z == 1 && turn.Yaw == -35,
            "the cast's mirror follows forward motion and reverses lateral motion and turning");
        Require(UiProbe.Decoys == 1 && UiProbe.LastActor == Runner.NetworkObjectId && Game.alerts.Count == 0,
            "a caged trickster can create a mirror decoy when placement is clear");
        Runner.caged = false;
        InputController.instance.sprintHeld = true;
        Runner.SprintAmountVar.Value = .3f;
        Runner.PhysicsTick();
        Require(Math.Abs(Runner.Velocity.x - .42f * .35f * .02f) < .00001, "extra acceleration");
        Require(Almost(Runner.SprintAmountVar.Value, .296f), "trickster pays normal sprint cost during acceleration");
        Draw();
        Require(Almost(UiProbe.Wait, 30) && Almost((float)(UiProbe.BoostUntil - Time.time), 2), "two second boost");
        Require(UiProbe.Hud == "match/Trickster/None/100" && Last(3).Wait == 0, "decoy leaves the shaman ready");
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

    private static void CheckRemoteDecoy(RatController rat, RatController ordinary)
    {
        ulong sender = rat.OwnerClientId;
        int before = Bus.Sent.Count;
        int decoys = UiProbe.Decoys;
        rat.TauntServerRpc();
        Require(Bus.Sent.Count == before && UiProbe.Decoys == decoys && Last(rat).Wait == 0,
            "an ordinary remote taunt cannot create a decoy before the camera request");

        // Feed each owner's packet back through the client receive path before sampling input in LateUpdate.
        void PressTaunt()
        {
            InputController.instance.taunt = true;
            Draw();
            InputController.instance.taunt = false;
        }
        Net.IsHost = false;
        Net.LocalClientId = ordinary.OwnerClientId;
        ordinary.IsOwner = true;
        Bus.Inject(0, Bus.Sent.Last(m => m.Id == ordinary.OwnerClientId).Bytes);
        PressTaunt();
        ordinary.IsOwner = false;
        Net.LocalClientId = sender;
        Bus.Inject(0, Bus.Sent.Last(m => m.Id == sender).Bytes);
        PressTaunt();
        rat.IsOwner = true;
        rat.NetworkObjectId++;
        PressTaunt();
        rat.NetworkObjectId--;
        Require(Bus.Sent.Count == before, "ordinary roles, non-owners and replacement actors cannot request a decoy");
        rat.FirstPersonCameraPosition.eulerAngles = new Vector3(23, 90, -8);
        PressTaunt();
        var request = Bus.Sent.Skip(before).Single();
        Require(request.Id == NetworkManager.ServerClientId && request.Bytes.SequenceEqual(DecoyRequest(90)),
            "the owner sends only the epoch and the camera's horizontal angle at activation");
        rat.FirstPersonCameraPosition.eulerAngles = new Vector3(0, 215);
        rat.IsOwner = false;
        Net.LocalClientId = 0;
        Net.IsHost = true;

        before = Bus.Sent.Count;
        Bus.Inject(ordinary.OwnerClientId, request.Bytes);
        Bus.Inject(sender, DecoyRequest(float.NaN));
        Bus.Inject(sender, DecoyRequest(360));
        byte[] stale = (byte[])request.Bytes.Clone();
        stale[0] ^= 1;
        Bus.Inject(sender, stale);
        rat.OwnerClientId = 99;
        Bus.Inject(sender, request.Bytes);
        rat.OwnerClientId = sender;
        rat.HeldObject = new PickUpInteractable();
        Bus.Inject(sender, request.Bytes);
        rat.HeldObject = null;
        Require(Bus.Sent.Count == before && UiProbe.Decoys == decoys && Last(rat).Wait == 0,
            "the host rejects wrong roles, invalid angles, stale epochs, mismatched ownership and occupied hands");

        Bus.Inject(sender, request.Bytes);
        Bus.Inject(sender, request.Bytes);
        rat.TauntServerRpc();
        CheckCast(before, EffectKind.Rat, rat, 90);
        var point = rat.CharacterController.transform.position;
        var reflected = UiProbe.Reflect(point.x, point.z, 90);
        Require(UiProbe.Decoys == decoys + 1 && Almost(reflected.X, point.x) && Almost(reflected.Z, point.z - .32f) &&
            reflected.Yaw == 90, "the mirror uses the owner's captured yaw once even if the host sees a later rotation");
    }

    private static void Struggle(RatController rat, float finish, int presses = 10)
    {
        for (int tap = 1; tap <= presses; tap++)
        {
            Tick(finish - (presses - tap) * .125f);
            rat.TauntServerRpc();
            if (tap < presses)
                Require(rat.IsHeldByChef && Last(rat.OwnerClientId).Struggle == tap &&
                    Last(rat.OwnerClientId).Wait == 0, $"held after tap {tap}/{presses} with no cooldown");
        }
    }

    private static void CheckEscape()
    {
        Fighter.CharacterController.transform.position = Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Fighter.Grab(Chef);
        Fighter.pickup.CanDropVar.Value = false;
        Tick(17.26f);
        Fighter.TauntServerRpc();
        Require(Fighter.IsHeldByChef && Last(1).Struggle == 1, "the first tap counts immediately at the cage");
        Tick(17.31f);
        Fighter.TauntServerRpc();
        Require(Last(1).Struggle == 1 && Fighter.IsHeldByChef, "too-fast tap ignored");
        Fighter.pickup.CanDropVar.Value = true;
        Tick(17.8f);
        Fighter.TauntServerRpc();
        Require(Last(1).Struggle == 2, "a later valid tap adds to the same hold");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Tick(18);
        Fighter.Grab(Chef);
        Fighter.pickup.CanDropVar.Value = false;
        Tick(18.01f);
        Fighter.TauntServerRpc();
        Require(Last(1).Struggle == 1, "same chef re-grab resets previous progress");
        Fighter.pickup.CanDropVar.Value = true;
        Tick(19.3f);
        Require(Last(1).Struggle == 0 && Fighter.IsHeldByChef, "long pause resets progress");
        Struggle(Fighter, 20.5f);
        Require(!Fighter.IsHeldByChef && Chef.HeldRat == null, "ten valid taps free the fighter even at the cage");
        Require(Last(1).Wait == 45 && Last(1).Cooldown == 45 && Last(1).BoostUntil == 24.5 && Last(4).EscapeLock == 10,
            "escape grants a four-second burst, starts shared cooldown and protects the chef");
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
        Scout.TauntServerRpc();
        Require(Last(2).BoostUntil > Time.time && Last(4).Phase == Phase.Match,
            "a new connection does not stop an existing player's same-frame action");
        Tick(40);
        Require(Last(2).Job == Job.Scout && Last(2).BoostUntil > Time.time && Last(1).Job == Job.Fighter,
            "a late join does not reroll or cancel ongoing skills");
        Net.Disconnect(90);

        // A fresh guest has neither the host's local settings nor an existing session.
        var settings = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "Enabled")];
        settings.Value = false;
        var guest = new NetworkManager { LocalClientId = 1 };
        var messages = guest.CustomMessagingManager;
        var snapshot = Bus.Sent.Last(m => m.Id == 1 && m.Bytes.Length == FrameBytes).Bytes;
        var cast = Effects(0, EffectKind.Rat).First(m => m.Id == 1).Bytes;
        int decoys = UiProbe.Decoys;
        NetworkManager.Singleton = guest;
        Fighter.IsOwner = true;
        Tick(41);
        messages.Inject(0, cast);
        messages.Inject(2, snapshot);
        Draw();
        Require(UiProbe.Decoys == decoys && UiProbe.Hud == null, "a cast or another guest cannot start a client session");
        messages.Inject(0, snapshot);
        Draw();
        Require(UiProbe.Hud == $"match/Fighter/None/{Fighter.NetworkObjectId}" && Decode<Frame>(UiProbe.LocalFrame).Job == Job.Fighter &&
            messages.Sent.Count == 0, "the first host snapshot starts a guest without opt-in or a reply");
        Fighter.IsOwner = false;
        NetworkManager.Singleton = Net;
        settings.Value = true;
        EnterLobby(45f);
        StartRound(45.1f, OpeningDrill, ChefStyle.Listen);
        Runner.FirstPersonCameraPosition.eulerAngles = new Vector3(12, 135, 3);
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        CheckCast(before, EffectKind.Rat, Runner, 135);
        Require(UiProbe.Decoys == decoys + 1, "a host decoy uses the current camera after a new round clears cooldowns");
    }

    private static void CheckTeamDraw()
    {
        SeatPlayers(4, 0);
        EnterLobby(60);
        StartRound(60.5f);
        Draw();
        var roles = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(roles.Any(job => job is Job.Trickster or Job.Fighter or Job.Bowl) &&
            roles.Any(job => job is Job.Scout or Job.Glider) &&
            roles.Any(job => job is Job.Medium or Job.Shaman or Job.Magician or Job.Spring) && roles.Contains(Job.None),
            "three skilled rats cover the three groups alongside an ordinary rat");
        Require(UiProbe.Hud == "match/Chef/None/500" && UiProbe.Style != (int)ChefStyle.None,
            "the host chef receives a style");
        AssignDrill(new[] { Job.Trickster, Job.Medium, Job.Scout, Job.None }, ChefStyle.Listen);
        Tick(61);
    }

    private static void CheckLocalListen()
    {
        var host = Game.ChefControllers.Single(c => c.OwnerClientId == 0);
        var near = Game.RatControllers[0];
        var hidden = Game.RatControllers[1];
        var captive = Game.RatControllers[2];
        host.CharacterController.transform.position = new Vector3(0);
        var held = host.HoldCheese(722);
        InputController.instance.sprint = true;
        Tick(61.1f);
        Require(UiProbe.Denials == 1 && Last(host).Wait == 0, "local Shift denied while holding cheese");
        held.Drop(host);

        near.CharacterController.transform.position = new Vector3(36);
        near.SyncedVelocity.Value = new Vector3(0, 9);
        hidden.CharacterController.transform.position = captive.CharacterController.transform.position = new Vector3(31);
        hidden.EnteredObject = new Component();
        captive.caged = true;
        InputController.instance.sprint = true;
        Tick(61.2f);
        Draw();
        Require(Almost(UiProbe.Wait, 30) && UiProbe.Sequence == 1 && UiProbe.Hud == "match/Chef/Windup/500" &&
            Last(4).Cue == Cue.Windup, "the host can listen at the cage and ordinary rats also receive a warning");
        Require(Last(1).Cue == Cue.Windup && Last(2).Cue == Cue.None && Last(3).Cue == Cue.None, "hidden and caged rats excluded");
        Tick(63.1f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Miss/500" && Last(1).Cue == Cue.Quiet && NoMark(Last(4)),
            "stationary or vertical movement can foil listen");
        Require(Almost(Last(host).Wait, 28.1f), "a miss spends the full primary cooldown from the warning");
        Tick(91);
        InputController.instance.sprint = true;
        Tick(91.1f);
        Require(Last(host).Wait > 0 && UiProbe.Denials == 2, "the chef cannot bypass the thirty-second cooldown");
        Tick(91.5f);
        InputController.instance.sprint = true;
        Tick(91.6f);
        Draw();
        Require(Almost(UiProbe.Wait, 30) && UiProbe.Sequence == 2, "the listener can spend again after thirty seconds");
        near.NetworkObjectId += 1000;
        near.SyncedVelocity.Value = new Vector3(2);
        Tick(93.5f);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Miss/500" && Last(1).Cue == Cue.None, "new rat object did not receive the warning");

        Tick(122);
        hidden.EnteredObject = null;
        hidden.CharacterController.transform.position = new Vector3(33);
        hidden.SyncedVelocity.Value = new Vector3(2);
        captive.caged = false;
        captive.SyncedVelocity.Value = new Vector3(2);
        captive.TauntServerRpc();
        int before = Bus.Sent.Count;
        int echoes = UiProbe.Echoes;
        InputController.instance.sprint = true;
        Tick(122.1f);
        Require(Last(3).Job == Job.Scout && Last(3).BoostUntil > Time.time && Last(3).Cue == Cue.Windup,
            "a scanning scout receives the same warning as other rats");
        Tick(124);
        Draw();
        Require(UiProbe.Hud == "match/Chef/Heard/500" && UiProbe.Sequence == 3 && UiProbe.Wait > 0 &&
            UiProbe.MarkX == 36 && Last(1).Cue == Cue.Detected && Last(2).Cue == Cue.Detected &&
            Last(3).Cue == Cue.Detected && Last(3).BoostUntil > Time.time && NoMark(Last(4)) && Last(4).Cue == Cue.Quiet,
            "listening detects all three moving rats including the active scout");
        Require(UiProbe.Echoes == echoes + 2 && UiProbe.EchoActor == captive.NetworkObjectId && UiProbe.EchoX == 31 &&
            Effects(before, EffectKind.Echo).Length == 0, "a host-only echo never goes to rats");
        Tick(155);
        InputController.instance.sprint = true;
        Tick(155.1f);
        Draw();
        Require(UiProbe.Sequence == 4 && UiProbe.Hud == "match/Chef/Windup/500", "fourth listen is available");
    }

    private static void CheckChefStyle()
    {
        EnterLobby(400);
        StartRound(400.5f);
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Scarecrow);
        Tick(401);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        int before = Bus.Sent.Count;
        InputController.instance.sprint = true;
        Tick(402);
        CheckCast(before, EffectKind.Scarecrow, Chef);
        var host = Last(Chef);
        Require(UiProbe.Doubles == 1 && host.Wait == 26 && host.Cooldown == 26 && host.Cue == Cue.None,
            "a host with eleven rats can use scarecrow at the cage on the twenty-six-second tier");
        var door = Game.RatCage.CageDoorInteractable;
        int opens = door.opens;
        InputController.instance.g = true;
        Tick(402.5f);
        InputController.instance.g = false;
        Request(1, 64);
        Require(UiProbe.Moves == 0 && Last(Chef).MoveWait == 0, "G and the old command no longer move the cage");
        Chef.NetworkObjectId++;
        Require(!door.CanBeInteractedBy(Chef), "a replacement chef needs a matching frame");
        Tick(403);
        var food = Chef.HoldCheese(701);
        Require(!door.CanBeInteractedBy(Chef) && food.HeldBy == Chef, "holding an item prevents cage movement");
        food.Drop(Chef);
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef && !door.CanBeInteractedBy(Chef), "a chef carrying a rat keeps the original capture action");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.caged = true;
        Require(!door.CanBeInteractedBy(Chef), "an occupied cage cannot move");
        Runner.caged = false;
        door.IsOpenVar.Value = true;
        Require(!door.CanBeInteractedBy(Chef), "an open cage cannot move");
        door.IsOpenVar.Value = false;
        Require(door.CanBeInteractedBy(Chef) && door.GetText(Chef) == "搬空笼", "an empty-handed chef gets the native cage prompt");
        door.StartInteract(Runner);
        Require(!door.CanBeInteractedBy(Chef) && door.GetStatusBarText() == "Opening cage",
            "the chef cannot take over a rat's in-progress rescue");
        door.StopInteract(Runner);
        door.StartInteract(Chef);
        Require(door.CanBeInteractedBy(Chef) && door.InteractionTime == .8f && door.GetStatusBarText() == "正在搬笼",
            "the current chef keeps the native interaction and progress label");
        door.Advance(.75f);
        Require(door.IsTimingVar.Value && UiProbe.Moves == 0 && door.FillAmountVar.Value > .9f,
            "a partial hold does not move or open the cage");
        door.StopInteract(Chef);
        door.Advance(.1f);
        door.CompleteStatusInteraction(Chef);
        Require(UiProbe.Moves == 0 && door.opens == opens && Last(Chef).MoveWait == 0, "releasing cancels without cooldown");
        door.StartInteract(Chef);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position + new Vector3(10);
        door.Advance(.8f);
        Require(UiProbe.Moves == 0 && !door.IsTimingVar.Value && !door.IsOpenVar.Value, "walking away invalidates the hold");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        door.StartInteract(Chef);
        Runner.caged = true;
        door.Advance(.8f);
        Require(UiProbe.Moves == 0 && !door.IsTimingVar.Value && !door.IsOpenVar.Value,
            "a rat entering the cage before completion prevents the move");
        Runner.caged = false;
        var oldDoor = new CageDoorInteractable();
        oldDoor.StartInteract(Chef);
        oldDoor.Advance(.8f);
        Require(UiProbe.Moves == 0 && !oldDoor.IsOpenVar.Value && !door.IsOpenVar.Value,
            "completing a stale door cannot move the live cage");
        int notices = UiProbe.CageNotices;
        int mapUpdates = MinimapCamera.instance.Updates;
        door.StartInteract(Chef);
        Tick(404);
        door.Advance(.8f);
        Tick(404.5f);
        host = Last(Chef);
        Require(UiProbe.Moves == 1 && host.MoveWait == 59.5f && host.Wait == 23.5f && !door.IsTimingVar.Value &&
            !door.IsOpenVar.Value && door.opens == opens, "a full door hold moves the cage without opening it or spending Shift");
        Require(UiProbe.CageNotices == notices + 1 && UiProbe.LastCageSite == host.CageSite &&
            host.CageSite == (int)Game.RatCage.LocationVar.Value && MinimapCamera.instance.Updates == mapUpdates + 1,
            "the new cage site reaches the host HUD and refreshes the minimap");
        Tick(405);
        Require(UiProbe.CageNotices == notices + 1 && MinimapCamera.instance.Updates == mapUpdates + 1,
            "a periodic frame at the same cage site does not repeat the notice");
        CheckRemoteCageMove();
    }

    private static void CheckRemoteCageMove()
    {
        SeatPlayers(11, 4);
        EnterLobby(410);
        StartRound(410.5f);
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Hunt);
        Tick(411);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Require(Last(Chef).MoveWait == 0, "the next round clears the cage timer");
        var door = Game.RatCage.CageDoorInteractable;
        Net.IsHost = false;
        Net.LocalClientId = Chef.OwnerClientId;
        Chef.IsOwner = true;
        Bus.Inject(0, Bus.Sent.Last(m => m.Id == Chef.OwnerClientId).Bytes);
        Require(door.CanBeInteractedBy(Chef) && door.GetText(Chef) == "搬空笼",
            "the remote owner gets the same native cage prompt");
        int sent = Bus.Sent.Count;
        InputController.instance.g = true;
        Tick(411);
        InputController.instance.g = false;
        Require(Bus.Sent.Count == sent && UiProbe.Moves == 1, "a guest pressing G sends no command");
        door.StartInteract(Chef);
        door.Advance(.8f);
        Require(door.IsTimingVar.Value && UiProbe.Moves == 1, "the client cannot complete a host-owned timer");
        door.StopInteract(Chef);
        Net.IsHost = true;
        Net.LocalClientId = 0;
        Chef.IsOwner = false;
        int before = Bus.Sent.Count;
        Request(4, 64);
        Require(Bus.Sent.Count == before && UiProbe.Moves == 1 && Last(Chef).MoveWait == 0,
            "the retired remote command cannot bypass the native hold");
        door.StartInteract(Chef);
        var food = Chef.HoldCheese(702);
        door.Advance(.8f);
        Require(food.HeldBy == Chef && !door.IsOpenVar.Value && !door.IsTimingVar.Value && UiProbe.Moves == 1,
            "the host rechecks occupied hands at completion");
        food.Drop(Chef);
        var target = AimAtRat();
        door.StartInteract(Chef);
        Request(4, 0);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).HuntUntil == 418,
            "a duplicate remote action cannot restart or spend an active lock");
        door.Advance(.8f);
        Require(UiProbe.Moves == 2 && Last(Chef).Wait == 26 && Last(Chef).HuntPhase == 2,
            "moving the cage leaves the instant lock intact");
        Tick(411.5f);
        Require(UiProbe.LastCageSite == Last(Runner).CageSite && Last(Runner).CageSite == Last(Chef).CageSite &&
            UiProbe.CageNotices == 2, "a remote chef's move sends the same site to the rat host");
        Require(Last(Chef).HuntTarget == target.NetworkObjectId && Last(Chef).Wait == 25.5f && Last(Chef).MoveWait == 59.5f,
            "eleven rats set a twenty-six-second cooldown at lock, independent of cage movement");
        Tick(417.99f);
        Require(Last(Chef).HuntPhase == 2 && Last(Chef).HuntUntil == 418, "tracking remains active just before seven seconds");
        Tick(418);
        Require(Last(Chef).HuntPhase == 0 && Last(Chef).HuntTarget == 0 && Last(Chef).Wait == 19,
            "tracking ends after exactly seven seconds without ending cooldown");
        Tick(436.9f);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).HuntPhase == 0, "the hunter cannot start early");
        Tick(437);
        Request(4, 0);
        Require(Last(Chef).HuntPhase == 2 && Last(Chef).Wait == 26 && Last(Chef).MoveWait == 34,
            "hunt locks again twenty-six seconds after the first cast");
        Tick(438);
        Require(Last(Chef).HuntPhase == 2 && Last(Chef).Wait == 25, "the second lock remains active during the cage cooldown");
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Tick(470.9f);
        door.StartInteract(Chef);
        door.Advance(.8f);
        Require(UiProbe.Moves == 2, "the cage cannot move early");
        Tick(471);
        door.StartInteract(Chef);
        Net.ConnectedClients.Add(90, new object());
        door.Advance(.8f);
        AimAtRat();
        Request(4, 0);
        Require(Last(4).HuntPhase == 2 && Last(4).Phase == Phase.Match, "a late connection leaves remote skills available");
        Tick(471.5f);
        Require(UiProbe.Moves == 3 && !door.IsOpenVar.Value && Last(Chef).MoveWait == 59.5f && Last(4).Phase == Phase.Match,
            "the cage recovers after sixty seconds and a late connection cannot cancel the move");
    }
}
