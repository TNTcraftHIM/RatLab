using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.LocalPair;

public sealed partial class PairProbe
{
    private const ushort PhoneFeature = 8, CageCheck = 16, ExpectedFeatures = PhoneFeature | CageCheck;
    private static ChefController _chef;
    private static RatController _rat;
    private static BellInteractable _bell;
    private static SkinnedMeshRenderer[] _body;
    private static Material[] _original;
    private static ShadowCastingMode[] _shadows;
    private static int _actions, _requests, _wireFrames, _wireBits, _wireErrors, _rings;
    private static int _readySent, _readyReceived, _scans;
    private static int _tauntFrame = -1;
    private static int _enter, _exit, _poseBits, _gameSends, _lobbyTraffic;
    private static readonly List<string> Sights = new();
    private static (uint Epoch, ulong Sender, ulong Chef, ulong Rat) _returning;
    private static byte _sightKind;
    private static double _enterAt, _leaveAt;
    private static bool _observing, _firstAccepted;
    private static Packet _wireState, _wireNumbers;
    private static uint _firstEpoch;
    private static ulong _firstActor;
    private static string _last;

    // Retired [Skills] keys from all 20/20 ported roles must no longer be bound.
    private static readonly string[] RetiredSkills =
    {
        "FighterTugs", "GlideSpeed", "GlideSprint", "HuntSeconds", "HuntSpeed", "HuntPressure",
        "GambleRange", "GambleSeconds", "GambleCooldown", "WarningTenths", "ListenScanTenths", "ListenRootTenths",
        "CloakCd", "CloakEnterTenths", "CloakExitTenths", "CloakSlow", "CloakSpeed",
        "ExileSeconds", "ExileMissCost", "MoleSwapTenths", "MoleFood", "MoleBoost",
        "PatrolSpeedTenths", "PatrolChaseTenths", "TarotCooldown", "ScoutRest", "SwapCd", "SwapCost",
        "ThunderCd", "TricksterCd", "WispOpacity", "RotationSeconds",
        "SpiritRest", "PuppetCost", "PuppetDrainTenths", "PuppetCd",
        "GunRecallCd", "DuelSeconds", "DuelShots", "DuelStunTenths",
        "BreathSeconds", "BreathCd"
    };
    // Registered-role settings on both machines. The guest keeps its own values even when the host overrides them for the match.
    private static readonly (string Role, string Key, int Host, int Guest)[] NumberPresets =
    {
        ("Scout", "rest", 6, 12), ("Magician", "cooldown", 43, 19), ("Magician", "cost", 35, 10), ("Tarot", "cooldown", 43, 19),
        ("Cloak", "cooldown", 8, 12), ("Cloak", "enter", 15, 10), ("Cloak", "exit", 15, 10), ("Cloak", "slow", 65, 40), ("Cloak", "speed", 30, 15),
        ("Shepherd", "report-cd", 57, 23),
        ("Fighter", "escape", 12, 6), ("Glider", "glide-speed", 25, 10), ("Glider", "glide-sprint", 45, 15),
        ("Hunter", "time", 11, 7), ("Hunter", "speed", 32, 19), ("Hunter", "pressure", 14, 3),
        ("Gambler", "range", 9, 3), ("Gambler", "time", 7, 2), ("Gambler", "cooldown", 53, 17),
        ("Medium", "rest", 0, 10),
        ("Puppeteer", "cost", 7, 9), ("Puppeteer", "drain", 13, 20), ("Puppeteer", "cooldown", 27, 42),
        ("Gunslinger", "recall-cooldown", 137, 30), ("Gunslinger", "time", 10, 10), ("Gunslinger", "shots", 4, 4), ("Gunslinger", "stun", 15, 15)
    };

