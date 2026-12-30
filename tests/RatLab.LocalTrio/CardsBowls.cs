using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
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

    private static bool StockHold(RatController rat, PickUpInteractable item) =>
        rat && rat.IsSpawned && item && item.IsSpawned && item.HeldBy == rat && rat.HeldObject == item &&
        item.OwnerClientId == rat.OwnerClientId;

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

    // Compare the actual local UI to the private notice. Only the rat gets a different keycap and marker.
    private static bool BlindPanel(byte bowl)
    {
        var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Gamble/Panel");
        if (!panel || !panel.gameObject.activeInHierarchy || !InHand || !HandVisible)
            return false;
        var title = panel.Find("Title")?.GetComponent<TextMeshProUGUI>();
        var table = panel.Find("Table")?.GetComponent<RawImage>();
        if (!Visible(title) || title.isTextTruncated || !table ||
            (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                (!table.isActiveAndEnabled || !table.texture)))
            return false;
        var caps = Enumerable.Range(1, 3).Select(i => panel.Find($"Bowl {i}/Keycap/Paper")?.GetComponent<Image>()).ToArray();
        if (caps.Any(c => !c || !c.isActiveAndEnabled))
            return false;
        var secret = panel.Find("Secret");
        if (Cook)
            return !secret && bowl == 0 && title.text == "老鼠藏在哪只碗下？" && caps.All(c => c.color == caps[0].color);
        return bowl is >= 1 and <= 3 && title.text == $"你在 {bowl} 号碗下" && secret && secret.gameObject.activeInHierarchy &&
            Mathf.Abs(secret.localPosition.x - panel.Find("Bowl " + bowl).localPosition.x) < .1f &&
            caps.Count(c => c.color == caps[bowl - 1].color) == 1;
    }

    private static bool BowlResult(byte answer, byte choice, bool hit)
    {
        var line = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Gamble Result/Message")?.GetComponent<TextMeshProUGUI>();
        string expected = hit
            ? Cook ? $"猜中了！你从 {answer} 号碗下抓到了老鼠" : $"厨师猜中了！你在 {answer} 号碗下被抓了"
            : Cook ? $"{choice} 号碗是空的！老鼠藏在 {answer} 号碗下" : $"厨师掀了 {choice} 号碗，你从 {answer} 号碗下跑了";
        return !InHand && !HandVisible && Visible(line) && !line.isTextTruncated && line.text == expected;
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
        var first = spawned[ids[0]].GetComponent<PickUpInteractable>();
        var second = spawned[ids[1]].GetComponent<PickUpInteractable>();
        Require("bowl game starts empty and no earlier notices", CardTablesClear && first && second &&
            first != second && !first.HeldBy && !second.HeldBy && !_actor.HeldObject && !_shell.HeldObject &&
            !_chef.IsHoldingItem && _notices == 0 && _wire == 0 && _picks == 0);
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
        var origin = Flat(me);
        var start = ServerNow;
        Log($"bowls r={round} stage=ready first={first.NetworkObjectId} second={second.NetworkObjectId} held=2");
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
        string side = Cook ? "Chef" : playing ? "Rat" : "Observer";
        if (playing)
            yield return Until("own private table", () => _notices == 1 && HandVisible && InHand, 3);
        yield return CardsGate("bowl-drawn", target.NetworkObjectId.ToString(CultureInfo.InvariantCulture));
        Require("both endpoints and witness saw the same native drop", Roles.All(r =>
            CardsData(r, "bowl-drawn") == target.NetworkObjectId.ToString(CultureInfo.InvariantCulture)));
        if (playing)
        {
            Move = Vector2.right;
            // A stale interaction must not restore the dropped object to either locked hand.
            dropped.StartInteract(me);
        }
        yield return Delay(.22f);
        Move = Vector2.zero;
        var hand = Hand;
        byte bowl = (byte)Read(hand, "Bowl");
        double deadline = (double)Read(hand, "Until");
        bool locked = !me.CanControlCharacter();
        bool marker = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Gamble/Panel/Secret");
        Require("only the drawn rat sees the secret before the guess", Fresh && Epoch == _epoch && !_badPacket &&
            locked == playing && marker == target.IsOwner && _notices == (playing ? 1 : 0) && _wire == (playing && !Host ? 1 : 0) &&
            (playing ? hand.Equals(_lastNotice) && BlindPanel(bowl) && (byte)Read(hand, "Choice") == 0 &&
                (uint)Read(hand, "Turn") == 1 && deadline > ServerNow && me.PossibleInteractables.Count == 0 &&
                !me.GetCurrentInteractable() && Vector3.Distance(Flat(me), origin) < .08f :
                CardTablesClear && bowl == 0 && deadline == 0) &&
            Loose(target, dropped) && StockHold(witness, kept) && !_chef.IsHoldingItem &&
            (!Cook || (float)Read(State, "Cooldown") == 30 && (float)Read(State, "Wait") > 0 &&
                deadline >= start + 4.8 && deadline <= ServerNow + 5.2));
        Log($"bowls r={round} stage=blind side={side} actor={me.NetworkObjectId} target={target.NetworkObjectId} " +
            $"turn={Read(hand, "Turn")} until={deadline.ToString("R", CultureInfo.InvariantCulture)} bowl={bowl} choice=0 " +
            $"notices={_notices} wire={_wire} locked={locked} secret={marker} dropped={dropped.NetworkObjectId} kept={kept.NetworkObjectId}");

        // No chef reads a test answer until all three peers have committed their blind observations.
        yield return CardsGate("bowl-blind");
        yield return CardsGate("bowl-secret", target.IsOwner ? $"{target.NetworkObjectId}|{bowl}" : "-");
        bool hit = round == 2;
        _choosing = true;
        yield return CardsGate("bowl-choosing");
        if (Cook)
        {
            string owner = Roles.Single(r => CardsData(r, "seat").Split('|')[2] ==
                target.NetworkObjectId.ToString(CultureInfo.InvariantCulture));
            var observation = CardsData(owner, "bowl-secret").Split('|');
            byte answer = byte.Parse(observation[1], CultureInfo.InvariantCulture);
            Require("blind chef uses only the selected rat's observed hand", bowl == 0 && answer is >= 1 and <= 3 &&
                observation[0] == target.NetworkObjectId.ToString(CultureInfo.InvariantCulture) && _picks == 0 &&
                Roles.Where(r => r != owner).All(r => CardsData(r, "bowl-secret") == "-"));
            _picked = hit ? answer : (byte)(answer % 3 + 1);
            _key = (hit ? new[] { Key.A, Key.S, Key.D } : new[] { Key.Digit1, Key.Digit2, Key.Digit3 })[_picked - 1];
            Log($"bowls r={round} stage=pick target={target.NetworkObjectId} turn=1 key={_key} choice={_picked}");
            _keyFrame = Time.frameCount + 1;
        }
        bool Captured() => _chef.HeldRat == target && target.IsHeldByChef &&
            target.HeldByVar.Value.TryGet(out ChefController cook) && cook == _chef;
        if (playing)
            yield return Until("private result arrives", () => _notices == 2 && !InHand &&
                GameObject.Find("RatLab Gamble Result"), 4);
        if (hit)
            yield return Until("original bidirectional chef grip", Captured, 3);
        yield return CardsGate("bowl-resolved");
        string outcome = hit ? "Hit" : "Miss";
        var end = Hand;
        byte revealed = (byte)Read(end, "Bowl"), choice = (byte)Read(end, "Choice");
        Require("choice resolved once without moving a free body", !_badPacket && Epoch == _epoch &&
            _notices == (playing ? 2 : 0) && _wire == (playing && !Host ? 2 : 0) &&
            (playing ? end.Equals(_lastNotice) && Read(end, "Result").ToString() == outcome &&
                (Cook ? choice == _picked : revealed == bowl) && BowlResult(revealed, choice, hit) :
                CardTablesClear && choice == 0 && revealed == 0) && me.CanControlCharacter() &&
            (hit && target.IsOwner || Vector3.Distance(Flat(me), origin) < .10f) &&
            (hit ? Captured() : !_chef.IsHoldingItem && !target.IsHeldByChef) && !witness.IsHeldByChef &&
            Loose(target, dropped) && StockHold(witness, kept) && Game.RestaurantRatingVar.Value == stars);
        string grip = _chef.HeldRat ? _chef.HeldRat.NetworkObjectId.ToString(CultureInfo.InvariantCulture) : "-";
        Log($"bowls r={round} stage=result side={side} actor={me.NetworkObjectId} target={target.NetworkObjectId} " +
            $"turn={Read(end, "Turn")} until={((double)Read(end, "Until")).ToString("R", CultureInfo.InvariantCulture)} " +
            $"bowl={revealed} choice={choice} result={(playing ? outcome : "None")} notices={_notices} wire={_wire} held={grip} free=True");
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
