using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => GuestCooks ? "RushGuest" : "Rush";
    private static bool ValidPermit(string mode) => mode == "plain";
    private static string Progress => $"epoch={Epoch} job={Job} fresh={Fresh} frames={_frames} tier={Tier} energy={Power} aimed={_aimed} casts={_charges}/{_tosses}";
    private static string Outcome => $"epoch={_epoch} frames={_frames} aimed={_aimed} charges={_charges} tosses={_tosses} pulls={_issued}/{_played}/{_leaks}";
    internal static bool Pressed(bool use) => !use && PressSprint;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        WatchPackets(harmony);
        WatchCasts(harmony);
    }

    private static void TickScenario()
    {
        if (_language == Chinese && Fresh && Job == "None")
            SelectLanguage(true);
        ObserveGrip();
    }

    // Independent expectations for the package defaults. The host deliberately
    // omits both prices. Clients have conflicting local values of 33 and 17.
    private const int ChargePrice = 35, PullPrice = 5;
    private const int EscapeTugs = 20;
    private const float DefaultShove = 3.5f;
    private const int AfterCharge = 100 - ChargePrice, AfterToss = AfterCharge - ChargePrice;
    private const int PaidPulls = AfterCharge / PullPrice;
    private const int AllPresses = 3 + PaidPulls + 2; // three charges and two rejected taps
    private static int Reserve(int paid) => AfterCharge - paid * PullPrice;
    private static bool Strong => _actor && _actor.IsOwner;
    private static bool Shell => _shell && _shell.IsOwner;
    private static bool Cook => _chef && _chef.IsOwner;
    private static string _strongPeer;
    private static float Power => (float)Read(State, "Energy");
    private static byte Tier => (byte)Read(State, "HuntTier");
    private static double HuntUntil => (double)Read(State, "HuntUntil");
    private static float Wait => (float)Read(State, "Wait");
    private static float Yaw => _actor.FirstPersonCameraPosition.eulerAngles.y;
    private static Vector3 _center;
    private static Vector3 Lane => _center + Vector3.left * 1.35f + Vector3.back * .66f;
    private static Vector3 Body(PlayerController player) => player.CharacterController.transform.position;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static int _f = -1, _sprint = -1, _release = -1, _taunts;
    internal static bool PressF => !_stopped && (Time.frameCount == _f || Time.frameCount == _quickF);
    internal static bool PressSprint => !_stopped && Time.frameCount == _sprint;
    internal static bool Release => !_stopped && Time.frameCount == _release;
    internal static Vector2 Move;
    internal static Vector2 Look => Time.frameCount == _lookFrame ? new Vector2(_lookInput, 0) : Vector2.zero;
    private static void Sprint() => _sprint = Time.frameCount + 1;
    private static float _eye, _aim, _castYaw, _tossYaw;
    private static int _aimed, _charges, _stops, _tosses, _landStops, _tierFrames;
    private static double _castStart = -1;
    private static int _chefReady;
    private static int _observedFrame = -1, _ordinaryTaunts;

    // Eating the test cheese uses the stock food RPC. No seat should request a rat meal.
    // An ordinary food charge never grants the rat-meal buff. While held, the native meter shows
    // paid tugs in this grip, even when the rush cooldown or an empty reserve affects the hint.
    private static void CheckPullMeter(string stage, int progress, int energy)
    {
        if (!Strong)
            return;
        int paid = (int)Read(State, "Struggle");
        var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        string expected = $"挣脱 {progress} / {EscapeTugs}";
        bool shown = panel && panel.GetComponentsInChildren<TextMeshProUGUI>()
            .Any(label => label.name == "Time" && Visible(label) && !label.isTextOverflowing && Clean(label.text) == expected);
        Log($"pullMeter stage={stage} progress={paid}/{EscapeTugs} energy={Power} held={Held} shown={shown}");
        Require(stage + " tug meter follows this grip", Fresh && Held && shown && paid == progress &&
            Power == energy && (double)Read(State, "BoostUntil") == 0);
    }

    internal static void ObserveTaunt(RatController rat)
    {
        if (!rat || !rat.IsOwner || _epoch == 0 || (rat != _actor && (!GuestCooks || rat != _shell)))
            return;
        // A host enters the native ServerRpc once for sending and again for local execution.
        if (Host && _observedFrame == Time.frameCount)
            return;
        _observedFrame = Time.frameCount;
        if (rat == _shell)
        {
            _badPacket |= !PressF || !rat.CanControlCharacter() || !OtherHeld;
            Log($"ordinaryF actor={rat.NetworkObjectId} count={++_ordinaryTaunts} input={PressF} held={OtherHeld}");
            return;
        }
        _eye = Yaw;
        Log($"nativeF actor={rat.NetworkObjectId} count={++_taunts} eye={_eye:F3} input={PressF} control={rat.CanControlCharacter()}");
        _badPacket |= !PressF || !rat.CanControlCharacter();
    }

    // Read a copy of each datagram. Never consume, replace, delay or synthesize messages.
    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, n = reader.Length - p;
        if (n == 21)
        {
            UnexpectedMeal();
            return;
        }
        byte[] data = reader.ToArray();
        int I(int offset) => BitConverter.ToInt32(data, p + offset);
        ulong U(int offset) => BitConverter.ToUInt64(data, p + offset);
        float F(int offset) => BitConverter.ToSingle(data, p + offset);
        // Only a guest chef sends the opening readiness action, even with Hunter as the sole enabled style.
        if (n == 5)
        {
            byte action = data[p + 4];
            uint round = BitConverter.ToUInt32(data, p);
            _badPacket |= !GuestCooks || !Host || action != 4 || !Game || sender != Game.ChefClientIdVar.Value ||
                round == 0 || round != Epoch || _chefReady != 0;
            Log($"chefReady bytes=5 sender={sender} action={action} epoch={round} count={++_chefReady}");
            return;
        }
        if (n is not (FrameBytes or 8 or 40))
        {
            _badPacket = true;
            Log($"unexpected packet bytes={n} sender={sender}");
            return;
        }
        uint epoch = BitConverter.ToUInt32(data, p);
        _badPacket |= epoch == 0 || (_epoch != 0 && epoch != _epoch);
        if (n == 8)
        {
            _aim = F(4);
            if (!GuestCooks)
                RecordRequest();
            _badPacket |= !Host || !_actor || sender != _actor.OwnerClientId || _aim is not (>= 0 and < 360);
            Log($"aim bytes=8 sender={sender} count={++_aimed} yaw={_aim:F3} replica={(_actor ? Yaw : -1):F3}");
            return;
        }
        _badPacket |= Host || sender != NetworkManager.ServerClientId;
        if (n == FrameBytes)
        {
            _frames++;
            if (I(20) == 1)
            {
                byte level = data[p + 231];
                _badPacket |= level > 1 || F(232) != -1 || I(137) != 0 ||
                    (I(24) != 0 && I(24) != 12 && !(GuestCooks && I(24) == 4)) ||
                    data[p + 155] != EscapeTugs || data[p + 177] != PullPrice ||
                    data[p + 185] != 5 || data[p + 186] != ChargePrice ||
                    I(108) is < 0 or >= EscapeTugs || I(24) != 12 && (F(96) != 0 || I(108) != 0) ||
                    I(24) == 12 && (F(96) is not (>= 0 and <= 100) || BitConverter.ToDouble(data, p + 12) != 0) ||
                    data[p + 187] != 20 || data[p + 188] != 25 || data[p + 189] != 15;
                if (level == 1 && BitConverter.ToDouble(data, p + 223) > 0)
                    _tierFrames++;
            }
            return;
        }
        if (I(4) != 13)
            return;
        ulong id = U(8);
        float phase = F(36);
        if (phase == 4)
        {
            if (GuestCooks && Cook)
            {
                ReadGuestPull(sender, id, BitConverter.ToDouble(data, p + 16), F(24), F(28), F(32));
                return;
            }
            _badPacket = true;
            Log($"leaked pull id={id} to={Net.LocalClientId} count={++_leaks}");
            return;
        }
        float yaw = Quaternion.LookRotation(new Vector3(F(24), 0, F(32))).eulerAngles.y;
        _badPacket |= F(28) != 0 || Mathf.Abs(F(24) * F(24) + F(32) * F(32) - 1) > .001f;
        double stamp = BitConverter.ToDouble(data, p + 16);
        if (Strong && id == _actor.NetworkObjectId && phase == 0 && stamp > _castStart)
        { _charges++; _castYaw = yaw; _castStart = stamp; }
        else if (Strong && id == _actor.NetworkObjectId && phase == 3 && stamp == _castStart)
            _stops++;
        else if (Shell && id == _shell.NetworkObjectId && phase == 2 && stamp > _castStart)
        { _tosses++; _tossYaw = yaw; _castStart = stamp; }
        else if (Shell && id == _shell.NetworkObjectId && phase == 3 && stamp == _castStart)
            _landStops++;
        else
            _badPacket = true;
        Log($"rush bytes=40 id={id} phase={phase} yaw={yaw:F3} stamp={BitConverter.ToDouble(data, p + 16):F4}");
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

    private static void Place(bool toss, bool trail = false, bool solo = false)
    {
        var start = Lane + Vector3.right * (trail ? 1.45f : toss ? 2.7f : 0);
        var target = Lane + Vector3.right * (toss ? 1.98f : .72f);
        var side = target + Vector3.forward * 1.1f;
        if (Cook)
        {
            var at = Floor(solo ? side + Vector3.right * 1.33f : trail ? Lane : toss ? side : target);
            var aim = start + Vector3.up * .1f;
            var heading = Vector3.ProjectOnPlane(aim - at, Vector3.up);
            _chef.TeleportTo(ChefFloor(at), Quaternion.LookRotation(heading));
            _chef.CameraPositionTransform.localEulerAngles = new Vector3(
                Mathf.Clamp(Mathf.Atan2(at.y + 1.48f - aim.y, heading.magnitude) * Mathf.Rad2Deg, -65f, 70f), 0, 0);
        }
        else if (Strong)
            _actor.TeleportTo(Floor(start), Quaternion.Euler(0, trail ? 90f : toss ? 235f : 55f, 0));
        else
            _shell.TeleportTo(Floor(toss ? target : side), Quaternion.LookRotation(Vector3.left));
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

    private static IEnumerable<Func<bool>> Meal(string prefix = "", int reserve = 0)
    {
        if (Host)
        {
            var cheese = Instantiate(PrefabManager.instance.CheeseTrianglePrefab, _actor.GetItemPosition(), Quaternion.identity);
            cheese.NetworkObject.Spawn(destroyWithScene: true);
            Put(prefix + "cheese", cheese.NetworkObjectId.ToString(Culture));
        }
        yield return Until("cheese replicated", () => Has("host-" + prefix + "cheese") &&
            Net.SpawnManager.SpawnedObjects.ContainsKey(ulong.Parse(Data("host", prefix + "cheese"), Culture)));
        ulong id = ulong.Parse(Data("host", prefix + "cheese"), Culture);
        var food = Net.SpawnManager.SpawnedObjects[id].GetComponent<RatEatable>();
        var pickup = food.PickupInteractable;
        int score = Score(_actor, ScoreDataField_Rat.FoodEaten);
        float before = Power, amount = Mathf.Min(100, food.FoodAmount * 100);
        float expected = Mathf.Min(100, reserve + amount);
        Require(prefix + "real timed triangle and expected reserve", !food.InstantlyEat && !food.IsPoisonedVar.Value &&
            amount == 100 && !pickup.HeldBy && !_actor.HeldObject && before == (Strong ? reserve : 0) &&
            pickup.CanBeInteractedBy(_actor));
        yield return Gate(prefix + "meal-ready");
        if (Strong)
            pickup.StartInteract(_actor);
        yield return Until("pickup ownership", () => _actor.HeldObject == pickup && pickup.HeldBy == _actor &&
            pickup.OwnerClientId == _actor.OwnerClientId && food.CanBeInteractedBy(_actor));
        yield return Gate(prefix + "meal-held");
        if (Strong)
            food.StartInteract(_actor);
        yield return Until("native timer", () => food && food.IsTimingVar.Value && food.FillAmountVar.Value > 0);
        Require(prefix + "partial meal grants no energy", Power == before && Score(_actor, ScoreDataField_Rat.FoodEaten) == score);
        yield return Until("food despawn score and energy", () => (!food || !food.IsSpawned) && !_actor.HeldObject &&
            Score(_actor, ScoreDataField_Rat.FoodEaten) == score + 1 && (!Strong || Power == expected));
        Log($"meal id={id} score={score}->{Score(_actor, ScoreDataField_Rat.FoodEaten)} amount={amount} energy={Power} before={before}");
        Require(prefix + "one native meal grants private power", Power == (Strong ? expected : 0) && (!Strong || prefix != "" || Wait == 0));
        yield return Gate(prefix + "fed");
    }
    private static IEnumerable<Func<bool>> Impact(bool toss)
    {
        string task = toss ? "toss" : "push";
        int index = toss ? 2 : 1;
        float direction = toss ? -1 : 1;
        float intended = toss ? 270 : 90;
        Place(toss);
        yield return Gate(task + "-placed");
        yield return Delay(.75f);
        if (Strong)
            yield return Until("ready after cooldown", () => Fresh && Wait == 0 && _actor.CanControlCharacter());
        var runner = Body(_actor);
        PlayerController target = toss ? _shell : _chef;
        PlayerController other = toss ? _chef : _shell;
        var initial = Body(target);
        var witness = Body(other);
        var gap = initial - runner;
        Log($"lane kind={task} runner={runner:F3} target={initial:F3} witness={witness:F3} gap={gap:F3} yaw={Yaw:F3} power={Power}");
        Require(task + " ready", gap.x * direction is > .59f and < .85f && Mathf.Abs(gap.z) < .1f &&
            _actor.IsGroundedOrClimbing && !_actor.IsHeldByChef && !_actor.HeldObject && (!Strong || Power == (toss ? AfterCharge : 100)));
        yield return Gate(task + "-ready");
        if (Strong)
        {
            // Turn only our own first-person eye; the plugin reads it after the native Update.
            float before = Yaw;
            _actor.FirstPersonCameraPosition.rotation = Quaternion.Euler(-5, intended, 0);
            GameCamera.instance.HardsetPosition();
            Require(task + " fresh turn before F", Mathf.Abs(Mathf.DeltaAngle(before, Yaw)) > 28f);
            _f = Time.frameCount + 1;
        }
        float peak = 0;
        yield return Until(task + " replicated impact", () =>
        {
            var step = Body(target) - initial;
            peak = Mathf.Max(peak, step.y);
            return step.x * direction > (toss ? 1.6f : DefaultShove - .3f) &&
                (!Strong || (_taunts == index && _charges == index && _stops == index && Wait > 0 && Power == (toss ? AfterToss : AfterCharge))) &&
                (!Host || _aimed == index) && (!Shell || !toss || _tosses == 1);
        }, 4);
        yield return Delay(.65f);
        yield return Gate(task + "-eye", Strong ? _eye.ToString("R", Culture) : "-");
        float reference = float.Parse(Data(_strongPeer, task + "-eye"), Culture);
        float actual = Strong ? _castYaw : Host ? _aim : toss ? _tossYaw : reference;
        var forward = Quaternion.Euler(0, reference, 0) * Vector3.forward;
        var dashed = Body(_actor) - runner;
        var displacement = Body(target) - initial;
        float drift = Vector3.ProjectOnPlane(Body(other) - witness, Vector3.up).magnitude;
        float travel = Vector3.Dot(dashed, forward);
        float distance = Vector3.Dot(displacement, forward);
        Log($"impact kind={task} eye={reference:F3} wire={actual:F3} dash={travel:F3} delta={displacement:F3} forward={distance:F3} peak={peak:F3} drift={drift:F3} energy={Power} wait={Wait:F3} counts={_taunts}/{_aimed}/{_charges}/{_stops}/{_tosses}");
        Require(task + " follows owned camera once", !_badPacket && Mathf.Abs(Mathf.DeltaAngle(reference, intended)) < .3f &&
            Mathf.Abs(Mathf.DeltaAngle(actual, reference)) < .3f && travel is > .045f and < 1.98f &&
            Mathf.Abs(dashed.z) < .12f && (!Strong || (_taunts == index && _charges == index && _stops == index &&
            (float)Read(State, "Cooldown") == 5 && Wait > 0 && Power == (toss ? AfterToss : AfterCharge))) &&
            (!Host || _aimed == index) && (!Shell || _tosses == (toss ? 1 : 0)));
        Require(task + " physical result and witness", (toss ? distance is > 1.6f and < 2.2f :
            Mathf.Abs(distance - DefaultShove) < .17f && Mathf.Abs(displacement.y) < .10f && (!Cook || _chef.CanControlCharacter())) &&
            Mathf.Abs(displacement.z) < .15f && drift < .15f && (!toss || (!Shell || peak is > .8f and < 1.2f) &&
                !_shell.IsStunnedOrDead() && _shell.IsGroundedOrClimbing));
        yield return Gate(task + "-done");
    }

    private static int _steps;
    private static float _native, _spent;
    private static bool _record;
    internal static void SprintStep(RatController rat, float before)
    {
        if (!_record || !Strong || rat != _actor || !rat.IsSprinting || before <= 0 || before <= rat.SprintAmountVar.Value)
            return;
        _steps++;
        _native += Time.fixedDeltaTime / rat.Movement.SprintDuration;
        _spent += before - rat.SprintAmountVar.Value;
    }

    private static IEnumerable<Func<bool>> Meter(string label, byte tier)
    {
        yield return Gate(label + "-begin");
        if (Strong)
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
    private static IEnumerable<Func<bool>> Hunt()
    {
        Place(false, true);
        yield return Gate("track-lane");
        yield return Delay(.8f);
        int old = (int)Read(Advanced("TrailView"), "_count");
        Require("before hunt no trail mesh", !Track && Tier == 0 && HuntUntil == 0 && !Game.RatCage.CageDoorInteractable.IsOpenVar.Value);
        var from = Body(_actor);
        yield return Gate("walk");
        if (Strong)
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
            Sprint();
        yield return Until("Shift hunt", () => Fresh && HuntUntil > Net.ServerTime.Time && Tier == 0 && (!Host || (Track && Track.vertexCount >= 4)));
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
        if (Strong)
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
            Fresh && Tier == 1 && Score(_shell, ScoreDataField_Rat.TimesTrapped) == caught + 1);
        Log($"prison tier={Tier} until={HuntUntil:R} guestFrames={_tierFrames} score={Score(_shell, ScoreDataField_Rat.TimesTrapped)}");
        Require("one caged rat raises live tier", HuntUntil == stamp && !_actor.IsInCage() && (Host || _tierFrames > 0));
        Hud("pressure");
        yield return Gate("pressure");
        if (Host)
        {
            float free = _actor.HungerAmountVar.Value, prisoner = _shell.HungerAmountVar.Value;
            yield return Delay(.85f);
            float a = free - _actor.HungerAmountVar.Value, b = prisoner - _shell.HungerAmountVar.Value;
            Log($"hunger free={a:F7} prisoner={b:F7} ratio={a / b:F4}");
            Require("native hunger pressure excludes prisoner", b > 0 && Mathf.Abs(a / b - 1.15f) < .02f);
        }
        foreach (var wait in Meter("pressure-cost", 1))
            yield return wait;
        if (Strong)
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
        yield return Until("tier returns to zero", () => !_shell.IsInCage() && Fresh && Tier == 0 && HuntUntil == stamp);
        Require("rescue lowers same active hunt", HuntUntil > Net.ServerTime.Time && Score(_actor, ScoreDataField_Rat.RatsFreed) == saved + 1);
        foreach (var wait in Meter("released", 0))
            yield return wait;
        yield return Until("natural hunt end", () => Fresh && Tier == 0 && HuntUntil == 0 && !door.IsOpenVar.Value, 24);
        Require("hunt expired without resetting session", Epoch == _epoch && Net.ServerTime.Time >= stamp - .2);
        yield return Gate("expired");
    }
    private static int Answer(string question)
    {
        var normal = Regex.Match(question, @"^(\d+)([x+\-])(\d+) = \?$");
        var missing = Regex.Match(question, @"^\?\+(\d+) = (\d+)$");
        int Number(Group g) => int.Parse(g.Value, Culture);
        if (missing.Success)
            return Number(missing.Groups[2]) - Number(missing.Groups[1]);
        if (!normal.Success)
            throw new InvalidOperationException("unexpected computer text " + question);
        int a = Number(normal.Groups[1]), b = Number(normal.Groups[3]);
        return normal.Groups[2].Value switch { "x" => a * b, "+" => a + b, _ => a - b };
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
                pc.Puzzles.Any(p => p.GetText().Contains("x")) && pc.Puzzles[0].GetText() == first &&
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
        var tuning = Read(State, "Tuning");
        byte Tuned(string key) => (byte)Read(tuning, key);
        Log($"prices charge={Tuned("StrongCost")} pull={Tuned("PullCost")} cooldown={Tuned("StrongCd")}");
        Log($"tugSettings required={Tuned("StrongTugs")} budget={PaidPulls}");
        Require("v23 Hunter Strongman versus setup", _epoch != 0 && Game.GameModeVar.Value == GameMode.Versus &&
            !Game.InTestModeVar.Value && me && me.IsControlled && me.IsOwner && me.CanControlCharacter() &&
            (_chef.OwnerClientId != 0) == GuestCooks && !_chef.IsBotVar.Value && !Paired && Id("MoleOwnerPlusOne") == 0 &&
            (Cook ? Job == "Chef" && Read(State, "Style").ToString() == "Hunter" : Job is "Strongman" or "None") &&
            Tuned("StrongCd") == 5 && Tuned("StrongCost") == ChargePrice && Tuned("PullCost") == PullPrice && Tuned("StrongTugs") == EscapeTugs &&
            System.Runtime.InteropServices.Marshal.OffsetOf(Advanced("Frame"), "Struggle").ToInt32() == 104 &&
            System.Runtime.InteropServices.Marshal.OffsetOf(Advanced("Tuning"), "StrongTugs").ToInt32() == 6 &&
            System.Runtime.InteropServices.Marshal.OffsetOf(Advanced("Tuning"), "StrongCost").ToInt32() == 37 &&
            System.Runtime.InteropServices.Marshal.OffsetOf(Advanced("Tuning"), "PullCost").ToInt32() == 28 && Tuned("HuntSeconds") == 20 &&
            Tuned("HuntSpeed") == 25 && Tuned("HuntPressure") == 15);
        Log($"huntSettings seconds={Tuned("HuntSeconds")} speed={Tuned("HuntSpeed")} pressure={Tuned("HuntPressure")}");
        yield return Gate("seat", $"{Net.LocalClientId}|{Job}|{me.NetworkObjectId}");
        RatController Rat(string job)
        {
            var seat = Roles.Select(r => Data(r, "seat").Split('|')).Single(s => s[1] == job);
            return Game.RatControllers.Single(r => r && r.IsSpawned && r.OwnerClientId == ulong.Parse(seat[0], Culture) &&
                r.NetworkObjectId == ulong.Parse(seat[2], Culture));
        }
        _actor = Rat("Strongman");
        _shell = Rat("None");
        _strongPeer = Roles.Single(r => Data(r, "seat").Split('|')[1] == "Strongman");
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
        foreach (var wait in Meal())
            yield return wait;
        if (GuestCooks)
        {
            foreach (var wait in GuestHolder())
                yield return wait;
            Voice("final");
            yield break;
        }
        foreach (var wait in Impact(false))
            yield return wait;
        foreach (var wait in Impact(true))
            yield return wait;
        Place(false, solo: true);
        yield return Gate("refill-placement");
        yield return Delay(.65f);
        foreach (var wait in Meal("refill-", AfterToss))
            yield return wait;
        foreach (var wait in RunClearLane())
            yield return wait;
        foreach (var wait in Pulls())
            yield return wait;
        foreach (var wait in Hunt())
            yield return wait;
        foreach (var wait in Extra())
            yield return wait;
        Voice("final");
        Require("remote outcome and ownership retained", Owns(_chef) && Owns(_actor) && Owns(_shell) && _epoch == Epoch &&
            Fresh && !_badPacket && _aimed == (Host ? AllPresses : 0) && _charges == (Strong ? 3 : 0) &&
            _stops == _charges && _taunts == (Strong ? AllPresses : 0) && _tosses == (Shell ? 1 : 0) && _landStops == _tosses &&
            _issued == (Host ? PaidPulls : 0) && _played == _issued && _leaks == 0 && Power == 0 &&
            (Host ? _frames == 0 : _tierFrames > 0));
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