    private static void InstallObservers(Harmony harmony)
    {
        HarmonyMethod Hook(string method) => new(typeof(PairProbe), method);
        _sightKind = (byte)Enum.Parse(Advanced("Message"), "Sight");
        harmony.Patch(AccessTools.Method(typeof(CustomMessagingManager), nameof(CustomMessagingManager.SendNamedMessage),
            new[] { typeof(string), typeof(ulong), typeof(FastBufferWriter), typeof(NetworkDelivery) }),
            postfix: Hook(nameof(AfterSendMessage)));
        harmony.Patch(AccessTools.Method(_session, "Handle"), prefix: Hook(nameof(BeforeHandle)),
            postfix: Hook(nameof(AfterHandle)));
        foreach (var method in AccessTools.GetDeclaredMethods(_session).Where(m => m.Name is "FromPlayer" or "FromHost" or "RelaySight"))
            harmony.Patch(method, prefix: Hook(nameof(CheckDispatch)));
        harmony.Patch(AccessTools.Method(Advanced("ScoutAlert"), "Receive"), prefix: Hook(nameof(CheckDispatch)));
        harmony.Patch(AccessTools.Method(_session, "RequestChoice"), postfix: Hook(nameof(AfterRequest)));
        var wire = AccessTools.Inner(_session, "RoleWire");
        harmony.Patch(AccessTools.Method(wire, "Press"), postfix: Hook(nameof(AfterPress)));
        harmony.Patch(AccessTools.Method(wire, "Send"), postfix: Hook(nameof(AfterSend)));
        harmony.Patch(AccessTools.Method(_local, "Draw"), postfix: Hook(nameof(AfterDraw)));
        harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetTauntTriggered)),
            postfix: Hook(nameof(ScoutInput)));
        InstallSteps(harmony);
    }

    private static void ResetObservers()
    {
        _gameSends = 0;
        Sights.Clear();
        _actions = _requests = _wireFrames = _wireBits = _wireErrors = _beatInstances = 0;
        _readySent = _readyReceived = _scans = 0;
        _bellEvents = _leaks = _shakeCount = 0;
        _mixMask = _mixErrors = 0;
        _music = null;
        _inSignal = _nativeTest = false;
        _step = default;
        _enter = _exit = _poseBits = 0;
        _enterAt = _leaveAt = 0;
        _firstAccepted = _observing = false;
        _wireState = _wireNumbers = null;
        _firstEpoch = 0;
        _firstActor = 0;
        _last = null;
        Beats.Clear();
    }

    private static void VerifyBuild()
    {
        var plugins = Chainloader.PluginInfos;
        var names = plugins.Keys.Where(n => n.StartsWith("ratlab.", StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Require($"exact {ProbeBuild.Version} production modules", string.Join(",", names) == "ratlab.advanced,ratlab.api,ratlab.config,ratlab.qol" &&
            names.All(n => plugins[n].Instance && plugins[n].Metadata.Version.ToString() == ProbeBuild.Version));
        _modules = string.Join(",", names.Select(n => plugins[n].Instance.GetType().Assembly.ManifestModule.ModuleVersionId.ToString("N")));
        static int Kind(string name) => (int)Enum.Parse(Advanced("EffectKind"), name);
        static string[] Pool(string name) => ((System.Collections.IEnumerable)Read(Advanced("JobDraw"), name))
            .Cast<object>().Select(value => value.ToString()).ToArray();
        var rats = Pool("Roles");
        var chefs = Pool("Styles");
        int tarot = (int)Enum.Parse(Advanced("Job"), "Tarot");
        int gambler = (int)Enum.Parse(Advanced("ChefStyle"), "Gambler");
        var config = plugins["ratlab.advanced"].Instance.Config;
        // The Magician and Shepherd need more rats. Enabling them tests their numbers without changing the draw.
        bool Selected(string role) => RoleBook.Switch(role) is var flag && (bool)flag.DefaultValue &&
            (!Host || flag.Value == (role is "Scout" or "Cloak" or "Magician" or "Shepherd"));
        Log($"MVID={_modules} assemblyCSharp={typeof(GameManager).Assembly.ManifestModule.ModuleVersionId:N} " +
            $"channel={Read(_session, "Channel")} {Packet.Layout()} rats={rats.Length} chefs={chefs.Length} " +
            $"tarot={tarot} gambler={gambler} bowl={Kind("Bowl")} " +
            $"trapEffects={Kind("Trap")}/{Kind("SnarePrompt")}/{Kind("WardenEnd")}/{Kind("WardenHold")} plugins={ProbeBuild.Version}");
        // Which roles have their own class decides where their numbers live and which request a key press sends.
        Log($"ported={string.Join(",", rats.Concat(chefs).Append("Mole").Where(RoleBook.Ported).OrderBy(role => role, StringComparer.Ordinal))}");
        Require("eleven rat jobs and eight chef styles, host only draws Scout and Cloak",
            rats.Length == 11 && new HashSet<string>(rats).SetEquals(new[] {
                "Trickster", "Fighter", "Puppeteer", "Scout", "Glider", "Wildcard", "Wisp", "Medium", "Shaman", "Magician", "Tarot" }) &&
            chefs.Length == 8 && new HashSet<string>(chefs).SetEquals(new[] {
                "Listen", "Scarecrow", "Cloak", "Shepherd", "Hunter", "Gunslinger", "Exile", "Gambler" }) &&
            tarot == 14 && gambler == 8 &&
            rats.Concat(chefs).All(Selected));
        Require("MoveEmptyCage defaults on and respects the host opt-out",
            config.TryGetEntry<bool>("Match", "MoveEmptyCage", out var move) && (bool)move.DefaultValue && move.Value == !Host);
        Require("TaskKick defaults on and only the host opts out",
            config.TryGetEntry<bool>("Chef", "TaskKick", out var kick) && (bool)kick.DefaultValue && kick.Value == !Host);
        Require("FillRoles defaults on and preserves the host opt-out",
            config.TryGetEntry<bool>("Match", "FillRoles", out var fill) && (bool)fill.DefaultValue && fill.Value == !Host);
        Require("cage timing defaults on but follows the local role switch before play",
            config.TryGetEntry<bool>("Match", "CageCheck", out var timing) && (bool)timing.DefaultValue && timing.Value &&
            (bool)Read(Read(plugins["ratlab.advanced"].Instance, "_settings"), "CageCheck") == Host);
        Require("local presets differ from the host and moved settings are gone",
            RetiredSkills.All(key => !config.TryGetEntry<int>("Skills", key, out _)) &&
            !config.TryGetEntry<bool>("Chef", "Breath", out _) &&
            NumberPresets.All(n => RoleBook.Number(n.Role, n.Key).Value == (Host ? n.Host : n.Guest)));
        static ushort Flag(string name) => Convert.ToUInt16(Enum.Parse(Advanced("TaskFeatures"), name));
        Require("advanced channel and feature flags", (string)Read(_session, "Channel") == "ratlab.advanced." + ProbeBuild.Version &&
            Flag("Phone") == PhoneFeature && Flag("CageCheck") == CageCheck && Flag("TaskKick") == 128 &&
            Flag("Paper") == 256 && Flag("All") == 511);
    }

    private static void CheckDispatch()
    {
        if (Game && Game.CurrentGameState.Value == GameState.InLobby)
            Check("advanced dispatch in lobby", false);
    }

    private static bool FreshSight(Packet packet)
    {
        if (!packet.Valid || packet.Kind != "Sight" || packet.Get<byte>("Seen") > 1)
            return false;
        double sample = packet.Get<double>("SampledAt"), now = Net.ServerTime.Time;
        return sample >= 0 && sample <= now + .1 && now < sample + .35;
    }

    // One chef and one scout. Compare the entire ordered stream, including any packet still in flight
    // when the other machine first reaches the lobby. A replay cannot borrow an earlier send.
    private static void AfterSendMessage(string __0, ulong __1, FastBufferWriter __2, NetworkDelivery __3)
    {
        if (__0 != "ratlab.advanced." + ProbeBuild.Version)
            return;
        if (!Game || Game.CurrentGameState.Value != GameState.InGame || Epoch == 0)
        {
            Check("advanced send outside live game", false);
            return;
        }
        _gameSends++;
        var bytes = __2.ToArray();
        if (bytes.Length <= sizeof(uint) || bytes[sizeof(uint)] != _sightKind)
            return;
        using var copy = new FastBufferReader(bytes, Allocator.Temp);
        var packet = new Packet(copy, fromServer: Host);
        if (!OwnChef || __3 != NetworkDelivery.ReliableSequenced || packet.Epoch != Epoch || !FreshSight(packet))
            Check("invalid outgoing Sight", false);
        Sights.Add($"{Net.LocalClientId}/{__1}/{Convert.ToBase64String(bytes)}");
    }

    private static bool Retired()
    {
        var alert = Advanced("ScoutAlert");
        return _returning.Epoch != 0 && Game.CurrentGameState.Value == GameState.InLobby &&
            (uint)Read(_session, "_epoch") == 0 && (uint)Read(_session, "_previous") == _returning.Epoch &&
            ((Dictionary<ulong, double>)Read(_session, "LastSight")).Count == 0 &&
            ((uint, double))Read(alert, "_latest") == default && !(bool)Read(alert, "_visible");
    }

    private static void BeforeHandle(ulong sender, FastBufferReader reader, out (Packet Packet, bool Lobby) __state)
    {
        var packet = new Packet(reader, fromServer: sender == NetworkManager.ServerClientId);
        __state = (packet, Game && Game.CurrentGameState.Value == GameState.InLobby);
        if (packet.Kind == "Sight")
        {
            string key = $"{sender}/{Net.LocalClientId}/{Convert.ToBase64String(reader.ToArray(), reader.Position, packet.Bytes)}";
            if (__state.Lobby && Sights.Contains(key))
                Check("replayed lobby Sight", false);
            Sights.Add(key);
        }
        if (__state.Lobby)
        {
            _lobbyTraffic++;
            if (!Retired())
                Check("unexpected lobby traffic", false);
            return;
        }
        // No enhanced traps, warden, decoys or cage door interaction in this exercise.
        if (packet.Valid && (Host ? packet.Kind is "Choice" or "Press" or "Send" or "Sight" : packet.Kind is "State" or "Numbers" or "Sight" ||
            (packet.Kind == "Effect" && packet.Name("Kind") is not ("Trap" or "Bowl" or "SnarePrompt" or "WardenEnd" or "WardenHold"))))
            return;
        _wireErrors++;
        Log($"unexpected wire message={packet.Kind} bytes={packet.Bytes} sender={sender} valid={packet.Valid}");
        __state = default;
    }

    private static void AfterHandle(ulong sender, FastBufferReader reader, (Packet Packet, bool Lobby) __state)
    {
        var packet = __state.Packet;
        if (__state.Lobby)
        {
            // The old bodies may already be despawned. Use the identity agreed before returning.
            int consumed = packet.Bytes - (reader.Length - reader.Position);
            Check($"ignored {packet.Kind} epoch={packet.Epoch} sender={sender} chef={_returning.Chef} rat={_returning.Rat} consumed={consumed}",
                !OwnChef && consumed == 0 && Retired() && packet.Epoch == _returning.Epoch && sender == _returning.Sender &&
                FreshSight(packet) && packet.Get<ulong>("Chef") == _returning.Chef && packet.Get<ulong>("Rat") == _returning.Rat);
            return;
        }
        if (packet == null || packet.Kind == "Effect" || _stopped)
            return;
        if (packet.Kind == "Sight")
        {
            // Either the guest chef reports to the host scout, or the host forwards to the guest scout.
            if (OwnChef || !SightPacket.Matches(packet, sender, Epoch, Game))
                _wireErrors++;
            return;
        }
        if (Host)
        {
            // Ready can precede VerifyRound, when the cached chef is still the previous body.
            // All 20/20 roles send Press (Sprint/Taunt) or Send (Phantom Use reveal); Choice is only for chef offer ready (4).
            bool press = packet.Kind == "Press", send = packet.Kind == "Send";
            int choice = press || send ? -1 : packet.Choice;
            var body = Game.GetControlledPlayerControllerForClient(sender);
            bool valid = packet.Epoch != 0 && packet.Epoch == Epoch && sender != Net.LocalClientId && Net.ConnectedClients.ContainsKey(sender) &&
                body && body.IsSpawned && body.OwnerClientId == sender && body.ControllingClientIdVar.Value == sender;
            if (press)
                valid &= Aimed(packet) && RoleBook.Ported(packet.Role) && (packet.Role == "Scout"
                    ? body is RatController && !_observing && _scans < 2
                    : packet.Role == "Cloak" && _observing && body == _chef);
            else if (send)
                valid &= RoleBook.Ported(packet.Role) && packet.Role == "Cloak" && packet.Code == 1 &&
                    packet.DataBytes == 0 && _observing && body == _chef;
            else
                valid &= body is ChefController chef && !chef.IsBotVar.Value &&
                    choice == 4 && _readyReceived == 0 && _actions == 0;
            if (!valid)
                _wireErrors++;
            else if (choice == 4)
                _readyReceived++;
            else if (press && packet.Role == "Scout")
                _scans++;
            else
                _actions++;
            string detail = press ? "role=" + packet.Role : send ? $"role={packet.Role} code={packet.Code}" : "choice=" + choice;
            Log($"RX message={packet.Kind} {detail} bytes={packet.Bytes} " +
                $"epoch={packet.Epoch} sender={sender} valid={valid}");
            return;
        }
        // The match opens once both its first state and its settings are in. Settings are sent once per match.
        bool repeated = packet.Kind == "Numbers" && packet.Epoch == _wireNumbers?.Epoch;
        if (packet.Kind == "Numbers")
            _wireNumbers = packet;
        else
            _wireState = packet;
        if (repeated || sender != NetworkManager.ServerClientId)
            _wireErrors++;
        if (Epoch == 0)
            return;
        var f = _wireState;
        var n = _wireNumbers;
        if (f?.Epoch != Epoch || n?.Epoch != Epoch)
        {
            _wireErrors++;
            return;
        }
        // The local view must hold exactly the received state, with every unused skill still empty.
        bool matches = f.Body.Equals(State) && f.Name("Phase") == "Match" && f.Get<int>("Struggle") == 0 &&
            f.Get<int>("TaskProgress") == 0 && f.Get<ulong>("MoleOwnerPlusOne") == 0 &&
            f.Get<ushort>("Features") == ExpectedFeatures && f.Idle("Duel");
        if (!matches)
            _wireErrors++;
        if (!_firstAccepted)
        {
            _firstAccepted = true;
            _firstEpoch = f.Epoch;
            _firstActor = f.Get<ulong>("Actor");
            Check("host settings applied as received", n.Body.Equals(Read(Advanced("Tuning"), "Current")));
            // All 20/20 roles send their numbers in the registered-role tail of Numbers.
            Log($"first accepted message={f.Kind} bytes={f.Bytes} epoch={f.Epoch} sender={sender} actor={_firstActor} role={f.RoleKey:x16} " +
                $"job={f.Get<int>("Job")} style={f.Get<int>("Style")} layout={f.Get<int>("Layout")} cloak={f.Get<byte>("Cloak")} numbers={n.Bytes} " +
                $"roles={RoleBook.Join(n.Roles)} " +
                $"gunRecallUntil={f.Get<double>("GunRecallUntil")} moleOwnerPlusOne={f.Get<ulong>("MoleOwnerPlusOne")} trapMeters={f.Get<float>("TrapMeters")} " +
                $"features={f.Get<ushort>("Features")} cageMultiplier={f.Get<byte>("CageMultiplier")}");
        }
        _wireFrames++;
        _wireBits |= 1 << f.Get<byte>("Cloak");
    }

    private static void AfterRequest(byte __0)
    {
        bool valid = Fresh && Epoch != 0 && OwnChef && Game.GetControlledPlayerController() is ChefController chef &&
            chef && chef.IsOwner && chef.IsSpawned && !chef.IsBotVar.Value && chef.OwnerClientId == Net.LocalClientId &&
            chef.NetworkObjectId == (ulong)Read(State, "Actor");
        if (__0 == 4 && valid && !Host && _readySent == 0 && _requests == 0)
            _readySent++;
        else
        {
            _wireErrors++;
            Check("unexpected local choice " + __0, false);
            return;
        }
        Log($"request choice={__0} epoch={Epoch} sender={Net.LocalClientId} valid=True");
    }

    // Fired on RoleWire.Press — only after RoleView.OnPress accepted the input and dispatched it.
    private static void AfterPress(object __0)
    {
        string name = RoleBook.NameOf((ulong)Read(__0, "Role"));
        bool chef = name == "cloak" && OwnChef && _observing;
        bool scout = name == "scout" && !OwnChef && (!Host || _scoutPerf) && !_observing;
        if (!Fresh || Epoch == 0 || !(chef || scout))
        {
            _wireErrors++;
            Check("unexpected local press " + (name ?? "?"), false);
            return;
        }
        if (chef)
            _requests++;
        else if (_scoutPerf)
            _scans++;
        Log($"request press={name} epoch={Epoch} sender={Net.LocalClientId} valid=True");
    }

    // Fired on RoleWire.Send — Phantom reveals via Use key with code 1 and empty payload.
    private static void AfterSend(ulong __0, byte __1, byte[] __2)
    {
        string name = RoleBook.NameOf(__0);
        if (!Fresh || Epoch == 0 || !OwnChef || !_observing || name != "cloak" || __1 != 1 || (__2?.Length ?? 0) != 0)
        {
            _wireErrors++;
            Check($"unexpected local send {name ?? __0.ToString("x16")} code={__1}", false);
            return;
        }
        _requests++;
        Log($"request send={name} code={__1} epoch={Epoch} sender={Net.LocalClientId} valid=True");
    }

    // Neither role aims at anyone. The rest must be a real camera ray at a recent moment.
    private static bool Aimed(Packet packet)
    {
        var aim = new Vector3(packet.Get<float>("Dx"), packet.Get<float>("Dy"), packet.Get<float>("Dz"));
        double age = Net.ServerTime.Time - packet.Get<double>("At");
        return Mathf.Abs(aim.sqrMagnitude - 1f) < .001f && age is > -.1 and < 1 && packet.Get<ulong>("TargetPlusOne") == 0;
    }

    private static string VerifyPhone()
    {
        var phone = UnityEngine.Object.FindObjectsByType<PhoneInteractable>(FindObjectsSortMode.None).Single();
        var paper = GameObject.Find("/postit (1)");
        var target = phone.WantedNumber;
        Require("both peers use host phone and cage timing", Convert.ToUInt16(Read(State, "Features")) == ExpectedFeatures &&
            Convert.ToUInt16(Read(_session, "Features")) == ExpectedFeatures && Convert.ToUInt16(Read(_module, "Features")) == ExpectedFeatures &&
            !(bool)Read(_module, "TaskKickEnabled") &&
            phone.IsSpawned && phone.NetworkManager == Net &&
            Chainloader.PluginInfos["ratlab.advanced"].Instance.Config.TryGetEntry<bool>("Match", "RandomPhone", out var preset) &&
            preset.Value == Host);
        Require("phone and original paper in restaurant", paper && paper.scene == phone.gameObject.scene &&
            target is { Length: 10 } && target.All(c => c is >= '0' and <= '9') && target != phone.SecretNumber);
        var note = paper.GetComponentsInChildren<TMPro.TextMeshPro>().Single(t => t.text == target);
        Require("visible single-line phone number", note.isActiveAndEnabled && !note.isTextOverflowing &&
            note.textInfo.lineCount == 1 && note.textInfo.characterCount == target.Length &&
            note.textInfo.characterInfo.Take(target.Length).All(c => c.isVisible));
        Log($"phone target={target} note={note.text}");
        return target;
    }

    private static void VerifyRound(uint previous, int apiId)
    {
        _chef = Game.ChefControllers.Single();
        _rat = Game.RatControllers.Single();
        _bell = UnityEngine.Object.FindAnyObjectByType<BellInteractable>(FindObjectsInactive.Include);
        _music = UnityEngine.Object.FindAnyObjectByType<MusicPlayer>();
        Require("the rat has an active native music emitter", OwnChef || (_music && _music.RatMusic));
        Require("one native chef, rat and service bell", _chef && _rat && _chef.IsSpawned && _rat.IsSpawned && _bell);
        _feet = _chef.GetComponentInChildren<FootstepPlayer>(true);
        Require("live chef footstep is distinct from task bell", _feet && !_feet.Sound.IsNull && !_bell.BellSound.IsNull &&
            !_feet.Sound.Guid.Equals(_bell.BellSound.Guid));
        _rings = _bell.RingTimesVar.Value;
        var actor = Game.GetControlledPlayerController();
        var f = State;
        Log($"match epoch={Epoch} api={Read(_api, "Id")} host={Host} local={Net.LocalClientId} actor={actor.NetworkObjectId} job={Read(f, "Job")} style={Read(f, "Style")} chef={_chef.NetworkObjectId}/{_chef.OwnerClientId} rat={_rat.NetworkObjectId}/{_rat.OwnerClientId} layout={Read(f, "Layout")}");
        Require("new nonzero session and matching local view", Epoch != 0 && Epoch != previous &&
            Epoch == (uint)Read(_local, "_epoch") && Fresh && Phase == "None" && (ulong)Read(f, "CloakActor") == 0);
        Check("native host API started once, guest remains observer", (bool)Read(_api, "Active") == Host &&
            (bool)Read(_module, "Active") == Host && (int)Read(_api, "Id") == apiId + (Host ? 1 : 0));
        if (!Host)
            Check("guest adopted server epoch and own actor", _firstAccepted && _firstEpoch == Epoch && _firstActor == actor.NetworkObjectId);
        bool Control(PlayerController who, bool mine) => who.IsControlled == mine && who.IsOwner == mine &&
            who.CanControlCharacter() == mine && who.ControllingClientIdVar.Value == who.OwnerClientId &&
            (who.OwnerClientId == Net.LocalClientId) == mine && Game.GetControlledPlayerControllerForClient(who.OwnerClientId) == who;
        Require("local input and ownership follow both native roles", Control(_chef, OwnChef) && Control(_rat, !OwnChef) &&
            actor.NetworkObjectId == (ulong)Read(f, "Actor") && (OwnChef ? actor == _chef : actor == _rat));
        Require("host draw controls both roles", OwnChef ? Read(f, "Job").ToString() == "Chef" &&
            Read(f, "Style").ToString() == "Cloak" : Read(f, "Job").ToString() == "Scout");
        int layout = (int)Read(f, "Layout");
        Check("shuffled layout", (layout >> 3) is >= 1 and <= 384 && (layout & 7) is >= 1 and <= 6);
        // What the host set wins in the match, and the guest's own settings file keeps what it had.
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Check("host skill settings apply and preserve the local preset",
            RetiredSkills.All(key => !config.TryGetEntry<int>("Skills", key, out _)) &&
            NumberPresets.All(n => RoleBook.Number(n.Role, n.Key).Value == (Host ? n.Host : n.Guest)));
        // Everything this machine will use for registered roles. The guest has it from the wire only.
        Log($"sheets={RoleBook.Sheets()}");
        Check("registered numbers applied as received", Host || RoleBook.Sheets() == RoleBook.Join(_wireNumbers.Roles));
        Check("no gun recall pending", (double)Read(f, "GunRecallUntil") == 0);
        Check("hunt idle and host trap changes disabled", (double)Read(f, "HuntUntil") == 0 &&
            (byte)Read(f, "HuntTier") == 0 && (float)Read(f, "TrapMeters") == -1 && (byte)Read(f, "CageMultiplier") == 0);
        Check("no puppet, goal lock or mole on round start", (ulong)Read(f, "PuppetActor") == 0 &&
            (ulong)Read(f, "PuppetShell") == 0 && (double)Read(f, "GoalLockUntil") == 0 &&
            (ulong)Read(f, "MoleOwnerPlusOne") == 0);
        bool HasState(PlayerController player) => (bool)AccessTools.Method(_local, "TryGetState",
            new[] { player.GetType(), Advanced("Frame").MakeByRefType() }).Invoke(null, new object[] { player, null });
        Check("local frame authorizes only owned controller", HasState(_chef) == OwnChef && HasState(_rat) != OwnChef);
    }

    private static void AfterDraw()
    {
        if (!_observing || !_chef || !Fresh)
            return;
        string phase = Phase;
        var f = State;
        double at = (double)Read(f, "CloakAt");
        double elapsed = Net.ServerTime.Time - at;
        if (phase != _last)
        {
            _last = phase;
            if (phase == "Entering")
            { _enter++; _enterAt = at; }
            if (phase == "Leaving")
            { _exit++; _leaveAt = at; }
            Log($"view phase={phase} actor={Read(f, "Actor")} target={Read(f, "CloakActor")} start={at:F5} elapsed={(at == 0 ? 0 : elapsed):F3} wait={Read(f, "Wait")} cd={Read(f, "Cooldown")}");
            // Only the chef keeps the reveal timestamp for the one-second speed boost.
            bool burst = phase == "None" && _exit != 0 && OwnChef;
            Check("personal actor and cloak target are independent", (ulong)Read(f, "Actor") ==
                (OwnChef ? _chef.NetworkObjectId : _rat.NetworkObjectId) && (ulong)Read(f, "CloakActor") ==
                (phase != "None" || burst ? _chef.NetworkObjectId : 0UL) &&
                (phase != "None" || at == (burst ? _leaveAt : 0)));
            if (OwnChef && phase != "None")
                Check("no recovery before full reveal", (float)Read(f, "Wait") == 0);
            if (phase == "Hidden" || (phase == "None" && _exit != 0))
            {
                bool hidden = phase == "Hidden";
                double start = hidden ? _enterAt : _leaveAt;
                double duration = Net.ServerTime.Time - start;
                double expected = hidden ? EnterSeconds : ExitSeconds;
                // The guest estimates server time. Enforce the actual lower bound on the host.
                Log($"transition phase={phase} cycle={_enter} start={Micros(start)} duration={Micros(duration)}");
                Check("transition duration " + phase, duration >= expected - (Host ? .00001 : .12) &&
                    duration < expected + .3);
            }
        }
        if (OwnChef || _body == null || _enter > 1)
            return;
        int bit = phase switch { "Entering" => 1, "Hidden" => 2, "Leaving" => 4, "None" when _exit > 0 => 8, _ => 0 };
        if (bit == 0 || (_poseBits & bit) != 0)
            return;
        if (bit is 1 or 4)
        {
            double progress = elapsed / (bit == 1 ? EnterSeconds : ExitSeconds);
            if (progress < .22 || progress > .86)
                return;
            double expected = bit == 1 ? 1 - progress : progress;
            bool Fade(SkinnedMeshRenderer renderer, int i)
            {
                var mat = renderer.sharedMaterial;
                return !renderer.forceRenderingOff && mat && mat != _original[i] && mat.HasProperty("_BaseColor") &&
                    mat.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") &&
                    Math.Abs(mat.GetColor("_BaseColor").a - expected) < .055 && renderer.shadowCastingMode == ShadowCastingMode.Off;
            }
            int count = _body.Where(Fade).Count();
            var sample = _body.Where(Fade).FirstOrDefault();
            Log($"material {phase} fading={count}/{_body.Length} actualAlpha={(sample ? sample.sharedMaterial.GetColor("_BaseColor").a : -1):F3} expected={expected:F3} elapsed={elapsed:F3}");
            Check("observer material follows server time " + phase, count > 0 && !_chef.FlashlightLight.enabled);
        }
        else if (bit == 2)
        {
            Check("observer sees no body, beam, or shadow while hidden", _body.All(m => m.forceRenderingOff &&
                m.shadowCastingMode == ShadowCastingMode.Off) && _chef.FlashlightRenderer.forceRenderingOff &&
                _chef.FlashlightOnVar.Value && !_chef.FlashlightLight.enabled);
        }
        else
        {
            int restored = _body.Where((m, i) => !m.forceRenderingOff && m.sharedMaterial == _original[i] &&
                m.shadowCastingMode == _shadows[i]).Count();
            Log($"restored body materials={restored}/{_body.Length} torch={_chef.FlashlightLight.enabled}");
            Check("observer sees original bindings, shadows and light restored", restored == _body.Length &&
                !_chef.FlashlightRenderer.forceRenderingOff && _chef.FlashlightOnVar.Value && _chef.FlashlightLight.enabled);
        }
        _poseBits |= bit;
    }

    private static Vector3 Floor(float x, float z)
    {
        if (Physics.Raycast(new Vector3(x, 1.85f, z), Vector3.down, out var hit, 5f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * .035f;
        throw new InvalidOperationException("missing restaurant floor");
    }

    private static void ScoutInput(ref bool __result) => __result |= !_stopped && Time.frameCount == _tauntFrame;

    // In round two the guest is the scout. Exercise the native taunt twice before cloak measurements.
    private static IEnumerable<Func<bool>> CheckScanDelay()
    {
        bool Scanning() => (double)Read(State, "BoostUntil") > 0;
        float DelayLeft() => (float)Read(State, "Cooldown");
        float Energy() => (float)Read(State, "Energy");
        Require("full scout reserve before first scan", !Scanning() && Energy() == 4 && DelayLeft() == 0);
        _tauntFrame = Time.frameCount + 1;
        yield return Until("guest scan active", Scanning, 4);
        Require("no refill countdown while scanning", DelayLeft() == 0);
        _tauntFrame = Time.frameCount + 1;
        yield return Until("guest scan closed", () => !Scanning(), 4);
        float left = Energy(), wait = (float)Read(State, "Wait"), first = DelayLeft();
        bool reusable = left is >= 1.5f and <= 2.5f && wait == 0 && first is > 0 and <= 6;
        if (!reusable)
            Log($"scan closed reserveUs={Micros(left)} waitUs={Micros(wait)} delayUs={Micros(first)}");
        Require("reserve permits reuse before refill", reusable);
        yield return Until("next refill countdown frame", () => DelayLeft() < first, 4);
        Require("refill delay decreases without spending reserve", !Scanning() && DelayLeft() > 0 &&
            (float)Read(State, "Wait") == 0 && Energy() == left);
        Log($"scan reserveUs={Micros(left)} waitUs={Micros((float)Read(State, "Wait"))} delayUs={Micros(first)} laterUs={Micros(DelayLeft())}");
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        if (_round == 2)
        {
            if (!Host)
                foreach (var wait in CheckScanDelay())
                    yield return wait;
            yield return Gate("scan-complete");
        }
        // Only move the locally owned actor. Keep the rat inside the native footstep shake radius.
        var cook = Floor(-11.24f, -3.92f);
        var mouse = Floor(-8.1f, -4.58f);
        if (OwnChef)
        {
            var cc = _chef.CharacterController;
            _chef.TeleportTo(cook + Vector3.up * (cc.height * .5f - cc.center.y),
                Quaternion.LookRotation(Vector3.ProjectOnPlane(mouse - cook, Vector3.up)));
        }
        else
            _rat.TeleportTo(mouse, Quaternion.LookRotation(cook + Vector3.up * 1.05f - mouse));
        yield return Gate("placed");
        yield return Delay(.85f);
        _body = _chef.GetComponentsInChildren<SkinnedMeshRenderer>().Where(m => m.enabled && !m.forceRenderingOff &&
            m.shadowCastingMode != ShadowCastingMode.ShadowsOnly && m.sharedMaterial).ToArray();
        _original = _body.Select(m => m.sharedMaterial).ToArray();
        _shadows = _body.Select(m => m.shadowCastingMode).ToArray();
        if (!OwnChef)
            Require("live visible remote chef and flashlight", _body.Length > 0 &&
            _chef.FlashlightOnVar.Value && _chef.FlashlightLight.enabled);
        _observing = true;
        NativeStep("None");
        if (!OwnChef)
            Pulse();
        yield return Gate("negative");
        yield return Delay(.42f);
        Check("rat sprint cannot start cloak", _requests == 0 && _actions == 0 && Phase == "None");
        yield return Gate("armed");
        if (OwnChef)
            Pulse();
        yield return Until("entering", () => _enter == 1, 5);
        NativeStep("Entering");
        if (OwnChef && Net.ServerTime.Time - _enterAt < .38)
            Pulse(true);
        yield return Until("hidden", () => Phase == "Hidden" && _last == "Hidden", 5);
        NativeStep("Hidden");
        yield return Gate("hidden", _enterAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Check("same entering timestamp on peers", PeerData("hidden") == _enterAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        double began = Net.ServerTime.Time;
        yield return Delay(_round == 1 ? 12f : 1.1f);
        Log($"hidden hold={(Net.ServerTime.Time - began):F3} phase={Phase} requests={_requests} frames={_wireFrames}");
        Check("held cloak across periodic refresh, no repeated action", Fresh && Phase == "Hidden" &&
            _enter == 1 && _exit == 0 && _requests == (OwnChef ? 1 : 0) && Beats.SequenceEqual(new[] { "Entering1", "Entering2" }));
        if (!OwnChef)
            Check("all observed body meshes still hidden", _body.All(m => m.forceRenderingOff));
        yield return Gate("reveal");
        if (OwnChef)
            Pulse(_round != 2);
        yield return Until("leaving", () => _exit == 1, 5);
        NativeStep("Leaving");
        if (OwnChef && Net.ServerTime.Time - _leaveAt < .65)
            Pulse();
        yield return Until("fully visible", () => Phase == "None" && _last == "None", 5);
        Check("no queued interaction or extra request", !_chef.HeldRat && !_rat.IsHeldByChef && _requests == (OwnChef ? 2 : 0));
        Check("two entry and three exit chimes", _beatInstances == 5 && _shakeCount == 0 && _bellEvents == 5 && _leaks == 0 &&
            Beats.SequenceEqual(new[] { "Entering1", "Entering2", "Leaving1", "Leaving2", "Leaving3" }) &&
            _bell.RingTimesVar.Value == _rings);
        if (!OwnChef)
            Check("all four observer visual samples collected", _poseBits == 15);
        yield return Gate("visible", _leaveAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Check("same leaving timestamp on peers", PeerData("visible") == _leaveAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        foreach (var wait in CheckRecovery())
            yield return wait;
        Check("second cloak after recovery and two new chimes", _exit == 1 && _requests == (OwnChef ? 3 : 0) &&
            Beats.SequenceEqual(ExpectedSteps) && _beatInstances == 7 && _shakeCount == 0 && _bellEvents == 7 && _leaks == 0 &&
            _bell.RingTimesVar.Value == _rings);
        Check("proximity parameters are silent only while fully hidden", _mixErrors == 0 &&
            _mixMask == (OwnChef ? 0 : 1023));
        Log($"music mask={_mixMask} errors={_mixErrors}");
        Check("wire payloads and actor ownership", _wireErrors == 0 &&
            _readySent == (!Host && OwnChef ? 1 : 0) && _readyReceived == (Host && !OwnChef ? 1 : 0) &&
            _scans == (Host && OwnChef && RoleBook.Ported("Scout") ? 2 : 0) &&
            (Host ? _actions == (OwnChef ? 0 : 3) : _wireFrames >= 5 && _wireBits == 15));
        Log($"choice readySent={_readySent} readyReceived={_readyReceived}");
        Log($"evidence requests={_requests} remoteActions={_actions} frames={_wireFrames} wirePhases={_wireBits} wireErrors={_wireErrors} visual={_poseBits} beats={string.Join(",", Beats)} created={_beatInstances} shakes={_shakeCount} bells={_bellEvents} leaks={_leaks} taskRings={_rings}->{_bell.RingTimesVar.Value}");
    }

    private static IEnumerable<Func<bool>> CheckRecovery()
    {
        double visible = _leaveAt + ExitSeconds;
        double Age() => Net.ServerTime.Time - visible;
        float Wait() => (float)Read(State, "Wait");
        foreach (double delay in new[] { 0d, 7d })
        {
            yield return Until("recovery sample", () => Age() >= delay, 9);
            if (OwnChef)
            {
                float wait = Wait();
                float cooldown = (float)Read(State, "Cooldown");
                Log($"recovery sample={(int)delay} age={Micros(Age())} wait={Micros(wait)} cd={Micros(cooldown)}");
                // Wait is a raw personal frame, rebroadcast every 0.4 seconds.
                Require("eight-second visible recovery", cooldown == RecoverySeconds && wait > 0 && wait <= RecoverySeconds &&
                    Math.Abs(wait + Age() - RecoverySeconds) < .6 && Age() < delay + .5);
                Pulse();
            }
            yield return Delay(.24f);
            Require("early sprint rejected " + (int)delay, Phase == "None" && _enter == 1 &&
                _requests == (OwnChef ? 2 : 0) && Beats.Count == 5);
        }
        yield return Until("recovery complete", () => Age() >= RecoverySeconds && (!OwnChef || Wait() == 0), 3);
        yield return Gate("recovered");
        Require("no deferred sprint on recovery", Phase == "None" && _enter == 1 && _requests == (OwnChef ? 2 : 0));
        if (OwnChef)
            Pulse();
        yield return Until("post-recovery re-entry", () => _enter == 2 && Phase == "Hidden" && _last == "Hidden", 5);
        double gap = _enterAt - visible;
        Log($"reentry start={Micros(_enterAt)} visible={Micros(visible)} gap={Micros(gap)}");
        Require("re-entry follows full eight seconds", gap >= RecoverySeconds && gap < RecoverySeconds + 1);
        yield return Gate("second", _enterAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        Require("same second entry timestamp on peers", PeerData("second") == _enterAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
    }
}
