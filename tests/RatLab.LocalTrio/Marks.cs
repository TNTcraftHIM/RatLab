using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const int EchoKind = 8, MoleMarkKind = 17;
    private static bool _marks, _miss;
    private static int _markPhase, _sentEcho, _sentMark, _gotMark;
    private static Vector3 _fixedPoint;
    private static double _expires;
    private static AlertMessageElement _observedPin;
    private static TextMeshProUGUI _caption;
    private static GameScreen Screen => Canvas.GetScreen<GameScreen>();
    private static double Server => Net.ServerTime.Time;
    private static string PointKey(Vector3 p) =>
        $"{BitConverter.SingleToInt32Bits(p.x):X8}{BitConverter.SingleToInt32Bits(p.y):X8}{BitConverter.SingleToInt32Bits(p.z):X8}";

    private static void InstallMarks(Harmony harmony, bool miss)
    {
        _marks = true;
        _miss = miss;
        var cast = Advanced("Cast");
        int Offset(string field) => System.Runtime.InteropServices.Marshal.OffsetOf(cast, field).ToInt32();
        Require("mark wire contract", (int)Enum.Parse(Advanced("EffectKind"), "MoleMark") == MoleMarkKind &&
            (int)Enum.Parse(Advanced("EffectKind"), "Echo") == EchoKind &&
            Offset("Kind") == 0 && Offset("Actor") == 4 && Offset("Start") == 12 &&
            Offset("X") == 20 && Offset("Y") == 24 && Offset("Z") == 28 && Offset("Yaw") == 32);
        harmony.Patch(AccessTools.Method(_session, "Emit"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveEmission)));
        Log($"mark-profile={(miss ? "hit-miss" : "hit")}");
    }

    // Read the actual recipient, including host-local Echo, which never enters NGO's receive path.
    private static void ObserveEmission(object[] __args)
    {
        var cast = __args[0];
        int kind = Convert.ToInt32(Read(cast, "Kind"));
        if (kind is not (EchoKind or MoleMarkKind))
            return;
        ulong actor = (ulong)Read(cast, "Actor");
        double until = (double)Read(cast, "Start");
        var point = new Vector3((float)Read(cast, "X"), (float)Read(cast, "Y"), (float)Read(cast, "Z"));
        float yaw = (float)Read(cast, "Yaw");
        bool empty = _markPhase == 2;
        ulong recipient = __args[1] is ulong id ? id : ulong.MaxValue;
        bool valid = Host && _markPhase != 0 && _epoch == Epoch && _actor && _shell &&
            recipient == (kind == EchoKind ? _chef.OwnerClientId : _shell.OwnerClientId) &&
            actor == (empty ? _shell.NetworkObjectId : _actor.NetworkObjectId) &&
            Math.Abs(until - Server - 1.5) < .0001 &&
            (empty ? kind == MoleMarkKind && yaw == 1 && point == Vector3.zero :
                yaw == 0 && Vector3.Distance(point, Body(_actor)) < .001f);
        if (kind == EchoKind)
        {
            _fixedPoint = point;
            _expires = until;
            valid &= ++_sentEcho == 1;
        }
        else
        {
            valid &= ++_sentMark == _markPhase;
            if (!empty)
                valid &= _sentEcho == 1 && until == _expires && point.Equals(_fixedPoint);
        }
        _badPacket |= !valid;
        Log($"mark-send kind={kind} epoch={_epoch} to={recipient} actor={actor} " +
            $"until={BitConverter.DoubleToInt64Bits(until)} xyz={PointKey(point)} empty={empty} valid={valid}");
    }

    private static void ReceivedMark(ulong sender, uint epoch, ulong actor, double until, Vector3 point, float yaw)
    {
        bool empty = _markPhase == 2;
        _gotMark++;
        bool valid = Shell && !Host && sender == NetworkManager.ServerClientId && epoch == _epoch && epoch == Epoch &&
            _gotMark == _markPhase && Job == "Mole" && Id("Actor") == _shell.NetworkObjectId &&
            actor == (empty ? _shell.NetworkObjectId : _actor.NetworkObjectId) && until > Server && until <= Server + 1.6 &&
            (empty ? yaw == 1 && point.Equals(Vector3.zero) : yaw == 0 && Vector3.Distance(point, Body(_actor)) < .12f);
        _badPacket |= !valid;
        _expires = until;
        _fixedPoint = point;
        Log($"mark-rx kind={MoleMarkKind} bytes=40 epoch={epoch} from={sender} actor={actor} " +
            $"until={BitConverter.DoubleToInt64Bits(until)} xyz={PointKey(point)} empty={empty} valid={valid}");
    }

    private static AlertMessageElement[] Pins(string prefix) => Screen.AlertMessageParent
        .GetComponentsInChildren<AlertMessageElement>().Where(a => a && a.isActiveAndEnabled &&
            a.Id != null && a.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

    // Mole labels are detached from the bouncing icon and parented directly to the GameScreen.
    private static TextMeshProUGUI Caption(string name) =>
        Screen.transform.Find(name)?.GetComponent<TextMeshProUGUI>();

    private static bool InFrame(TextMeshProUGUI text)
    {
        if (!Visible(text) || text.richText || text.isTextOverflowing || text.canvasRenderer.cull)
            return false;
        var panel = (RectTransform)Screen.transform;
        var corners = new Vector3[4];
        text.rectTransform.GetWorldCorners(corners);
        var area = panel.rect;
        return corners.Select(panel.InverseTransformPoint).All(p => p.x >= area.xMin - 1 && p.x <= area.xMax + 1 &&
            p.y >= area.yMin - 1 && p.y <= area.yMax + 1);
    }

    private static void WatchPrivacy()
    {
        if (_markPhase == 0)
            return;
        if (_badPacket || !Fresh || !PairOff || Epoch != _epoch || Id("MoleOwnerPlusOne") != _shell.OwnerClientId + 1)
            throw new InvalidOperationException("changed report participants or unexpected packet");
        var echo = Pins("ratlab-echo-");
        var mine = Pins("ratlab-mole-");
        var hit = Caption("Goal");
        var miss = Caption("Mole miss");
        if (echo.Length > 1 || mine.Length > 1 || (!Host && echo.Length != 0) ||
            (!Shell && (mine.Length != 0 || Visible(hit) || Visible(miss) || _gotMark != 0)) ||
            (_markPhase == 1 && Visible(miss)) ||
            (_markPhase == 2 && (echo.Length != 0 || mine.Length != 0 || Visible(hit))) ||
            echo.Concat(mine).Any(p => p.Id != (Host ? "ratlab-echo-" : "ratlab-mole-") + _actor.NetworkObjectId ||
                !p.WorldPos.Equals(_fixedPoint)))
            throw new InvalidOperationException("report marker moved or leaked");
    }

    private static bool LiveCaption()
    {
        var pin = Pins("ratlab-mole-").SingleOrDefault();
        var label = Caption("Goal");
        return _gotMark == 1 && pin && pin.transform.localScale.x > .01f && pin.WorldPos.Equals(_fixedPoint) &&
            pin.MaxTime is > 0 and <= 1.5f && Server < _expires && InFrame(label) && !label.parseCtrlCharacters &&
            label.text == "Marked " + _pilotPeer && _actor.UserNameVar.Value.ToString() == _pilotPeer;
    }

    private static IEnumerable<Func<bool>> FollowMark()
    {
        if (Shell)
        {
            yield return Until("mole sees named target and native pin", LiveCaption, 3);
            _caption = Caption("Goal");
            _observedPin = Pins("ratlab-mole-").Single();
            Log($"mark-caption target={_actor.NetworkObjectId} name={_pilotPeer} text=[{_caption.text}] visible=True");
        }
        if (Host)
            Require("chef received only original echo", _sentEcho == 1 && _sentMark == 1 && Pin() &&
                Pin().WorldPos.Equals(_fixedPoint) && Server < _expires && (double)Read(State, "BoostUntil") > Server);
        yield return Gate("mark-seen");
        var start = Body(_actor);
        if (Pilot)
            Move = Vector2.up;
        yield return Delay(.23f);
        Move = Vector2.zero;
        yield return Delay(.32f);
        float moved = Vector3.Distance(Body(_actor), start);
        Require("target moved under native input", moved > .06f && _actor.CanControlCharacter() == Pilot);
        if (Shell || Host)
        {
            var pin = Host ? Pin() : _observedPin;
            Require("snapshot stays at reported point", pin && pin.WorldPos.Equals(_fixedPoint) &&
                Vector3.Distance(Body(_actor), pin.WorldPos) > .06f && Server < _expires &&
                (Host || (LiveCaption() && _caption == Caption("Goal"))));
            Log($"mark-fixed actor={_actor.NetworkObjectId} xyz={PointKey(pin.WorldPos)} movedMm={(int)(1000 * moved)}");
        }
        else
            Require("target receives neither report effect", _gotMark == 0 && !Pin() && !Caption("Goal"));
    }

    private static IEnumerable<Func<bool>> FinishMarks()
    {
        if (Shell)
        {
            yield return Until("natural mole pin and label expiry", () => !_observedPin && !_caption, 4);
            double delta = Server - _expires;
            Require("mole hit expired on time", delta >= -.001 && delta < .3 && !Caption("Goal") && Pins("ratlab-mole-").Length == 0);
            Log($"mark-expired hitMs={(int)(delta * 1000)}");
        }
        yield return Gate("mark-expired");
        Require("no residual report effects", !Pin() && !Caption("Goal") && !Caption("Mole miss") &&
            Pins("ratlab-mole-").Length == 0 && (Host ? _sentEcho == 1 && _sentMark == 1 : _gotMark == (Shell ? 1 : 0)));
        if (_miss)
            foreach (var wait in EmptyReport())
                yield return wait;
        WatchPrivacy();
        Log($"mark-count sentEcho={_sentEcho} sentMark={_sentMark} received={_gotMark} reports={_reports} taunts={_taunts} leaks=0");
        _markPhase = 0;
    }

    private static IEnumerable<Func<bool>> EmptyReport()
    {
        // Keep the full native 30-second cooldown. Turn the reporter away without touching
        // a production timestamp, cast, visibility test, participant or setting.
        if (Shell)
        {
            yield return Until("natural mole cooldown", () => (float)Read(State, "Wait") == 0, 35);
            _shell.FirstPersonCameraPosition.rotation = Quaternion.AngleAxis(180, Vector3.up) * _shell.FirstPersonCameraPosition.rotation;
            yield return Until("empty first-person view", () => GameCamera.instance.Cam.WorldToViewportPoint(
                _actor.CharacterController.bounds.center).z < -.1f, 3);
            Require("empty report target behind camera", _shell.InFirstPersonVar.Value && _shell.CanControlCharacter());
        }
        yield return Gate("miss-ready", limit: 44);
        _markPhase = 2;
        yield return Gate("miss-armed");
        if (Shell)
            Taunt();
        if (Host)
            yield return Until("empty report from mole", () => _reports == 2 && _sentMark == 2, 5);
        if (Shell)
        {
            yield return Until("empty result on reporter", () => _gotMark == 2 && InFrame(Caption("Mole miss")) &&
                (float)Read(State, "Wait") > 0, 4);
            var notice = Caption("Mole miss");
            Require("only reporter sees empty result", notice.text == "No rats in sight" && _taunts == 2 &&
                !Pin() && !Caption("Goal") && Server < _expires);
            Log($"mark-miss actor={_shell.NetworkObjectId} text=[{notice.text}] visible=True");
            yield return Until("empty result expires", () => !notice, 4);
            double delta = Server - _expires;
            Require("empty result expired on time", delta >= -.001 && delta < .3);
            Log($"mark-expired missMs={(int)(delta * 1000)}");
        }
        yield return Gate("miss-expired");
        Require("empty report no chef mark or swap", _sentEcho == (Host ? 1 : 0) &&
            !Caption("Mole miss") && !Pin() && (!Host || (double)Read(State, "BoostUntil") == 0));
    }
}
