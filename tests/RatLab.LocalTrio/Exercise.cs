using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Local";
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"epoch={Epoch} job={Job} fresh={Fresh} frames={_frames} paired={Paired} dropped={_dropped}";
    private static string Outcome => $"epoch={_epoch} frames={_frames} dropped={_dropped} reports={_reports} echoes={_echoes}";
    private static int _releaseAt = -1;
    private static bool _watchGrip, _recruitPressed, _releasePressed;
    private static bool HoldingShell => _chef.HeldRat == _shell && _shell.IsHeldByChef &&
        _shell.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
    internal static bool Pressed(bool use)
    {
        bool pressed = use ? !_stopped && Time.frameCount == _releaseAt : PressSprint;
        if (pressed && Host && _watchGrip && !(use ? _releasePressed : _recruitPressed))
        {
            if (use)
                _releasePressed = true;
            else
                _recruitPressed = true;
            Log($"recruitInput key={(use ? "E" : "Shift")} held={HoldingShell}");
        }
        return pressed;
    }

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        if (args.Contains("-trio-marks"))
            InstallMarks(harmony, args.Contains("-trio-miss"));
    }

    private static void TickScenario()
    {
        if (!Host && _language == Chinese && Fresh && Job == "None")
            SelectLanguage(true);
        if (_watchGrip && !_releasePressed && !HoldingShell)
            throw new InvalidOperationException("Shepherd lost the rat before manual release.");
        TrackTurn();
        WatchPrivacy();
    }

    static partial void FinishScenario()
    {
        Require("turn samples recorded", _turnIndex == TurnTimes.Length);
        Require("received pilot heading converged with actual pilot camera", !_eyeMismatch);
    }

    private static bool Pilot => _actor && _actor.IsOwner;
    private static bool Shell => _shell && _shell.IsOwner;
    private static int _f = -1, _sprint = -1, _taunts, _puppetRequests, _reports, _echoes, _dropped, _wornFrames, _moleFrames;
    private static bool _drop;
    private static Vector3 _center, _forward;
    private static string _pilotPeer;
    private static bool _eyeMismatch;
    internal static bool PressF => !_stopped && Time.frameCount == _f;
    internal static bool PressSprint => !_stopped && Time.frameCount == _sprint;
    internal static Vector2 Move, Look;
    private static void Taunt() => _f = Time.frameCount + 1;
    private static void Sprint() => _sprint = Time.frameCount + 1;
    internal static void ObserveTaunt(RatController rat)
    {
        if (rat && rat.IsOwner && _epoch != 0)
        {
            _taunts++;
            if (Shell && _markPhase == 2 && !_testingHunger)
            {
                bool behind = GameCamera.instance.Cam.WorldToViewportPoint(_actor.CharacterController.bounds.center).z < -.1f;
                _badPacket |= !behind;
                Mark($"view target={_actor.NetworkObjectId} behind={behind} mole={rat.NetworkObjectId} xyz={PointKey(Body(rat))}");
            }
            Log($"nativeF actor={rat.NetworkObjectId} count={_taunts} canControl={rat.CanControlCharacter()}");
        }
    }

    // Inspect an independent copy. The only fault injected is a short pause in the shell's inbound Match states.
    private static bool Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "State":
                if (!ReadState(sender, packet, 16))
                    return true;
                if (_drop && Shell && packet.Epoch == _epoch)
                {
                    _dropped++;
                    return false;
                }
                _frames++;
                _badPacket |= packet.Get<int>("TaskProgress") != 0 || packet.Get<double>("HuntUntil") != 0 ||
                    packet.Get<byte>("HuntTier") != 0 || packet.Get<float>("TrapMeters") != -1;
                if (_actor && _shell)
                {
                    if (packet.Get<ulong>("PuppetActor") == _actor.NetworkObjectId && packet.Get<ulong>("PuppetShell") == _shell.NetworkObjectId)
                        _wornFrames++;
                    if (packet.Get<ulong>("MoleOwnerPlusOne") == _shell.OwnerClientId + 1 && packet.Name("Job") == (Shell ? "Mole" : "Puppeteer"))
                        _moleFrames++;
                }
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Puppeteer", "cost", "PuppetCost", 5),
                    ("Puppeteer", "drain", "PuppetDrainTenths", 10),
                    ("Puppeteer", "cooldown", "PuppetCd", 20),
                    ("Shepherd", "swap", "MoleSwapTenths", 30),
                    ("Shepherd", "boost", "MoleBoost", 25),
                    ("Shepherd", "report-cd", null, ReportSeconds));
                break;
            case "Press" when packet.Role == "Puppeteer":
                ulong target = packet.Get<ulong>("TargetPlusOne");
                _puppetRequests++;
                _badPacket |= !Host || !_actor || !_shell || sender != _actor.OwnerClientId || packet.Epoch != _epoch ||
                    _puppetRequests != 1 || target != _shell.NetworkObjectId + 1 ||
                    packet.Get<double>("At") is not (>= 0 and < double.PositiveInfinity);
                Log($"puppetRequest bytes={packet.Bytes} epoch={packet.Epoch} sender={sender} targetPlusOne={target}");
                break;
            case "Away":
                _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch != _epoch ||
                    !_shell || packet.AwayBody != _shell.NetworkObjectId;
                break;
            case "Report":
                ulong body = packet.Get<ulong>("Actor");
                float yaw = packet.Get<float>("Yaw"), pitch = packet.Get<float>("Pitch"), distance = packet.Get<float>("Distance");
                float fov = packet.Get<float>("Fov"), aspect = packet.Get<float>("Aspect");
                bool ok = Host && _shell && sender == _shell.OwnerClientId && packet.Epoch == _epoch &&
                    body == _shell.NetworkObjectId && yaw is >= 0f and < 360f && pitch is >= -90f and <= 90f &&
                    distance == 0f && fov is > 0f and <= 120f && aspect is >= .2f and <= 5;
                _reports++;
                _badPacket |= !ok;
                Log($"report bytes={packet.Bytes} epoch={packet.Epoch} sender={sender} actor={body} yaw={yaw:F3} pitch={pitch:F3} distance={distance:F3} fov={fov:F3} aspect={aspect:F3} valid={ok}");
                break;
            case "Signal" when _marks || packet.Role == "Mole":
                ReceivedSignal(sender, packet);
                break;
            case "Refuse" when _miss:
                ReceivedHungry(sender, packet);
                break;
            case "Effect":
                if (packet.Name("Kind") is "Echo" or "ShepherdJump" or "SnarePrompt" or "WardenEnd" or "WardenHold")
                {
                    _echoes++;
                    Unexpected(packet, sender);
                }
                else if (_marks && packet.Name("Kind") == "MoleMark")
                    ReceivedMark(sender, packet);
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
        return true;
    }

    private static Vector3 Floor(Vector3 at)
    {
        if (Physics.Raycast(new Vector3(at.x, 1.85f, at.z), Vector3.down, out var hit, 5f,
                LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * .035f;
        throw new InvalidOperationException("no restaurant floor " + at);
    }
    private static Vector3 Body(PlayerController player) => player.CharacterController.transform.position;
    private static void SetChef(Vector3 at, Vector3 aim)
    {
        float feet = _chef.CharacterController.height * .5f - _chef.CharacterController.center.y;
        var heading = Vector3.ProjectOnPlane(aim - at, Vector3.up);
        _chef.TeleportTo(at + Vector3.up * feet, Quaternion.LookRotation(heading));
        _chef.CameraPositionTransform.localEulerAngles = new Vector3(
            Mathf.Clamp(Mathf.Atan2(at.y + 1.48f - aim.y, heading.magnitude) * Mathf.Rad2Deg, -65f, 70f), 0, 0);
    }
    private static void Place(bool report)
    {
        var cook = Floor(report ? _center + Vector3.left * 1.35f : _center - _forward * .55f);
        var a = Floor(report ? _center + Vector3.right * 1.4f + Vector3.back * .66f : _center + _forward);
        // Same as CardsTarot: two 0.10 m radii with a 0.02 m gap.
        var s = Floor(report ? cook + Vector3.ProjectOnPlane(a - cook, Vector3.up).normalized * .95f :
            a - _forward * .22f);
        if (Host)
            SetChef(cook, a + Vector3.up * .07f);
        else if (Pilot)
            _actor.TeleportTo(a, Quaternion.LookRotation(s - a + Vector3.up * .005f));
        else if (Shell)
            _shell.TeleportTo(s, Quaternion.LookRotation(a - s - Vector3.up * .01f));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Log($"place report={report} chef={cook:F3} pilot={a:F3} shell={s:F3}");
    }
    private static bool Masked => _shell.RatAnimation.RatRenderers.Count > 0 &&
        _shell.RatAnimation.RatRenderers.All(r => r && r.forceRenderingOff);
    private static bool PairOn => Fresh && Paired && Id("PuppetActor") == _actor.NetworkObjectId &&
        Id("PuppetShell") == _shell.NetworkObjectId && (RatController)Read(_puppet, "Actor") == _actor &&
        (RatController)Read(_puppet, "Shell") == _shell;
    private static bool PairOff => !Paired && !Masked && Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null;
    private static bool Controls(PlayerController who) => who && who.IsSpawned &&
        who.IsControlled == who.IsOwner && who.OwnerClientId == who.ControllingClientIdVar.Value &&
        Game.GetControlledPlayerControllerForClient(who.OwnerClientId) == who;
    private static void Ownership(string label)
    {
        Require(label + " owners preserved", Controls(_chef) && Controls(_actor) && Controls(_shell) &&
            Game.GetControlledPlayerController().NetworkObjectId == Id("Actor") &&
            Game.GetControlledPlayerController().OwnerClientId == Net.LocalClientId && Epoch == _epoch);
    }
    private static void CameraCheck(string label, bool followPilot)
    {
        if (Host)
            return;
        var who = followPilot || Pilot ? _actor : _shell;
        var other = who == _actor ? _shell : _actor;
        var camera = GameCamera.instance.Cam;
        var reference = Shell && followPilot ? _pilotHeading : who.FirstPersonCameraPosition.forward;
        float yawError = Vector3.Angle(camera.transform.forward, reference);
        float otherError = Vector3.Angle(camera.transform.forward, other.FirstPersonCameraPosition.forward);
        float eyeError = Vector3.Distance(camera.transform.position, who.FirstPersonCameraPosition.position);
        Log($"view stage={label} follows={who.NetworkObjectId} own={Id("Actor")} angle={yawError:F3} otherAngle={otherError:F3} eyeError={eyeError:F3} fov={camera.fieldOfView:F2} mask={camera.cullingMask} control={Game.GetControlledPlayerController().CanControlCharacter()}");
        Require(label + " first-person camera follows correct body", who.InFirstPersonVar.Value &&
            !GameCamera.instance.InFreeModeOrEndOfGame && camera.cullingMask != 0 && yawError < 6f &&
            (!Shell || !followPilot || otherError > 35f) && eyeError < .24f);
    }

    // Only the initial placement waits for the stock eye to settle. While moving we compare the
    // shell's camera directly with the live owner's view, even if NGO is still interpolating the eye.
    private static IEnumerable<Func<bool>> ReplicatedEye(string phase)
    {
        string key = "eye-" + phase;
        var cam = GameCamera.instance.Cam;
        var direction = cam.transform.forward;
        yield return Gate(key, string.Join("|", new[] { direction.x, direction.y, direction.z }
            .Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
        var values = Data(_pilotPeer, key).Split('|').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var reference = new Vector3(values[0], values[1], values[2]);
        _pilotHeading = reference;
        float Error() => Vector3.Angle(reference, _actor.FirstPersonCameraPosition.forward);
        float start = Now, initial = Error();
        if (phase == "before")
            yield return Until("initial placement replication", () => Error() < 4f || Now - start > 6f, 9f);
        var error = Error();
        float cameraError = Vector3.Angle(reference, cam.transform.forward);
        Log($"syncView stage={phase} initial={initial:F2} elapsed={Now - start:F3} replicaError={error:F3} cameraError={cameraError:F3} target={reference:F3} replica={_actor.FirstPersonCameraPosition.forward:F3} shell={_shell.FirstPersonCameraPosition.forward:F3}");
        if ((Pilot || (Shell && PairOn)) && cameraError >= 6f)
            _eyeMismatch = true;
        yield return Gate(key + "-sampled");
    }
    private static void PairCheck(string label)
    {
        Ownership(label);
        Require(label + " both network bodies and borrowed shell", PairOn && Masked &&
            Vector3.Distance(Body(_actor), Body(_shell)) < .12f && (Host || _wornFrames > 0));
        Require(label + " only pilot and chef retain character input", _actor.CanControlCharacter() == Pilot &&
            !_shell.CanControlCharacter() && _chef.CanControlCharacter() == Host);
        CameraCheck(label, true);
        Voice(label);
        Hud(label);
    }
    private static AlertMessageElement Pin() => Canvas.GetScreen<GameScreen>().AlertMessageParent
        .GetComponentsInChildren<AlertMessageElement>().FirstOrDefault(a => a && a.isActiveAndEnabled && a.Id == "ratlab-echo-" + MarkTarget.NetworkObjectId);

    // Local runs one real chef and two rats. Check the real draw before staging the skill exercise.
    private static void StageShepherd()
    {
        var shepherd = Enum.Parse(Advanced("ChefStyle"), "Shepherd");
        var choices = ((IEnumerable)Read(Advanced("JobDraw"), "Styles")).Cast<object>().ToArray();
        Require("only Shepherd enabled", choices.Contains(shepherd) && choices.All(style =>
            RoleBook.Switch(style.ToString()).Value == style.Equals(shepherd)));

        var styles = (IDictionary)Read(Advanced("ChefSkills"), "_styles");
        Require("two rats exclude the sole enabled style", Host && Net.IsHost && !Game.UseSteamNetwork &&
            _epoch != 0 && Fresh && Job == "Chef" && _chef.IsOwner && _chef.OwnerClientId == Net.LocalClientId &&
            Game.RatControllers.Count == 2 && Net.ConnectedClientsIds.Count == 3 &&
            styles.Count == 1 && styles[Net.LocalClientId]?.ToString() == "None" &&
            Read(State, "Style").ToString() == "None" && !(bool)Read(Advanced("ChefChoice"), "CanChange"));

        // Change only this round's host assignment. Wait for the normal frame, leaving input and RPCs intact.
        styles[Net.LocalClientId] = shepherd;
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        _epoch = Epoch;
        _chef = Game.ChefControllers.Single();
        if (Host)
        {
            StageShepherd();
            yield return Until("fixed Shepherd frame", () =>
                Fresh && Epoch == _epoch && Read(State, "Style").ToString() == "Shepherd");
            Log($"style-fixture epoch={_epoch} rats=2 enabled=Shepherd drawn=None fixed=Shepherd");
        }
        var me = Game.GetControlledPlayerController();
        Require("ordinary versus with local input", _epoch != 0 && me && me.IsOwner && me.IsControlled && me.CanControlCharacter() &&
            Game.GameModeVar.Value == GameMode.Versus && !Game.InTestModeVar.Value && _chef.OwnerClientId == 0 &&
            Id("MoleOwnerPlusOne") == 0 && !Paired && (Host ? Job == "Chef" && Read(State, "Style").ToString() == "Shepherd" :
                Job is "None" or "Puppeteer"));
        int layout = (int)Read(State, "Layout");
        Require("shuffled layout and no hunt or trap", (layout >> 3) is >= 1 and <= 384 && (layout & 7) is >= 1 and <= 6 &&
            Convert.ToUInt16(Read(State, "Features")) == 16 && Convert.ToUInt16(Read(_session, "Features")) == 16 &&
            (int)Read(State, "TaskProgress") == 0 &&
            (double)Read(State, "HuntUntil") == 0 && (double)Read(State, "GunRecallUntil") == 0 &&
            (byte)Read(State, "CageMultiplier") == 0 &&
            RoleNumber("Puppeteer", "cooldown", "PuppetCd") == 20 &&
            RoleNumber("Shepherd", "swap", "MoleSwapTenths") == 30 &&
            RoleNumber("Shepherd", "report-cd", null) == ReportSeconds &&
            (byte)Read(State, "HuntTier") == 0 && (float)Read(State, "TrapMeters") == -1);
        yield return Gate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        var seats = Roles.Select(role => Data(role, "seat").Split('|')).ToArray();
        RatController Rat(string job)
        {
            var seat = seats.Single(s => s[1] == job);
            return Game.RatControllers.Single(r => r && r.IsSpawned && r.NetworkObjectId == ulong.Parse(seat[2]) &&
                r.OwnerClientId == ulong.Parse(seat[0]));
        }
        _actor = Rat("Puppeteer");
        _shell = Rat("None");
        _pilotPeer = Roles.Single(r => Data(r, "seat").Split('|')[1] == "Puppeteer");
        Require("language follows the assigned seat", _language == (Shell ? "English" : Chinese));
        Ownership("initial");
        Voice("initial");
        string match = $"{_epoch}|{_chef.NetworkObjectId}/{_chef.OwnerClientId}|{_actor.NetworkObjectId}/{_actor.OwnerClientId}|{_shell.NetworkObjectId}/{_shell.OwnerClientId}|{Read(State, "Layout")}|{_modules}";
        Log($"match epoch={_epoch} local={Net.LocalClientId} job={Job} actor={me.NetworkObjectId} identity={match}");
        if (Host)
        {
            var spawn = Game.GetChefSpawnPoint();
            var dir = Vector3.ProjectOnPlane(spawn.forward, Vector3.up).normalized;
            if (dir.sqrMagnitude < .5f)
                dir = Vector3.forward;
            Put("anchor", string.Join("|", new[] { spawn.position.x, spawn.position.z, dir.x, dir.z }.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
        }
        yield return Gate("identity", match);
        Require("same epoch bodies owners layout and modules", Roles.All(r => Data(r, "identity") == match));
        var q = Data("host", "anchor").Split('|').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        _center = Floor(new Vector3(q[0], 0, q[1]));
        _forward = new Vector3(q[2], 0, q[3]);
        Place(false);
        yield return Gate("placed");
        yield return Delay(1f);
        float apart = Vector3.Distance(_actor.CharacterController.bounds.center, _shell.CharacterController.bounds.center);
        Log($"ready separation={apart:F3} pilot={Body(_actor):F3} shell={Body(_shell):F3} chef={Body(_chef):F3}");
        Require("independent bodies within native reach", apart is >= .2f and <= .25f && PairOff && Fresh &&
            _actor.CanControlCharacter() == Pilot && _shell.CanControlCharacter() == Shell);
        if (Pilot)
        {
            var eye = _actor.FirstPersonCameraPosition;
            var hitbox = _shell.GetComponentsInChildren<Collider>().First(c =>
                c.enabled && c.gameObject.activeInHierarchy && c.CompareTag("GunHitbox"));
            var view = Read(Advanced("RoleRuntime"), "View");
            bool Selected() => ReferenceEquals(Read(view, "Target"), _shell.NetworkObject);
            bool Hit() => hitbox.Raycast(new Ray(eye.position, eye.forward), out _, _actor.MaxInteractDistance);

            // Read the real per-frame preview twice without spending the single native F press.
            eye.rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, _forward));
            yield return Delay(.2f);
            Require("puppet ignores the off-axis partner", !Hit() && !Selected());
            eye.LookAt(hitbox.bounds.center);
            yield return Delay(.2f);
            Require("puppet selects the aimed partner", Hit() && Selected());
        }
        foreach (var wait in ReplicatedEye("before"))
            yield return wait;
        CameraCheck("before", false);
        Hud("before");
        yield return Gate("armed");
        if (Pilot)
            Taunt();
        yield return Until("network puppet", () => PairOn && Masked);
        yield return Delay(.55f);
        PairCheck("worn");
        Require("one native cast", _taunts == (Pilot ? 1 : 0) && _puppetRequests == (Host ? 1 : 0));
        if (Pilot)
            Require("host charged cooldown", (float)Read(State, "Cooldown") == 20f && (float)Read(State, "Wait") > 0);
        yield return Gate("worn");
        var from = Body(_actor);
        var initialDirection = _actor.FirstPersonCameraPosition.forward;
        var before = _shell.FirstPersonCameraPosition.forward;
        _turnFrame = Time.frameCount;
        if (Pilot)
        {
            _actor.FirstPersonCameraPosition.rotation = Quaternion.AngleAxis(35f, Vector3.up) * _actor.FirstPersonCameraPosition.rotation;
            Move = Vector2.up;
        }
        if (Shell)
        {
            Move = Vector2.down;
            Look = new Vector2(10f, 4f);
            Taunt();
            Sprint();
        }
        yield return Delay(.19f);
        Move = Look = Vector2.zero;
        yield return Gate("moved");
        yield return Until("measured first second", () => _turnIndex == TurnTimes.Length, 6);
        float moved = Vector3.Distance(from, Body(_actor));
        foreach (var wait in ReplicatedEye("moving"))
            yield return wait;
        float turned = Vector3.Angle(initialDirection, _actor.FirstPersonCameraPosition.forward);
        Log($"motion moved={moved:F3} turned={turned:F2} shellTurn={Vector3.Angle(before, _shell.FirstPersonCameraPosition.forward):F2} ownF={_taunts}");
        Require("remote pilot moved and turned", moved > .025f && (!Pilot || turned is > 20 and < 55));
        Require("shell cannot sprint turn or taunt", !_shell.IsSprinting && _taunts == (Pilot ? 1 : 0) &&
            (!Shell || Vector3.Angle(before, _shell.FirstPersonCameraPosition.forward) < 3f));
        PairCheck("moving");
        yield return Gate("moving");
        if (Shell)
        {
            _drop = true;
            float begin = Now;
            yield return Until("stale snapshot", () => !Fresh && PairOff && _shell.CanControlCharacter(), 7);
            yield return Delay(.45f);
            Log($"stale delta={Now - begin:F3} age={Time.unscaledTime - (float)Read(_local, "_receivedAt"):F3} skipped={_dropped}");
            Require("stale frame frees only local controls", !Fresh && PairOff && Epoch == _epoch && _dropped > 0 &&
                Time.unscaledTime - (float)Read(_local, "_receivedAt") >= 1.6f && _shell.CanControlCharacter());
            CameraCheck("stale", false);
            Voice("stale");
            Hud("stale");
        }
        yield return Gate("expired");
        if (!Shell)
            Require("other peers stayed paired throughout loss", PairOn);
        _drop = false;
        yield return Until("pair resynchronization", () => PairOn && Masked);
        yield return Delay(.45f);
        PairCheck("resumed");
        yield return Gate("caught-ready");
        if (Host)
        {
            var grab = _actor.GetComponentInChildren<RatPickupInteractable>();
            Require("chef invokes pilot's original grab RPC", grab && grab.IsSpawned && grab.Rat == _actor && !_chef.IsHoldingItem);
            grab.PickUpRatServerRpc(new NetworkBehaviourReference(_actor), new NetworkBehaviourReference(_chef));
        }
        yield return Until("grab outer shell", () => PairOff && _chef.HeldRat == _shell && _shell.IsHeldByChef &&
            Id("PuppetActor") == 0 && Id("PuppetShell") == 0);
        yield return Delay(.55f);
        Ownership("caught");
        Require("grab hit outer shell and restored controls", !_actor.IsHeldByChef && _chef.HeldRat == _shell &&
            _shell.CanControlCharacter() == Shell && !Masked && !_shell.InFirstPersonVar.Value);
        Voice("caught");
        Hud("caught");
        if (Shell)
        {
            var camera = GameCamera.instance.Cam;
            var offset = _shell.AllVisuals.position - camera.transform.position;
            float error = Vector3.Angle(camera.transform.forward, offset);
            Log($"heldView distance={offset.magnitude:F3} angle={error:F3} fov={camera.fieldOfView:F2} nativeFov={GameCamera.instance.RatFov:F2}");
            Require("native held third-person camera", !GameCamera.instance.InFreeModeOrEndOfGame &&
                camera.cullingMask != 0 && offset.magnitude > .08f && error < 8f &&
                Mathf.Abs(camera.fieldOfView - GameCamera.instance.RatFov) < .5f);
        }
        _watchGrip = true;
        yield return Gate("caught");
        if (Host)
            Sprint();
        bool Recruited() => Fresh && PairOff && Epoch == _epoch && Id("MoleOwnerPlusOne") == _shell.OwnerClientId + 1 &&
            (Host ? Job == "Chef" : _moleFrames > 0 && Job == (Shell ? "Mole" : "Puppeteer"));
        yield return Until("recruited while held", () => HoldingShell && Recruited());
        yield return Delay(.65f);
        Ownership("recruited");
        Require("shepherd kept the same rat through recruitment", HoldingShell && Recruited() &&
            !_actor.IsHeldByChef && !_shell.InFirstPersonVar.Value && !_shell.IsInCage() &&
            _shell.CanControlCharacter() == Shell && _actor.CanControlCharacter() == Pilot &&
            _recruitPressed == Host && !_releasePressed);
        string identity = $"epoch={_epoch} chef={_chef.NetworkObjectId} rat={_shell.NetworkObjectId} owner={_shell.OwnerClientId}";
        Log($"recruit stage=held {identity} job={Job} held={HoldingShell}");
        Hud("recruited");
        // The host remains under continuous observation until the use-key query. Guests can receive
        // the release RPC as soon as all three have recorded the held mole.
        if (!Host)
            _watchGrip = false;
        yield return Gate("recruited-held");
        if (Host)
        {
            var grip = _shell.GetComponentInChildren<RatPickupInteractable>();
            yield return Until("held mole is the native use target", () => HoldingShell && Recruited() &&
                grip && grip.IsSpawned && grip.Rat == _shell && grip.CanDropVar.Value && grip.CanBeInteractedBy(_chef) &&
                _chef.CanControlCharacter() && _chef.PossibleInteractables.Contains(grip) &&
                _chef.PossibleInteractables.Count(i => i && i.InteractionKey == InteractionKey.Use) == 1);
            _releaseAt = Time.frameCount + 1;
        }
        yield return Until("manual release of the recruited mole", () => _releasePressed == Host &&
            !_chef.HeldRat && !_chef.IsHoldingItem && !_shell.IsHeldByChef && _shell.InFirstPersonVar.Value && Recruited());
        _watchGrip = false;
        Ownership("released");
        Require("manual release preserved the mole and other jobs", Recruited() && !_actor.IsHeldByChef &&
            !_shell.IsInCage() && _shell.CanControlCharacter() == Shell && _actor.CanControlCharacter() == Pilot);
        Log($"recruit stage=free {identity} job={Job} held={HoldingShell}");
        yield return Gate("recruited-free");
        Place(true);
        yield return Gate("report-position");
        yield return Delay(1.2f);
        CameraCheck("free", false);
        Voice("free");
        Hud("free");
        if (Shell)
        {
            var vp = GameCamera.instance.Cam.WorldToViewportPoint(_actor.CharacterController.bounds.center);
            Log($"viewpoint pilot={vp:F3} distance={Vector3.Distance(Body(_actor), Body(_shell)):F3} wait={Read(State, "Wait")}");
            Require("former shell can see the other rat", vp.z > 0 && vp.x is > .05f and < .95f &&
                vp.y is > .05f and < .95f && (float)Read(State, "Wait") == 0 && _taunts == 0);
        }
        if (_marks)
            BeginMark(1);
        yield return Gate("report-ready");
        if (Shell)
            Taunt();
        if (Host)
        {
            yield return Until("private chef Echo", () => _reports == 1 && Pin(), 7);
            var pin = Pin();
            float error = Vector3.Distance(pin.WorldPos, Body(_actor));
            Log($"Echo id={pin.Id} error={error:F4} maxTime={pin.MaxTime:F3}");
            Require("only observed rat marked on chef", error < .12f && pin.MaxTime is > 2.5f and <= MarkSeconds);
        }
        else if (Shell)
        {
            yield return Until("report cooldown", () => Job == "Mole" && (float)Read(State, "Wait") > 0, 7);
            Require("unblocked native F starts private cooldown", _taunts == 1 && (float)Read(State, "Cooldown") == ReportSeconds);
        }
        yield return Gate("reported");
        if (_marks)
        {
            foreach (var wait in FollowMark())
                yield return wait;
        }
        else
            yield return Delay(.55f);
        Hud("cooldown");
        Require("one private camera report no leaked echo", !_badPacket && _echoes == 0 &&
            (Host ? _reports == 1 && _frames == 0 : _reports == 0 && !Pin() && _wornFrames > 0 && _moleFrames > 0));
        Log($"wire accepted={_frames} paired={_wornFrames} recruited={_moleFrames} lost={_dropped} report={_reports} leaked={_echoes}");
        if (Host && !_marks)
            yield return Until("natural marker expiry", () => !Pin(), 5);
        if (_marks)
            foreach (var wait in FinishMarks())
                yield return wait;
    }
}
