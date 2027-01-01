using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool _watchDraw;
    private static int _drawCount, _readerCount, _shownHands, _tarotAlerts, _sentHands;
    private static Type _tarotHud;
    private static byte _seenCard, _seenReveal, _dealtCard;
    private static ulong _seenPartner;
    private static int _seenDelta;
    private static object _dealtResult, _emptyTarotResult;
    private static Random.State? _beforeControlledDraw;
    private static int _drawTicket;
    private const byte Fool = 7, Lovers = 8, Death = 9;
    private static bool ExpectedTarot(byte card, byte reveal) => _cardsRound == 1
        ? card == Fool && reveal == Death
        : card == Lovers && reveal == Lovers;
    private static double _readingUntil;
    private static float _casterBefore, _targetBefore;

    static partial void WatchTarot(Harmony harmony)
    {
        var tarot = Advanced("Tarot");
        _tarotHud = Advanced("TarotHud");
        _emptyTarotResult = Activator.CreateInstance(Advanced("TarotResult"));
        HarmonyMethod Observe(string method) => new(typeof(TrioProbe), method);
        harmony.Patch(AccessTools.Method(tarot, "Draw"), prefix: Observe(nameof(BeforeTarot)),
            postfix: Observe(nameof(AfterTarot)), finalizer: Observe(nameof(RestoreDrawState)));
        harmony.Patch(AccessTools.Method(_session, "SendTarot"), prefix: Observe(nameof(TarotSent)));
        harmony.Patch(AccessTools.Method(tarot, "Receive"), postfix: Observe(nameof(TarotReceived)));
        harmony.Patch(AccessTools.Method(_tarotHud, "Show"), prefix: Observe(nameof(ShowingTarot)));
        harmony.Patch(AccessTools.Method(typeof(GameScreen), nameof(GameScreen.ShowAlertMessage), new[] { typeof(Vector3) }),
            postfix: Observe(nameof(TarotAlert)));
    }

    private static bool TarotCleared() => Read(_tarotHud, "_root") == null && Read(_tarotHud, "_face") == null &&
        Read(_tarotHud, "_caster") == null && Read(_tarotHud, "_target") == null && Read(_tarotHud, "_partner") == null &&
        _emptyTarotResult.Equals(Read(_tarotHud, "_result"));

    private static void ShowingTarot()
    {
        _shownHands++;
        _badPacket |= !_watchDraw || Cook || _shownHands != 1 || !Fresh || Epoch != _epoch;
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
        // Choose only the input state. The real server still draws, settles and sends both hands.
        // Tickets 4..7 draw Fool. Skipping Fool in the uniform 14-face deck maps index 7 to Death.
        _beforeControlledDraw = Random.state;
        for (int i = 0; i < 8192; i++)
        {
            var before = Random.state;
            int ticket = Random.Range(0, 100);
            if (_cardsRound == 1 ? ticket is < 4 or > 7 || Random.Range(0, 14) != 7 : ticket is < 57 or > 68)
                continue;
            _drawTicket = ticket;
            Random.state = before;
            return;
        }
        throw new InvalidOperationException($"No matching tarot input for round {_cardsRound}.");
    }

    private static void RestoreDrawState()
    {
        if (_beforeControlledDraw is not Random.State saved)
            return;
        Random.state = saved;
        _beforeControlledDraw = null;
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
        _badPacket |= bit == 0 || (_sentHands & bit) != 0 || (_sentHands != 0 && !result.Equals(_dealtResult)) ||
            (ulong)Read(result, "Caster") != _actor.NetworkObjectId || (ulong)Read(result, "Target") != _shell.NetworkObjectId ||
            Math.Abs((double)Read(result, "Until") - ServerNow - 4) > .001;
        _dealtResult = result;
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
            $"casterAfter={F(caster)} targetAfter={F(target)} draw={(_cardsRound == 1 ? "fool-death" : "lovers")} ticket={_drawTicket}");
        // Fool's temporary face never determines the real effect. Lovers has exactly one other live rat.
        bool shared = _cardsRound == 2;
        float average = (_casterBefore + _targetBefore) / 2;
        int delta = shared ? (int)Math.Round((average - _targetBefore) * 100f) : 0;
        _badPacket |= !ExpectedTarot(_dealtCard, Convert.ToByte(Read(_dealtResult, "Reveal"))) ||
            (shared && delta >= 0) || (sbyte)Read(_dealtResult, "ShareDelta") != delta ||
            (ulong)Read(_dealtResult, "Partner") != (shared ? _actor.NetworkObjectId : 0) ||
            Math.Abs(caster - (shared ? average : _casterBefore)) > .00001f ||
            Math.Abs(target - (shared ? average : _targetBefore)) > .00001f;
    }

    // The host still settles the draw when it is chef. Local delivery is reserved for a mouse.
    private static void TarotReceived(object[] __args)
    {
        _readerCount++;
        if (!_watchDraw || Cook || _readerCount != 1 || !Fresh || Epoch != _epoch)
        {
            _badPacket = true;
            return;
        }
        var result = __args[0];
        _seenCard = Convert.ToByte(Read(result, "Card"));
        _seenReveal = Convert.ToByte(Read(result, "Reveal"));
        _seenPartner = (ulong)Read(result, "Partner");
        _seenDelta = (sbyte)Read(result, "ShareDelta");
        _readingUntil = (double)Read(result, "Until");
        Log($"readingReceived r={_cardsRound} actor={Id("Actor")} card={_seenCard}/{_seenReveal} " +
            $"received={_readerCount} shown={_shownHands} left={_readingUntil - ServerNow:F6} " +
            $"wait={Read(State, "Wait")} fresh={Fresh} local={Net.LocalTime.Time:F6} server={ServerNow:F6}");
        _badPacket |= (ulong)Read(result, "Caster") != _actor.NetworkObjectId ||
            (ulong)Read(result, "Target") != _shell.NetworkObjectId ||
            _readingUntil <= ServerNow || _readingUntil > ServerNow + 4.1 ||
            !ExpectedTarot(_seenCard, _seenReveal) ||
            (_seenCard == Lovers ? _seenPartner != _actor.NetworkObjectId || _seenDelta is < -50 or > 50 :
                _seenPartner != 0 || _seenDelta != 0);
        if (!Host)
            _badPacket |= !result.Equals(_tarotPacket?.Body);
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
        _drawCount = _readerCount = _shownHands = _tarotAlerts = _sentHands = 0;
        _seenCard = _seenReveal = _dealtCard = 0;
        _seenPartner = 0;
        _seenDelta = 0;
        _dealtResult = null;
        _drawTicket = -1;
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
            var meal = stock.First(item => !item.GetComponent<RatEatable>().InstantlyEat);
            items = $"{snack.NetworkObjectId}|{meal.NetworkObjectId}";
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
        yield return Until("tarot first snack", () => Held(cube) && _actor.HungerAmountVar.Value < .975f);
        yield return CardsGate("tarot-snack");
        if (Partner)
        {
            var food = cube.GetComponent<RatEatable>();
            Require("edible native instant cheese", food.InstantlyEat && food.CanBeInteractedBy(_shell));
            food.StartInteract(_shell);
        }
        yield return Until("tarot real hunger difference", () => (!cube || !cube.IsSpawned) && !_shell.HeldObject &&
            _shell.HungerAmountVar.Value > _actor.HungerAmountVar.Value + .015f);
        Log($"tarot meal r={_cardsRound} caster={_actor.HungerAmountVar.Value:F5} target={_shell.HungerAmountVar.Value:F5}");
        yield return CardsGate("tarot-fed");
        Take(triangle);
        yield return Until("tarot meal replicated", () => Held(triangle));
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
        float nextTrace = Now;
        if (Pilot)
            Taunt();
        yield return Until("visible tarot face", () =>
        {
            if (Cook)
                return true;
            if (Now >= nextTrace)
            {
                nextTrace = Now + .50f;
                var screen = Canvas.GetScreen<GameScreen>();
                var root = screen.transform.Find("RatLab Tarot");
                var shown = Read(_tarotHud, "_result");
                Log($"readingView r={_cardsRound} wire={_tarotResults} seen={_readerCount} shown={_shownHands} " +
                    $"card={_seenCard}/{_seenReveal} real={Read(shown, "Card")} face={Face()} left={_readingUntil - ServerNow:F3} " +
                    $"root={root && root.gameObject.activeInHierarchy} alpha={root?.GetComponent<CanvasGroup>()?.alpha:F3} " +
                    $"wait={Read(State, "Wait")} cooldown={Read(State, "Cooldown")} cue={Read(State, "Cue")} " +
                    $"intro={Read(Advanced("RoleIntro"), "Showing")} canvas={((RectTransform)screen.transform).rect} " +
                    $"fresh={Fresh} badPacket={_badPacket}");
            }
            if (_readerCount != 1)
                return false;
            byte face = Face();
            if (_seenCard == Fool && face == Death)
            {
                var panel = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
                var name = panel.Find("Reading/Name")?.GetComponent<TextMeshProUGUI>();
                var effect = panel.Find("Reading/Effect")?.GetComponent<TextMeshProUGUI>();
                flashed |= Visible(name) && name.text == "死神" && effect && string.IsNullOrEmpty(effect.text);
            }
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
        yield return Until("tarot reveal ended", () => ServerNow >= _readingUntil && Face() == 0, 7);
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

        // Check the mouse's actual canvas output independently of the packet.
        bool FullCard(Transform panel, out int change)
        {
            change = 0;
            if (!panel || !panel.gameObject.activeInHierarchy || !panel.TryGetComponent<CanvasGroup>(out var group) ||
                group.alpha < .9f || group.blocksRaycasts)
                return false;
            UnityEngine.Canvas.ForceUpdateCanvases();
            TextMeshProUGUI Line(string id) => panel.Find("Reading/" + id)?.GetComponent<TextMeshProUGUI>();
            string who = Row(Line("Target")), mate = Row(Line("Partner")), title = Row(Line("Name")),
                effect = Row(Line("Effect")), by = Row(Line("Caster"));
            var seal = panel.Find("Card/Seal")?.GetComponent<Graphic>();
            var mesh = seal ? seal.canvasRenderer.GetMesh() : null;
            string caster = _actor.UserNameVar.Value.ToString(), target = _shell.UserNameVar.Value.ToString();
            string expected = "-", expectedMate = "-", expectedBy = Pilot ? "由你抽的" : $"由 {caster} 抽的";
            string expectedTitle = _seenCard == Fool ? "愚者" : "恋人 · 平分饱食度";
            string details = "空牌，没有效果";
            bool legible = new[] { who, mate, title, effect, by }.All(text => text != null);
            Log($"tarot canvas r={_cardsRound} target={who} mate={mate} title={title} effect={effect} by={by} " +
                $"vertices={mesh?.vertexCount} culled={seal && seal.canvasRenderer.cull} legible={legible}");
            if (_seenCard == Lovers && !Cook)
            {
                // The packet stores the recipient's signed delta. Each viewer reads "you" on their own
                // row and an unsigned number of points in their own direction.
                expected = Pilot ? target : "你";
                expectedMate = Pilot ? "你" : caster;
                change = Pilot ? -_seenDelta : _seenDelta;
                details = change switch
                {
                    > 0 => $"平分后你多了 {change} 点",
                    < 0 => $"平分后你少了 {-change} 点",
                    _ => "现在一样饱"
                };
            }
            return legible && seal && seal.isActiveAndEnabled && !seal.canvasRenderer.cull && mesh &&
                mesh.vertexCount >= 4 && Convert.ToByte(Read(seal, "Card")) == _seenCard &&
                who == expected && mate == expectedMate && title == expectedTitle && effect == details && by == expectedBy;
        }

        Func<bool> Sample(string stage)
        {
            bool cast = stage != "setup", active = stage is "draw" or "retry";
            int expected = Pilot ? stage == "draw" ? 1 : cast ? 2 : 0 : 0;
            bool held = Held(triangle);
            byte face = Face();
            float wait = (float)Read(State, "Wait");
            var screen = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Tarot");
            bool full = FullCard(screen, out int change);
            bool LiveAndFree(RatController rat) => rat && rat.IsSpawned && !rat.IsStunnedOrDead() &&
                !rat.IsHeldByChef && !rat.IsInCage() && Game.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat;
            bool free = LiveAndFree(_shell) && LiveAndFree(_actor);
            Log($"cards-tarot stage={stage} r={_cardsRound} epoch={Epoch} food={triangle.NetworkObjectId} " +
                $"held={(held ? 1 : 0)} owner={triangle.OwnerClientId} seen={_readerCount} card={_seenCard} reveal={_seenReveal} " +
                $"until={_readingUntil.ToString("F6", CultureInfo.InvariantCulture)} face={face} alerts={_tarotAlerts} " +
                $"wait={wait.ToString("F3", CultureInfo.InvariantCulture)} taunts={_taunts} " +
                $"partner={_seenPartner} delta={_seenDelta} shown={change} full={full} free={free} flashed={flashed}");
            Require("tarot original custody and alarm " + stage, !_chef.IsHoldingItem && !_actor.HeldObject &&
                free && held && _tarotAlerts == 0 && Game.RestaurantRatingVar.Value == stars &&
                flashed == (cast && !Cook && _cardsRound == 1));
            Require("tarot one real draw and mouse recipients " + stage, Fresh && Epoch == _epoch && !_badPacket &&
                _taunts == expected && _drawCount == (Host && cast ? 1 : 0) && _sentHands == (Host && cast ? 3 : 0) &&
                _readerCount == (!Cook && cast ? 1 : 0) && _shownHands == _readerCount &&
                _tarotResults == (!Host && !Cook && cast ? 1 : 0) &&
                _tarotRequests == (Host && !Pilot && cast ? 1 : 0));
            Require("tarot original deadline and cooldown " + stage, Pilot && cast ?
                wait is > 0 and <= 30 && (float)Read(State, "Cooldown") == 30 &&
                Math.Abs(ServerNow + wait - _readingUntil - 26) < 1.6 : wait == 0);
            bool visible = screen && screen.gameObject.activeInHierarchy;
            var hud = Advanced("TarotHud");
            var shown = Read(hud, "_result");
            Require("tarot actual mouse card window " + stage, active && !Cook ?
                visible && full && face == _seenCard && (_seenCard != Fool || flashed) && ServerNow < _readingUntil &&
                (ulong)Read(hud, "_viewer") == Id("Actor") && (double)Read(shown, "Until") == _readingUntil &&
                (ulong)Read(shown, "Caster") == _actor.NetworkObjectId && (ulong)Read(shown, "Target") == _shell.NetworkObjectId &&
                (ulong)Read(shown, "Partner") == _seenPartner && (sbyte)Read(shown, "ShareDelta") == _seenDelta &&
                Convert.ToByte(Read(shown, "Card")) == _seenCard && Convert.ToByte(Read(shown, "Reveal")) == _seenReveal :
                !visible && !full && face == 0 && TarotCleared() && (!cast || ServerNow >= _readingUntil) &&
                (!Cook || (_seenCard == 0 && _seenReveal == 0 && _readingUntil == 0 && _seenPartner == 0 &&
                    _seenDelta == 0 && _tarotPacket == null)));
            return CardsGate("tarot-" + stage);
        }
    }
}
