using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const int TugKind = 12;
    private const int FighterPresses = 8;
    private static int OpeningPulls => GuestCooks ? 2 : 3;
    private static int EscapePull => OpeningPulls + 5 + FighterPresses / 2;
    private static int TotalPulls => EscapePull + 1;
    private static string Scenario => GuestCooks ? "RushGuest" : "Rush";
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"epoch={Epoch} job={Job} fresh={Fresh} frames={_frames} tier={Tier} taps={_taunts} pulls={_issued}/{_received}/{_played}";
    private static string Outcome => $"epoch={_epoch} frames={_frames} taps={_taunts} pulls={_issued}/{_received}/{_played} leaks={_leaks}";
    internal static bool Pressed(bool use) => !use && PressSprint;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        WatchCasts(harmony);
        harmony.Patch(AccessTools.Method(Advanced("NativeHud"), "Draw"),
            postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveMeter)));
    }

    private static void TickScenario()
    {
        if (_language == Chinese && Fresh && Job == "None")
            SelectLanguage(true);
        ObserveGrip();
    }

    private static bool Fighter => _actor && _actor.IsOwner;
    private static bool Shell => _shell && _shell.IsOwner;
    private static bool Cook => _chef && _chef.IsOwner;
    private static int Struggle => (int)Read(State, "Struggle");
    private static double BoostUntil => (double)Read(State, "BoostUntil");
    private static byte Tier => (byte)Read(State, "HuntTier");
    private static byte CageRate => (byte)Read(State, "CageMultiplier");
    private static double HuntUntil => (double)Read(State, "HuntUntil");
    private static float Wait => (float)Read(State, "Wait");
    private static Vector3 _center;
    private static Vector3 Lane => _center + Vector3.left * 1.35f + Vector3.back * .66f;
    private static Vector3 Body(PlayerController player) => player.CharacterController.transform.position;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static int _f = -1, _sprint = -1, _release = -1, _taunts;
    internal static bool PressF => !_stopped && Time.frameCount == _f;
    internal static bool PressSprint => !_stopped && Time.frameCount == _sprint;
    internal static bool Release => !_stopped && Time.frameCount == _release;
    internal static Vector2 Move;
    internal static Vector2 Look => Time.frameCount == _lookFrame ? new Vector2(_lookInput, 0) : Vector2.zero;
    private static void Sprint() => _sprint = Time.frameCount + 1;
    private static int _tierFrames, _chefReady, _escapeSignals, _observedFrame = -1;

    internal static void ObserveTaunt(RatController rat)
    {
        if (!rat || !rat.IsOwner || _epoch == 0 || (rat != _actor && rat != _shell))
            return;
        // A host enters the native ServerRpc once for sending and again for local execution.
        if (Host && _observedFrame == Time.frameCount)
            return;
        _observedFrame = Time.frameCount;
        bool held = Holding(rat);
        Log($"nativeF actor={rat.NetworkObjectId} count={++_taunts} input={PressF} control={rat.CanControlCharacter()} held={held}");
        _badPacket |= !PressF || !rat.CanControlCharacter() || !held;
    }

    // Read a copy of each message. The two rats use native taunts exclusively.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "Sight":
                // A guest chef reports sightings, but neither of these two rats is a scout.
                _badPacket |= !GuestCooks || !Host || !SightPacket.Matches(packet, sender, Epoch, Game);
                break;
            case "Choice":
                _badPacket |= !GuestCooks || !Host || packet.Choice != 4 || !Game || sender != Game.ChefClientIdVar.Value ||
                    packet.Epoch != Epoch || _chefReady != 0;
                Log($"chefReady message={packet.Kind} bytes={packet.Bytes} sender={sender} choice={packet.Choice} epoch={packet.Epoch} count={++_chefReady}");
                break;
            case "State":
                bool match = ReadState(sender, packet, 0, hunger: true);
                string job = packet.Name("Job");
                // Only the ordinary guest is caged.
                byte rate = packet.Get<byte>("CageMultiplier");
                _badPacket |= rate != 0 && (rate != 2 || GuestCooks || !Shell || !match || job != "None");
                if (!match)
                    return;
                _frames++;
                byte level = packet.Get<byte>("HuntTier");
                int progress = packet.Get<int>("Struggle");
                bool ready = job == "Fighter" && packet.Get<float>("EscapeLock") == 0 && packet.Get<float>("Wait") == 0;
                _badPacket |= level > 1 || packet.Get<float>("TrapMeters") != -1 || packet.Get<int>("TaskProgress") != 0 ||
                    packet.Get<float>("Energy") != 0 ||
                    (job is not ("None" or "Fighter") && !(GuestCooks && job == "Chef" && packet.Name("Style") == "Hunter")) ||
                    progress < 0 || progress >= (ready ? FighterPresses : job == "Chef" ? 1 : 2);
                if (level == 1 && packet.Get<double>("HuntUntil") > 0)
                    _tierFrames++;
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Fighter", "cooldown", null, 45),
                    ("Fighter", "stamina", null, 4),
                    ("Fighter", "escape", null, FighterPresses),
                    ("Fighter", "stun", null, 10),
                    ("Hunter", "time", null, 20),
                    ("Hunter", "speed", null, 25),
                    ("Hunter", "pressure", null, 15),
                    ("Hunter", "interval", null, 30),
                    ("Hunter", "marker", null, 15),
                    ("Hunter", "{cooldown}", null, 30),
                    ("Mole", "{cooldown}", null, 30));
                _badPacket |= packet.Get<byte>("ChefCd") != 30;
                break;
            case "Signal" when packet.Role == "Fighter":
                // Only the remote Brawler receives the private escape deadline. The host uses the local callback.
                _badPacket |= Host || !Fighter || sender != NetworkManager.ServerClientId || packet.Epoch != Epoch ||
                    packet.Code != 1 || packet.DataBytes != sizeof(double) || ++_escapeSignals != 1;
                break;
            // Only a genuine grab can drive a tug. A floor snare or warden hold cannot substitute for it.
            case "Effect" when packet.Name("Kind") != "Tug":
                _badPacket |= Host || sender != NetworkManager.ServerClientId ||
                    packet.Name("Kind") is "Trap" or "Bowl" or "SnarePrompt" or "WardenEnd" or "WardenHold";
                break;
            case "Effect" when GuestCooks && Cook:
                ReadGuestPull(sender, packet);
                break;
            case "Effect":
                _badPacket = true;
                Log($"leaked pull to={Net.LocalClientId} count={++_leaks}");
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static Vector3 Floor(Vector3 at, float lift = .035f)
    {
        if (Physics.Raycast(new Vector3(at.x, 1.85f, at.z), Vector3.down, out var hit, 5f,
                LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * lift;
        throw new InvalidOperationException("no restaurant floor " + at);
    }

    // The stock chef capsule stays one skin width above a level floor. The rat's
    // .035 m spawn lift puts the chef inside the contact envelope by .045 m.
    private static Vector3 ChefFloor(Vector3 at)
    {
        var cc = _chef.CharacterController;
        return Floor(at, cc.height * .5f - cc.center.y + cc.skinWidth);
    }

    private static void Place(bool trail)
    {
        var start = Lane + Vector3.right * (trail ? 1.45f : 0);
        if (Cook)
        {
            var at = trail ? Lane : Lane + Vector3.right * 1.35f;
            var heading = trail ? Quaternion.LookRotation(Vector3.right) : Quaternion.identity;
            _chef.TeleportTo(ChefFloor(at), heading);
            // Look down the walking lane for the hunt. A level camera can clip every nearby print.
            _chef.CameraPositionTransform.localEulerAngles = trail ? new Vector3(40f, 0, 0) : Vector3.zero;
        }
        else if (Fighter)
            _actor.TeleportTo(Floor(start), Quaternion.Euler(0, trail ? 90f : 55f, 0));
        else
            _shell.TeleportTo(Floor(Lane + Vector3.right * .72f + Vector3.forward * 1.1f), Quaternion.LookRotation(Vector3.left));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static int Score(RatController rat, ScoreDataField_Rat field)
    {
        foreach (var record in Game.ScoreDatas)
            if (!record.IsChefData && record.ClientId == rat.OwnerClientId)
                return record.GetValue(field);
        return 0;
    }
    private static bool Owns(PlayerController who) => who && who.IsSpawned && who.IsOwner == who.IsControlled &&
        who.OwnerClientId == who.ControllingClientIdVar.Value && Game.GetControlledPlayerControllerForClient(who.OwnerClientId) == who;

    private static int _steps;
    private static float _native, _spent;
    private static bool _record;
    internal static void SprintStep(RatController rat, float before)
    {
        if (!_record || !Fighter || rat != _actor || !rat.IsSprinting || before <= 0 || before <= rat.SprintAmountVar.Value)
            return;
        _steps++;
        _native += Time.fixedDeltaTime / rat.Movement.SprintDuration;
        _spent += before - rat.SprintAmountVar.Value;
    }

    private static IEnumerable<Func<bool>> Meter(string label, byte tier)
    {
        yield return Gate(label + "-begin");
        if (Fighter)
        {
            _native = _spent = 0;
            _steps = 0;
            _record = true;
            Sprint();
            yield return Until(label + " native sprint", () => _steps >= 12, 3);
            _record = false;
            _release = Time.frameCount + 1;
            yield return Until(label + " sprint released", () => !_actor.IsSprinting, 3);
            Log($"sprint kind={label} tier={Tier} steps={_steps} native={_native:F6} actual={_spent:F6} ratio={_spent / _native:F4}");
            Require(label + " physical sprint multiplier", Fresh && Tier == tier && HuntUntil > Net.ServerTime.Time &&
                _native > 0 && Mathf.Abs(_spent / _native - (tier == 1 ? 1.15f : 1f)) < .005f);
        }
        yield return Gate(label + "-end");
    }

    private static Mesh Track => (Mesh)Read(Advanced("TrailView"), "_mesh");
    private static bool HasCageNotice()
    {
        var label = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Skill/CageMove")?.GetComponent<TextMeshProUGUI>();
        return Visible(label) && !label.isTextOverflowing && label.text == "Caged #1 · Hunger drain ×2";
    }

    private static IEnumerable<Func<bool>> Hunt()
    {
        Place(true);
        yield return Gate("track-lane");
        yield return Delay(.8f);
        int old = (int)Read(Advanced("TrailView"), "_count");
        Require("before hunt no trail mesh", !Track && Tier == 0 && CageRate == 0 && HuntUntil == 0 &&
            !Game.RatCage.CageDoorInteractable.IsOpenVar.Value);
        var from = Body(_actor);
        yield return Gate("walk");
        if (Fighter)
        {
            Move = Vector2.up;
            yield return Until("normal walk", () => Body(_actor).x - from.x > .9f, 3);
            Move = Vector2.zero;
        }
        yield return Until("walking rat reached host", () => Body(_actor).x - from.x > .5f &&
            (!Host || (int)Read(Advanced("TrailView"), "_count") > old), 5);
        yield return Gate("walked");
        double beforeShift = Net.ServerTime.Time;
        if (Host)
        {
            var camera = GameCamera.instance.Cam;
            var mid = camera.WorldToViewportPoint(Floor(from + Vector3.right * .5f, .008f));
            Log($"trailView eye={camera.transform.position:F3} pitch={camera.transform.eulerAngles.x:F2} fov={camera.fieldOfView:F2} mid={mid:F3} marks={Read(Advanced("TrailView"), "_count")}");
            Require("walking lane in chef view", mid.z > camera.nearClipPlane && mid.x is > 0 and < 1 && mid.y is > 0 and < 1);
            Sprint();
        }
        yield return Until("Shift hunt", () => Fresh && HuntUntil > Net.ServerTime.Time && Tier == 0);
        if (Host)
            yield return Until("visible trail mesh", () => Track && Track.vertexCount >= 4, 1);
        double stamp = HuntUntil;
        if (Host)
        {
            double observed = Net.ServerTime.Time;
            Log($"huntWindow before={beforeShift:R} observed={observed:R} until={stamp:R}");
            Require("twenty second hunt begins on Shift", stamp >= beforeShift + 20 && stamp <= observed + 20 &&
                observed - beforeShift < 1);
        }
        yield return Gate("hunt", stamp.ToString("R", Culture));
        int marks = (int)Read(Advanced("TrailView"), "_count");
        int vertices = Track ? Track.vertexCount : 0;
        bool footprint = false;
        if (Host && Track)
        {
            var points = Track.vertices;
            for (int i = 0; i + 3 < points.Length; i += 4)
            {
                var center = (points[i] + points[i + 2]) * .5f;
                if (Vector3.Dot((points[i + 1] - points[i]).normalized, Vector3.right) > .85f &&
                    Mathf.Abs(center.z - from.z) < .18f && center.x > from.x + .1f)
                    footprint = true;
            }
        }
        Log($"trail before={old} after={marks} vertices={vertices} forward={footprint} until={stamp:R} tier={Tier} walk={Body(_actor) - from:F3}");
        Require("one hunt and chef-only forward footprints", Roles.All(r => Data(r, "hunt") == stamp.ToString("R", Culture)) &&
            (Host ? marks > old && footprint && vertices % 4 == 0 && Wait > 0 : marks == 0 && !Track));
        Hud("tracking");
        foreach (var wait in Meter("baseline", 0))
            yield return wait;

        var cage = Game.RatCage;
        var door = cage.CageDoorInteractable;
        var grab = _shell.GetComponentInChildren<RatPickupInteractable>();
        int caught = Score(_shell, ScoreDataField_Rat.TimesTrapped);
        int saved = Score(_actor, ScoreDataField_Rat.RatsFreed);
        if (Host)
        {
            Require("native chef can grab", grab && grab.CanBeInteractedBy(_chef));
            grab.StartInteract(_chef);
        }
        yield return Until("holding ordinary mouse", () => _chef.HeldRat == _shell && _shell.IsHeldByChef);
        yield return Gate("held");
        if (Fighter)
        {
            Require("empty cage door available", door.CanBeInteractedBy(_actor));
            door.StartInteract(_actor);
        }
        yield return Until("normal door timer", () => door.IsOpenVar.Value);
        yield return Gate("open");
        if (Host)
        {
            float left = (float)Read(door, "openTimer");
            Require("native cage action before auto-close", left > 1 && cage.CanBeInteractedBy(_chef) && door.IsOpenVar.Value);
            cage.StartInteract(_chef);
            Log($"cage closeBefore={left:F3} after={Read(door, "openTimer")} open={door.IsOpenVar.Value}");
            Require("chef caging immediately closes open door", !door.IsOpenVar.Value && (float)Read(door, "openTimer") == 0);
        }
        yield return Until("live cage tier", () => !door.IsOpenVar.Value && !_chef.HeldRat && _shell.IsInCage() &&
            Fresh && Tier == 1 && CageRate == (Shell ? 2 : 0) && HasCageNotice() == Shell &&
            Score(_shell, ScoreDataField_Rat.TimesTrapped) == caught + 1);
        Log($"prison tier={Tier} until={HuntUntil:R} guestFrames={_tierFrames} score={Score(_shell, ScoreDataField_Rat.TimesTrapped)} cageMultiplier={CageRate}");
        Require("one caged rat raises live tier", HuntUntil == stamp && !_actor.IsInCage() && (Host || _tierFrames > 0));
        Hud("pressure");
        yield return Gate("pressure");
        if (Host)
        {
            float free = _actor.HungerAmountVar.Value, prisoner = _shell.HungerAmountVar.Value;
            yield return Delay(.85f);
            float a = free - _actor.HungerAmountVar.Value, b = prisoner - _shell.HungerAmountVar.Value;
            Log($"hunger free={a:F7} prisoner={b:F7} ratio={a / b:F4}");
            Require("first cage doubles drain without hunt pressure", b > 0 && Mathf.Abs(a / b - 1.15f / 2) < .02f);
        }
        foreach (var wait in Meter("pressure-cost", 1))
            yield return wait;
        if (Fighter)
        {
            Require("rescue available", door.CanBeInteractedBy(_actor));
            door.StartInteract(_actor);
        }
        yield return Until("native rescue credited", () => door.IsOpenVar.Value && Score(_actor, ScoreDataField_Rat.RatsFreed) == saved + 1);
        yield return Gate("rescued");
        if (Shell)
        {
            // Fixture placement after a genuine, scored unlock. Do not assume the open door itself removes the prisoner.
            _shell.TeleportTo(Floor(Lane + Vector3.forward * 1.1f), Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
        }
        yield return Until("tier returns to zero", () => !_shell.IsInCage() && Fresh && Tier == 0 &&
            CageRate == 0 && !HasCageNotice() && HuntUntil == stamp);
        Log($"rescued tier={Tier} until={HuntUntil:R} score={Score(_actor, ScoreDataField_Rat.RatsFreed)} cageMultiplier={CageRate}");
        Hud("released");
        Require("rescue lowers same active hunt", HuntUntil > Net.ServerTime.Time && Score(_actor, ScoreDataField_Rat.RatsFreed) == saved + 1);
        foreach (var wait in Meter("released", 0))
            yield return wait;
        yield return Until("natural hunt end", () => Fresh && Tier == 0 && HuntUntil == 0 && !door.IsOpenVar.Value, 24);
        Require("hunt expired without resetting session", Epoch == _epoch && Net.ServerTime.Time >= stamp - .2);
        yield return Gate("expired");
    }

    private static int Answer(string question)
    {
        var normal = Regex.Match(question, @"^(\d+)([x/+\-])(\d+) = \?$");
        var missing = Regex.Match(question, @"^\?\+(\d+) = (\d+)$");
        int Number(Group g) => int.Parse(g.Value, Culture);
        if (missing.Success)
            return Number(missing.Groups[2]) - Number(missing.Groups[1]);
        if (!normal.Success)
            throw new InvalidOperationException("unexpected computer text " + question);
        int a = Number(normal.Groups[1]), b = Number(normal.Groups[3]);
        return normal.Groups[2].Value switch
        {
            "x" => a * b,
            "/" when b > 0 && a % b == 0 => a / b,
            "+" => a + b,
            "-" => a - b,
            _ => throw new InvalidOperationException("invalid division " + question)
        };
    }

    private static IEnumerable<Func<bool>> Extra()
    {
        var pc = UnityEngine.Object.FindAnyObjectByType<Computer>();
        yield return Until("stock computer initialized", () => pc && pc.IsSpawned && pc.PuzzleTextVar.Value.Length > 0 &&
            pc.PuzzleText.text == pc.PuzzleTextVar.Value.ToString());
        string first = pc.PuzzleText.text;
        bool playable = Game.GoalIsActive(GameGoal.HackComputer);
        yield return Gate("computer", first + "|" + playable);
        Require("synchronized computer text", Roles.All(r => Data(r, "computer") == first + "|" + playable) && Answer(first) >= 0);
        if (Host)
        {
            Log($"computer generated={string.Join(" | ", pc.Puzzles.Select(p => p.GetText()))} active={playable}");
            Require("original difficulty with valid mixed questions", pc.Puzzles.Count == GameDifficultySettings.Current.ComputerPuzzleCount &&
                pc.Puzzles.Any(p => p.GetText().Contains("x")) && pc.Puzzles.Any(p => p.GetText().Contains("/")) &&
                pc.Puzzles[0].GetText() == first &&
                pc.Puzzles.All(p => Answer(p.GetText()) == p.Result));
        }
        if (playable)
        {
            var digits = pc.GetComponentsInChildren<NumpadInteractable>().ToDictionary(k => k.GetComponentInChildren<TextMeshPro>().text);
            var enter = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>().Single(k => k.SpecialKey == ComputerSpecialKey.Submit);
            if (Shell)
            {
                Require("native computer key permitted", digits["0"].CanBeInteractedBy(_shell) && enter.CanBeInteractedBy(_shell));
                digits["0"].StartInteract(_shell);
            }
            yield return Until("wake keyboard", () => pc.IsBeingHackedVar.Value);
            int count = GameDifficultySettings.Current.ComputerPuzzleCount;
            for (int i = 0; i < count; i++)
            {
                yield return Until("question visible", () => pc.CurrentPuzzleIndexVar.Value == i && pc.PuzzleText.text == pc.PuzzleTextVar.Value.ToString());
                string question = pc.PuzzleText.text;
                string answer = Answer(question).ToString(Culture);
                yield return Gate("question-" + i, question);
                Require("same question " + i, Roles.All(r => Data(r, "question-" + i) == question));
                if (Shell)
                    foreach (var c in answer)
                        digits[c.ToString()].StartInteract(_shell);
                yield return Until("replicated digits", () => pc.CurrentInputVar.Value.ToString() == answer);
                yield return Gate("submit-" + i);
                if (Shell)
                    enter.StartInteract(_shell);
                yield return Until("native answer check", () => pc.CurrentPuzzleIndexVar.Value == i + 1 && pc.CurrentInputVar.Value.Length == 0);
                yield return Delay(.18f);
                Log($"answer index={i} question=[{question}] digits={answer}");
            }
            yield return Until("computer completed", () => pc.IsCompleted);
            Require("native computer completion", !Host || pc.CompletedBy == _shell);
        }
        yield return Gate("pc-done");
        if (Host)
        {
            var door = UnityEngine.Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
                .FirstOrDefault(d => d && d.IsSpawned && !d.IsOpenVar.Value && d.CanBeInteractedBy(_shell));
            Put("room-door", door ? door.NetworkObjectId + "|" + door.NetworkBehaviourId : "none");
        }
        yield return Until("door choice", () => Has("host-room-door"));
        var path = Data("host", "room-door");
        if (path == "none")
        {
            Log("roomDoor unavailable no unlocked big door");
            yield break;
        }
        var d = UnityEngine.Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
            .Single(item => item && item.IsSpawned && item.NetworkObjectId + "|" + item.NetworkBehaviourId == path);
        Require("ordinary door unlocked", !d.IsOpenVar.Value && d.CanBeInteractedBy(_shell));
        yield return Gate("normal-opening");
        if (Shell)
            d.StartInteract(_shell);
        yield return Until("small door opening", () => d.IsOpenVar.Value && Mathf.Abs(d.OpenAmountVar.Value) == d.SmallOpenAmount);
        yield return Delay(.45f);
        var angle = d.transform.localRotation;
        yield return Gate("normal-closing");
        if (Shell)
            d.StartInteract(_shell);
        yield return Until("small door closing", () => !d.IsOpenVar.Value && d.OpenAmountVar.Value == 0 &&
            Quaternion.Angle(d.transform.localRotation, Quaternion.identity) < 1);
        float degrees = Quaternion.Angle(angle, d.transform.localRotation);
        Log($"roomDoor id={path} openedAndClosed={degrees:F3}");
        Require("ordinary rat closes stock room door", degrees > d.SmallOpenAmount * .6f);
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        _epoch = Epoch;
        _chef = Game.ChefControllers.Single();
        var me = Game.GetControlledPlayerController();
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Require("host disables cage timing and traps without changing guest presets",
            config.TryGetEntry<bool>("Match", "CageCheck", out var timing) && (bool)timing.DefaultValue && timing.Value == !Host &&
            config.TryGetEntry<bool>("Match", "Traps", out var traps) && traps.Value == !Host &&
            Convert.ToUInt16(Read(State, "Features")) == 0 && Convert.ToUInt16(Read(_session, "Features")) == 0 &&
            (float)Read(State, "TrapMeters") == -1);
        Require("Tarot and Gambler default on but stay out of Rush",
            config.TryGetEntry<bool>("tarot", "Enabled", out var tarot) && (bool)tarot.DefaultValue && !tarot.Value &&
            config.TryGetEntry<bool>("gambler", "Enabled", out var gambler) && (bool)gambler.DefaultValue && !gambler.Value);
        bool PresetNumber(string role, string key, int expected, int guest)
        {
            var entry = RoleBook.Number(role, key);
            return (int)entry.DefaultValue == expected && entry.Value == (Host ? expected : guest);
        }
        bool LiveNumber(string role, string key, int expected, int guest) =>
            PresetNumber(role, key, expected, guest) && RoleNumber(role, key, null) == expected;
        string[] retiredSkills =
        {
            "GambleRange", "GambleSeconds", "GambleCooldown", "FighterTugs", "DuelStunTenths",
            "FighterCd", "Stamina", "GunRecallCd", "HuntSeconds", "HuntSpeed", "HuntPressure"
        };
        Require("card settings follow the host",
            retiredSkills.All(key => !config.TryGetEntry<int>("Skills", key, out _)) &&
            PresetNumber("tarot", "cooldown", 30, 19) && PresetNumber("gambler", "range", 6, 3) &&
            PresetNumber("gambler", "time", 6, 2) && PresetNumber("gambler", "cooldown", 30, 17));
        Require("fighter and duel settings follow the host",
            LiveNumber("fighter", "escape", FighterPresses, 6) && PresetNumber("gunslinger", "stun", 15, 30));
        Log($"tugSettings required={RoleNumber("fighter", "escape", null)} cooldown={RoleNumber("fighter", "cooldown", null)} stamina={RoleNumber("fighter", "stamina", null)} " +
            $"duelStunTenths={(int)RoleBook.Number("gunslinger", "stun").DefaultValue}");
        Require("Hunter Fighter versus setup", _epoch != 0 && Game.GameModeVar.Value == GameMode.Versus &&
            !Game.InTestModeVar.Value && me && me.IsControlled && me.IsOwner && me.CanControlCharacter() &&
            (_chef.OwnerClientId != 0) == GuestCooks && !_chef.IsBotVar.Value && !Paired && Id("MoleOwnerPlusOne") == 0 &&
            (Cook ? Job == "Chef" && Read(State, "Style").ToString() == "Hunter" : Job is "Fighter" or "None") &&
            RoleNumber("fighter", "cooldown", null) == 45 && RoleNumber("fighter", "stamina", null) == 4 &&
            RoleNumber("fighter", "escape", null) == FighterPresses &&
            (int)RoleBook.Number("gunslinger", "recall-cooldown").DefaultValue == 90 &&
            (double)Read(State, "GunRecallUntil") == 0 && CageRate == 0 &&
            LiveNumber("hunter", "time", 20, 7) && LiveNumber("hunter", "speed", 25, 19) &&
            LiveNumber("hunter", "pressure", 15, 3) && Tuned("ChefCd") == 30);
        Log($"huntSettings seconds={RoleNumber("hunter", "time", null)} speed={RoleNumber("hunter", "speed", null)} pressure={RoleNumber("hunter", "pressure", null)}");
        yield return Gate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        RatController Rat(string job)
        {
            var seat = Roles.Select(r => Data(r, "seat").Split('|')).Single(s => s[1] == job);
            return Game.RatControllers.Single(r => r && r.IsSpawned && r.OwnerClientId == ulong.Parse(seat[0], Culture) &&
                r.NetworkObjectId == ulong.Parse(seat[2], Culture));
        }
        _actor = Rat("Fighter");
        _shell = Rat("None");
        var identity = $"{Epoch}|{_chef.NetworkObjectId}/{_chef.OwnerClientId}|{_actor.NetworkObjectId}/{_actor.OwnerClientId}|{_shell.NetworkObjectId}/{_shell.OwnerClientId}|{Read(State, "Layout")}|{_modules}";
        Log($"match epoch={_epoch} local={Net.LocalClientId} job={Job} actor={me.NetworkObjectId} identity={identity}");
        if (Host)
        {
            var spawn = Game.GetChefSpawnPoint().position;
            Put("anchor", spawn.x.ToString("R", Culture) + "|" + spawn.z.ToString("R", Culture));
        }
        yield return Gate("identity", identity);
        Require("same epoch bodies owners layout and modules", Roles.All(r => Data(r, "identity") == identity) &&
            Owns(_chef) && Owns(_actor) && Owns(_shell) && Id("Actor") == me.NetworkObjectId && _language == (Shell ? "English" : Chinese));
        var anchor = Data("host", "anchor").Split('|');
        _center = Floor(new Vector3(float.Parse(anchor[0], Culture), 0, float.Parse(anchor[1], Culture)));
        Voice("initial");
        Place(false);
        yield return Gate("seated");
        yield return Delay(.8f);
        foreach (var wait in Pulls())
            yield return wait;
        if (!GuestCooks)
        {
            foreach (var wait in Hunt())
                yield return wait;
            foreach (var wait in Extra())
                yield return wait;
        }
        Voice("final");
        Require("remote outcome and ownership retained", Owns(_chef) && Owns(_actor) && Owns(_shell) && _epoch == Epoch &&
            Fresh && !_badPacket && _leaks == 0 && Receipt(TotalPulls) && _chefReady == (Host && GuestCooks ? 1 : 0) &&
            _escapeSignals == (Fighter && !Host ? 1 : 0) &&
            _taunts == (Fighter ? OpeningPulls * 2 + FighterPresses + 2 : Shell ? 11 : 0) &&
            (Host ? _frames == 0 : _frames > 0 && (GuestCooks || _tierFrames > 0)));
    }
}

[HarmonyPatch]
internal static class MeterObserver
{
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintEnded))]
    private static void Release(ref bool __result) => __result |= TrioProbe.Release;

    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Before(RatController __instance, out float __state) =>
        __state = __instance.IsSpawned && __instance.IsOwner ? __instance.SprintAmountVar.Value : 0;

    [HarmonyPostfix, HarmonyAfter("ratlab.advanced"), HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void After(RatController __instance, float __state) => TrioProbe.SprintStep(__instance, __state);
}
