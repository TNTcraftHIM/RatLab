using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只在专项里把种子放到真正抽牌的入口。按 F 到 LateUpdate 之间，原版动画也可能取随机数。
    [HarmonyPatch]
    private static class TarotProbe
    {
        internal static int Seed, Draws, Results, Alerts;
        internal static TarotResult Result;
        internal static Vector3 AlertPoint;
        internal static readonly HashSet<ulong> Woken = new();

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-tarot-check");

        internal static void Clear()
        {
            Seed = Draws = Results = Alerts = 0;
            Result = default;
            AlertPoint = default;
            Woken.Clear();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Tarot), nameof(Tarot.Draw))]
        private static void Begin(out Random.State __state)
        {
            __state = Random.state;
            Draws++;
            if (Seed > 0)
                Random.InitState(Seed);
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(Tarot), nameof(Tarot.Draw))]
        private static void Restore(Random.State __state)
        {
            if (Seed > 0)
                Random.state = __state;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Tarot), nameof(Tarot.Receive))]
        private static void Received(TarotResult result)
        {
            Results++;
            Result = result;
        }

        // 本地房主的 RPC 入口会走两次。只在原版收包后核对报警坐标，不要求鼠看到厨师的提示。
        [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "TryAlertBot")]
        private static void Alert(Vector3 worldPos)
        {
            if (Seed <= 0)
                return;
            Alerts++;
            AlertPoint = worldPos;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.ReviveClientRpc))]
        private static void Revived(RatController __instance)
        {
            if (Seed > 0)
                Woken.Add(__instance.NetworkObjectId);
        }
    }

    private static (int Seed, TarotCard Reveal, RatController Partner) TarotSeed(TarotCard wanted, RatController target)
    {
        static int Pick(int count) => Random.Range(0, count);
        var saved = Random.state;
        try
        {
            // 本场四只鼠全活。恋人保留原版名单次序，愚者借太阳牌面，能区分真回满与仅显示。
            var others = GameManager.instance.RatControllers.Where(r => r != target).ToArray();
            for (int seed = 1; seed <= 4096; seed++)
            {
                Random.InitState(seed);
                var card = TarotRules.Draw(Pick);
                if (card != wanted)
                    continue;
                var partner = card == TarotCard.Lovers ? others[Pick(others.Length)] : null;
                var reveal = TarotRules.Reveal(card, Pick);
                if ((card != TarotCard.Fool || reveal == TarotCard.Sun) && partner != Exercises.Mice[0])
                    return (seed, reveal, partner);
            }
            return default;
        }
        finally { Random.state = saved; }
    }

    private static Transform TarotPanel => GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Tarot");

    private static bool TarotPrompt(RatController target)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool self = target == Exercises.Mice[0];
        string action = NativeHud.Text[self ? "action.tarot" : "action.tarot-ally"];
        string hint = self ? NativeHud.Text["tarot.self"] : NativeHud.Text.Format("tarot.ally", TarotHud.Name(target));
        var skill = screen.transform.Find("RatLab Skill");
        if (!skill || !HubShows(skill.Find("Hint")?.GetComponent<TextMeshProUGUI>(), hint))
            return false;
        string key = InputController.instance.GetActionDisplayString("Taunt");
        var native = screen.InteractElements.Find(e => e && e.Enable && e.isActiveAndEnabled &&
            e.ControlName?.ToLowerInvariant() == "taunt" && e.ControlText.text == key && e.InteractText.text == action);
        var labels = skill.GetComponentsInChildren<TextMeshProUGUI>();
        return !string.IsNullOrWhiteSpace(key) && (native || labels.Any(t => HubShows(t, action)) && labels.Any(t => HubShows(t, key)));
    }

    private static void TarotPicture(string name)
    {
        if (Room.HasArg("-ratlab-preview") && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            Snapshot("tarot-" + name, width: 1280, height: 720);
    }

    private static bool TarotFace(TarotCard face, bool fake, RatController target, TextTable copy)
    {
        var panel = TarotPanel;
        if (!panel || !panel.gameObject.activeInHierarchy || !panel.TryGetComponent<CanvasGroup>(out var group) ||
            group.alpha < .9f || group.blocksRaycasts)
            return false;
        Canvas.ForceUpdateCanvases();
        TextMeshProUGUI Line(string id) => panel.Find("Reading/" + id)?.GetComponent<TextMeshProUGUI>();
        var heading = Line("Name");
        var effect = Line("Effect");
        var who = Line("Target");
        var seal = panel.Find("Card/Seal")?.GetComponent<Graphic>();
        var mesh = seal ? seal.canvasRenderer.GetMesh() : null;
        string key = face.ToString().ToLowerInvariant();
        string recipient = target == Exercises.Mice[0] ? copy["target.self"] : copy.Format("target.ally", TarotHud.Name(target));
        Room.Trace($"Tarot face={face} fake={fake} heading={heading?.text} effect={effect?.text} " +
            $"label={who?.text} vertices={mesh?.vertexCount} left={TarotProbe.Result.Until - target.NetworkManager.ServerTime.Time:F3}");
        return seal && seal.isActiveAndEnabled && !seal.canvasRenderer.cull && mesh && mesh.vertexCount >= 4 &&
            AccessTools.Field(seal.GetType(), "Card")?.GetValue(seal) is TarotCard shown && shown == face &&
            HubShows(heading, copy[key + ".name"]) && HubShows(who, recipient) && effect &&
            (fake ? effect.text == "" : HubShows(effect, copy[key + ".effect"]));
    }

    private static IEnumerator CheckTarot()
    {
        var game = GameManager.instance;
        var mice = Exercises.Mice;
        bool isolated = Room.LegacyChecks && Room.Silent && Isolation.LocalProfile && Room.Ready && Round.Active &&
            game.InTestModeVar.Value && game.CurrentLevel.Id == LevelId.Restaurant && !ReorderLab.Requested &&
            mice.Length == 4 && game.RatControllers.Count == 4 && mice.All(r => r && r.IsSpawned && game.RatControllers.Contains(r));
        Check("tarot uses the four original rats in an isolated practice restaurant", isolated);
        if (!isolated)
            yield break;

        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var previous = DrillInput.Move;
        var copy = new TextTable(typeof(TarotHud), "tarot");
        var caster = mice[0];
        var ally = mice[1];
        double Now() => caster.NetworkManager.ServerTime.Time;
        string Food() => string.Join(",", mice.Select(r => r.HungerAmountVar.Value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)));
        bool Ready() => Room.Current == Course.Tarot && Room.ShowSkills && Exercises.CurrentJob == Job.Tarot &&
            caster.IsControlled && caster.CanControlCharacter() && !caster.HeldObject && Exercises.CanStageTarot &&
            Jobs.State(caster) is { Wait: 0, Cooldown: 30 } && LocalView.TryGetState(caster, out var frame) &&
            frame.Job == Job.Tarot && frame.Wait == 0 && !TarotPanel;
        IEnumerator Until(double deadline)
        {
            float limit = Time.unscaledTime + (float)System.Math.Max(0, deadline - Now()) + 2;
            while (Now() < deadline && Time.unscaledTime < limit)
                yield return null;
            yield return null;
        }
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Tarot);
            yield return Delay(.65f);
            TarotProbe.Clear();
            bool start = Ready() && Exercises.TarotPartnerNear && Tarot.Aim(caster) == ally;
            Room.Trace($"Tarot initial eye={caster.FirstPersonCameraPosition.position:F3} " +
                $"forward={caster.FirstPersonCameraPosition.forward:F3} aim={Tarot.Aim(caster)?.NetworkObjectId} " +
                $"self={caster.NetworkObjectId} ally={ally.NetworkObjectId}");
            Check("tarot lesson starts aimed at the nearby partner", start);
            if (!start)
                yield break;
            Check("the ready hint names the ally with the real taunt binding", TarotPrompt(ally));
            TarotPicture("ally-ready");

            var item = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .FirstOrDefault(p => p.IsSpawned && p.isActiveAndEnabled && p.ItemId == "lighter" && !p.HeldBy && p.HoldableByRat);
            Check("a stock lighter is available to exercise held-item rules", item);
            if (!item)
                yield break;
            item.StartInteract(caster);
            yield return Delay(.2f);
            Check("holding a real item blocks aiming", caster.HeldObject == item && item.HeldBy == caster && !Tarot.Aim(caster));
            yield return HubKey(Key.F);
            Check("held F does not roll or start cooldown", caster.HeldObject == item && TarotProbe.Draws == 0 &&
                TarotProbe.Results == 0 && Jobs.State(caster).Wait == 0 && !TarotPanel);
            item.Drop(caster);
            yield return Delay(.35f);
            Room.Assist(Key.G);
            yield return Delay(.25f);
            Check("G moves the partner outside the aim ray and changes the prompt to self",
                Ready() && !Exercises.TarotPartnerNear && Tarot.Aim(caster) == caster && TarotPrompt(caster));
            Session.RequestTarot(caster.NetworkObjectId, ally.NetworkObjectId, Now());
            Check("an out-of-range request cannot turn into a self draw", TarotProbe.Results == 0 &&
                Jobs.State(caster).Wait == 0 && !TarotPanel);
            Room.Assist(Key.G);
            yield return Delay(.25f);
            Check("G restores the real partner and the crosshair", Exercises.TarotPartnerNear && Tarot.Aim(caster) == ally);

            int complete = 0;
            foreach (var card in new[] { TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown,
                TarotCard.Judgement, TarotCard.Fool, TarotCard.Lovers, TarotCard.Tower })
            {
                // 验一次完整自然冷却，第二次仍用同一局。余下各次从课程的重练入口重新开始。
                if (card != TarotCard.Moon)
                    Room.Retry();
                yield return Delay(.45f);
                TarotProbe.Clear();
                bool self = card is TarotCard.Sun or TarotCard.WheelDown or TarotCard.Judgement or TarotCard.Fool;
                var target = self ? caster : ally;
                if (Exercises.TarotPartnerNear == self)
                    Room.Assist(Key.G);
                yield return Delay(.3f);
                bool aimed = Ready() && Tarot.Aim(caster) == target && mice.All(r => !r.IsStunnedOrDead() && !r.HeldObject);
                Room.Trace($"Tarot prepare={card} epoch={Session.Epoch} near={Exercises.TarotPartnerNear} " +
                    $"eye={caster.FirstPersonCameraPosition.position:F3} forward={caster.FirstPersonCameraPosition.forward:F3} " +
                    $"target={target.NetworkObjectId} aim={Tarot.Aim(caster)?.NetworkObjectId}");
                Check($"{card} ready with the intended recipient", aimed);
                if (!aimed)
                    yield break;
                if (card == TarotCard.Sun)
                    TarotPicture("self-ready");

                // 只安排起点。持物、昏迷和初始饱食均经过原版动作，抽牌后的变化只读。
                float[] food = { .125f, .375f, .625f, .9375f };
                for (int i = 0; i < mice.Length; i++)
                    mice[i].ChangeHungerAmountServerRpc(food[i] - mice[i].HungerAmountVar.Value);
                if (card == TarotCard.Tower)
                    item.StartInteract(ally);
                if (card == TarotCard.Judgement)
                {
                    mice[2].StunClientRpc(8);
                    mice[3].StunClientRpc(8);
                }
                yield return Delay(.25f);
                bool staged = Tarot.Aim(caster) == target && mice.Select(r => r.HungerAmountVar.Value).SequenceEqual(food) &&
                    (card != TarotCard.Tower || ally.HeldObject == item && item.HeldBy == ally) &&
                    (card != TarotCard.Judgement || mice.Skip(2).All(r =>
                        r.RatStateVar.Value == RatController.RatState.Stunned && r.StunTimer > 6));
                Check($"{card} native preconditions and live aim", staged);
                if (!staged)
                    yield break;

                var plan = TarotSeed(card, target);
                Check($"{card} reproducible draw from the stock random stream", plan.Seed > 0);
                if (plan.Seed == 0)
                    yield break;
                float[] expected = (float[])food.Clone();
                int who = self ? 0 : 1;
                if (card == TarotCard.Lovers)
                {
                    int peer = System.Array.IndexOf(mice, plan.Partner);
                    expected[peer] = expected[who] = (food[peer] + food[who]) / 2;
                }
                else if (card is TarotCard.WheelUp or TarotCard.WheelDown)
                {
                    for (int i = 0; i < mice.Length; i++)
                        expected[i] = Mathf.Clamp01(food[i] + (card == TarotCard.WheelUp ? .25f : -.25f));
                }
                else if (card is TarotCard.Sun or TarotCard.Moon)
                    expected[who] = card == TarotCard.Sun ? 1 : 0;
                bool CorrectFood() => mice.Select(r => r.HungerAmountVar.Value).SequenceEqual(expected);
                var point = target.CharacterController.transform.position;
                double before = Now();
                Room.Trace($"Tarot draw={card} seed={plan.Seed} partner={plan.Partner?.NetworkObjectId} before={Food()}");
                TarotProbe.Seed = plan.Seed;
                yield return HubKey(Key.F);
                var outcome = TarotProbe.Result;
                var state = Jobs.State(caster);
                double dealt = outcome.Until - Tarot.RevealSeconds;
                bool accepted = TarotProbe.Draws == 1 && TarotProbe.Results == 1 && outcome.Valid &&
                    outcome.Caster == caster.NetworkObjectId && outcome.Target == target.NetworkObjectId &&
                    outcome.Card == card && outcome.Reveal == plan.Reveal && dealt >= before - .01 && dealt <= Now() + .01;
                Room.Trace($"Tarot result={outcome.Card} reveal={outcome.Reveal} caster={outcome.Caster} target={outcome.Target} " +
                    $"until={outcome.Until:F3} wait={state.Wait:F3} after={Food()} wakes={TarotProbe.Woken.Count} " +
                    $"alerts={TarotProbe.Alerts} point={TarotProbe.AlertPoint:F3} calls={TarotProbe.Draws}/{TarotProbe.Results}");
                Check($"{card} one real F draw and one local private result", accepted);
                if (!accepted)
                    yield break;
                Check($"{card} four-second reveal and thirty-second cooldown", Tarot.RevealSeconds == 4 &&
                    state.Cooldown == 30 && state.Wait > 0 && System.Math.Abs(Now() + state.Wait - dealt - 30) < .05);
                Check($"{card} exact hunger change for all four bodies", CorrectFood());
                Check($"{card} only the two stunned rats revive on Judgement", mice.All(r =>
                    r.RatStateVar.Value == RatController.RatState.Normal && r.StunTimer == 0) &&
                    (card == TarotCard.Judgement ? TarotProbe.Woken.SetEquals(mice.Skip(2).Select(r => r.NetworkObjectId)) :
                        TarotProbe.Woken.Count == 0));
                Check($"{card} only Tower alerts at the recipient and drops the original item", card == TarotCard.Tower ?
                    TarotProbe.Alerts == 1 && Vector3.Distance(TarotProbe.AlertPoint, point) < .05f &&
                    item && item.IsSpawned && !ally.HeldObject && !item.HeldBy : TarotProbe.Alerts == 0);
                if (card == TarotCard.Fool)
                {
                    yield return Until(dealt + .55);
                    Check("Fool briefly shows the Sun without its effect or healing", TarotFace(plan.Reveal, true, target, copy) &&
                        plan.Reveal == TarotCard.Sun && CorrectFood());
                    TarotPicture("fool-sun");
                }
                yield return Until(dealt + 1.4);
                Check($"{card} visible artwork, recipient, name and actual effect", TarotFace(card, false, target, copy));
                TarotPicture(card.ToString().ToLowerInvariant());
                yield return HubKey(Key.F);
                Check($"{card} a second F cannot redraw, repeat an effect or move the deadline",
                    TarotProbe.Draws == 1 && TarotProbe.Results == 1 && TarotProbe.Result.Until == outcome.Until &&
                    System.Math.Abs(Now() + Jobs.State(caster).Wait - dealt - 30) < .05 && CorrectFood() &&
                    TarotProbe.Alerts == (card == TarotCard.Tower ? 1 : 0));
                TarotProbe.Seed = 0;
                if (card == TarotCard.Sun)
                {
                    uint epoch = Session.Epoch;
                    yield return Until(outcome.Until + .1);
                    Check("the card clears while cooldown stays active", !TarotPanel && Jobs.State(caster).Wait > 0);
                    yield return HubKey(Key.F);
                    Check("no delayed second draw after the reveal", TarotProbe.Results == 1 && TarotProbe.Draws == 1);
                    yield return Until(dealt + 30.2);
                    Check("the same reader becomes ready again without retrying", Session.Epoch == epoch && Ready());
                }
                complete++;
            }
            Room.Select(Course.Sprint);
            yield return Delay(.35f);
            Check("all eight draws finish and leaving clears the last reading",
                complete == 8 && Room.Current == Course.Sprint && !TarotPanel && Exercises.CurrentJob != Job.Tarot);
        }
        finally
        {
            TarotProbe.Clear();
            DrillInput.Move = previous;
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
