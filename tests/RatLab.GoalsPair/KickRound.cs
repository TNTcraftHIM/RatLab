using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const GameGoal KickPaper = (GameGoal)1009;
    private static bool KickScenario => Scenario == "Kick";
    private static bool KickPaperRound => _round is 3 or 4;
    private static ushort KickFeatures => KickPaperRound ? (ushort)(128 | 256) : (ushort)128;
    private static GameGoal[] KickStock => _round switch
    {
        1 or 2 => new[] { GameGoal.OverflowSinkKitchen, GameGoal.EmptyBeerTaps, GameGoal.PushBottle, GameGoal.HackComputer },
        3 or 4 => new[] { GameGoal.ChewCables, GameGoal.RingBell, GameGoal.PushBottle, GameGoal.HackComputer },
        _ => new[] { GameGoal.HackComputer, GameGoal.RingBell, GameGoal.PushBottle, GameGoal.ChewCables }
    };

    private static Type KickType(string name) => _session.Assembly.GetType("RatLab.Advanced." + name, true);
    private static int KickCount(GameGoal goal) =>
        (int)AccessTools.Method(KickType("TaskKick"), "Count").Invoke(null, new object[] { goal });

    private static int _kickRequests, _kickCounts;
    private static (int Packets, int Calls, int Plays) _kickAudio;
    private static Vector3? _kickPosition;
    [ThreadStatic] private static bool _inKickSound;
    private static int _kickPrevious, _kickSubmitMs;
    private static double _kickDownAt;
    private static ulong _kickStation;
    private static bool _watchKick, _kickBar;
    private static Interactable _closing;
    private static float _beforeClose;

    private static void InstallKickProbe(Harmony harmony)
    {
        HarmonyMethod Hook(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(_session, "Handle"), prefix: Hook(nameof(ObserveKickWire)));
        harmony.Patch(AccessTools.Method(_session, "RequestKick"), prefix: Hook(nameof(ObserveKickSubmit)));
        harmony.Patch(AccessTools.Method(KickType("KickPrompt"), "Draw"), postfix: Hook(nameof(ObserveKickBar)));
        harmony.Patch(AccessTools.Method(KickType("KickSound"), "Play"),
            prefix: Hook(nameof(BeginKickSound)), finalizer: Hook(nameof(EndKickSound)));
        harmony.Patch(AccessTools.Method(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(FMODUnity.EventReference), typeof(Vector3), typeof((string, float)[]) }),
            prefix: Hook(nameof(ObserveKickSound)));
        if (!Host)
            return;
        harmony.Patch(AccessTools.Method(_task, "Draw"), prefix: Hook(nameof(KickPaperSeed)), finalizer: Hook(nameof(RestoreRandom)));
        foreach (var (type, handler) in new[] { (typeof(OpenFaucetInteractable), "__rpc_handler_1907421309"),
            (typeof(BeerTapInteractable), "__rpc_handler_3004362759") })
            harmony.Patch(AccessTools.Method(type, handler), prefix: Hook(nameof(ObserveClosing)));
    }

    // Ignore ordinary switch clicks and the bell's own sound. Observe only the native call inside KickSound.Play.
    private static void BeginKickSound(ulong target)
    {
        if (_inKickSound || target != _kickStation)
            _wireBad++;
        _inKickSound = true;
        _kickAudio.Calls++;
    }

    private static void EndKickSound() => _inKickSound = false;

    private static void ObserveKickSound(FMODUnity.EventReference __0, Vector3 __1)
    {
        if (!_inKickSound)
            return;
        var expected = FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/LightSwitch/LightSwitch_Off");
        if (__0.IsNull || !__0.Guid.Equals(expected.Guid))
            _wireBad++;
        _kickAudio.Plays++;
        _kickPosition = __1;
    }

    // The same local entry serves host and guest chefs. Observe it without sending a test packet.
    private static void ObserveKickSubmit(byte previous, ulong target)
    {
        if (!_watchKick || !IsChef || !Keyboard.current.eKey.isPressed || _kickSubmitMs != -1 || target != _kickStation)
            _wireBad++;
        _kickSubmitMs = Ms(Time.unscaledTimeAsDouble - _kickDownAt);
        _kickPrevious = previous;
    }

    // Read the actual receiving endpoint's packet before its reader advances. No requests originate here.
    private static void ObserveKickWire(ulong sender, FastBufferReader reader)
    {
        if (_round is < 1 or > 6)
            return;
        var packet = new Packet(reader, fromServer: sender == NetworkManager.ServerClientId);
        bool valid = packet.Epoch != 0 && (Epoch == 0 || packet.Epoch == Epoch);
        switch (packet.Kind)
        {
            case "Kick":
                _kickRequests++;
                valid &= Host && !IsChef && sender == Chef.OwnerClientId && packet.Valid && packet.Bytes == 26;
                if (valid)
                {
                    _kickPrevious = packet.Get<byte>("Previous");
                    var direction = new Vector3(packet.Get<float>("X"), packet.Get<float>("Y"), packet.Get<float>("Z"));
                    valid = packet.Get<ulong>("Target") == _kickStation && direction.sqrMagnitude is >= .999f and <= 1.001f;
                }
                break;
            case "KickCounts":
                _kickCounts++;
                valid &= !Host && IsChef && sender == NetworkManager.ServerClientId && packet.Valid && packet.Bytes == 8 &&
                    packet.Get<byte>("Bell") == (_round == 4 ? Math.Max(0, _kickCounts - 2) : 0) &&
                    packet.Get<byte>("Computer") == (_round == 6 ? 1 : 0) &&
                    packet.Get<byte>("Paper") == (_round == 4 ? Math.Min(2, _kickCounts) : 0);
                break;
            case "SabotageSound":
                _kickAudio.Packets++;
                valid &= !Host && sender == NetworkManager.ServerClientId && packet.Valid &&
                    packet.Bytes == 13 && packet.SabotageTarget == _kickStation;
                break;
            case "Paper":
                // The paper task is revealed throughout the scoring run. No five-byte effect is due for a scored pull.
                valid &= Host && IsChef && KickPaperRound && packet.Valid && packet.Bytes == 13 &&
                    sender == Rat.OwnerClientId && packet.Get<ulong>("Actor") == Rat.NetworkObjectId;
                break;
            case "Tasks":
                _wireFrames++;
                valid &= !Host && sender == NetworkManager.ServerClientId && packet.Valid &&
                    packet.Bytes == 35 && packet.Get<ushort>("Features") == KickFeatures && packet.Get<double>("GoalLockUntil") == 0;
                break;
            default:
                valid = false;
                break;
        }
        if (!valid)
        {
            Log($"unexpected kick packet {packet.Kind} bytes={packet.Bytes} epoch={packet.Epoch} sender={sender}");
            _wireBad++;
        }
    }

    // The normal draw has one eligible expanded task. Only select its input seed, never set ChosenGoals.
    private static void KickPaperSeed(GameManager game, out Random.State __state)
    {
        __state = Random.state;
        if (!KickPaperRound || game != Game || !Deck().SequenceEqual(KickStock))
            throw new InvalidOperationException("Unexpected paper draw.");
        int pool = Math.Max(4, game.GetPickableGoals().Count);
        for (int seed = 1; seed <= 2000; seed++)
        {
            Random.InitState(seed);
            if (Random.Range(0, pool + 1) != 0)
                continue;
            Random.InitState(seed);
            _draws++;
            return;
        }
        throw new InvalidOperationException("No seed for the paper opening.");
    }

    private static void ConfigureKick()
    {
        _kickRequests = _kickCounts = 0;
        _kickAudio = default;
        var cfg = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        if (!cfg.TryGetEntry<bool>("Chef", "TaskKick", out var kick) || !(bool)kick.DefaultValue || !Host && kick.Value)
            throw new InvalidOperationException("Unexpected task kick default or guest preference.");
        if (!Host)
            return;
        bool save = cfg.SaveOnConfigSet;
        try
        {
            cfg.SaveOnConfigSet = false;
            kick.Value = (bool)kick.DefaultValue;
            foreach (var key in new[] { "GoalOvens", "GoalToilets", "GoalLock", "ExpandedGoals", "GoalPaper" })
            {
                if (!cfg.TryGetEntry<bool>("Match", key, out var entry))
                    throw new InvalidOperationException("Missing Match/" + key);
                entry.Value = KickPaperRound && key is "ExpandedGoals" or "GoalPaper";
            }
        }
        finally { cfg.SaveOnConfigSet = save; }
        Require(kick.Value, "task kick defaults on and is active for the host only");
    }

    private static string VerifyKickWorld()
    {
        var deck = KickStock;
        if (KickPaperRound)
            deck[0] = KickPaper;
        int features = Convert.ToInt32(Read(Frame, "Features"));
        Require(features == KickFeatures && (int)Read(Frame, "Layout") == 0 && LockUntil == 0 &&
            Deck().SequenceEqual(deck) && Game.GetCurrentGoals().SequenceEqual(deck.Take(2)) &&
            Points() == 0 && !Chef.IsBotVar.Value && !Chef.HeldRat && !Chef.HeldObject &&
            _stockDraws == (Host ? 1 : 0) && _draws == (Host && KickPaperRound ? 1 : 0) &&
            deck.Take(2).All(g => KickCount(g) == 0), "two revealed goals in an unlocked tasks-only kick round");
        var world = $"epoch={Epoch} chef={Chef.OwnerClientId} rat={Rat.OwnerClientId} features={features} lock={LockUntil} stars={Game.RestaurantRatingVar.Value} deck={string.Join(",", deck.Select(g => (int)g))}";
        Log("KICK_WORLD " + world);
        return world;
    }

    // Both sides use E in the paper rounds. Valve tests and the rat at the computer use native interactions.
    private static IEnumerable<Func<bool>> ExerciseKick() =>
        KickPaperRound || (IsChef && _round > 2) ? WithUseDevices("kick", KickActions()) : KickActions();

    private static IEnumerable<Func<bool>> KickActions()
    {
        if (_round <= 2)
        {
            _sinks = new[] { Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
                .Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen) };
            _faucets = new[] { _sinks[0].GetComponentsInChildren<OpenFaucetInteractable>().Single() };
            _bar = Object.FindObjectsByType<BeerTapGoal>(FindObjectsSortMode.None).Single();
            _handles = _bar.GetComponentsInChildren<BeerTapInteractable>().OrderBy(t => t.transform.position.z).ToArray();
            foreach (bool beer in new[] { false, true })
                foreach (int attempt in new[] { 1, 2 })
                    foreach (var wait in KickValve(beer, attempt))
                        yield return wait;
        }
        else if (KickPaperRound)
        {
            var rack = GameObject.Find("paper dispenser").GetComponents<Interactable>().Single(i => i.GetType().Name == "PaperDispenser");
            _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            foreach (var wait in KickCounter("paper", KickPaper, rack, 20, 0))
                yield return wait;
            foreach (var wait in KickCounter("bell", GameGoal.RingBell, _bell, GameDifficultySettings.Current.BellRingAmount, 1))
                yield return wait;
        }
        else
        {
            var pc = Object.FindObjectsByType<Computer>(FindObjectsSortMode.None).Single();
            foreach (var wait in KickCounter("computer", GameGoal.HackComputer, pc, GameDifficultySettings.Current.ComputerPuzzleCount, 0))
                yield return wait;
        }
    }

    private static void VerifyKickEnd()
    {
        int done = _round <= 2 ? 0 : KickPaperRound ? 2 : 1;
        int sounds = _round <= 2 ? 0 : KickPaperRound ? 4 : 1;
        Log($"KICK_WIRE requests={_kickRequests} counts={_kickCounts} frames={_wireFrames} invalid={_wireBad} " +
            $"audioPackets={_kickAudio.Packets} calls={_kickAudio.Calls} plays={_kickAudio.Plays}");
        Require(_wireBad == 0 && (Host ? _wireFrames == 0 : _wireFrames > 0) &&
            _kickAudio == (Host ? 0 : sounds, sounds, sounds) &&
            _kickRequests == (!Host ? 0 : _round switch { 4 => 4, 6 => 1, _ => 0 }) &&
            _kickCounts == (Host ? 0 : _round switch { 4 => 4, 6 => 1, _ => 0 }),
            "kick requests and counts stay on the expected endpoints");
        Require(Playing() && Fresh && Points() == done && Game.RestaurantRatingVar.Value == 3 - done &&
            LockUntil == 0 && (Keyboard.current == null || !Keyboard.current.eKey.isPressed), "no unearned credit or extra star lost");
        Log($"KICK_END epoch={Epoch} stars={Game.RestaurantRatingVar.Value} points={Points()}");
    }

    private static void VerifyKickReset()
    {
        Require(new[] { GameGoal.OverflowSinkKitchen, GameGoal.EmptyBeerTaps, KickPaper, GameGoal.RingBell, GameGoal.HackComputer }
            .All(g => KickCount(g) == 0) && (Keyboard.current == null || !Keyboard.current.eKey.isPressed) && !_watchKick && !_closing,
            "cleared kick counts and inputs");
    }

    // Read the server's unrounded timer on the closing RPC, before ValveKick can change it.
    private static void ObserveClosing(NetworkBehaviour target)
    {
        if (!_closing || target != _closing)
            return;
        if (target is BeerTapInteractable tap && tap.IsOpenVar.Value)
            _beforeClose = _bar.TimeOpenAmount;
        else if (target is OpenFaucetInteractable && _sinks[0].IsOpenVar.Value)
            _beforeClose = _sinks[0].FillAmountVar.Value;
    }

    private static IEnumerable<Func<bool>> KickValve(bool beer, int attempt)
    {
        var goal = beer ? GameGoal.EmptyBeerTaps : GameGoal.OverflowSinkKitchen;
        string name = beer ? "beer" : "water";
        string key = name + attempt;
        var tap = _handles[attempt - 1];
        Interactable target = beer ? tap : _faucets[0];
        bool Open() => beer ? tap.IsOpenVar.Value : _sinks[0].IsOpenVar.Value;
        float Amount() => beer ? _bar.TimeOpenAmount : _sinks[0].FillAmountVar.Value;
        Require(Game.GoalIsActive(goal) && !Game.GoalCompleted(goal) && !Open() && !Chef.HeldObject &&
            KickCount(goal) == (Host ? attempt - 1 : 0), "uncompleted revealed valve " + key);
        if (beer)
        {
            _stream = tap.GetComponentInChildren<AlcoholInteractable>();
            foreach (var wait in AtBar())
                yield return wait;
            yield return Gate(key + "-open");
            if (!IsChef)
                Use(target, Rat);
        }
        else
            foreach (var wait in FaucetUse(0, false, key + "-open"))
                yield return wait;
        yield return Until("native opening " + key, () => Open() && (!Host || Amount() >= (beer ? .9f : .06f)), 8);
        _closing = target;
        _beforeClose = -1;
        yield return Gate(key + "-flow");
        if (beer)
        {
            if (IsChef)
            {
                PlaceBarChef();
                yield return Delay(.45f);
            }
            yield return Until("chef within reach of tap", () =>
                Vector3.Distance(Chef.CameraPositionTransform.position, tap.transform.position) <= Chef.MaxGrabDistance + .2f, 6);
            yield return Gate(key + "-close");
            if (IsChef)
                Use(target, Chef);
        }
        else
            foreach (var wait in FaucetUse(0, true, key + "-close"))
                yield return wait;
        yield return Until("closed after native RPC " + key, () => !Open() && (!Host || KickCount(goal) == attempt), 6);
        yield return Delay(.30f);
        _closing = null;
        int local = !Host && beer ? -1 : Ms(Amount());
        if (Host)
        {
            Log($"KICK_LOSS goal={name} attempt={attempt} before={Ms(_beforeClose)} after={local}");
            Require(_beforeClose > 0 && Mathf.Abs(Amount() - _beforeClose * (attempt == 1 ? .50f : .75f)) < .0001f,
                "exact partial valve rollback " + key);
        }
        Require(!Open() && Points() == 0 && Game.RestaurantRatingVar.Value == 3 && !Game.GoalCompleted(goal),
            "closing preserved the live goal " + key);
        Log($"KICK_VALVE goal={name} attempt={attempt} id={target.NetworkObjectId} z={Mathf.RoundToInt(target.transform.position.z * 1000)} open={Open()} local={local} count={KickCount(goal)}");
        yield return Gate(key + "-checked", beer ? "closed" : local.ToString());
        if (!beer)
            Require(PeerData(key + "-checked") == local.ToString(), "matching replicated sink fill " + key);
    }

    private static void ObserveKickBar()
    {
        if (_watchKick && Screen.StatusBarText.text == "正在破坏" && Screen.StatusBar.fillAmount is > 0f and < 1f)
            _kickBar = true;
    }

    private static int CounterValue(Component target) => target switch
    {
        BellInteractable bell => bell.RingTimesVar.Value,
        Computer pc => pc.CurrentPuzzleIndexVar.Value,
        _ => (Progress >> 24) & 255
    };

    private static IEnumerable<Func<bool>> BuildCounter(Component target, int amount)
    {
        if (IsChef)
            yield break;
        if (target is Computer pc)
        {
            var keys = pc.GetComponentsInChildren<NumpadInteractable>().ToDictionary(k => k.GetComponentInChildren<TextMeshPro>().text);
            var submit = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>().Single(k => k.SpecialKey == ComputerSpecialKey.Submit);
            foreach (var wait in Stand(new Vector3(-7.433f, pc.transform.position.y, .455f), Vector3.right))
                yield return wait;
            if (!pc.IsBeingHackedVar.Value)
                Use(keys["0"], Rat);
            yield return Until("awake computer", () => pc.IsBeingHackedVar.Value && pc.CurrentInputVar.Value.Length == 0, 6);
            for (int i = CounterValue(pc); i < amount; i++)
            {
                yield return Delay(.2f);
                yield return Until("visible addition", () => pc.PuzzleText.text == pc.PuzzleTextVar.Value.ToString() &&
                    pc.PuzzleText.text.EndsWith(" = ?", StringComparison.Ordinal), 6);
                var question = pc.PuzzleText.text;
                var terms = question.Substring(0, question.Length - 4).Split('+');
                string answer = (int.Parse(terms[0]) + int.Parse(terms[1])).ToString();
                foreach (char digit in answer)
                    keys[digit.ToString()].StartInteract(Rat);
                yield return Until("replicated keypad entry", () => pc.CurrentInputVar.Value.ToString() == answer, 6);
                Use(submit, Rat);
                yield return Until("native solution", () => CounterValue(pc) == i + 1 && pc.CurrentInputVar.Value.Length == 0, 6);
            }
            yield break;
        }
        var station = (Interactable)target;
        bool bell = target is BellInteractable;
        if (bell)
        {
            Rat.TeleportTo(target.transform.position + new Vector3(0, .07f, -.23f), Quaternion.identity);
            yield return Delay(.4f);
        }
        else
            foreach (var wait in Stand(new Vector3(6.39f, 1.31f, -13.32f), Vector3.left).Concat(Aim(station)))
                yield return wait;
        for (int i = CounterValue(target); i < amount; i++)
        {
            yield return Until("native station ready", () => station.CanBeInteractedBy(Rat) &&
                (bell || Rat.PossibleInteractables.Contains(station)), 4);
            if (bell)
                Use(station, Rat);
            else
                foreach (var step in TapUseKey("kick", "paper"))
                    yield return step;
            yield return Until("native point of progress", () => CounterValue(target) == i + 1, 5);
        }
    }

    // Choose a supported stance and a real, unobstructed hit. Let normal camera updates run before pressing E.
    private static IEnumerable<Func<bool>> AimKick(Component target)
    {
        var aim = AccessTools.Method(KickType("CounterKick"), "Aim", new[] { typeof(ChefController) });
        var eye = Chef.CameraPositionTransform;
        var body = Chef.CharacterController;
        int layers = LayerMask.GetMask("Default", "DontPush");
        var points = target.GetComponentsInChildren<Collider>().Where(c => c.enabled)
            .Select(c => c.bounds.center).Prepend(target.transform.position).ToArray();
        var center = points.Length > 1 ? points[1] : points[0];
        foreach (float distance in new[] { 1.35f, 1.7f, 1.05f })
            for (int yaw = 0; yaw < 360; yaw += 30)
            {
                var offset = Quaternion.Euler(0, yaw, 0) * Vector3.forward * distance;
                var ground = new Vector3(center.x, .2f, center.z) + offset;
                if (!Physics.Raycast(ground, Vector3.down, out var floor, .3f, layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .95f || Physics.CheckCapsule(floor.point + Vector3.up * (body.radius + .03f),
                    floor.point + Vector3.up * (body.height - body.radius), body.radius, layers, QueryTriggerInteraction.Ignore))
                    continue;
                var pos = floor.point + Vector3.up * (body.height * .5f - body.center.y + .03f);
                var facing = Quaternion.LookRotation(-offset);
                Chef.TeleportTo(pos, facing);
                Chef.Visuals.SetPositionAndRotation(pos, facing);
                yield return Delay(.2f);
                foreach (var point in points)
                {
                    eye.rotation = Quaternion.LookRotation(point - eye.position);
                    GameCamera.instance.HardsetPosition();
                    if ((Component)aim.Invoke(null, new object[] { Chef }) != target)
                        continue;
                    yield return Delay(.15f);
                    if ((Component)aim.Invoke(null, new object[] { Chef }) == target &&
                        !Chef.PossibleInteractables.Any(a => a && a.InteractionKey == InteractionKey.Use) && body.isGrounded)
                    {
                        Log($"kick aim={target.name} eye={eye.position:F3} forward={eye.forward:F3} at={point:F3}");
                        yield break;
                    }
                }
            }
        throw new InvalidOperationException("No unobstructed chef position for " + target.name);
    }

    private static IEnumerable<Func<bool>> PressKick(string name, string stage, Component target)
    {
        bool expected = stage is "cancel" or "first" or "second";
        Require(Chef.IsOwner && Chef.CanControlCharacter() && !Chef.HeldObject && !Chef.HeldRat &&
            (Component)AccessTools.Method(KickType("CounterKick"), "Aim", new[] { typeof(ChefController) })
                .Invoke(null, new object[] { Chef }) == target, "empty handed chef still aimed at " + name);
        _watchKick = true;
        _kickBar = false;
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.E));
        yield return Until("real E press " + name, () => Keyboard.current.eKey.isPressed &&
            InputController.instance.PlayerInput.actions["Interact_Use"].IsPressed(), 2);
        _kickDownAt = Time.unscaledTimeAsDouble;
        // Keep holding through a second full interval to catch automatic retries without another press.
        yield return Delay(stage switch { "cancel" => .22f, "first" => 2.25f, _ => 1.25f });
        int held = Ms(Time.unscaledTimeAsDouble - _kickDownAt);
        Require(Keyboard.current.eKey.isPressed && InputController.instance.PlayerInput.actions["Interact_Use"].IsPressed(),
            "E remained held " + name + "-" + stage);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return Until("E released " + name, () => !Keyboard.current.eKey.isPressed, 2);
        _watchKick = false;
        Log($"KICK_USE goal={name} stage={stage} heldMs={held} bar={_kickBar} atMs={_kickSubmitMs}");
        Require(_kickBar == expected && (stage == "cancel" ? held is > 0 and < 1000 :
            held >= (stage == "first" ? 2100 : 1100)) &&
            (stage is "first" or "second" ? _kickSubmitMs >= 1000 && _kickSubmitMs <= held : _kickSubmitMs == -1),
            "held key and native status bar " + name + "-" + stage);
    }

    private static IEnumerable<Func<bool>> KickCounter(string name, GameGoal goal, Component target, int total, int earned)
    {
        int opening = target is Computer ? 2 : 8;
        Require(Game.GoalIsActive(goal) && !Game.GoalCompleted(goal) && CounterValue(target) == 0 && total > opening,
            "fresh revealed counter " + name);
        int attempts = 0;
        foreach (var stage in new[] { "cancel", "first", "second", "zero", "done" })
        {
            if (stage == "second" && target is Computer)
                continue;
            bool done = stage == "done";
            string key = name + "-" + stage;
            if (stage == "cancel" || done)
            {
                int amount = done ? total : opening;
                foreach (var wait in BuildCounter(target, amount))
                    yield return wait;
                yield return Until("shared native progress " + key, () => CounterValue(target) == amount &&
                    Game.GoalCompleted(goal) == done && Points() == earned + (done ? 1 : 0), 35);
                // Move the rat clear: its native grab action takes precedence over kicking.
                if (!IsChef)
                    Rat.TeleportTo(new Vector3(-9.5f, .125f, -4f), Quaternion.identity);
                yield return Gate(key + "-built");
                yield return Delay(.4f);
                if (IsChef)
                    foreach (var wait in AimKick(target))
                        yield return wait;
            }
            int before = CounterValue(target);
            int after = before;
            if (stage is "first" or "second")
                after -= before / (1 << ++attempts);
            int count = Host || IsChef ? attempts : 0;
            int points = earned + (done ? 1 : 0);
            int requests = _kickRequests, counts = _kickCounts;
            var audio = _kickAudio;
            _kickPosition = null;
            _kickStation = goal == KickPaper ? 0 : ((NetworkBehaviour)target).NetworkObjectId + 1;
            _kickSubmitMs = _kickPrevious = -1;
            yield return Gate(key + "-aim");
            if (IsChef)
                foreach (var wait in PressKick(name, stage, target))
                    yield return wait;
            yield return Gate(key + "-release");
            yield return Delay(.3f);
            yield return Until("observed counter " + key, () => CounterValue(target) == after && KickCount(goal) == count &&
                (after == before || _kickAudio.Plays > audio.Plays), 4);
            requests = _kickRequests - requests;
            counts = _kickCounts - counts;
            Require(requests == (after < before && Host && !IsChef ? 1 : 0) &&
                counts == (after < before && !Host && IsChef ? 1 : 0) &&
                _kickPrevious == (after < before && (Host || IsChef) ? attempts - 1 : -1),
                "one completion per successful kick " + key);
            Require(Game.GoalCompleted(goal) == done && Points() == points && Game.RestaurantRatingVar.Value == 3 - points &&
                !Chef.HeldRat && !Chef.HeldObject && LockUntil == 0, "score protection " + key);
            if (target is Computer pc && !done)
            {
                Require(pc.CurrentInputVar.Value.Length == 0 && pc.PuzzleText.text == pc.PuzzleTextVar.Value.ToString(),
                    "computer input and question match the live index");
                yield return Gate(key + "-puzzle", pc.PuzzleText.text);
                Require(PeerData(key + "-puzzle") == pc.PuzzleText.text, "same question after " + key);
            }
            int packets = _kickAudio.Packets - audio.Packets, calls = _kickAudio.Calls - audio.Calls;
            int plays = _kickAudio.Plays - audio.Plays, expected = after < before ? 1 : 0;
            var source = target.transform.position;
            static string Millimetres(Vector3 v) => $"{Ms(v.x)},{Ms(v.y)},{Ms(v.z)}";
            string at = _kickPosition.HasValue ? Millimetres(_kickPosition.Value) : "-";
            Log($"KICK_AUDIO goal={name} stage={stage} target={_kickStation} packets={packets} calls={calls} plays={plays} source={Millimetres(source)} at={at}");
            Require(packets == (Host ? 0 : expected) && calls == expected && plays == expected &&
                (expected == 0 ? !_kickPosition.HasValue : _kickPosition?.Equals(source) == true),
                "native sabotage sound at the station only after progress falls " + key);
            Log($"KICK_SAMPLE goal={name} stage={stage} before={before} after={CounterValue(target)} count={KickCount(goal)} stars={Game.RestaurantRatingVar.Value} points={Points()} requests={requests} previous={_kickPrevious} counts={counts}");
            yield return Gate(key + "-checked");
        }
    }
}
