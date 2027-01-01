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
    private const int EchoKind = 8, JumpKind = 16, MoleMarkKind = 17;
    // docs/protocol.md 报点传送。空报只显示 MoleMarks.MoleMark 的短提示。
    private const float MarkSeconds = 3f, MissSeconds = 1.4f, JumpCost = .75f;
    private const int RouteBytes = 6 * sizeof(float);
    private static bool _marks, _miss, _jumpArmed;
    private static int _markPhase, _sentEcho, _sentMark, _gotMark;
    private static Vector3 _fixedPoint;
    private static double _expires;
    private static int _landings, _arrived, _payments, _smoke, _puffs, _sounds;
    private static Vector3 _origin, _landing;
    private static float _landingYaw, _moleBefore, _targetBefore, _missAt;
    private static AlertMessageElement _observedPin;
    private static GameScreen Screen => Canvas.GetScreen<GameScreen>();
    private static double Server => Net.ServerTime.Time;
    private static string PointKey(Vector3 p) =>
        $"{BitConverter.SingleToInt32Bits(p.x):X8}{BitConverter.SingleToInt32Bits(p.y):X8}{BitConverter.SingleToInt32Bits(p.z):X8}";

    private static void InstallMarks(Harmony harmony, bool miss)
    {
        _marks = true;
        _miss = miss;
        Require("mark wire contract", Code("EffectKind", "MoleMark") == MoleMarkKind &&
            Code("EffectKind", "ShepherdJump") == JumpKind && Code("EffectKind", "Echo") == EchoKind &&
            Code("Message", "Signal") == 5);
        HarmonyMethod Hook(string name) => new(typeof(TrioProbe), name);
        harmony.Patch(AccessTools.Method(_session, "Emit"), prefix: Hook(nameof(ObserveEmission)));
        harmony.Patch(AccessTools.Method(Advanced("WarpFx"), "Puff"), postfix: Hook(nameof(ObservedPuff)));
        harmony.Patch(AccessTools.Method(typeof(FMOD.Studio.EventInstance), "start"), postfix: Hook(nameof(ObservedSound)));
        harmony.Patch(AccessTools.Method(Advanced("Shepherd"), "PayJump"), postfix: Hook(nameof(ObservedPayment)));
        if (Host)
        {
            CheckJumpFormat(Advanced("Cast"));
            harmony.Patch(AccessTools.Method(Advanced("ShepherdJump"), "Land"), prefix: Hook(nameof(ObserveLanding)));
            var wire = Read(_session, "Wire").GetType();
            harmony.Patch(AccessTools.Method(wire, "Send"), prefix: Hook(nameof(ObserveArrival)));
            harmony.Patch(AccessTools.Method(wire, "SignalAll"), prefix: Hook(nameof(ObserveSmoke)));
        }
        Log($"mark-profile={(miss ? "hit-miss" : "hit")}");
    }

    // Exercise the receiver's pure validator without dispatching any synthetic effect.
    private static void CheckJumpFormat(Type cast)
    {
        var valid = AccessTools.Method(_session, "ValidCast");
        bool Accepts(float yaw, Vector3 point, double deadline = 1)
        {
            var sample = Activator.CreateInstance(cast);
            AccessTools.Field(cast, "Kind").SetValue(sample, Enum.ToObject(Advanced("EffectKind"), JumpKind));
            AccessTools.Field(cast, "Start").SetValue(sample, deadline);
            AccessTools.Field(cast, "Yaw").SetValue(sample, yaw);
            AccessTools.Field(cast, "X").SetValue(sample, point.x);
            AccessTools.Field(cast, "Y").SetValue(sample, point.y);
            AccessTools.Field(cast, "Z").SetValue(sample, point.z);
            return (bool)valid.Invoke(null, new[] { sample });
        }
        Require("jump heading and blocked response bounds",
            Accepts(0, Vector3.one) && Accepts(359.99997f, Vector3.one) && Accepts(-1, Vector3.zero) &&
            !Accepts(-1, Vector3.right) && !Accepts(-1, Vector3.up) && !Accepts(-1, Vector3.forward) &&
            !Accepts(-.01f, Vector3.zero) && !Accepts(360, Vector3.one) && !Accepts(float.NaN, Vector3.one) &&
            !Accepts(0, new Vector3(float.PositiveInfinity, 0, 0)) && !Accepts(0, Vector3.one, 0));
    }

    // This scenario has a host chef. The landing is local and must never be broadcast to either rat.
    private static void ObserveLanding(object[] __args)
    {
        var cast = __args[1];
        _origin = Body(_chef);
        _landing = new Vector3((float)Read(cast, "X"), (float)Read(cast, "Y"), (float)Read(cast, "Z"));
        _landingYaw = (float)Read(cast, "Yaw");
        _landings++;
        _badPacket |= _landings != 1 || !_jumpArmed || _markPhase != 1 || !ReferenceEquals(__args[0], _chef) ||
            Convert.ToInt32(Read(cast, "Kind")) != JumpKind || (ulong)Read(cast, "Actor") != _chef.NetworkObjectId ||
            (double)Read(cast, "Start") != _expires || Server >= _expires ||
            !(_landingYaw is >= 0 and < 360) || !(_landing.sqrMagnitude < float.PositiveInfinity);
    }

    // A host chef acknowledges locally. Capture both balances before the synchronous confirmation.
    private static void ObserveArrival(ulong role, byte code, byte[] data)
    {
        if (!Host || !Net.IsHost || !_jumpArmed || _landings != 1 || ++_arrived != 1 || Epoch != _epoch ||
            role != RoleBook.Key("Shepherd") || code != 1 || data.Length != sizeof(double) ||
            BitConverter.ToDouble(data, 0) != _expires || Server >= _expires || Body(_chef) != _landing ||
            _puffs != 2 || !Controls(_chef) || !Controls(_shell) || !Controls(_actor))
        {
            _badPacket = true;
            return;
        }
        _moleBefore = _shell.HungerAmountVar.Value;
        _targetBefore = _actor.HungerAmountVar.Value;
        Log($"mark-arrived epoch={Epoch} role={role:x16} owner={Net.LocalClientId} code={code} " +
            $"until={BitConverter.DoubleToInt64Bits(_expires)} chef={_chef.NetworkObjectId} start={PointKey(_origin)} end={PointKey(Body(_chef))}");
    }

    private static void ObservedPayment(RatController rat, bool __result)
    {
        if (!Host || !_jumpArmed || _arrived != 1 || ++_payments != 1 || !__result || rat != _shell ||
            !rat.IsServer || _moleBefore is < JumpCost or > 1 || rat.HungerAmountVar.Value != _moleBefore - JumpCost ||
            _actor.HungerAmountVar.Value != _targetBefore)
            _badPacket = true;
        Log($"mark-paid epoch={Epoch} mole={rat.NetworkObjectId} owner={rat.OwnerClientId} " +
            $"before={BitConverter.SingleToInt32Bits(_moleBefore):X8} after={BitConverter.SingleToInt32Bits(rat.HungerAmountVar.Value):X8}");
    }

    private static Vector3 ReadPoint(byte[] data, int offset) =>
        new(BitConverter.ToSingle(data, offset), BitConverter.ToSingle(data, offset + 4), BitConverter.ToSingle(data, offset + 8));

    private static void SmokeRecord(string direction, ulong role, ulong owner, byte code) =>
        Log($"mark-smoke {direction} epoch={Epoch} role={role:x16} owner={owner} code={code} job={Job} actor={Id("Actor")} " +
            $"at={BitConverter.DoubleToInt64Bits(Server)} start={PointKey(_origin)} end={PointKey(_landing)}");

    private static void ObserveSmoke(ulong role, ulong owner, byte code, byte[] data)
    {
        _badPacket |= !_jumpArmed || _payments != 1 || ++_smoke != 1 || Epoch != _epoch || Job != "Chef" ||
            role != RoleBook.Key("Shepherd") || owner != _chef.OwnerClientId || code != 2 || data.Length != RouteBytes ||
            !ReadPoint(data, 0).Equals(_origin) || !ReadPoint(data, RouteBytes / 2).Equals(_landing);
        SmokeRecord($"tx data={data.Length}", role, owner, code);
    }

    private static void ReceivedSmoke(ulong sender, Packet packet)
    {
        // Packet validates the header and role. Read owner and route from the same independent copy.
        const int ownerOffset = sizeof(uint) + sizeof(byte) + sizeof(ulong);
        const int routeOffset = ownerOffset + sizeof(ulong) + sizeof(byte);
        var data = (byte[])Read(packet, "_data");
        ulong owner = BitConverter.ToUInt64(data, ownerOffset);
        if (Host || sender != NetworkManager.ServerClientId || _markPhase != 1 || !_jumpArmed || _smoke != 0 ||
            !Fresh || packet.Epoch != _epoch || packet.Epoch != Epoch || packet.Role != "Shepherd" ||
            packet.RoleKey != RoleBook.Key("Shepherd") || owner != _chef.OwnerClientId || packet.Code != 2 ||
            packet.DataBytes != RouteBytes || packet.Bytes != routeOffset + RouteBytes ||
            Job != (Shell ? "Mole" : "Puppeteer") || Id("Actor") != (Shell ? _shell : _actor).NetworkObjectId ||
            Shell == Pilot || !Controls(_shell) || !Controls(_actor) || !Controls(_chef))
        {
            Unexpected(packet, sender);
            return;
        }
        _origin = ReadPoint(data, routeOffset);
        _landing = ReadPoint(data, routeOffset + RouteBytes / 2);
        _smoke++;
        SmokeRecord($"rx bytes={packet.Bytes} from={sender}", packet.RoleKey, owner, packet.Code);
    }

    // The chef plays during MoveChef, the two rats during delivery of the public route.
    private static void ObservedPuff(Vector3 position, bool __result)
    {
        if (_markPhase == 0)
            return;
        _badPacket |= !_jumpArmed || !__result || (Host ? _landings != 1 || _arrived != 0 : _smoke != 1) ||
            _puffs >= 2 || !position.Equals(_puffs == 0 ? _origin : _landing);
        _puffs++;
    }

    private static void ObservedSound(FMOD.Studio.EventInstance __instance, FMOD.RESULT __result)
    {
        if (_markPhase == 0 || __instance.getDescription(out var sound) != FMOD.RESULT.OK ||
            sound.getPath(out var path) != FMOD.RESULT.OK || path != "event:/Interactions/SmokePuff")
            return;
        _badPacket |= !_jumpArmed || __result != FMOD.RESULT.OK || _puffs != ++_sounds;
    }

    // Read the actual recipient, including host-local Echo, which never enters NGO's receive path.
    private static void ObserveEmission(object[] __args)
    {
        var cast = __args[0];
        int kind = Convert.ToInt32(Read(cast, "Kind"));
        if (kind == JumpKind)
            _badPacket = true;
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
            Math.Abs(until - Server - MarkSeconds) < .0001 &&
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

    private static void ReceivedMark(ulong sender, Packet packet)
    {
        uint epoch = packet.Epoch;
        ulong actor = packet.Get<ulong>("Actor");
        double until = packet.Get<double>("Start");
        var point = new Vector3(packet.Get<float>("X"), packet.Get<float>("Y"), packet.Get<float>("Z"));
        float yaw = packet.Get<float>("Yaw");
        bool empty = _markPhase == 2;
        _gotMark++;
        bool valid = Shell && !Host && sender == NetworkManager.ServerClientId && epoch == _epoch && epoch == Epoch &&
            _gotMark == _markPhase && Job == "Mole" && Id("Actor") == _shell.NetworkObjectId &&
            actor == (empty ? _shell.NetworkObjectId : _actor.NetworkObjectId) && until > Server && until <= Server + MarkSeconds + .1 &&
            (empty ? yaw == 1 && point.Equals(Vector3.zero) : yaw == 0 && Vector3.Distance(point, Body(_actor)) < .12f);
        _badPacket |= !valid;
        _expires = until;
        _fixedPoint = point;
        if (empty)
            _missAt = Time.unscaledTime;
        Log($"mark-rx kind={MoleMarkKind} bytes={packet.Bytes} epoch={epoch} from={sender} actor={actor} " +
            $"until={BitConverter.DoubleToInt64Bits(until)} xyz={PointKey(point)} empty={empty} valid={valid}");
    }

    private static AlertMessageElement[] Pins(string prefix) => Screen.AlertMessageParent
        .GetComponentsInChildren<AlertMessageElement>().Where(a => a && a.isActiveAndEnabled &&
            a.Id != null && a.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

    // Both reports share the personal result line.
    private static TextMeshProUGUI Caption(string name) =>
        Screen.transform.Find(name)?.GetComponent<TextMeshProUGUI>();

    private static TextMeshProUGUI ReportCaption(bool empty, string path = "RatLab Skill/Result")
    {
        var result = Caption(path);
        return Visible(result) && (empty ? result.text is "No rats in sight" or "没看到可标记的鼠" :
            result.text is "Pinged 1" or "报了 1 只") ? result : null;
    }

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
        var hit = ReportCaption(false);
        var miss = ReportCaption(true);
        if (Caption("Mole miss") || ReportCaption(true, "Skill feedback/Feedback") || ReportCaption(false, "Skill feedback/Feedback") ||
            echo.Length > 1 || mine.Length > 1 || (!Host && echo.Length != 0) ||
            (!Shell && (mine.Length != 0 || hit || miss || _gotMark != 0)) ||
            (_markPhase == 1 && miss) ||
            (_markPhase == 2 && (echo.Length != 0 || mine.Length != 0 || hit || Shell && (float)Read(State, "Wait") != 0)) ||
            echo.Concat(mine).Any(p => p.Id != (Host ? "ratlab-echo-" : "ratlab-mole-") + _actor.NetworkObjectId ||
                !p.WorldPos.Equals(_fixedPoint)))
            throw new InvalidOperationException("report marker moved or leaked");
    }

    private static bool LivePin()
    {
        var pin = Pins("ratlab-mole-").SingleOrDefault();
        return _gotMark == 1 && pin && pin.transform.localScale.x > .01f && pin.WorldPos.Equals(_fixedPoint) &&
            pin.MaxTime is > 2.5f and <= MarkSeconds && Server < _expires;
    }

    private static IEnumerable<Func<bool>> FollowMark()
    {
        if (Shell)
        {
            yield return Until("mole sees one native pin", () => LivePin() && InFrame(ReportCaption(false)), 3);
            _observedPin = Pins("ratlab-mole-").Single();
            Log($"mark-pin target={_actor.NetworkObjectId} text=[{ReportCaption(false).text}] visible=True");
        }
        if (Host)
            Require("chef received only original echo", _sentEcho == 1 && _sentMark == 1 && Pin() &&
                Pin().WorldPos.Equals(_fixedPoint) && Server < _expires && (double)Read(State, "BoostUntil") == _expires);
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
                (Host || LivePin()));
            Log($"mark-fixed actor={_actor.NetworkObjectId} xyz={PointKey(pin.WorldPos)} movedMm={(int)(1000 * moved)}");
        }
        else
            Require("target receives neither report effect", _gotMark == 0 && !Pin());

        var chefStart = Body(_chef);
        var moleStart = Body(_shell);
        float hunger = _shell.HungerAmountVar.Value;
        _jumpArmed = true;
        Log($"mark-ready job={Job} actor={Id("Actor")} chef={_chef.NetworkObjectId} start={PointKey(chefStart)}");
        yield return Gate("jump-ready");
        if (Host)
        {
            Require("empty-handed jump available", !_chef.IsHoldingItem && _chef.CanControlCharacter() &&
                (double)Read(State, "BoostUntil") == _expires && Server < _expires);
            Sprint();
        }
        float Travel() => Vector3.ProjectOnPlane(Body(_chef) - chefStart, Vector3.up).magnitude;
        yield return Until("chef moved after ping", () => Travel() > .45f && _smoke == 1 &&
            _shell.HungerAmountVar.Value <= hunger - JumpCost &&
            (!Host || _landings == 1 && (double)Read(State, "BoostUntil") == 0), 2);
        yield return Delay(.15f);
        _jumpArmed = false;
        float drift = Vector3.Distance(Body(_shell), moleStart);
        Require("chef moved without moving the mole", Travel() > .45f && drift <= .08f && Controls(_chef) && Controls(_shell));
        Require("one paid jump with smoke at both ends", !_badPacket && _smoke == 1 && _payments == (Host ? 1 : 0) &&
            _puffs == 2 && _sounds == ((_origin - _landing).sqrMagnitude < 1f ? 1 : 2) &&
            Vector3.Distance(chefStart, _origin) < .12f && Vector3.Distance(Body(_chef), _landing) < .12f);
        Log($"mark-motion chef={_chef.NetworkObjectId} travelMm={(int)(Travel() * 1000)} mole={_shell.NetworkObjectId} driftMm={(int)(drift * 1000)} " +
            $"before={BitConverter.SingleToInt32Bits(hunger):X8} after={BitConverter.SingleToInt32Bits(_shell.HungerAmountVar.Value):X8} puffs={_puffs} sounds={_sounds}");
        if (Host)
        {
            var toward = Vector3.ProjectOnPlane(_fixedPoint - _landing, Vector3.up);
            float radius = Mathf.Max(2.25f, _chef.MaxGrabDistance + .25f);
            float gap = toward.magnitude - radius;
            Require("chef landed facing the original ping", !_badPacket && _landings == 1 &&
                Mathf.Min(Mathf.Abs(gap), Mathf.Abs(gap - .5f)) < .02f && Vector3.Distance(Body(_chef), _landing) < .12f &&
                Vector3.Angle(toward, _chef.CharacterController.transform.forward) < 1 &&
                Vector3.Angle(toward, Quaternion.Euler(0, _landingYaw, 0) * Vector3.forward) < .1f);
            Log($"mark-jump kind={JumpKind} epoch={_epoch} chef={_chef.NetworkObjectId} until={BitConverter.DoubleToInt64Bits(_expires)} " +
                $"xyz={PointKey(_landing)} yaw={_landingYaw.ToString("R", System.Globalization.CultureInfo.InvariantCulture)} radiusMm={Mathf.RoundToInt(radius * 1000)}");
        }
    }

    private static IEnumerable<Func<bool>> FinishMarks()
    {
        if (Shell)
        {
            yield return Until("natural mole pin expiry", () => !_observedPin, 4);
            double delta = Server - _expires;
            Require("mole hit expired on time", delta >= -.001 && delta < .3 && Pins("ratlab-mole-").Length == 0);
            Log($"mark-expired hitMs={(int)(delta * 1000)}");
        }
        yield return Gate("mark-expired");
        Require("no residual report effects", !Pin() && !ReportCaption(false) && !ReportCaption(true) &&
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
            yield return Until("empty result on reporter", () => _gotMark == 2 && InFrame(ReportCaption(true)), 4);
            var notice = ReportCaption(true);
            Require("only reporter sees empty result", notice.text == "No rats in sight" && _taunts == 2 &&
                !Pin() && Server < _expires && (float)Read(State, "Wait") == 0);
            Log($"mark-miss actor={_shell.NetworkObjectId} text=[{notice.text}] visible=True wait={Read(State, "Wait")}");
            yield return Until("empty result expires", () => !ReportCaption(true), 4);
            float shown = Time.unscaledTime - _missAt;
            Require("empty result expired on time", shown >= MissSeconds - .001f && shown < MissSeconds + .3f);
            Log($"mark-expired missMs={Mathf.RoundToInt(shown * 1000)}");
        }
        yield return Gate("miss-expired");
        Require("empty report no chef mark or jump", _sentEcho == (Host ? 1 : 0) && _landings == (Host ? 1 : 0) &&
            !ReportCaption(true) && !Pin() && (!Host || (double)Read(State, "BoostUntil") == 0));
    }
}
