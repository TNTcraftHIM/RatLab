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
    // docs/design.md 牧羊人和内鬼。两鼠局按独立基准计时，厨师通用基准仍为 30 秒。
    private const int ReportSeconds = 45;
    private const float MarkSeconds = 3f, ReportCost = .5f;
    private const int RouteBytes = 6 * sizeof(float);
    private static bool _marks, _miss, _jumpArmed;
    private static int _markPhase, _sentEcho, _sentMark, _gotMark;
    private static Vector3 _fixedPoint;
    private static double _expires;
    private static double _eyesUntil;
    private static SkinnedMeshRenderer _eyes;
    private static Material _normalEyes, _redEyes;
    private static int _landings, _arrived, _payments, _smoke, _puffs, _sounds, _tones;
    private static Vector3 _origin, _landing;
    private static float _landingYaw, _moleBefore, _targetBefore, _beforePress;
    private static bool _testingHunger, _refused;
    private static RatEatable _meal;
    private static int _mealDepth, _mealSounds;
    private static string _callout;
    private static RatController MarkTarget => _markPhase == 2 ? _shell : _actor;
    private static float Fullness => _shell.HungerAmountVar.Value;
    private static string Balance(float before) =>
        $"before={BitConverter.SingleToInt32Bits(before):X8} after={BitConverter.SingleToInt32Bits(Fullness):X8}";
    private static void Mark(string line) => Log($"mark-{line} phase={_markPhase}");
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
        harmony.Patch(AccessTools.Method(typeof(RatEatable), "SpawnSmokeClientRpc"),
            prefix: Hook(nameof(EnterMealSmoke)), postfix: Hook(nameof(LeaveMealSmoke)));
        if (Host)
        {
            CheckJumpFormat(Advanced("Cast"));
            harmony.Patch(AccessTools.Method(Advanced("Shepherd"), "Report"),
                prefix: Hook(nameof(ObserveReport)), postfix: Hook(nameof(Reported)));
            harmony.Patch(AccessTools.Method(Advanced("ShepherdJump"), "Land"),
                prefix: Hook(nameof(ObserveLanding)), postfix: Hook(nameof(Landed)));
            var wire = Read(_session, "Wire").GetType();
            harmony.Patch(AccessTools.Method(wire, "Send"), prefix: Hook(nameof(ObserveArrival)));
            harmony.Patch(AccessTools.Method(wire, "SignalAll"), prefix: Hook(nameof(ObserveSignal)));
        }
        Log($"mark-profile={(miss ? "hit-miss" : "hit")}");
    }

    private static void BeginMark(int phase)
    {
        _markPhase = phase;
        _landings = _arrived = _smoke = _puffs = _sounds = _tones = 0;
        _eyesUntil = 0;
        _eyes = _shell.RatAnimation.EyeTransform.GetComponent<SkinnedMeshRenderer>();
        _normalEyes = _eyes.sharedMaterial;
        _redEyes = _chef.Visuals.GetComponentInChildren<ChefEyeUpdater>(true).RobotEyeChasing;
        Require("normal mole eyes before ping", _normalEyes && _redEyes && _normalEyes != _redEyes);
        _beforePress = Fullness;
    }

    // Only the authoritative host runs Report. No native hunger tick can intervene before its Echo.
    private static void ObserveReport(RatController rat)
    {
        _badPacket |= _markPhase == 0 || !Host || rat != _shell || !rat.IsServer || !Controls(rat) ||
            !Controls(_actor) || _payments != _markPhase - 1 || _testingHunger != (Fullness < ReportCost);
        _moleBefore = Fullness;
        _targetBefore = _actor.HungerAmountVar.Value;
    }

    private static void Reported(bool __result)
    {
        _badPacket |= _actor.HungerAmountVar.Value != _targetBefore || _testingHunger == __result;
        if (_testingHunger)
        {
            _badPacket |= Fullness != _moleBefore || _sentEcho != 1 || _sentMark != 1 ||
                (double)Read(State, "BoostUntil") != 0;
            Mark($"denied epoch={Epoch} mole={_shell.NetworkObjectId} {Balance(_moleBefore)}");
        }
        else
            _badPacket |= _payments != _markPhase || _sentMark != _markPhase || Fullness != _moleBefore - ReportCost;
    }

    private static void ReceivedHungry(ulong sender, Packet packet)
    {
        const string key = "mole.hungry";
        const int offset = sizeof(uint) + sizeof(byte) + sizeof(ulong);
        if (!_testingHunger || _refused || !Shell || sender != NetworkManager.ServerClientId || packet.Epoch != _epoch ||
            packet.Role != "Mole" || packet.RoleKey != RoleBook.Key("Mole") || packet.Bytes != offset + key.Length ||
            System.Text.Encoding.UTF8.GetString((byte[])Read(packet, "_data"), offset, key.Length) != key)
        {
            Unexpected(packet, sender);
            return;
        }
        _refused = true;
        Mark($"refused epoch={packet.Epoch} from={sender} role={packet.RoleKey:x16} key={key}");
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
        _moleBefore = Fullness;
        _targetBefore = _actor.HungerAmountVar.Value;
        _badPacket |= _landings != 1 || !_jumpArmed || _markPhase == 0 || !ReferenceEquals(__args[0], _chef) ||
            Convert.ToInt32(Read(cast, "Kind")) != JumpKind || (ulong)Read(cast, "Actor") != _chef.NetworkObjectId ||
            (double)Read(cast, "Start") != _expires || Server >= _expires ||
            !(_landingYaw is >= 0 and < 360) || !(_landing.sqrMagnitude < float.PositiveInfinity);
    }

    // A host chef acknowledges locally. Compare balances across the full synchronous landing.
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
        Mark($"arrived epoch={Epoch} role={role:x16} owner={Net.LocalClientId} code={code} " +
            $"until={BitConverter.DoubleToInt64Bits(_expires)} chef={_chef.NetworkObjectId} start={PointKey(_origin)} end={PointKey(Body(_chef))}");
    }

    private static void Landed()
    {
        _badPacket |= !_jumpArmed || _arrived != 1 || _smoke != 1 || Fullness != _moleBefore ||
            _actor.HungerAmountVar.Value != _targetBefore;
        Mark($"landed epoch={Epoch} mole={_shell.NetworkObjectId} {Balance(_moleBefore)}");
    }

    private static Vector3 ReadPoint(byte[] data, int offset) =>
        new(BitConverter.ToSingle(data, offset), BitConverter.ToSingle(data, offset + 4), BitConverter.ToSingle(data, offset + 8));

    private static void SmokeRecord(string direction, ulong role, ulong owner, byte code) =>
        Mark($"smoke {direction} epoch={Epoch} role={role:x16} owner={owner} code={code} job={Job} actor={Id("Actor")} " +
            $"at={BitConverter.DoubleToInt64Bits(Server)} start={PointKey(_origin)} end={PointKey(_landing)}");

    private static void EyeSignal(string direction, ulong role, ulong owner, byte code, byte[] data, int offset)
    {
        if (_eyesUntil != 0 || _testingHunger || !Fresh || Epoch != _epoch || !_shell || !Controls(_shell) ||
            role != RoleBook.Key("Mole") || owner != _shell.OwnerClientId || code != 1 || data.Length != offset + sizeof(double))
        {
            _badPacket = true;
            return;
        }
        _eyesUntil = BitConverter.ToDouble(data, offset);
        _badPacket |= !(_eyesUntil > Server && _eyesUntil <= Server + MarkSeconds + .1);
        if (_marks)
            Mark($"eyes {direction} epoch={Epoch} role={role:x16} owner={owner} code={code} until={BitConverter.DoubleToInt64Bits(_eyesUntil)}");
    }

    private static void ObserveSignal(ulong role, ulong owner, byte code, byte[] data)
    {
        if (role == RoleBook.Key("Mole"))
        {
            EyeSignal($"tx data={data.Length}", role, owner, code, data, 0);
            return;
        }
        _badPacket |= !_jumpArmed || _arrived != 1 || _payments != _markPhase || ++_smoke != 1 || Epoch != _epoch || Job != "Chef" ||
            role != RoleBook.Key("Shepherd") || owner != _chef.OwnerClientId || code != 2 || data.Length != RouteBytes ||
            !ReadPoint(data, 0).Equals(_origin) || !ReadPoint(data, RouteBytes / 2).Equals(_landing);
        SmokeRecord($"tx data={data.Length}", role, owner, code);
    }

    private static void ReceivedSignal(ulong sender, Packet packet)
    {
        // Packet validates the header and role. Read owner and route from the same independent copy.
        const int ownerOffset = sizeof(uint) + sizeof(byte) + sizeof(ulong);
        const int routeOffset = ownerOffset + sizeof(ulong) + sizeof(byte);
        var data = (byte[])Read(packet, "_data");
        ulong owner = BitConverter.ToUInt64(data, ownerOffset);
        if (packet.Role == "Mole" && !Host && sender == NetworkManager.ServerClientId && packet.Epoch == _epoch)
        {
            EyeSignal($"rx bytes={packet.Bytes} from={sender}", packet.RoleKey, owner, packet.Code, data, routeOffset);
            return;
        }
        if (Host || sender != NetworkManager.ServerClientId || _markPhase == 0 || !_jumpArmed || _smoke != 0 ||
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

    // The native cheese despawn uses the same SmokePuff event as a warp. A host may enter its
    // own ClientRpc recursively. Separate only this cube's playback, not the entire eating stage.
    private static void EnterMealSmoke(RatEatable __instance)
    {
        if (ReferenceEquals(__instance, _meal))
            _mealDepth++;
    }

    private static void LeaveMealSmoke(RatEatable __instance)
    {
        if (ReferenceEquals(__instance, _meal))
            _mealDepth--;
    }

    private static void ObservedSound(FMOD.Studio.EventInstance __instance, FMOD.RESULT __result)
    {
        if (_markPhase == 0 || __instance.getDescription(out var sound) != FMOD.RESULT.OK)
            return;
        // NativeHud plays Checkbox_Check once when the chef's jump window opens.
        if (Host && _sentEcho == _markPhase && _landings == 0 && AudioManager.instance &&
            sound.getID(out var id) == FMOD.RESULT.OK && id.Equals(AudioManager.instance.Checkbox_Check.Guid))
            _badPacket |= __result != FMOD.RESULT.OK || ++_tones != 1;
        if (sound.getPath(out var path) != FMOD.RESULT.OK || path != "event:/Interactions/SmokePuff")
            return;
        if (_mealDepth > 0)
        {
            _badPacket |= _jumpArmed || __result != FMOD.RESULT.OK || ++_mealSounds != 1;
            return;
        }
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
        bool valid = Host && _markPhase != 0 && !_testingHunger && _epoch == Epoch && _actor && _shell &&
            recipient == (kind == EchoKind ? _chef.OwnerClientId : _shell.OwnerClientId) &&
            actor == MarkTarget.NetworkObjectId && yaw == 0 && point.Equals(Body(MarkTarget)) &&
            Math.Abs(until - Server - MarkSeconds) < .0001;
        if (kind == EchoKind)
        {
            _fixedPoint = point;
            _expires = until;
            valid &= ++_sentEcho == _markPhase && ++_payments == _markPhase &&
                _moleBefore is >= ReportCost and <= 1 && Fullness == _moleBefore - ReportCost &&
                _actor.HungerAmountVar.Value == _targetBefore;
            Mark($"paid epoch={Epoch} mole={_shell.NetworkObjectId} owner={_shell.OwnerClientId} {Balance(_moleBefore)}");
        }
        else
            valid &= ++_sentMark == _markPhase && _sentEcho == _markPhase && until == _expires && point.Equals(_fixedPoint);
        _badPacket |= !valid;
        Mark($"send kind={kind} epoch={_epoch} to={recipient} actor={actor} " +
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
            actor == MarkTarget.NetworkObjectId && until > Server && until <= Server + MarkSeconds + .1 &&
            !_testingHunger && yaw == 0 && Vector3.Distance(point, Body(MarkTarget)) < .12f;
        _badPacket |= !valid;
        _expires = until;
        _fixedPoint = point;
        Mark($"rx kind={MoleMarkKind} bytes={packet.Bytes} epoch={epoch} from={sender} actor={actor} " +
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
        return Visible(result) && (empty ? result.text is "Pinged your location." or "已报出你的位置" :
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
            throw new InvalidOperationException($"report participants or packet: bad={_badPacket} fresh={Fresh} pairOff={PairOff} " +
                $"epoch={Epoch}/{_epoch} owner={Id("MoleOwnerPlusOne")}/{_shell.OwnerClientId + 1} " +
                $"puffs={_puffs} sounds={_sounds} meal={_mealSounds} depth={_mealDepth}");
        var echo = Pins("ratlab-echo-");
        var mine = Pins("ratlab-mole-");
        var hit = ReportCaption(false);
        var miss = ReportCaption(true);
        if (Caption("Mole miss") || ReportCaption(true, "Skill feedback/Feedback") || ReportCaption(false, "Skill feedback/Feedback") ||
            echo.Length > 1 || mine.Length > 1 || (!Host && echo.Length != 0) ||
            (!Shell && (mine.Length != 0 || hit || miss || _gotMark != 0)) ||
            (_markPhase == 1 && miss) || (_markPhase == 2 && hit) ||
            echo.Concat(mine).Any(p => p.Id != (Host ? "ratlab-echo-" : "ratlab-mole-") + MarkTarget.NetworkObjectId ||
                !p.WorldPos.Equals(_fixedPoint)))
            throw new InvalidOperationException("report marker moved or leaked");
    }

    private static bool LivePin(AlertMessageElement pin)
    {
        return pin && pin.transform.localScale.x > .01f && pin.WorldPos.Equals(_fixedPoint) &&
            pin.transform.parent.localScale == Vector3.one * .6f && !pin.SetAngle && pin.ShakeTime == float.MaxValue &&
            pin.MaxTime is > 2.5f and <= MarkSeconds && Server < _expires;
    }

    private static IEnumerable<Func<bool>> FollowMark()
    {
        bool empty = _markPhase == 2;
        var target = MarkTarget;
        if (Shell)
        {
            yield return Until("mole sees one native pin", () => _gotMark == _markPhase &&
                LivePin(Pins("ratlab-mole-").SingleOrDefault()) && InFrame(ReportCaption(empty)) &&
                (float)Read(State, "Wait") > 0, 3);
            _observedPin = Pins("ratlab-mole-").Single();
            float wait = (float)Read(State, "Wait");
            float cooldown = (float)Read(State, "Cooldown");
            Require("both reports start a full private cooldown", wait is > ReportSeconds - MarkSeconds and <= ReportSeconds &&
                cooldown == ReportSeconds && _taunts == (empty ? 3 : 1));
            Mark($"pin target={target.NetworkObjectId} text=[{ReportCaption(empty).text}] visible=True " +
                $"cooldown={cooldown} waitMs={Mathf.RoundToInt(wait * 1000)}");
        }
        if (Host)
        {
            const string path = "Skill feedback/Feedback";
            yield return Until("ordinary chef marker and teleport prompt", () =>
                LivePin(Pin()) && InFrame(Caption(path)) && _tones == 1, 3);
            string message = Caption(path).text;
            _callout ??= message;
            Require("chef received the same ready prompt and sound", _sentEcho == _markPhase && _sentMark == _markPhase &&
                (double)Read(State, "BoostUntil") == _expires && message == _callout &&
                message.StartsWith("按 ", StringComparison.Ordinal) && message.EndsWith(" 传送", StringComparison.Ordinal));
            Mark($"cue target={target.NetworkObjectId} text=[{message}] visible=True tones={_tones}");
        }
        // The first-person reporter can have hidden visuals. Observe visible geometry on the other rat.
        yield return Until("mole eye signal and red material", () => Server < _eyesUntil &&
            _eyes.sharedMaterial == _redEyes && (!Pilot || _eyes.enabled && _eyes.gameObject.activeInHierarchy &&
                !_eyes.forceRenderingOff), 3);
        Require("eye signal agrees with private marker deadline", Pilot || _eyesUntil == _expires);
        Mark($"look mole={_shell.NetworkObjectId} red=True visible={_eyes.enabled && _eyes.gameObject.activeInHierarchy && !_eyes.forceRenderingOff}");
        yield return Gate("mark-seen-" + _markPhase);
        var start = Body(target);
        if (target.IsOwner)
            Move = empty ? Vector2.right : Vector2.up;
        yield return Delay(.23f);
        Move = Vector2.zero;
        yield return Delay(.32f);
        float moved = Vector3.Distance(Body(target), start);
        Require("target moved under native input", moved > .06f && target.CanControlCharacter() == target.IsOwner);
        if (Shell || Host)
        {
            var pin = Host ? Pin() : _observedPin;
            Require("snapshot stays at reported point", LivePin(pin) && Vector3.Distance(Body(target), pin.WorldPos) > .06f);
            Mark($"fixed actor={target.NetworkObjectId} xyz={PointKey(pin.WorldPos)} movedMm={(int)(1000 * moved)}");
        }
        else
            Require("target receives neither report effect", _gotMark == 0 && !Pin());

        var chefStart = Body(_chef);
        var moleStart = Body(_shell);
        float hunger = Fullness;
        Require("report already paid on every peer", hunger < ReportCost && hunger <= _beforePress - ReportCost);
        _jumpArmed = true;
        Mark($"ready job={Job} actor={Id("Actor")} chef={_chef.NetworkObjectId} {Balance(_beforePress)} start={PointKey(chefStart)}");
        yield return Gate("jump-ready-" + _markPhase);
        if (Host)
        {
            Require("empty-handed jump available", !_chef.IsHoldingItem && _chef.CanControlCharacter() &&
                (double)Read(State, "BoostUntil") == _expires && Server < _expires);
            Sprint();
        }
        float Travel() => Vector3.ProjectOnPlane(Body(_chef) - chefStart, Vector3.up).magnitude;
        yield return Until("chef moved after ping", () => Travel() > .45f && _smoke == 1 &&
            (!Host || _landings == 1 && (double)Read(State, "BoostUntil") == 0), 2);
        yield return Delay(.15f);
        _jumpArmed = false;
        float drift = Vector3.Distance(Body(_shell), moleStart);
        Require("chef moved without moving the mole", Travel() > .45f && drift <= .08f && Controls(_chef) && Controls(_shell));
        Require("red eyes last past local landing", Server < _eyesUntil && _eyes.sharedMaterial == _redEyes);
        Require("one free jump with smoke at both ends", !_badPacket && _smoke == 1 && _payments == (Host ? _markPhase : 0) &&
            _puffs == 2 && _sounds == ((_origin - _landing).sqrMagnitude < 1f ? 1 : 2) &&
            Vector3.Distance(chefStart, _origin) < .12f && Vector3.Distance(Body(_chef), _landing) < .12f);
        Mark($"motion chef={_chef.NetworkObjectId} travelMm={(int)(Travel() * 1000)} mole={_shell.NetworkObjectId} driftMm={(int)(drift * 1000)} " +
            $"{Balance(hunger)} puffs={_puffs} sounds={_sounds} red=True");
        if (Host)
        {
            var toward = Vector3.ProjectOnPlane(_fixedPoint - _landing, Vector3.up);
            float radius = Mathf.Max(2.25f, _chef.MaxGrabDistance + .25f);
            float gap = toward.magnitude - radius;
            Require("chef landed facing the original ping " + _markPhase, !_badPacket && _landings == 1 &&
                Mathf.Min(Mathf.Abs(gap), Mathf.Abs(gap - .5f)) < .02f && Vector3.Distance(Body(_chef), _landing) < .12f &&
                Vector3.Angle(toward, _chef.CharacterController.transform.forward) < 1 &&
                Vector3.Angle(toward, Quaternion.Euler(0, _landingYaw, 0) * Vector3.forward) < .1f);
            Mark($"jump kind={JumpKind} epoch={_epoch} chef={_chef.NetworkObjectId} until={BitConverter.DoubleToInt64Bits(_expires)} " +
                $"xyz={PointKey(_landing)} yaw={_landingYaw.ToString("R", System.Globalization.CultureInfo.InvariantCulture)} radiusMm={Mathf.RoundToInt(radius * 1000)}");
        }
    }

    private static IEnumerable<Func<bool>> ExpireMark()
    {
        if (Host)
            yield return Until("natural marker expiry", () => !Pin(), 5);
        if (Shell)
        {
            yield return Until("natural mole pin expiry", () => !_observedPin, 4);
            double delta = Server - _expires;
            Require("mole pin expired on time", delta >= -.001 && delta < .3 && Pins("ratlab-mole-").Length == 0);
            Mark($"expired lateMs={(int)(delta * 1000)}");
        }
        yield return Until("native eye material restored", () => _eyes.sharedMaterial == _normalEyes, 4);
        Require("red eyes expired after the three second window", Server >= _eyesUntil);
        Mark($"restored mole={_shell.NetworkObjectId} until={BitConverter.DoubleToInt64Bits(_eyesUntil)}");
        yield return Gate("mark-expired-" + _markPhase);
        Require("no residual report effects", !Pin() && !ReportCaption(false) && !ReportCaption(true) &&
            Pins("ratlab-mole-").Length == 0 && (Host ? _sentEcho == _markPhase && _sentMark == _markPhase :
                _gotMark == (Shell ? _markPhase : 0)));
    }

    private static IEnumerable<Func<bool>> FinishMarks()
    {
        foreach (var wait in ExpireMark())
            yield return wait;
        if (_miss)
        {
            foreach (var wait in EmptyReport())
                yield return wait;
            foreach (var wait in FollowMark())
                yield return wait;
            foreach (var wait in ExpireMark())
                yield return wait;
        }
        foreach (var wait in EatCheese("meal"))
            yield return wait;
        if (Host)
        {
            double now = Server;
            float wait = (float)AccessTools.Method(Advanced("Shepherd"), "ReportWait").Invoke(null, new object[] { now });
            Require("eating leaves the report deadline unchanged", wait > 0 &&
                Math.Abs(now + wait - (_expires - MarkSeconds + ReportSeconds)) < .001);
            Mark($"cooldown now={BitConverter.DoubleToInt64Bits(now)} waitMs={Mathf.RoundToInt(wait * 1000)}");
        }
        if (Shell)
        {
            // Wait for at least one post-meal frame before sampling the personal cooldown.
            int frame = _frames;
            yield return Until("post-meal private cooldown", () => _frames > frame);
            float wait = (float)Read(State, "Wait");
            Require("private cooldown continues after eating", wait > 0 &&
                Math.Abs(Server + wait - (_expires - MarkSeconds + ReportSeconds)) < .5);
            Mark($"cooldown now={BitConverter.DoubleToInt64Bits(Server)} waitMs={Mathf.RoundToInt(wait * 1000)}");
        }
        WatchPrivacy();
        Log($"mark-count sentEcho={_sentEcho} sentMark={_sentMark} received={_gotMark} reports={_reports} taunts={_taunts} leaks=0");
        _markPhase = 0;
    }

    private static IEnumerable<Func<bool>> EmptyReport()
    {
        // Let the first cooldown expire naturally. Without food a second report must be refused.
        BeginMark(2);
        _testingHunger = true;
        if (Shell)
        {
            yield return Until("natural mole cooldown", () => (float)Read(State, "Wait") == 0 &&
                Screen.GetComponentsInChildren<TextMeshProUGUI>().Any(t => Visible(t) &&
                    t.text == "You need 50% Fullness to ping."), ReportSeconds + 5);
            Require("mole hungry before snack", Fullness < ReportCost && _shell.CanControlCharacter() &&
                Server >= _expires - MarkSeconds + ReportSeconds - .1);
            Hud("hungry");
        }
        yield return Gate("hungry", limit: ReportSeconds + 10);
        if (Shell)
        {
            Taunt();
            yield return Until("only the hungry reporter receives refusal", () => _refused);
        }
        yield return Gate("refused");
        Require("rejected report leaves cooldown and markers untouched", !Pin() && !_badPacket &&
            (Host ? _reports == 2 && _sentEcho == 1 && _sentMark == 1 :
                Shell ? _taunts == 2 && _gotMark == 1 && (float)Read(State, "Wait") == 0 : _gotMark == 0));
        _testingHunger = false;
        foreach (var wait in EatCheese("snack"))
            yield return wait;
        Place(true);
        yield return Gate("miss-position");
        yield return Delay(1.2f);
        if (Shell)
        {
            _shell.FirstPersonCameraPosition.rotation = Quaternion.AngleAxis(180, Vector3.up) * _shell.FirstPersonCameraPosition.rotation;
            float TargetDepth() => GameCamera.instance.Cam.WorldToViewportPoint(_actor.CharacterController.bounds.center).z;
            yield return Until("empty first-person view", () => TargetDepth() < -.1f, 3);
            Require("empty report target behind camera", _shell.InFirstPersonVar.Value && _shell.CanControlCharacter() &&
                (float)Read(State, "Wait") == 0 && Fullness >= ReportCost);
        }
        _beforePress = Fullness;
        yield return Gate("miss-armed");
        if (Shell)
            Taunt();
        if (Host)
            yield return Until("empty report from mole", () => _reports == 3 && _sentMark == 2 && Pin(), 5);
    }

    private static IEnumerable<Func<bool>> EatCheese(string stage)
    {
        // Same stock instant cheese interaction as CardsTarot. Do not write hunger or cooldown.
        string item = "";
        if (Host)
            item = UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && p.isActiveAndEnabled && !p.HeldBy && p.ItemId == "cheese" &&
                    p.TryGetComponent<RatEatable>(out var food) && food.InstantlyEat && !food.IsPoisonedVar.Value &&
                    food.FoodAmount == ReportCost)
                .OrderBy(p => p.NetworkObjectId).First().NetworkObjectId.ToString();
        yield return Gate(stage + "-food", item);
        ulong id = ulong.Parse(Data("host", stage + "-food"));
        var cube = UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Single(p => p.IsSpawned && p.NetworkObjectId == id);
        _meal = cube.GetComponent<RatEatable>();
        _mealSounds = 0;
        if (Shell)
        {
            _shell.TeleportTo(cube.transform.position + Vector3.left * .16f + Vector3.up * .02f,
                Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            Require("native cheese pickup", _shell.CanControlCharacter() && !_shell.HeldObject && !cube.HeldBy &&
                cube.CanBeInteractedBy(_shell) && Vector3.Distance(cube.transform.position, Body(_shell)) <= _shell.MaxInteractDistance);
            cube.StartInteract(_shell);
        }
        yield return Until("native cheese held", () => cube.HeldBy == _shell && _shell.HeldObject == cube &&
            cube.OwnerClientId == _shell.OwnerClientId);
        float before = Fullness;
        yield return Gate(stage + "-held");
        if (Shell)
        {
            Require("native instant cheese", _meal.InstantlyEat && _meal.CanBeInteractedBy(_shell));
            _meal.StartInteract(_shell);
        }
        yield return Until("native snack replenishes the mole", () => (!cube || !cube.IsSpawned) && !_shell.HeldObject &&
            Fullness > ReportCost);
        Require("one native cheese puff on this peer", _mealDepth == 0 && _mealSounds == 1);
        _meal = null;
        Mark($"{stage} mole={_shell.NetworkObjectId} {Balance(before)} eatSounds={_mealSounds}");
        yield return Gate(stage + "-fed");
    }
}
