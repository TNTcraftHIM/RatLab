using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool _watchDraw;
    private static int _drawCount, _readerCount, _tarotAlerts, _sentHands;
    private static byte _seenCard, _seenReveal, _dealtCard;
    private static double _readingUntil;
    private static float _casterBefore, _targetBefore;

    static partial void WatchTarot(Harmony harmony)
    {
        var tarot = Advanced("Tarot");
        HarmonyMethod Observe(string method) => new(typeof(TrioProbe), method);
        harmony.Patch(AccessTools.Method(tarot, "Draw"), prefix: Observe(nameof(BeforeTarot)),
            postfix: Observe(nameof(AfterTarot)));
        harmony.Patch(AccessTools.Method(_session, "SendTarot"), prefix: Observe(nameof(TarotSent)));
        harmony.Patch(AccessTools.Method(tarot, "Receive"), postfix: Observe(nameof(TarotReceived)));
        harmony.Patch(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.ShowAlertMessage), new[] { typeof(Vector3) }),
            postfix: Observe(nameof(TarotAlert)));
    }

    // Observe the same server call on both sides of settlement, before the next hunger tick.
    private static void BeforeTarot(RatController rat, ulong target)
    {
        if (!_watchDraw || !Host || rat != _actor || target != _shell.NetworkObjectId || ++_drawCount != 1)
        {
            _badPacket = true;
            return;
        }
        _casterBefore = _actor.HungerAmountVar.Value;
        _targetBefore = _shell.HungerAmountVar.Value;
    }

    private static void TarotSent(object[] __args)
    {
        if (!_watchDraw || !Host)
        {
            _badPacket = true;
            return;
        }
        ulong to = (ulong)__args[0];
        int bit = to == _actor.OwnerClientId ? 1 : to == _shell.OwnerClientId ? 2 : 0;
        var result = __args[1];
        byte card = Convert.ToByte(Read(result, "Card"));
        _badPacket |= bit == 0 || (_sentHands & bit) != 0 || (_sentHands != 0 && card != _dealtCard) ||
            (ulong)Read(result, "Caster") != _actor.NetworkObjectId || (ulong)Read(result, "Target") != _shell.NetworkObjectId ||
            Math.Abs((double)Read(result, "Until") - ServerNow - 4) > .001;
        _dealtCard = card;
        _sentHands |= bit;
    }

    private static void AfterTarot(bool __result)
    {
        if (!_watchDraw || !Host || !__result || _sentHands != 3)
        {
            _badPacket = true;
            return;
        }
        float caster = _actor.HungerAmountVar.Value, target = _shell.HungerAmountVar.Value;
        string F(float value) => value.ToString("F6", CultureInfo.InvariantCulture);
        Log($"cards-effect r={_cardsRound} epoch={Epoch} casterBefore={F(_casterBefore)} targetBefore={F(_targetBefore)} " +
            $"casterAfter={F(caster)} targetAfter={F(target)}");
        // Fool's temporary face never determines the real effect. Lovers has exactly one other live rat.
        float Expected(float initial, bool recipient) => _dealtCard switch
        {
            1 when recipient => 1f,
            2 when recipient => 0f,
            3 => Mathf.Min(1, initial + .25f),
            4 => Mathf.Max(0, initial - .25f),
            8 => (_casterBefore + _targetBefore) / 2,
            _ => initial
        };
        _badPacket |= _dealtCard is < 1 or > 8 || Math.Abs(caster - Expected(_casterBefore, false)) > .00001f ||
            Math.Abs(target - Expected(_targetBefore, true)) > .00001f;
    }

    // This is the local delivery path, including a host rat. A host chef sees the server call only.
    private static void TarotReceived(object[] __args)
    {
        _readerCount++;
        if (!_watchDraw || Cook || _readerCount != 1)
        {
            _badPacket = true;
            return;
        }
        var result = __args[0];
        _seenCard = Convert.ToByte(Read(result, "Card"));
        _seenReveal = Convert.ToByte(Read(result, "Reveal"));
        _readingUntil = (double)Read(result, "Until");
        _badPacket |= (ulong)Read(result, "Caster") != _actor.NetworkObjectId ||
            (ulong)Read(result, "Target") != _shell.NetworkObjectId ||
            _readingUntil <= ServerNow || _readingUntil > ServerNow + 4.1 ||
            _seenCard is < 1 or > 8 || _seenReveal is < 1 or > 8 ||
            (_seenCard == 7 ? _seenReveal == 7 : _seenReveal != _seenCard);
    }

    private static void TarotAlert(Vector3 worldPos)
    {
        if (!_watchDraw)
            return;
        _tarotAlerts++;
        _badPacket |= !Cook || _tarotAlerts != 1 ||
            Vector3.Distance(worldPos, _shell.CharacterController.transform.position) > .15f;
    }

    private static IEnumerable<Func<bool>> CheckTarot()
    {
        _drawCount = _readerCount = _tarotAlerts = _sentHands = 0;
        _seenCard = _seenReveal = _dealtCard = 0;
        _readingUntil = 0;
        int stars = Game.RestaurantRatingVar.Value;
        var stock = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.isActiveAndEnabled && !item.HeldBy && item.ItemId == "cheese" &&
                item.TryGetComponent<RatEatable>(out var food) && food.FoodAmount > 0 && !food.IsPoisonedVar.Value)
            .OrderBy(item => item.NetworkObjectId).ToArray();
        string items = "";
        if (Host)
        {
            var snack = stock.First(item => item.GetComponent<RatEatable>().InstantlyEat);
            var cargo = stock.First(item => !item.GetComponent<RatEatable>().InstantlyEat);
            items = $"{snack.NetworkObjectId}|{cargo.NetworkObjectId}";
        }
        yield return CardsGate("tarot-source", items);
        var ids = CardsData("host", "tarot-source").Split('|').Select(s => ulong.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var cube = stock.Single(item => item.NetworkObjectId == ids[0]);
        var triangle = stock.Single(item => item.NetworkObjectId == ids[1]);
        bool Held(PickUpInteractable item) => item && item.IsSpawned && item.HeldBy == _shell &&
            _shell.HeldObject == item && item.OwnerClientId == _shell.OwnerClientId;
        void Take(PickUpInteractable item)
        {
            if (!Partner)
                return;
            var point = item.transform.position;
            _shell.TeleportTo(point + Vector3.left * .16f + Vector3.up * .02f, Quaternion.LookRotation(Vector3.right));
            Physics.SyncTransforms();
            Require("native tarot food pickup", _shell.CanControlCharacter() && !_shell.HeldObject &&
                !item.HeldBy && item.CanBeInteractedBy(_shell) &&
                Vector3.Distance(point, _shell.CharacterController.transform.position) <= _shell.MaxInteractDistance);
            item.StartInteract(_shell);
        }
        // Give Lovers a measurable difference using a real snack. Never set either hunger variable.
        Take(cube);
        yield return Until("tarot first snack", () => Held(cube) && _actor.HungerAmountVar.Value < .994f);
        yield return CardsGate("tarot-snack");
        if (Partner)
        {
            var food = cube.GetComponent<RatEatable>();
            Require("edible native instant cheese", food.InstantlyEat && food.CanBeInteractedBy(_shell));
            food.StartInteract(_shell);
        }
        yield return Until("tarot real hunger difference", () => (!cube || !cube.IsSpawned) && !_shell.HeldObject &&
            _shell.HungerAmountVar.Value > _actor.HungerAmountVar.Value + .003f);
        Log($"tarot meal r={_cardsRound} caster={_actor.HungerAmountVar.Value:F5} target={_shell.HungerAmountVar.Value:F5}");
        yield return CardsGate("tarot-fed");
        Take(triangle);
        yield return Until("tarot cargo replicated", () => Held(triangle));
        var place = new Vector3(-10.887f, 0, -3.924f);
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(place + Vector3.right * 1.65f), Quaternion.LookRotation(Vector3.left));
            _chef.CameraPositionTransform.localEulerAngles = new Vector3(40f, 0, 0);
        }
        else
        {
            var mouse = Pilot ? _actor : _shell;
            mouse.TeleportTo(Floor(place + Vector3.forward * (Pilot ? -.25f : .25f)),
                Quaternion.LookRotation(Pilot ? Vector3.forward : Vector3.right));
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return CardsGate("tarot-placed");
        yield return Delay(.9f);
        if (Pilot)
        {
            _actor.FirstPersonCameraPosition.LookAt(_shell.CharacterController.bounds.center);
            yield return Delay(.2f);
            var aimed = AccessTools.Method(Advanced("Tarot"), "Aim").Invoke(null, new object[] { _actor });
            Log($"tarot eye r={_cardsRound} selected={(aimed as RatController)?.NetworkObjectId} expected={_shell.NetworkObjectId}");
            Require("tarot original eye selected partner", ReferenceEquals(aimed, _shell));
        }
        Require("tarot pair in reach and empty caster", !_actor.HeldObject && Held(triangle) &&
            Vector3.Distance(_actor.CharacterController.transform.position, _shell.CharacterController.transform.position) <= .75f);
        bool flashed = false;
        _watchDraw = true;
        yield return Sample("setup");
        if (Pilot)
            Taunt();
        yield return Until("visible tarot face", () =>
        {
            if (Cook)
                return true;
            if (_readerCount != 1)
                return false;
            byte face = Face();
            flashed |= _seenCard == 7 && face == _seenReveal;
            return face == _seenCard && (!Pilot || (float)Read(State, "Wait") > 0);
        }, 6);
        yield return CardsGate("tarot-shown");
        yield return Delay(.16f);
        yield return Sample("draw");
        if (Pilot)
            Taunt();
        yield return Until("second native tarot F", () => !Pilot || _taunts == 2);
        yield return CardsGate("tarot-second");
        yield return Delay(.32f);
        yield return Sample("retry");
        yield return Until("tarot reveal ended", () => Cook || ServerNow >= _readingUntil && Face() == 0, 7);
        yield return CardsGate("tarot-hidden");
        yield return Sample("expired");
        _watchDraw = false;
        if (Partner && Held(triangle))
            triangle.Drop(_shell);
        yield return Until("tarot clear for bowls", () => !_chef.IsHoldingItem && !_actor.HeldObject &&
            !_shell.HeldObject && !triangle.HeldBy && triangle.OwnerClientId == NetworkManager.ServerClientId);
        yield return CardsGate("tarot-clear");

        byte Face()
        {
            var hud = Advanced("TarotHud");
            var root = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
            if (!root || !root.gameObject.activeInHierarchy || !root.GetComponent<CanvasGroup>() ||
                root.GetComponent<CanvasGroup>().alpha <= 0 || Read(hud, "_face") is not Component face || !face)
                return 0;
            return Convert.ToByte(Read(face, "Card"));
        }

        Func<bool> Sample(string stage)
        {
            bool cast = stage != "setup", active = stage is "draw" or "retry";
            int expected = Pilot ? stage == "draw" ? 1 : cast ? 2 : 0 : 0;
            bool held = Held(triangle);
            byte face = Face();
            float wait = (float)Read(State, "Wait");
            Log($"cards-tarot stage={stage} r={_cardsRound} epoch={Epoch} food={triangle.NetworkObjectId} " +
                $"held={(held ? 1 : 0)} owner={triangle.OwnerClientId} seen={_readerCount} card={_seenCard} reveal={_seenReveal} " +
                $"until={_readingUntil.ToString("F6", CultureInfo.InvariantCulture)} face={face} alerts={_tarotAlerts} " +
                $"wait={wait.ToString("F3", CultureInfo.InvariantCulture)} taunts={_taunts}");
            bool tower = cast && (Cook ? _tarotAlerts == 1 : _seenCard == 5);
            Require("tarot original custody and alarm " + stage, !_chef.IsHoldingItem && !_actor.HeldObject &&
                (tower ? !triangle.HeldBy && !_shell.HeldObject && triangle.OwnerClientId == 0 : held) &&
                _tarotAlerts == (Cook && tower ? 1 : 0) && Game.RestaurantRatingVar.Value == stars);
            Require("tarot one real draw and private recipients " + stage, Fresh && Epoch == _epoch && !_badPacket &&
                _taunts == expected && _drawCount == (Host && cast ? 1 : 0) && _sentHands == (Host && cast ? 3 : 0) &&
                _readerCount == (!Cook && cast ? 1 : 0) && _tarotResults == (!Host && !Cook && cast ? 1 : 0) &&
                _tarotRequests == (Host && !Pilot && cast ? 1 : 0));
            Require("tarot original deadline and cooldown " + stage, Pilot && cast ?
                wait is > 0 and <= 30 && (float)Read(State, "Cooldown") == 30 &&
                Math.Abs(ServerNow + wait - _readingUntil - 26) < 1.6 : wait == 0);
            var screen = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
            bool visible = screen && screen.gameObject.activeInHierarchy;
            var hud = Advanced("TarotHud");
            var shown = Read(hud, "_result");
            Require("tarot actual private card window " + stage, !Cook && active ?
                visible && face == _seenCard && (_seenCard != 7 || flashed) && ServerNow < _readingUntil &&
                (ulong)Read(hud, "_viewer") == Id("Actor") && (double)Read(shown, "Until") == _readingUntil &&
                (ulong)Read(shown, "Caster") == _actor.NetworkObjectId && (ulong)Read(shown, "Target") == _shell.NetworkObjectId &&
                Visible(screen.Find("Reading/Target").GetComponent<TextMeshProUGUI>()) &&
                Visible(screen.Find("Reading/Name").GetComponent<TextMeshProUGUI>()) &&
                Visible(screen.Find("Reading/Effect").GetComponent<TextMeshProUGUI>()) :
                !visible && face == 0 && (double)Read(shown, "Until") == 0 && (Cook || !cast || ServerNow >= _readingUntil));
            return CardsGate("tarot-" + stage);
        }
    }
}
