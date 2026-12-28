using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Meal";
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"epoch={Epoch} job={Job} fresh={Fresh} frames={_frames} sent={_sent} received={_received}";
    private static string Outcome => $"epoch={_epoch} frames={_frames} sent={_sent} received={_received} warnings={_warnings}";
    internal static bool Pressed(bool use) => !_stopped && Time.frameCount == (use ? _useFrame : _sprintFrame);

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony, nameof(SentMeal));
        harmony.Patch(AccessTools.Method(_session, "Emit"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(Outgoing)));
    }

    private static void TickScenario() => ObserveMeal();

    private static RatReviveInteractable _action;
    private static ulong _eaterId, _victimId, _eaterPeer, _victimPeer;
    private static string _eaterRole, _victimRole;
    private static bool _watch;
    private static int _sent, _received, _warnings, _warningFrames, _phase, _f = -1, _taunts;
    private static int _useFrame = -1, _stopFrame = -1, _sprintFrame = -1, _releaseFrame = -1;
    private static double _begin, _finished, _death, _deadlineMeal;
    private static float _peak;
    private static Vector3 _lane;
    private static bool Eater => Role == _eaterRole;
    private static bool Victim => Role == _victimRole;
    private static double Clock => Net.ServerTime.Time;
    private static float Power => (float)Read(State, "Energy");
    private static double Buff => (double)Read(State, "BoostUntil");
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    internal static bool PressF => !_stopped && Time.frameCount == _f;
    internal static bool EndUse => !_stopped && Time.frameCount == _stopFrame;
    internal static bool EndSprint => !_stopped && Time.frameCount == _releaseFrame;
    internal static bool Sprinting => !_stopped && _sprintFrame >= 0 && Time.frameCount >= _sprintFrame &&
        (_releaseFrame < _sprintFrame || Time.frameCount < _releaseFrame);
    internal static Vector2 Move;
    internal static Vector2 Look => Vector2.zero;
    internal static void ObserveTaunt(RatController rat)
    {
        if (!rat || !rat.IsOwner || rat != _actor || _epoch == 0)
            return;
        _taunts++;
        _badPacket |= !Eater || !PressF;
    }

    private static void SentMeal(object __0)
    {
        ulong eater = (ulong)Read(__0, "Eater"), target = (ulong)Read(__0, "Target");
        byte corpse = (byte)Read(__0, "Corpse");
        _badPacket |= !Eater || eater != _eaterId || target != _victimId || corpse != 0 ||
            _performing != _actor || _useFrame != Time.frameCount || !_actor.PossibleInteractables.Contains(_action);
        Log($"mealSend index={++_sent} eater={eater} target={target} corpse={corpse}");
    }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        byte[] b = reader.ToArray();
        if (n < 4)
        {
            _badPacket = true;
            return;
        }
        uint round = BitConverter.ToUInt32(b, p);
        _badPacket |= round == 0 || (_epoch != 0 && _epoch != round);
        if (n == 21)
        {
            ulong eater = BitConverter.ToUInt64(b, p + 4), target = BitConverter.ToUInt64(b, p + 12);
            byte corpse = b[p + 20];
            _badPacket |= !Host || sender != _eaterPeer || eater != _eaterId || target != _victimId || corpse != 0;
            Log($"mealWire index={++_received} bytes={n} epoch={round} sender={sender} eater={eater} target={target} corpse={corpse}");
            return;
        }
        if (n == 8)
        {
            _badPacket |= !Host || sender != _eaterPeer;
            Log($"rushAim sender={sender} yaw={BitConverter.ToSingle(b, p + 4):F3}");
            return;
        }
        if (Host || sender != NetworkManager.ServerClientId || n is not (FrameBytes or 40))
        {
            _badPacket = true;
            Log($"unexpected packet sender={sender} n={n}");
            return;
        }
        if (n != FrameBytes)
            return;
        _frames++;
        if (BitConverter.ToInt32(b, p + 20) != 1)
            return;
        ulong body = BitConverter.ToUInt64(b, p + 4);
        int cue = BitConverter.ToInt32(b, p + 44);
        if (cue == 10)
        {
            _badPacket |= !Victim || body != _victimId;
            _warningFrames++;
        }
        if (_watch && !Eater && (BitConverter.ToSingle(b, p + 96) != 0 || BitConverter.ToDouble(b, p + 12) != 0))
            _badPacket = true;
    }

    private static int _pushes;
    private static double _hit;
    private static void Outgoing(object cast, ulong? recipient)
    {
        if (Read(cast, "Kind").ToString() != "Rush" || (float)Read(cast, "Yaw") != 5)
            return;
        _pushes++;
        _hit = (double)Read(cast, "Start");
        _badPacket |= !Host || recipient != _chef.OwnerClientId || (ulong)Read(cast, "Actor") != _chef.NetworkObjectId ||
            (float)Read(cast, "Y") != 3.5f || Mathf.Abs((float)Read(cast, "X") - 1) > .001f;
        Log($"fedHit count={_pushes} phase=5 metres={Read(cast, "Y")} stamp={_hit:R}");
    }

    private static void Timing(bool before, bool timing)
    {
        if (!Host || !_watch)
            return;
        if (timing)
            _begin = Clock;
        else
            _finished = Clock;
        Log($"timer attempt={_phase} active={timing} stamp={Clock:R} fill={_action.FillAmountVar.Value:F4}");
    }

    private static bool Danger(out TextMeshProUGUI label)
    {
        label = Canvas.GetScreen<GameScreen>().transform.Find("Skill feedback/Feedback")?.GetComponent<TextMeshProUGUI>();
        return Visible(label) && Clean(label.text) == "你要被吃了，快跑！";
    }

    private static void ObserveMeal()
    {
        if (!_watch || !Game || !Net || !Canvas || Canvas.CurrentScreen is not GameScreen)
            return;
        if (_action && _action.IsSpawned && _action.IsTimingVar.Value && _action.InteractingPlayer == _actor)
            _peak = Mathf.Max(_peak, _action.FillAmountVar.Value);
        if (Danger(out var label))
        {
            if (!Victim)
                _badPacket = true;
            else if ((_warnings & (1 << _phase)) == 0 && _phase is 1 or 2 && Read(State, "Cue").ToString() == "Devour")
            {
                _warnings |= 1 << _phase;
                float left = (float)((double)Read(State, "CueUntil") - Clock);
                Hud("meal-danger-" + _phase);
                Log($"danger attempt={_phase} actor={Id("Actor")} font={label.fontSize:F2} left={left:F4} visible={Visible(label)} overflow={label.isTextOverflowing} text={Clean(label.text)}");
                _badPacket |= label.fontSize < 24f || label.isTextOverflowing || Id("Actor") != _victimId;
            }
        }
        if (_shell && _shell.IsSpawned && _shell.RatStateVar.Value == RatController.RatState.Dead && _death == 0)
        {
            _death = Clock;
            Log($"death actor={_shell.NetworkObjectId} owner={_shell.OwnerClientId} state={_shell.RatStateVar.Value} stamp={_death:R}");
        }
        if (Host && _chef)
            TrackStun();
    }

    private static Vector3 Floor(Vector3 p, float lift = .035f)
    {
        if (!Physics.Raycast(new Vector3(p.x, 1.85f, p.z), Vector3.down, out var hit, 5,
                LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            throw new InvalidOperationException("no floor " + p);
        return hit.point + Vector3.up * lift;
    }

    private static Vector3 Body(PlayerController p) => p.CharacterController.transform.position;
    private static bool Controlled(PlayerController player, ulong owner) => player && player.IsSpawned &&
        player.OwnerClientId == owner && player.ControllingClientIdVar.Value == owner &&
        Game.GetControlledPlayerControllerForClient(owner) == player &&
        (Net.LocalClientId != owner || (player.IsOwner && player.IsControlled && Game.GetControlledPlayerController() == player));

    private static void PlaceChef(Vector3 point)
    {
        var cc = _chef.CharacterController;
        _chef.TeleportTo(Floor(point, cc.height * .5f - cc.center.y + cc.skinWidth), Quaternion.LookRotation(Vector3.left));
        _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
    }

    private static void Aim()
    {
        var eye = _actor.FirstPersonCameraPosition;
        eye.rotation = Quaternion.LookRotation(_shell.CharacterController.bounds.center - eye.position);
        GameCamera.instance.HardsetPosition();
    }

    private static bool Prompt(PlayerController player, Interactable action, out string key)
    {
        key = "";
        if (!player || !action || !player.CanControlCharacter() || !player.PossibleInteractables.Contains(action) ||
            !action.CanBeInteractedBy(player))
            return false;
        var caption = action.GetText(player);
        string binding = InputController.instance.GetActionDisplayString(action.InteractionKey);
        foreach (var row in Canvas.GetScreen<GameScreen>().InteractElements)
        {
            if (!row || !row.Enable || !row.isActiveAndEnabled || !Visible(row.InteractText) || !Visible(row.ControlText) ||
                Clean(row.InteractText.text) != caption || string.IsNullOrWhiteSpace(binding))
                continue;
            key = Clean(row.ControlText.text);
            if (key.Contains(binding))
                return true;
        }
        return false;
    }

    private static IEnumerable<Func<bool>> TargetRat(int attempt)
    {
        var eye = _actor.FirstPersonCameraPosition;
        foreach (float ratio in new[] { .9f, .82f, .95f, .76f })
        {
            float gap = _actor.MaxInteractDistance * ratio;
            _actor.TeleportTo(Floor(Body(_shell) + Vector3.left * gap), Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            float end = Now + .55f;
            int seen = 0;
            do
            {
                Aim();
                yield return null;
                seen = Prompt(_actor, _action, out _) ? seen + 1 : 0;
            } while (Now < end && seen < 3);
            Vector3 to = _shell.CharacterController.bounds.center - eye.position;
            bool visible = Prompt(_actor, _action, out var key);
            var hits = Physics.SphereCastAll(eye.position, _actor.InteractRadius, eye.forward, _actor.MaxInteractDistance);
            // The native crosshair accepts a collider anywhere on the target, not just the capsule midpoint.
            bool onTarget = hits.Any(hit => hit.collider && hit.collider.GetComponentInParent<RatController>() == _shell);
            Log($"ray attempt={attempt} ratio={ratio:F2} eye={eye.position:F3} to={to:F3} dist={to.magnitude:F3} reach={_actor.MaxInteractDistance:F3} angle={Vector3.Angle(eye.forward, to):F2} fps={_actor.InFirstPerson()} hits={string.Join(",", hits.Select(hit => hit.collider.name))} choices={string.Join(",", _actor.PossibleInteractables.Select(i => i.GetType().Name))} visible={visible} key={key}");
            if (visible && seen >= 3 && _actor.InFirstPerson() && onTarget)
            {
                Log($"targetHit attempt={attempt} body={_victimId} candidate=True ray=True stable={seen}");
                yield break;
            }
        }
        Hud("missing-crosshair-" + attempt);
        throw new InvalidOperationException("no stable native crosshair and visible action");
    }

    private static IEnumerable<Func<bool>> Bite(int round)
    {
        _phase = round;
        _begin = _finished = 0;
        _peak = 0;
        bool cancel = round == 1;
        if (Eater)
            foreach (var step in TargetRat(round))
                yield return step;
        yield return Gate("attempt-" + round);
        if (Eater)
        {
            bool offered = _action.CanBeInteractedBy(_actor);
            bool shown = Prompt(_actor, _action, out var key);
            bool candidate = _actor.PossibleInteractables.Contains(_action);
            Hud("ready-" + round);
            Log($"offer attempt={round} allowed={offered} nativeCandidate={candidate} shown={shown} key=[{key}] dist={Vector3.Distance(Body(_actor), Body(_shell)):F3} text={_action.GetText(_actor)}");
            Require("native one-second rat action " + round, offered && candidate && shown && _action.InteractionTime == 1f &&
                _action.GetText(_actor) == "吃掉这只鼠" && _action.InteractionKey == InteractionKey.Use);
            _useFrame = Time.frameCount + 1;
        }
        yield return Until("server timing " + round, () => _action && _action.IsTimingVar.Value &&
            _action.InteractingPlayer == _actor && _action.FillAmountVar.Value > 0, 4);
        if (Eater)
        {
            var screen = Canvas.GetScreen<GameScreen>();
            yield return Until("visible native progress " + round, () => Visible(screen.StatusBarText) &&
                screen.StatusBarText.text == "正在吃鼠" && screen.StatusBar.fillAmount is > .01f and < 1f &&
                _actor.GetCurrentInteractable() == _action, 1.2f);
            Log($"progress attempt={round} native={_actor.GetCurrentInteractable() == _action} inputFrame={_useFrame} fill={screen.StatusBar.fillAmount:F4} text={screen.StatusBarText.text}");
            Require("meal caption and request " + round, _sent == round && _presses == round &&
                _action.GetStatusBarText() == "正在吃鼠" && Power == 0);
            if (cancel)
            {
                yield return Until("partial meter", () => _action.FillAmountVar.Value >= .40f, 2);
                _stopFrame = Time.frameCount + 1;
            }
        }
        yield return Until("native finish " + round, () => !_action || !_action.IsTimingVar.Value, 4);
        if (Eater && !cancel)
            _stopFrame = Time.frameCount + 1;
        if (Host)
        {
            double duration = _finished - _begin;
            Log($"hold attempt={round} elapsed={duration:F4} peak={_peak:F4} duration={_action.InteractionTime:F1} cancelled={cancel}");
            Require("timer span " + round, _received == round && _begin > 0 && _peak > .1f &&
                (cancel ? duration is > .1 and < .95 : duration is >= .68 and < 1.30));
        }
        if (cancel)
        {
            yield return Delay(.65f);
            Require("cancelled with no debit or death", !Danger(out _) && _death == 0 && _shell &&
                Controlled(_shell, _victimPeer) && !_shell.IsStunnedOrDead() && Power == 0 && Buff == 0 && (!Eater || _releases == 1) &&
                (!Victim || (_warnings & 2) != 0 && Read(State, "Cue").ToString() != "Devour"));
            yield return Gate("cancelled");
            yield break;
        }
        yield return Until("ordinary owner death", () => _death > 0 && (!Eater || (Power == 35 && Buff > Clock)), 5);
        Require("devour warning only on victim", !_badPacket && (Victim ? _warnings == 6 && _warningFrames >= 2 :
            _warnings == 0 && _warningFrames == 0));
        if (Eater)
        {
            _deadlineMeal = Buff;
            Put("buff", Buff.ToString("R", Culture));
        }
        yield return Gate("death");
        _deadlineMeal = double.Parse(Data(_eaterRole, "buff"), Culture);
        Log($"feed power={Power} actor={_eaterId} buff={_deadlineMeal:R} timerEnd={_finished:R} diff={_deadlineMeal - _finished:F4}");
        Require("one owner receives fifteen seconds and 35 power", (Eater ? Power == 35 && Buff == _deadlineMeal :
            Power == 0 && Buff == 0) && (!Host || Math.Abs(_deadlineMeal - _finished - 15) < .08));
        yield return Until("native death to controlled ghost", () => Game.GetControlledPlayerControllerForClient(_victimPeer) is GhostController ghost &&
            Controlled(ghost, _victimPeer) && !_shell && (!Victim || Fresh && Job == "Ghost" && Id("Actor") == ghost.NetworkObjectId), 12);
        var spirit = (GhostController)Game.GetControlledPlayerControllerForClient(_victimPeer);
        _ghostId = spirit.NetworkObjectId;
        double after = Clock - _death;
        Log($"ghost old={_victimId} ghost={_ghostId} owner={_victimPeer} delay={after:F3} rats={Game.RatControllers.Count} job={Job}");
        Require("old body removed after stock ghost spawn", !Net.SpawnManager.SpawnedObjects.ContainsKey(_victimId) &&
            _ghostId != _victimId && after > 2.2 && after < 9 && Game.RatControllers.Count == 1 && !Danger(out _));
        yield return Gate("ghost", _ghostId.ToString(Culture));
        Require("shared ghost identity", Roles.All(r => Data(r, "ghost") == _ghostId.ToString(Culture)));
    }

    private static ulong _ghostId;
    private static IEnumerable<Func<bool>> Exercise()
    {
        _epoch = Epoch;
        _chef = Game.ChefControllers.Single();
        var me = Game.GetControlledPlayerController();
        Require("chef host and two owned live rats", _epoch != 0 && _chef.OwnerClientId == 0 &&
            me && me.IsOwner && me.IsControlled && me.CanControlCharacter() && !Paired &&
            (Host ? Job == "Chef" : Job is "Strongman" or "None") && Id("Actor") == me.NetworkObjectId);
        yield return Gate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        string RoleOf(string job) => Roles.Single(r => Data(r, "seat").Split('|')[1] == job);
        _eaterRole = RoleOf("Strongman");
        _victimRole = RoleOf("None");
        ulong Peer(string role) => ulong.Parse(Data(role, "seat").Split('|')[0], Culture);
        _eaterPeer = Peer(_eaterRole);
        _victimPeer = Peer(_victimRole);
        _actor = Game.RatControllers.Single(r => r.OwnerClientId == _eaterPeer);
        _shell = Game.RatControllers.Single(r => r.OwnerClientId == _victimPeer);
        _eaterId = _actor.NetworkObjectId;
        _victimId = _shell.NetworkObjectId;
        _action = _shell.GetComponentInChildren<RatReviveInteractable>();
        string ids = $"{_epoch}|{_chef.NetworkObjectId}/0|{_eaterId}/{_eaterPeer}|{_victimId}/{_victimPeer}|{_modules}";
        Log($"match epoch={_epoch} local={Net.LocalClientId} job={Job} actor={me.NetworkObjectId} identity={ids}");
        if (Host)
        {
            var anchor = Game.GetChefSpawnPoint().position;
            Put("anchor", anchor.x.ToString("R", Culture) + "|" + anchor.z.ToString("R", Culture));
        }
        yield return Gate("identity", ids);
        Require("same lobby actors and four plugin builds", _eaterPeer != 0 && _victimPeer != 0 &&
            _eaterPeer != _victimPeer && Roles.All(r => Data(r, "identity") == ids) &&
            Controlled(_actor, _eaterPeer) && Controlled(_shell, _victimPeer) && _action && _action.IsSpawned && Power == 0 && Buff == 0);
        var xy = Data("host", "anchor").Split('|');
        _lane = new Vector3(float.Parse(xy[0], Culture) - 1.35f, 0, float.Parse(xy[1], Culture) - .66f);
        Voice("initial");
        _watch = true;
        if (Host)
        {
            _action.IsTimingVar.OnValueChanged += Timing;
            PlaceChef(_lane + Vector3.right * 1.8f + Vector3.forward * 1.1f);
        }
        if (Eater)
            _actor.TeleportTo(Floor(_lane), Quaternion.LookRotation(Vector3.right));
        if (Victim)
            _shell.TeleportTo(Floor(_lane + Vector3.right * .27f), Quaternion.LookRotation(Vector3.left));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return Gate("placed");
        yield return Until("two rats in range", () => Vector3.Distance(Body(_actor), Body(_shell)) is > .22f and < .55f, 6);
        yield return Delay(.5f);
        foreach (var step in Bite(1))
            yield return step;
        foreach (var step in Bite(2))
            yield return step;
        foreach (var step in Rebirth())
            yield return step;
        foreach (var step in VerifyBuff())
            yield return step;
        _watch = false;
        Voice("final");
        Require("only two matching meal intents and no stale state", !_badPacket && _sent == (Eater ? 2 : 0) &&
            _received == (Host ? 2 : 0) && _warnings == (Victim ? 6 : 0) && _epoch == Epoch && !Paired);
    }
}
