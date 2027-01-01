using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static byte ViewAnswer => (byte)Read(Advanced("GambleView"), "Answer");
    private static object Hand => Read(Advanced("GambleView"), "State");
    private static bool HandVisible => (bool)Read(Advanced("GambleView"), "Visible");
    private static bool InHand => (bool)Read(Advanced("GambleView"), "Active");

    private static string BowlItems()
    {
        var items = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p && p.IsSpawned && p.isActiveAndEnabled && p.IsOwner && !p.HeldBy && p.ItemId == "cheese" &&
                p.HoldableByRat && p.HoldableByChef && p.TryGetComponent<RatEatable>(out var food) &&
                !food.IsTimingVar.Value && !food.IsPoisonedVar.Value && p.CanBeInteractedBy(_actor))
            .OrderBy(p => p.LastHeldBy ? 1 : 0).ThenBy(p => p.NetworkObjectId).Take(2).ToArray();
        Require("two unclaimed native meals before the bowl game", items.Length == 2);
        return string.Join("|", items.Select(p => p.NetworkObjectId));
    }

    private static void StageBowls()
    {
        var middle = new Vector3(-10.887f, 0, -3.924f);
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(middle + Vector3.right * 1.65f), Quaternion.LookRotation(Vector3.left));
            _chef.CameraPositionTransform.localEulerAngles = new Vector3(40, 0, 0);
        }
        else
        {
            var rat = Pilot ? _actor : _shell;
            rat.TeleportTo(Floor(middle + Vector3.forward * (Pilot ? -.35f : .35f)), Quaternion.LookRotation(Vector3.right));
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static bool BowlPrompt(bool result, bool hit = false, bool heldMove = false)
    {
        var screen = Canvas.GetScreen<GameScreen>().transform;
        var root = screen.Find("RatLab Bowl");
        if (!root || !root.gameObject.activeInHierarchy || GameObject.Find("RatLab Bowl Cover"))
            return false;
        var action = root.Find("Action")?.GetComponent<TextMeshProUGUI>();
        var clock = root.Find("Clock")?.GetComponent<TextMeshProUGUI>();
        var hint = root.Find("Hint")?.GetComponent<TextMeshProUGUI>();
        if (!Visible(action) || action.isTextTruncated || action.isTextOverflowing || !clock || !hint)
            return false;
        if (result)
            return !InHand && !HandVisible && !Visible(clock) && !Visible(hint) && action.text ==
                (hit ? Cook ? "抓住了！" : "厨师抓住了你" : Cook ? "空碗，鼠跑了！" : "厨师揭错了，你逃掉了！");
        return InHand && HandVisible && Visible(clock) && !clock.isTextTruncated && clock.text.EndsWith(" 秒") &&
            (Cook ? action.text == "走近碗，对准后按 E 揭开" && !Visible(hint) :
                action.text == (_answer switch { 1 => "你在 1 号碗，厨师左边", 2 => "你在 2 号碗，正中间", 3 => "你在 3 号碗，厨师右边", _ => null }) &&
                Mathf.Abs(GameCamera.instance.Cam.fieldOfView - GameCamera.instance.FirstPersonRatFov) < .2f &&
                Visible(hint) && !hint.isTextTruncated && !hint.isTextOverflowing &&
                hint.text == (heldMove ? "松开方向键，别让碗动" : "你被赌徒选中了，别暴露你在哪个碗下"));
    }

    private static IEnumerable<Func<bool>> CheckBowls()
    {
        int round = _cardsRound;
        var me = Game.GetControlledPlayerController();
        var stars = Game.RestaurantRatingVar.Value;
        yield return CardsGate("bowl-items", Host ? BowlItems() : "ok");
        var ids = CardsData("host", "bowl-items").Split('|').Select(s => ulong.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var spawned = Net.SpawnManager.SpawnedObjects;
        yield return Until("native bowl items", () => ids.All(spawned.ContainsKey));
        HashSet<ulong> Containers() => new(spawned.Values.Where(o => o && o.GetComponent<RatEnterable>()).Select(o => o.NetworkObjectId));
        var native = Containers();
        var first = spawned[ids[0]].GetComponent<PickUpInteractable>();
        var second = spawned[ids[1]].GetComponent<PickUpInteractable>();
        Require("bowl game starts empty and no earlier notices", CardTablesClear && first && second &&
            first != second && !first.HeldBy && !second.HeldBy && !_actor.HeldObject && !_shell.HeldObject &&
            !_chef.IsHoldingItem && _notices == 0 && _wire == 0 && _ready == 0 && ReadyActors.Count == 0);
        yield return CardsGate("bowl-empty");
        if (!Cook)
        {
            var rat = Pilot ? _actor : _shell;
            var item = Pilot ? first : second;
            var point = item.transform.position;
            rat.TeleportTo(point + Vector3.left * .16f + Vector3.up * .02f, Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            Require("bowl pickup in original interaction range", rat.IsOwner && rat.CanControlCharacter() &&
                item.CanBeInteractedBy(rat) && Vector3.Distance(point, rat.CharacterController.transform.position) <= rat.MaxInteractDistance);
            item.StartInteract(rat);
        }
        yield return Until("both possible opponents actually hold food", () => StockHold(_actor, first) && StockHold(_shell, second));
        StageBowls();
        yield return CardsGate("bowl-placed");
        yield return Delay(.9f);
        Require("both meals settled in the original grips", StockHold(_actor, first) && StockHold(_shell, second) &&
            first.LastHeldBy == _actor && second.LastHeldBy == _shell && !me.GetCurrentInteractable());
        static Vector3 Flat(PlayerController who) => Vector3.ProjectOnPlane(who.CharacterController.bounds.center, Vector3.up);
        var origin = me.CharacterController.transform.position;
        var eye = Cook ? _chef.CameraPositionTransform : ((RatController)me).FirstPersonCameraPosition;
        var facing = eye.rotation;
        var start = ServerNow;
        Log($"bowls r={round} stage=ready first={first.NetworkObjectId} second={second.NetworkObjectId} held=2");
        _warning = new RingObservation("draw", _actor);
        yield return CardsGate("bowl-ready");
        if (Cook)
            _shift = Time.frameCount + 1;

        // Identify the actual selected body from the native drop, independently of any role or hand message.
        bool Loose(RatController who, PickUpInteractable item) =>
            item && item.IsSpawned && !item.HeldBy && !who.HeldObject && item.OwnerClientId == NetworkManager.ServerClientId;
        yield return Until("one native drop", () => Loose(_actor, first) && StockHold(_shell, second) ||
            Loose(_shell, second) && StockHold(_actor, first), 5);
        bool tarotPicked = Loose(_actor, first);
        var target = tarotPicked ? _actor : _shell;
        var witness = tarotPicked ? _shell : _actor;
        var dropped = tarotPicked ? first : second;
        var kept = tarotPicked ? second : first;
        bool playing = Cook || target.IsOwner;
        bool heldMove = target.IsOwner && round == 1;
        string side = Cook ? "Chef" : playing ? "Rat" : "Observer";
        // A third player keeps the ordinary restaurant view and the other meal. Never read the host's referee.
        bool AtTable(PlayerController player) => Vector3.Distance(player.CharacterController.transform.position, KitchenCenter) < 5;
        float trace = Now + .5f;
        bool InKitchen()
        {
            bool arrived = AtTable(_chef) && AtTable(target) && !AtTable(witness) && target.EnteredObject &&
                target.EnteredObject.EnteredBy == target && target.EnteredObject.OwnerClientId == target.OwnerClientId &&
                (!playing || SeenHand("Pending") && BowlPrompt(false, heldMove: heldMove));
            if (!arrived && Now >= trace)
            {
                trace = Now + 1;
                Log($"kitchenEntry side={side} notices={_notices} ready={_ready} body={target.CharacterController.transform.position:F3} " +
                    $"chef={_chef.CharacterController.transform.position:F3} entered={target.EnteredObject?.NetworkObjectId} " +
                    $"action={Canvas.GetScreen<GameScreen>().transform.Find("RatLab Bowl/Action")?.GetComponent<TextMeshProUGUI>()?.text}");
            }
            return arrived;
        }
        yield return Until("native bodies in the kitchen and real two-way bowl occupancy", InKitchen, 6);
        yield return CardsGate("bowl-drawn", target.NetworkObjectId.ToString(CultureInfo.InvariantCulture));
        Require("both endpoints and witness saw the same native drop", Roles.All(r =>
            CardsData(r, "bowl-drawn") == target.NetworkObjectId.ToString(CultureInfo.InvariantCulture)));
        FinishGambleRing(target);
        var entrants = new PlayerController[] { _chef, target };
        Require("only occupied seats report ready once", ReadyActors.SetEquals(entrants
            .Where(p => Host && !p.IsOwner).Select(p => p.NetworkObjectId)) && _ready == (playing ? 1 : 0));
        var active = Containers();
        active.ExceptWith(native);
        var hand = Hand;
        byte bowl = ViewAnswer;
        double deadline = HandUntil("Pending");
        bool secret = bowl != 0;
        bool SameGrips() => Loose(target, dropped) && StockHold(witness, kept) && !witness.IsHeldByChef;
        Require("only the drawn rat sees the secret before the guess", Fresh && Epoch == _epoch && !_badPacket &&
            secret == target.IsOwner && bowl == _answer && _notices == (playing ? 2 : 0) && _wire == (playing && !Host ? 2 : 0) &&
            active.Count == 3 && SameGrips() && !_chef.IsHoldingItem && !_actor.IsLocallyMuted && !_shell.IsLocallyMuted &&
            (playing ? hand.Equals(_lastNotice) && BowlPrompt(false, heldMove: heldMove) && (byte)Read(hand, "Bowl") == 0 &&
                (uint)Read(hand, "Turn") == 1 && deadline > ServerNow && deadline <= ServerNow + 6.2 &&
                deadline >= HandUntil("Preparing") + 1 && HandUntil("Preparing") >= start + 4.8 &&
                _bowlIds != null && active.SetEquals(_bowlIds) &&
                (!secret || target.EnteredObject.NetworkObjectId == _bowlIds[bowl - 1]) :
                CardTablesClear && _bowlIds == null && deadline == 0 && me.CanControlCharacter() &&
                Vector3.Distance(origin, me.CharacterController.transform.position) < .10f) &&
            (!Cook || (float)Read(State, "Cooldown") == 30 && (float)Read(State, "Wait") > 0));
        string list = playing ? string.Join("/", _bowlIds) : "-";
        Log($"bowls r={round} stage=blind side={side} actor={me.NetworkObjectId} target={target.NetworkObjectId} " +
            $"turn={Read(hand, "Turn")} until={deadline.ToString("R", CultureInfo.InvariantCulture)} bowl={bowl} " +
            $"notices={_notices} wire={_wire} ready={_ready} secret={secret} ids={list} dropped={dropped.NetworkObjectId} kept={kept.NetworkObjectId}");

        if (heldMove)
        {
            var occupied = target.EnteredObject;
            var at = target.CharacterController.bounds.center;
            var spot = occupied.transform.position;
            float startPhysics = Time.fixedTime;
            yield return Delay(.20f);
            int stillMs = Millimeters(Time.fixedTime - startPhysics);
            int ratMm = Millimeters(GroundPlane(target.CharacterController.bounds.center - at).magnitude);
            int bowlMm = Millimeters(GroundPlane(occupied.transform.position - spot).magnitude);
            Require("entry direction is held while mouse and bowl stay still",
                InputController.instance.GetMove().x > .5f && CoveredBy(target, occupied) &&
                BowlPrompt(false, heldMove: true) && stillMs >= 100 && ratMm <= 10 && bowlMm <= 10);
            Move = Vector2.zero;
            yield return Until("neutral input restores the movement hint", () =>
                InputController.instance.GetMove() == Vector2.zero && CoveredBy(target, occupied) && BowlPrompt(false), 1);
            Log($"table r={round} stage=release target={target.NetworkObjectId} axis=right stillMs={stillMs} " +
                $"ratMm={ratMm} bowlMm={bowlMm} neutral=True");
        }
        // Only after the three blind observations does the test driver read the mouse's own answer.
        yield return CardsGate("bowl-blind");
        yield return CardsGate("bowl-secret", secret ? $"{target.NetworkObjectId}|{bowl}" : "-");
        int answer = bowl;
        if (Cook)
        {
            string owner = Roles.Single(r => CardsData(r, "seat").Split('|')[2] ==
                target.NetworkObjectId.ToString(CultureInfo.InvariantCulture));
            var observation = CardsData(owner, "bowl-secret").Split('|');
            answer = int.Parse(observation[1], CultureInfo.InvariantCulture);
            Require("blind chef uses only the selected rat's observed hand", bowl == 0 && answer is >= 1 and <= 3 &&
                observation[0] == target.NetworkObjectId.ToString(CultureInfo.InvariantCulture) &&
                Roles.Where(r => r != owner).All(r => CardsData(r, "bowl-secret") == "-"));
        }
        bool hit = round == 2;
        foreach (var step in PlayPhysicalBowls(target, answer, hit))
            yield return step;

        string outcome = hit ? "Hit" : "Miss";
        bool Captured() => _chef.HeldRat == target && target.IsHeldByChef &&
            target.HeldByVar.Value.TryGet(out ChefController cook) && cook == _chef;
        bool Home() => hit && target.IsOwner ?
            Captured() && Vector3.Distance(target.CharacterController.transform.position, _chef.RatHoldTransform.position) < .15f :
            Vector3.Distance(me.CharacterController.transform.position, origin) < .10f && Quaternion.Angle(eye.rotation, facing) < 5;
        yield return Until("native grip, camera and kitchen cleanup on return", () =>
            (playing ? SeenHand(outcome) && BowlPrompt(true, hit) : CardTablesClear) && !target.EnteredObject &&
            (hit ? Captured() : !_chef.IsHoldingItem && !target.IsHeldByChef) && Home() &&
            active.All(i => !spawned.ContainsKey(i)) && Read(Advanced("BowlStage"), "Root") == null, 4);
        var end = Hand;
        int expected = playing ? hit ? 5 : 4 : 0;
        Require("physical choice resolved once and original bodies returned", !_badPacket && Fresh && Epoch == _epoch &&
            _notices == expected && _wire == (Host ? 0 : expected) && ViewAnswer == 0 && (byte)Read(end, "Bowl") == 0 &&
            (playing ? end.Equals(_lastNotice) && Read(end, "Result").ToString() == outcome &&
                SeenHand("Lifting") && SeenHand("Chasing") == hit && HandUntil("Lifting") < deadline + .15 &&
                HandUntil(outcome) > ServerNow && (!hit || HandUntil(outcome) - 1.25 <= HandUntil("Chasing") + .1) :
                CardTablesClear && _ready == 0) && me.CanControlCharacter() && SameGrips() &&
            Containers().SetEquals(native) && Game.RestaurantRatingVar.Value == stars);
        string grip = _chef.HeldRat ? _chef.HeldRat.NetworkObjectId.ToString(CultureInfo.InvariantCulture) : "-";
        Log($"bowls r={round} stage=result side={side} actor={me.NetworkObjectId} target={target.NetworkObjectId} " +
            $"turn={Read(end, "Turn")} until={((double)Read(end, "Until")).ToString("R", CultureInfo.InvariantCulture)} " +
            $"bowl={Read(end, "Bowl")} result={(playing ? outcome : "None")} notices={_notices} wire={_wire} held={grip} free=True");
        yield return CardsGate("bowl-grip");
        if (Cook && hit)
        {
            var pickup = target.GetComponentInChildren<RatPickupInteractable>();
            yield return Until("original chef can release", () => Captured() && pickup.CanBeInteractedBy(_chef));
            pickup.StartInteract(_chef);
        }
        if (witness.IsOwner)
            kept.Drop(witness);
        yield return Until("original empty hands and private views cleared", () => !_chef.IsHoldingItem &&
            !target.IsHeldByChef && Loose(target, dropped) && Loose(witness, kept) && CardTablesClear);
        yield return CardsGate("bowl-clear");
        var from = Flat(me);
        Move = Vector2.right;
        yield return Until("native movement after private view", () => Vector3.Distance(from, Flat(me)) > .045f, 3);
        Move = Vector2.zero;
        Require("original body back under its owner's control", Game.GetControlledPlayerController() == me &&
            me.IsOwner && me.IsControlled && me.CanControlCharacter() && !me.HeldObject &&
            (!Cook || (float)Read(State, "Wait") > 0) && CardTablesClear);
        Log($"bowls r={round} stage=return target={target.NetworkObjectId} moved=True released=True clear=True");
        yield return CardsGate("bowl-return");
    }
}
