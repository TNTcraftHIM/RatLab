using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.LocalPair;

public sealed partial class PairProbe
{
    private const int FrameBytes = 382;
    private const int ReportBytes = 32;
    private const int TrapKind = 13, BowlKind = 23, SnarePrompt = 24, WardenEnd = 25, WardenHold = 26;
    private const byte PhoneFeature = 8, CageCheck = 16, ExpectedFeatures = PhoneFeature | CageCheck;
    private static ChefController _chef;
    private static RatController _rat;
    private static BellInteractable _bell;
    private static SkinnedMeshRenderer[] _body;
    private static Material[] _original;
    private static ShadowCastingMode[] _shadows;
    private static int _actions, _requests, _wireFrames, _wireBits, _wireErrors, _rings;
    private static int _readySent, _readyReceived;
    private static int _tauntFrame = -1;
    private static int _enter, _exit, _poseBits, _lobbyTraffic;
    private static double _enterAt, _leaveAt;
    private static bool _observing, _firstAccepted;
    private static uint _firstEpoch;
    private static ulong _firstActor;
    private static string _last;

    private static void InstallObservers(Harmony harmony)
    {
        HarmonyMethod Hook(string method) => new(typeof(PairProbe), method);
        harmony.Patch(AccessTools.Method(_session, "Receive"), prefix: Hook(nameof(BeforeReceive)),
            postfix: Hook(nameof(AfterReceive)));
        harmony.Patch(AccessTools.Method(_session, "RequestAction"), postfix: Hook(nameof(AfterRequest)));
        harmony.Patch(AccessTools.Method(_local, "Draw"), postfix: Hook(nameof(AfterDraw)));
        harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetTauntTriggered)),
            postfix: Hook(nameof(ScoutInput)));
        InstallSteps(harmony);
    }

    private static void ResetObservers()
    {
        _actions = _requests = _wireFrames = _wireBits = _wireErrors = _beatInstances = 0;
        _readySent = _readyReceived = 0;
        _bellEvents = _leaks = _shakeCount = 0;
        _mixMask = _mixErrors = 0;
        _music = null;
        _inSignal = _nativeTest = false;
        _step = default;
        _enter = _exit = _poseBits = 0;
        _enterAt = _leaveAt = 0;
        _firstAccepted = _observing = false;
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
        var frame = Advanced("Frame");
        var tuning = Advanced("Tuning");
        int Offset(string name) => Marshal.OffsetOf(frame, name).ToInt32();
        int SkillOffset(string name) => Marshal.OffsetOf(tuning, name).ToInt32();
        static int Kind(string name) => (int)Enum.Parse(Advanced("EffectKind"), name);
        static string[] Pool(string name) => ((System.Collections.IEnumerable)Read(Advanced("JobDraw"), name))
            .Cast<object>().Select(value => value.ToString()).ToArray();
        var rats = Pool("Roles");
        var chefs = Pool("Styles");
        int tarot = (int)Enum.Parse(Advanced("Job"), "Tarot");
        int gambler = (int)Enum.Parse(Advanced("ChefStyle"), "Gambler");
        var config = plugins["ratlab.advanced"].Instance.Config;
        bool Selected(string section, string key, string only) =>
            // A role with its own class has its own section.
            (config.TryGetEntry<bool>(section, key, out var flag) ||
                config.TryGetEntry(key.ToLowerInvariant(), "Enabled", out flag)) && (bool)flag.DefaultValue &&
            (!Host || flag.Value == (key == only));
        Log($"MVID={_modules} assemblyCSharp={typeof(GameManager).Assembly.ManifestModule.ModuleVersionId:N} " +
            $"channel={Read(_session, "Channel")} payload={Read(_session, "FrameBytes")} frame={Marshal.SizeOf(frame)} " +
            $"report={Read(_session, "ReportBytes")} tuning={Marshal.SizeOf(tuning)} sight={Read(_session, "SightBytes")} " +
            $"tasks={Read(_session, "TaskFrameBytes")} rats={rats.Length} chefs={chefs.Length} " +
            $"tarot={tarot} gambler={gambler} tarotPackets={Read(_session, "TarotRequestBytes")}/{Read(_session, "TarotResultBytes")} " +
            $"gamblePackets={Read(_session, "ReadyBytes")}/{Read(_session, "GambleNoticeBytes")} " +
            $"puppetAim={Read(_session, "PuppetBytes")} bowl={Kind("Bowl")} " +
            $"actionBytes={Read(_session, "ActionBytes")} afterlife={Read(_session, "Afterlife")} " +
            $"care={Read(_session, "CareBytes")} snare={Read(_session, "SnareBytes")} " +
            $"cageReport={Read(_session, "CageReportBytes")} " +
            $"trapEffects={Kind("Trap")}/{Kind("SnarePrompt")}/{Kind("WardenEnd")}/{Kind("WardenHold")} plugins={ProbeBuild.Version}");
        Require("eleven rat jobs and eight chef styles, host only enables Scout and Cloak",
            rats.Length == 11 && new HashSet<string>(rats).SetEquals(new[] {
                "Trickster", "Fighter", "Puppeteer", "Scout", "Glider", "Wildcard", "Wisp", "Medium", "Shaman", "Magician", "Tarot" }) &&
            chefs.Length == 8 && new HashSet<string>(chefs).SetEquals(new[] {
                "Listen", "Scarecrow", "Cloak", "Shepherd", "Hunter", "Gunslinger", "Exile", "Gambler" }) &&
            tarot == 14 && gambler == 8 &&
            rats.All(job => Selected("Rats", job, "Scout")) && chefs.All(style => Selected("Chef", style, "Cloak")));
        Require("MoveEmptyCage defaults on and respects the host opt-out",
            config.TryGetEntry<bool>("Match", "MoveEmptyCage", out var move) && (bool)move.DefaultValue && move.Value == !Host);
        Require("cage timing defaults on but follows the local role switch before play",
            config.TryGetEntry<bool>("Match", "CageCheck", out var timing) && (bool)timing.DefaultValue && timing.Value &&
            (bool)Read(Read(plugins["ratlab.advanced"].Instance, "_settings"), "CageCheck") == Host);
        Require("fighter default 8 and duel stun default 15 respect local presets",
            config.TryGetEntry<int>("Skills", "FighterTugs", out var tugs) && (int)tugs.DefaultValue == 8 &&
            tugs.Value == (Host ? 12 : 6) &&
            config.TryGetEntry<int>("Skills", "DuelStunTenths", out var stun) && (int)stun.DefaultValue == 15 && stun.Value == 15);
        var result = Advanced("TarotResult");
        Require("tarot packets include the four-byte epoch",
            (int)Read(_session, "TarotRequestBytes") == 28 && Marshal.SizeOf(Advanced("TarotRequest")) == 24 &&
            (int)Read(_session, "TarotResultBytes") == 39 && Marshal.SizeOf(result) == 35 &&
            Marshal.OffsetOf(result, "Partner").ToInt32() == 26 && result.GetField("Partner")?.FieldType == typeof(ulong) &&
            Marshal.OffsetOf(result, "ShareDelta").ToInt32() == 34 && result.GetField("ShareDelta")?.FieldType == typeof(sbyte));
        Require("task frame 29 + epoch 4", (int)Read(_session, "TaskFrameBytes") == 33 &&
            Marshal.SizeOf(Advanced("TaskFrame")) == 29);
        Require("private scout sight packet", (int)Read(_session, "SightBytes") == SightPacket.Bytes &&
            SightPacket.Layout(Advanced("ScoutSignal")));
        Require("frame 378 + epoch 4", (string)Read(_session, "Channel") == "ratlab.advanced." + ProbeBuild.Version &&
            (int)Read(_session, "FrameBytes") == FrameBytes && Marshal.SizeOf(frame) == 378 && Marshal.SizeOf(tuning) == 66 &&
            Offset("Phase") == 16 && Offset("Job") == 20 && Offset("Wait") == 28 && Offset("Cooldown") == 36 &&
            Offset("Style") == 96 && Offset("Layout") == 100 && Offset("Struggle") == 104 &&
            Offset("CloakActor") == 116 && Offset("CloakAt") == 124 && Offset("Cloak") == 132 &&
            Offset("TaskProgress") == 133 && Offset("RotationAt") == 137 && Offset("Tuning") == 145 && Offset("CarryBoost") == 211 &&
            Offset("PuppetActor") == 212 && Offset("PuppetShell") == 220 && Offset("GoalLockUntil") == 228 &&
            Offset("MoleOwnerPlusOne") == 236 && Offset("HuntUntil") == 244 && Offset("HuntTier") == 252 &&
            Offset("TrapMeters") == 253 && Offset("Features") == 257 && Offset("Duel") == 258 &&
            Marshal.SizeOf(Advanced("DuelState")) == 66 && Offset("Exile") == 324 && Marshal.SizeOf(Advanced("ExileState")) == 45 &&
            SkillOffset("FighterTugs") == 6 && SkillOffset("WarningTenths") == 22 &&
            SkillOffset("ScoutRest") == 10 && SkillOffset("SpiritRest") == 13 &&
            SkillOffset("CloakCd") == 38 && SkillOffset("CloakExitTenths") == 40 &&
            SkillOffset("DuelStunTenths") == 45 && SkillOffset("PatrolChaseTenths") == 61 && SkillOffset("GunRecallCd") == 62 &&
            SkillOffset("TarotCooldown") == 63 && SkillOffset("GambleRange") == 64 &&
            SkillOffset("GambleSeconds") == 65 && SkillOffset("GambleCooldown") == 66 &&
            Offset("GunRecallUntil") == 369 && Offset("CageMultiplier") == 377 &&
            Enum.GetUnderlyingType(Advanced("TaskFeatures")) == typeof(byte) &&
            Convert.ToByte(Enum.Parse(Advanced("TaskFeatures"), "Phone")) == PhoneFeature &&
            Convert.ToByte(Enum.Parse(Advanced("TaskFeatures"), "CageCheck")) == CageCheck &&
            Convert.ToByte(Enum.Parse(Advanced("TaskFeatures"), "Bottle")) == 2);
        Require("duel request 41 + epoch 4", (int)Read(_session, "DuelBytes") == 45 &&
            Marshal.SizeOf(Advanced("DuelRequest")) == 41 && Marshal.OffsetOf(Advanced("DuelRequest"), "Until").ToInt32() == 33);
        Require("exile report 18 + epoch 4", (int)Read(_session, "ExileBytes") == 22 &&
            Marshal.SizeOf(Advanced("ExileReport")) == 18 && Marshal.OffsetOf(Advanced("ExileReport"), "Misses").ToInt32() == 17);
        Require("action, aim and cast sizes", (int)Read(_session, "ActionBytes") == 5 && (byte)Read(_session, "Afterlife") == 5 &&
            (int)Read(_session, "AimedBytes") == 8 && (int)Read(_session, "CastBytes") == 40 &&
            (int)Enum.Parse(Advanced("EffectKind"), "Patrol") == 19 &&
            (int)Enum.Parse(Advanced("EffectKind"), "ShepherdJump") == 16);
        // Offsets below are in the body, after the four-byte epoch.
        var puppet = Advanced("PuppetRequest");
        var cast = Advanced("Cast");
        static bool Field(Type body, string name, int offset, Type type) =>
            Marshal.OffsetOf(body, name).ToInt32() == offset && body.GetField(name)?.FieldType == type;
        var care = Advanced("CareRequest");
        var snare = Advanced("SnareRequest");
        var cage = Advanced("CageReport");
        Require("treatment and snare requests", (int)Read(_session, "CareBytes") == 30 && Marshal.SizeOf(care) == 26 &&
            Field(care, "Actor", 0, typeof(ulong)) && Field(care, "Target", 8, typeof(ulong)) &&
            Field(care, "Start", 16, typeof(double)) && Field(care, "Action", 24, typeof(byte)) && Field(care, "Detail", 25, typeof(byte)) &&
            (int)Read(_session, "SnareBytes") == 17 && Marshal.SizeOf(snare) == 13 &&
            Field(snare, "Actor", 0, typeof(ulong)) && Field(snare, "Turn", 8, typeof(uint)) && Field(snare, "Direction", 12, typeof(byte)));
        Require("cage door timing report",
            (int)Read(_session, "CageReportBytes") == 21 && Marshal.SizeOf(cage) == 17 &&
            Field(cage, "Actor", 0, typeof(ulong)) && Field(cage, "Door", 8, typeof(ulong)) && Field(cage, "Result", 16, typeof(byte)));
        Require("snare and warden event numbers", Kind("Trap") == TrapKind && Kind("SnarePrompt") == SnarePrompt &&
            Kind("WardenEnd") == WardenEnd && Kind("WardenHold") == WardenHold);
        var ready = Advanced("GambleReady");
        var notice = Advanced("GambleNotice");
        var side = Advanced("GambleSide");
        var stage = Advanced("GambleResult");
        Require("physical bowl ready 12 + epoch 4",
            (int)Read(_session, "ReadyBytes") == 16 && Marshal.SizeOf(ready) == 12 &&
            Field(ready, "Turn", 0, typeof(uint)) && Field(ready, "Actor", 4, typeof(ulong)));
        Require("private bowl notice 50 + epoch 4",
            (int)Read(_session, "GambleNoticeBytes") == 54 && Marshal.SizeOf(notice) == 50 &&
            Field(notice, "Turn", 0, typeof(uint)) && Field(notice, "Until", 4, typeof(double)) &&
            Field(notice, "Actor", 12, typeof(ulong)) && Field(notice, "Side", 20, side) &&
            Field(notice, "Bowl", 21, typeof(byte)) && Field(notice, "Result", 22, stage) &&
            Field(notice, "Left", 26, typeof(ulong)) && Field(notice, "Middle", 34, typeof(ulong)) &&
            Field(notice, "Right", 42, typeof(ulong)) && Enum.GetUnderlyingType(side) == typeof(byte) &&
            Convert.ToByte(Enum.Parse(side, "Chef")) == 1 && Convert.ToByte(Enum.Parse(side, "Rat")) == 2 &&
            Enum.GetUnderlyingType(stage) == typeof(int) && (int)Enum.Parse(stage, "Preparing") == 5 &&
            (int)Enum.Parse(stage, "Lifting") == 6 && (int)Enum.Parse(stage, "Chasing") == 7 && (int)Enum.Parse(stage, "Escaped") == 8);
        Require("targeted prop request 48 + epoch 4",
            (int)Read(_session, "PuppetBytes") == 52 && Marshal.SizeOf(puppet) == 48 &&
            Field(puppet, "Actor", 0, typeof(ulong)) && Field(puppet, "Target", 8, typeof(ulong)) &&
            Field(puppet, "At", 16, typeof(double)) && Field(puppet, "X", 24, typeof(float)) &&
            Field(puppet, "Y", 28, typeof(float)) && Field(puppet, "Z", 32, typeof(float)) &&
            Field(puppet, "Dx", 36, typeof(float)) && Field(puppet, "Dy", 40, typeof(float)) &&
            Field(puppet, "Dz", 44, typeof(float)));
        Require("bowl effect uses the original cast layout",
            (int)Enum.Parse(Advanced("EffectKind"), "Bowl") == BowlKind && Marshal.SizeOf(cast) == 36 &&
            Field(cast, "Kind", 0, Advanced("EffectKind")) && Field(cast, "Actor", 4, typeof(ulong)) &&
            Field(cast, "Start", 12, typeof(double)) && Field(cast, "X", 20, typeof(float)) &&
            Field(cast, "Y", 24, typeof(float)) && Field(cast, "Z", 28, typeof(float)) &&
            Field(cast, "Yaw", 32, typeof(float)));
        var view = Advanced("MoleView");
        int ViewOffset(string name) => Marshal.OffsetOf(view, name).ToInt32();
        Require("report 28 + epoch 4", (int)Read(_session, "ReportBytes") == ReportBytes && Marshal.SizeOf(view) == 28 &&
            ViewOffset("Actor") == 0 && ViewOffset("Yaw") == 8 && ViewOffset("Pitch") == 12 &&
            ViewOffset("Distance") == 16 && ViewOffset("Fov") == 20 && ViewOffset("Aspect") == 24);
    }

    // Passive copy. A FastBufferReader passed by value still shares its cursor with NGO.
    private static void BeforeReceive(FastBufferReader reader, out byte[] __state)
    {
        __state = null;
        if (Game && Game.CurrentGameState.Value == GameState.InLobby)
            _lobbyTraffic++;
        int remaining = reader.Length - reader.Position;
        if (remaining is not (5 or 8 or ReportBytes or FrameBytes or SightPacket.Bytes))
        {
            // No enhanced traps, warden, decoys or cage door interaction in this exercise.
            if (remaining != 40 || BitConverter.ToInt32(reader.ToArray(), reader.Position + sizeof(uint))
                is TrapKind or BowlKind or SnarePrompt or WardenEnd or WardenHold)
                _wireErrors++;
            return;
        }
        __state = new byte[remaining];
        Buffer.BlockCopy(reader.ToArray(), reader.Position, __state, 0, remaining);
    }

    private static void AfterReceive(ulong sender, byte[] __state)
    {
        var wire = __state;
        if (wire == null || _stopped)
            return;
        uint epoch = BitConverter.ToUInt32(wire, 0);
        if (wire.Length == SightPacket.Bytes)
        {
            // Either the guest chef reports to the host scout, or the host forwards to the guest scout.
            if (Epoch != 0 && (OwnChef || !SightPacket.Matches(wire, 0, sender, Epoch, Game)))
                _wireErrors++;
            return;
        }
        if (Host)
        {
            // Ready can precede VerifyRound, when the cached chef is still the previous body.
            int action = wire.Length == 5 ? wire[4] : -1;
            bool valid = epoch != 0 && epoch == Epoch && sender != Net.LocalClientId && Net.ConnectedClients.ContainsKey(sender) &&
                Game.GetControlledPlayerControllerForClient(sender) is ChefController chef && chef && chef.IsSpawned &&
                chef.OwnerClientId == sender && chef.ControllingClientIdVar.Value == sender && !chef.IsBotVar.Value &&
                (action == 4 ? _readyReceived == 0 && _actions == 0 : action == 0 && _observing && chef == _chef);
            if (valid && action == 4)
                _readyReceived++;
            else if (valid)
                _actions++;
            else
                _wireErrors++;
            Log($"RX action={action} bytes={wire.Length} epoch={epoch} sender={sender} valid={valid}");
            return;
        }
        if (Epoch == 0)
            return;
        if (wire.Length != FrameBytes || epoch != Epoch || sender != NetworkManager.ServerClientId)
        {
            _wireErrors++;
            return;
        }
        var f = State;
        ulong actor = BitConverter.ToUInt64(wire, 4);
        ulong mole = BitConverter.ToUInt64(wire, 240);
        byte phase = wire[136];
        int Int(int n) => BitConverter.ToInt32(wire, n);
        bool matches = Int(20) == 1 && Read(f, "Phase").ToString() == "Match" && actor == (ulong)Read(f, "Actor") &&
            BitConverter.ToDouble(wire, 12) == (double)Read(f, "BoostUntil") && BitConverter.ToSingle(wire, 96) == (float)Read(f, "Energy") &&
            Int(24) == Convert.ToInt32(Read(f, "Job")) && BitConverter.ToSingle(wire, 32) == (float)Read(f, "Wait") &&
            BitConverter.ToSingle(wire, 40) == (float)Read(f, "Cooldown") && Int(100) == Convert.ToInt32(Read(f, "Style")) &&
            Int(104) == (int)Read(f, "Layout") && Int(108) == 0 && Int(108) == (int)Read(f, "Struggle") &&
            BitConverter.ToUInt64(wire, 120) == (ulong)Read(f, "CloakActor") &&
            BitConverter.ToDouble(wire, 128) == (double)Read(f, "CloakAt") && phase == Convert.ToByte(Read(f, "Cloak")) &&
            Int(137) == 0 && Int(137) == (int)Read(f, "TaskProgress") && BitConverter.ToDouble(wire, 141) == (double)Read(f, "RotationAt") &&
            wire[215] == (byte)Read(f, "CarryBoost") && BitConverter.ToUInt64(wire, 216) == (ulong)Read(f, "PuppetActor") &&
            BitConverter.ToUInt64(wire, 224) == (ulong)Read(f, "PuppetShell") &&
            BitConverter.ToDouble(wire, 232) == (double)Read(f, "GoalLockUntil") &&
            mole == 0 && mole == (ulong)Read(f, "MoleOwnerPlusOne") &&
            BitConverter.ToDouble(wire, 248) == (double)Read(f, "HuntUntil") && wire[256] == (byte)Read(f, "HuntTier") &&
            BitConverter.ToSingle(wire, 257) == (float)Read(f, "TrapMeters") &&
            wire[261] == ExpectedFeatures && wire[261] == Convert.ToByte(Read(f, "Features")) &&
            wire.Skip(263).All(b => b == 0) && (double)Read(f, "GunRecallUntil") == 0 && (byte)Read(f, "CageMultiplier") == 0;
        if (!matches)
            _wireErrors++;
        if (!_firstAccepted)
        {
            _firstAccepted = true;
            _firstEpoch = epoch;
            _firstActor = actor;
            var tuning = Read(f, "Tuning");
            var fields = tuning.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            Check("first frame all 66 tuning bytes", fields.Length == 66 && fields.All(field =>
                wire[149 + Marshal.OffsetOf(tuning.GetType(), field.Name).ToInt32()] == (byte)field.GetValue(tuning)));
            Log($"first accepted bytes={wire.Length} epoch={epoch} sender={sender} actor={actor} job={Int(24)} style={Int(100)} layout={Int(104)} cloak={phase} " +
                $"fighterTugs={wire[155]} refillDelay={wire[159]}/{wire[162]} glide={wire[179]}/{wire[180]} puppet={wire[181]}/{wire[182]}/{wire[183]} " +
                $"hunt={wire[184]}/{wire[185]}/{wire[186]} cloakTuning={wire[187]}/{wire[188]}/{wire[189]}/{wire[190]}/{wire[191]} " +
                $"duel={wire[192]}/{wire[193]}/{wire[194]} exile={wire[195]}/{wire[196]} wisp={wire[197]} " +
                $"mole={wire[198]}/{wire[199]}/{wire[200]} warning={wire[171]} listen={wire[201]}/{wire[202]}/{wire[203]}/{wire[204]}/{wire[205]} " +
                $"huntTiming={wire[206]}/{wire[207]} patrol={wire[208]}/{wire[209]} gunRecallCd={wire[210]} " +
                $"tarotCd={wire[211]} gamble={wire[212]}/{wire[213]}/{wire[214]} " +
                $"gunRecallUntil={BitConverter.ToDouble(wire, 373)} moleOwnerPlusOne={mole} trapMeters={BitConverter.ToSingle(wire, 257)} features={wire[261]} cageMultiplier={wire[381]}");
        }
        _wireFrames++;
        _wireBits |= 1 << phase;
    }

    private static void AfterRequest(byte __0)
    {
        bool valid = Fresh && Epoch != 0 && OwnChef && Game.GetControlledPlayerController() is ChefController chef &&
            chef && chef.IsOwner && chef.IsSpawned && !chef.IsBotVar.Value && chef.OwnerClientId == Net.LocalClientId &&
            chef.NetworkObjectId == (ulong)Read(State, "Actor");
        if (__0 == 4 && valid && !Host && _readySent == 0 && _requests == 0)
            _readySent++;
        else if (__0 == 0 && valid && _observing)
            _requests++;
        else
        {
            _wireErrors++;
            Check("unexpected local action " + __0, false);
            return;
        }
        Log($"request action={__0} epoch={Epoch} sender={Net.LocalClientId} valid=True");
    }

    private static string VerifyPhone()
    {
        var phone = UnityEngine.Object.FindObjectsByType<PhoneInteractable>(FindObjectsSortMode.None).Single();
        var paper = GameObject.Find("/postit (1)");
        var target = phone.WantedNumber;
        Require("both peers use host phone and cage timing", Convert.ToByte(Read(State, "Features")) == ExpectedFeatures &&
            Convert.ToByte(Read(_session, "Features")) == ExpectedFeatures && Convert.ToByte(Read(_module, "Features")) == ExpectedFeatures &&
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
        Check("no advanced traffic in lobby", _lobbyTraffic == 0);
        if (!Host)
            Check("guest adopted server epoch and own actor", _firstAccepted && _firstEpoch == Epoch && _firstActor == actor.NetworkObjectId);
        bool Control(PlayerController who, bool mine) => who.IsControlled == mine && who.IsOwner == mine &&
            who.CanControlCharacter() == mine && who.ControllingClientIdVar.Value == who.OwnerClientId &&
            (who.OwnerClientId == Net.LocalClientId) == mine && Game.GetControlledPlayerControllerForClient(who.OwnerClientId) == who;
        Require("local input and ownership follow both native roles", Control(_chef, OwnChef) && Control(_rat, !OwnChef) &&
            actor.NetworkObjectId == (ulong)Read(f, "Actor") && (OwnChef ? actor == _chef : actor == _rat));
        Require("host draw controls both roles", OwnChef ? Read(f, "Job").ToString() == "Chef" &&
            Read(f, "Style").ToString() == "Cloak" : Read(f, "Job").ToString() == "Scout");
        var tuning = Read(f, "Tuning");
        int layout = (int)Read(f, "Layout");
        Check("host skill snapshot and shuffled layout", (byte)Read(tuning, "GlideSpeed") == 25 &&
            (byte)Read(tuning, "GlideSprint") == 45 && (byte)Read(tuning, "PuppetCost") == 7 &&
            (byte)Read(tuning, "PuppetDrainTenths") == 13 && (byte)Read(tuning, "PuppetCd") == 27 &&
            (byte)Read(tuning, "DuelSeconds") == 10 && (byte)Read(tuning, "DuelShots") == 3 &&
            (byte)Read(tuning, "ScoutRest") == 6 && (byte)Read(tuning, "SpiritRest") == 0 &&
            (byte)Read(tuning, "WarningTenths") == 5 && (byte)Read(tuning, "ListenScanTenths") == 25 &&
            (byte)Read(tuning, "ListenRootTenths") == 12 && (byte)Read(tuning, "GunRecallCd") == 137 &&
            (byte)Read(tuning, "HuntSeconds") == 11 && (byte)Read(tuning, "HuntSpeed") == 32 &&
            (byte)Read(tuning, "HuntPressure") == 14 && (byte)Read(tuning, "CloakCd") == RecoverySeconds &&
            (byte)Read(tuning, "CloakEnterTenths") == 15 && (byte)Read(tuning, "CloakExitTenths") == 15 &&
            (byte)Read(tuning, "CloakSlow") == 65 && (byte)Read(tuning, "CloakSpeed") == 30 &&
            (layout >> 3) is >= 1 and <= 384 && (layout & 7) is >= 1 and <= 6);
        Check("gun recall preset and inactive deadline", (double)Read(f, "GunRecallUntil") == 0 &&
            Chainloader.PluginInfos["ratlab.advanced"].Instance.Config.TryGetEntry<int>("Skills", "GunRecallCd", out var recall) &&
            recall.Value == (Host ? 137 : 30));
        bool Synced(string name, int host, int guest) =>
            Chainloader.PluginInfos["ratlab.advanced"].Instance.Config.TryGetEntry<int>("Skills", name, out var entry) &&
            entry.Value == (Host ? host : guest) && (byte)Read(tuning, name) == host;
        Check("host fighter and duel settings preserve the local preset",
            Synced("FighterTugs", 12, 6) && Synced("DuelStunTenths", 15, 15));
        Check("tarot and gamble use host settings", Chainloader.PluginInfos["ratlab.advanced"].Instance.Config.TryGetEntry<int>("tarot", "cooldown", out var draw) &&
            draw.Value == (Host ? 43 : 19) &&
            Synced("GambleRange", 9, 3) && Synced("GambleSeconds", 7, 2) && Synced("GambleCooldown", 53, 17));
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
