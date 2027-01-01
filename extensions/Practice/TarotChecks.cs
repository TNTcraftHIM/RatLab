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
        internal static int Seed, Draws, LastDraws, Results, Alerts;
        internal static TarotResult Result;
        internal static bool DelayDelivery;
        internal static readonly List<(ulong To, TarotResult Card)> Pending = new();
        internal static Vector3 AlertPoint;
        internal static readonly HashSet<ulong> Woken = new();

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-tarot-check");

        internal static void Clear()
        {
            Seed = Draws = LastDraws = Results = Alerts = 0;
            DelayDelivery = false;
            Pending.Clear();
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

        [HarmonyPrefix, HarmonyPatch(typeof(Tarot), nameof(Tarot.LastDraw))]
        private static void Last(out Random.State __state)
        {
            __state = Random.state;
            LastDraws++;
            if (Seed > 0)
                Random.InitState(Seed);
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(Tarot), nameof(Tarot.LastDraw))]
        private static void RestoreLast(Random.State __state) => Restore(__state);

        [HarmonyPostfix, HarmonyPatch(typeof(Tarot), nameof(Tarot.Receive))]
        private static void Received(TarotResult result)
        {
            Results++;
            Result = result;
        }

        // 单练只有一个真实连接。暂存本次实际发出的牌，交给切换后的当前身体，另验迟到副本。
        [HarmonyPrefix, HarmonyPatch(typeof(Session), nameof(Session.SendTarot))]
        private static bool HoldForViewer(ulong to, TarotResult result)
        {
            if (!DelayDelivery)
                return true;
            Pending.Add((to, result));
            return false;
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

    private static (int Seed, TarotCard Reveal, RatController Partner) TarotSeed(TarotCard wanted, RatController target,
        RatController requestedPartner = null, bool selected = false, TarotCard falseFace = TarotCard.Sun)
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
                if (selected)
                {
                    if (card == wanted)
                        continue;
                    Random.InitState(seed);
                    card = wanted;
                }
                if (card != wanted)
                    continue;
                // 空笼和无人可复活的用例固定补抽太阳，避免误抽死神或换位干扰下一步。
                if (!selected && card is (TarotCard.Hierophant or TarotCard.Angel))
                {
                    if (TarotOdds.Default.Redraw(Pick, 1 << (int)card) != TarotCard.Sun)
                        continue;
                    return (seed, TarotCard.Sun, null);
                }
                var partner = card is TarotCard.Lovers or TarotCard.Magician or TarotCard.Star ? others[Pick(others.Length)] : null;
                var reveal = TarotRules.Reveal(card, Pick);
                if ((card != TarotCard.Fool || reveal == falseFace) &&
                    (requestedPartner ? partner == requestedPartner : partner != Exercises.Mice[0]))
                    return (seed, reveal, partner);
            }
            return default;
        }
        finally { Random.state = saved; }
    }

    private static Transform TarotPanel => GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Tarot");

    // 直接验原版鼠身，防止只擦到抓取球也通过。两鼠直径 0.2 米，代抽最远 0.25 米。
    private static bool TarotOnAlly(RatController caster, RatController target)
    {
        var eye = caster.FirstPersonCameraPosition;
        var body = DuelHitbox(target);
        float gap = Vector3.Distance(caster.CharacterController.bounds.center, target.CharacterController.bounds.center);
        return gap is >= .2f and <= .25f && body && body.Raycast(new Ray(eye.position, eye.forward), out _, .25f) &&
            Tarot.Aim(caster) == target;
    }

    private static bool TarotPrompt(RatController target)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        bool self = target == GameManager.instance.GetControlledPlayerController();
        string action = Words.Cards[self ? "tarot.action" : "tarot.ally-action"];
        var skill = screen.transform.Find("RatLab Skill");
        // 给自己抽时没别的事要说，那一行空着。
        var hint = skill ? skill.Find("Hint")?.GetComponent<TextMeshProUGUI>() : null;
        if (!skill || (self ? hint && hint.isActiveAndEnabled : !HubShows(hint, Words.Cards["tarot.ally"].Replace("{target}", TarotHud.Name(target)))))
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

    // 连送两只会堆起原版通知。只在它们挡住上半屏时等自然收起，不能在抽牌后延长四秒的显示期限。
    private static IEnumerator WaitForTarotRoom()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var area = ((RectTransform)screen.transform).rect;
        float scale = Mathf.Clamp01((area.width - 24) / TarotHud.Width);
        float ceiling = area.height * .5f - 24 - TarotHud.Tallest * Mathf.Min(scale, .75f);
        float Top() => HudArt.TransientTop(screen, TarotHud.Width * scale);
        float start = Time.unscaledTime;
        while (Top() > ceiling && screen.GameMessageParent && screen.GameMessageParent.childCount > 0 &&
            Time.unscaledTime - start < 11f)
            yield return Delay(.1f);
        Room.Trace($"Tarot preflight width={area.width:F1} height={area.height:F1} top={Top():F1} " +
            $"ceiling={ceiling:F1} wait={Time.unscaledTime - start:F3}s");
        Check("the live canvas has room for a card above the crosshair", scale > 0 && Top() <= ceiling);
    }

    private static bool TarotFace(TarotCard face, bool fake, RatController target, TextTable copy,
        string casterName = null, string targetName = null)
    {
        var panel = TarotPanel;
        if (!panel || !panel.gameObject.activeInHierarchy || !panel.TryGetComponent<CanvasGroup>(out var group) ||
            group.alpha < .9f || group.blocksRaycasts)
            return false;
        Canvas.ForceUpdateCanvases();
        TextMeshProUGUI Line(string id) => panel.Find("Reading/" + id)?.GetComponent<TextMeshProUGUI>();
        var heading = Line("Name");
        var effect = Line("Effect");
        // 名字写全，不缩短。空着的行要收起来。
        bool Row(string id, string text) => Line(id) is { } line && (text.Length == 0
            ? line.text.Length == 0 && !line.isActiveAndEnabled
            : !line.richText && !line.parseCtrlCharacters && !line.raycastTarget && line.textInfo.lineCount == 1 &&
                line.fontSize >= 13 && line.text == text && HubShows(line, text));
        var seal = panel.Find("Card/Seal")?.GetComponent<Graphic>();
        var mesh = seal ? seal.canvasRenderer.GetMesh() : null;
        var result = TarotProbe.Result;
        string key = face.ToString().ToLowerInvariant();
        var game = GameManager.instance;
        var viewer = game.GetControlledPlayerController();
        var caster = game.RatControllers.FirstOrDefault(r => r && r.IsSpawned && r.NetworkObjectId == result.Caster);
        if (!caster || !target || target.NetworkObjectId != result.Target || !viewer || !Tarot.CanView(viewer) ||
            !heading || !effect || (fake ? result.Card != TarotCard.Fool || result.Reveal != face : result.Card != face))
            return false;
        casterName ??= TarotHud.Name(caster);
        targetName ??= TarotHud.Name(target);
        string title = face == TarotCard.Lovers && !fake && result.Partner != result.Target ?
            copy["lovers.split"] : copy[key + ".name"];
        bool matched = face is TarotCard.Lovers or TarotCard.Magician or TarotCard.Star or TarotCard.Angel;
        var partner = matched ? game.RatControllers.FirstOrDefault(r => r && r.IsSpawned && r.NetworkObjectId == result.Partner) : null;
        string other = !partner ? null : partner == caster ? casterName : TarotHud.Name(partner);
        string by = caster == viewer ? copy["caster.you"] : copy.Format("caster.by", casterName);
        bool Details()
        {
            string told = copy[key + ".effect"];
            if (fake)
                return Row("Target", "") && Row("Partner", "") && Row("Effect", "") && Row("Caster", "");
            if (matched && !partner)
                return false;
            if (face is TarotCard.WheelUp or TarotCard.WheelDown or TarotCard.Fool)
                return Row("Target", "") && Row("Partner", "") && Row("Effect", told) && Row("Caster", by);
            if (face == TarotCard.Angel)
                return Row("Target", partner == viewer ? copy["target.you"] : other) && Row("Partner", "") &&
                    Row("Effect", told) && Row("Caster", by);
            if (!Row("Target", target == viewer ? copy["target.you"] : targetName) || !Row("Caster", caster == target ? "" : by))
                return false;
            if (!matched || partner == target)
                return Row("Partner", "") && Row("Effect", matched ? copy["lovers.none"] : told);
            int own = viewer == target ? result.ShareDelta : viewer == partner ? -result.ShareDelta : 0;
            string[] link = copy[face == TarotCard.Star ? "partner.beside" : "partner.and"].Split("{0}");
            return Row("Partner", partner == viewer ? copy["partner.you"] : other) &&
                Row("Link", link[0].Trim()) && Row("Tail", link[1].Trim()) &&
                Row("Effect", own > 0 ? copy.Format("lovers.gain", own) : own < 0 ? copy.Format("lovers.give", -own) : told);
        }
        var rect = (RectTransform)panel;
        var area = ((RectTransform)panel.parent).rect;
        float bottom = rect.rect.height * rect.localScale.y - rect.anchoredPosition.y;
        Room.Trace($"Tarot face={face} fake={fake} viewer={viewer.NetworkObjectId} heading={heading.text} target={Line("Target")?.text} " +
            $"link={Line("Link")?.text} partner={Line("Partner")?.text} tail={Line("Tail")?.text} effect={effect.text} by={Line("Caster")?.text} " +
            $"sizes={Line("Target")?.fontSize:F1}/{Line("Partner")?.fontSize:F1}/{Line("Caster")?.fontSize:F1} height={rect.rect.height:F0} vertices={mesh?.vertexCount} left={result.Until - target.NetworkManager.ServerTime.Time:F3} " +
            $"top={-rect.anchoredPosition.y:F1} bottom={bottom:F1} center={area.height * .5f:F1}");
        return rect.anchorMin == HudArt.Top && rect.anchorMax == HudArt.Top && rect.pivot == HudArt.Top &&
            rect.localScale.y > 0 && rect.anchoredPosition.y <= 0 && bottom <= area.height * .5f - 23.9f &&
            rect.rect.width * rect.localScale.x <= area.width - 23.9f &&
            heading.fontSize >= 26 && (fake || effect.fontSize >= 24) &&
            seal && seal.isActiveAndEnabled && !seal.canvasRenderer.cull && mesh && mesh.vertexCount >= 4 &&
            AccessTools.Field(seal.GetType(), "Card")?.GetValue(seal) is TarotCard shown && shown == face &&
            HubShows(heading, title) && Details();
    }

    private static IEnumerator CheckTarotCage(TextTable copy)
    {
        var caster = Exercises.Mice[0];
        var ally = Exercises.Mice[1];
        var chef = Exercises.Chef;
        var cage = GameManager.instance.RatCage;
        var door = cage.CageDoorInteractable;
        double Now() => caster.NetworkManager.ServerTime.Time;
        bool Held() => caster.IsHeldByChef && chef.HeldRat == caster && caster.IsControlled;
        bool Shut(int count) => !door.IsOpenVar.Value && !chef.HeldRat && caster.IsInCage() &&
            Exercises.Trapped == count && (count == 1 || ally.IsInCage());
        int openings = 0;
        void WatchDoor(bool prior, bool open)
        {
            if (open)
                openings++;
        }

        Room.Select(Course.Tarot);
        yield return Delay(.5f);
        door.IsOpenVar.OnValueChanged += WatchDoor;
        try
        {
            foreach (bool pair in new[] { false, true })
            {
                TarotProbe.Clear();
                var target = pair ? ally : caster;
                int count = pair ? 2 : 1;
                uint epoch = Session.Epoch;
                var grip = caster.GetComponentInChildren<RatPickupInteractable>(true);
                grip.PickUpRatServerRpc(new(caster), new(chef));
                yield return Delay(.6f);
                Check("native pickup holds the reader before delivery", Held() && !Tarot.Aim(caster) &&
                    Jobs.State(caster) is { Job: Job.Tarot, Struggle: 0, Wait: 0 });
                if (!Held())
                    yield break;
                if (!pair)
                {
                    yield return HubKey(Key.F);
                    Check("held F starts an ordinary struggle without drawing", Held() && Jobs.State(caster) is
                    { Struggle: 1, Wait: 0 } && TarotProbe.Draws == 0 && TarotProbe.Results == 0 && !TarotPanel);
                    yield return Delay(.15f);
                    yield return HubKey(Key.F);
                    Check("second held F completes a pull without escaping or drawing", Held() && Jobs.State(caster) is
                    { Struggle: 0, Wait: 0 } && TarotProbe.Draws == 0 && TarotProbe.Results == 0 && !TarotPanel);
                }
                cage.StartInteract(chef);
                yield return Delay(.5f);
                Check("native cage delivery retires the held struggle", Shut(1) && Jobs.State(caster).Struggle == 0);
                if (!Shut(1))
                    yield break;
                if (pair)
                {
                    // 第二只也走原生送笼。只沿笼内长轴错开两具身体，避免两只在交付点重叠。
                    var middle = cage.RatTargetTransform.position;
                    var side = cage.transform.forward * (Exercises.TarotSpacing / 2);
                    // 送笼落在正中，先给第二只腾出一整只鼠的位置。
                    caster.TeleportTo(middle - side * 2, Quaternion.LookRotation(side));
                    ally.GetComponentInChildren<RatPickupInteractable>(true).PickUpRatServerRpc(new(ally), new(chef));
                    yield return Delay(.6f);
                    Check("the second passenger is the actual nearby ally", ally.IsHeldByChef && chef.HeldRat == ally);
                    if (chef.HeldRat != ally)
                        yield break;
                    cage.StartInteract(chef);
                    yield return Delay(.5f);
                    Check("both deliveries count before aiming", Shut(2));
                    if (!Shut(2))
                        yield break;
                    caster.TeleportTo(middle - side, Quaternion.LookRotation(side));
                    ally.TeleportTo(middle + side, Quaternion.LookRotation(-side));
                    Physics.SyncTransforms();
                    yield return Delay(.3f);
                    caster.FirstPersonCameraPosition.LookAt(DuelHitbox(ally).bounds.center);
                }

                caster.ChangeHungerAmountServerRpc(.25f - caster.HungerAmountVar.Value);
                ally.ChangeHungerAmountServerRpc(.5f - ally.HungerAmountVar.Value);
                yield return Delay(.35f);
                yield return WaitForTarotRoom();
                float gap = Vector3.Distance(caster.CharacterController.bounds.center, ally.CharacterController.bounds.center);
                var aim = Tarot.Aim(caster);
                bool ready = Shut(count) && !caster.HeldObject && caster.CanControlCharacter() && aim == target &&
                    (!pair || TarotOnAlly(caster, ally) && RatStatus.ClearPath(caster, ally)) &&
                    Jobs.State(caster).Wait == 0 && caster.HungerAmountVar.Value == .25f && ally.HungerAmountVar.Value == .5f;
                Room.Trace($"Tarot cage ready epoch={epoch} count={Exercises.Trapped} gap={gap:F3} " +
                    $"aim={aim?.NetworkObjectId} expected={target.NetworkObjectId} eye={caster.FirstPersonCameraPosition.position:F3}");
                Check("closed cage allows the same empty-hand target and prompt " + count, ready && TarotPrompt(target));
                if (!ready)
                    yield break;
                var plan = TarotSeed(TarotCard.Sun, target);
                Check("cage draw has a reproducible Sun seed", plan.Seed > 0);
                if (plan.Seed == 0)
                    yield break;
                TarotProbe.Seed = plan.Seed;
                double before = Now();
                yield return HubKey(Key.F);
                var outcome = TarotProbe.Result;
                double dealt = outcome.Until - Tarot.RevealSeconds;
                bool PaidOnce() => TarotProbe.Draws == 1 && TarotProbe.Results == 1 && outcome.Valid &&
                    outcome.Caster == caster.NetworkObjectId && outcome.Target == target.NetworkObjectId &&
                    outcome.Card == TarotCard.Sun && TarotProbe.Result.Until == outcome.Until &&
                    dealt >= before - .01 && dealt <= Now() + .01 &&
                    System.Math.Abs(Now() + Jobs.State(caster).Wait - dealt - 30) < .05 &&
                    caster.HungerAmountVar.Value == (pair ? .25f : 1f) && ally.HungerAmountVar.Value == (pair ? 1f : .5f);
                Check("caged F fills only the aimed body and pays once " + count, PaidOnce() && Shut(count));
                yield return Delay(.8f);
                Check("same full card remains visible inside the cage " + count, TarotFace(TarotCard.Sun, false, target, copy));
                TarotPicture(pair ? "cage-ally" : "cage-self");
                yield return HubKey(Key.F);
                Session.RequestTarot(target.NetworkObjectId, Now());
                yield return Delay(.2f);
                Room.Trace($"Tarot cage result epoch={epoch} seed={plan.Seed} target={outcome.Target} " +
                    $"food={caster.HungerAmountVar.Value:F2}/{ally.HungerAmountVar.Value:F2} wait={Jobs.State(caster).Wait:F3} " +
                    $"draws={TarotProbe.Draws}/{TarotProbe.Results} trapped={Exercises.Trapped} openings={openings}");
                Check("neither repeated F nor a repeated request redraws or opens the cage " + count,
                    PaidOnce() && Shut(count) && openings == 0 && Session.Epoch == epoch);
                TarotProbe.Seed = 0;
                Room.Retry();
                yield return Delay(.5f);
                Check("retry clears confinement, card and cooldown and restores partner aim " + count,
                    Session.Epoch != epoch && Room.Current == Course.Tarot && !TarotPanel && !door.IsOpenVar.Value &&
                    Exercises.Trapped == 0 && !caster.IsInCage() && !ally.IsInCage() && !chef.HeldRat &&
                    Jobs.State(caster) is { Job: Job.Tarot, Wait: 0, Struggle: 0 } &&
                    Exercises.CanStageTarot && Exercises.TarotPartnerNear && Tarot.Aim(caster) == ally);
            }
        }
        finally
        {
            door.IsOpenVar.OnValueChanged -= WatchDoor;
            TarotProbe.Clear();
        }
    }

    private static IEnumerator CheckTarotShare(TextTable copy)
    {
        var caster = Exercises.Mice[0];
        var ally = Exercises.Mice[1];
        // 对调当事人和饱食度，分别核对受牌鼠、搭档和没有参与平分的施牌者。
        foreach (var (target, partner, delta, scene) in new[]
        {
            (caster, ally, 25, "gain"), (ally, caster, 25, "give"),
            (caster, ally, -25, "give-self"), (ally, caster, -25, "gain-partner"),
            (caster, ally, 0, "equal"), (ally, Exercises.Mice[2], -25, "reader")
        })
        {
            TarotProbe.Clear();
            if (target == caster)
                Room.Assist(Key.G);
            var plan = TarotSeed(TarotCard.Lovers, target, partner);
            // 1/256 个满条约为 0.39 点，实际发生平分而显示点数舍入为零。
            float shift = delta == 0 ? 1f / 256 : delta / 100f;
            target.ChangeHungerAmountServerRpc(.5f - shift - target.HungerAmountVar.Value);
            partner.ChangeHungerAmountServerRpc(.5f + shift - partner.HungerAmountVar.Value);
            yield return Delay(.3f);
            bool ready = plan.Seed > 0 && Tarot.Aim(caster) == target && Jobs.State(caster).Wait == 0 &&
                target.HungerAmountVar.Value == .5f - shift && partner.HungerAmountVar.Value == .5f + shift;
            Check("Lovers starts at the intended unequal levels " + scene, ready);
            if (!ready)
                yield break;
            TarotProbe.Seed = plan.Seed;
            yield return HubKey(Key.F);
            TarotProbe.Seed = 0;
            var result = TarotProbe.Result;
            bool shared = TarotProbe.Results == 1 && TarotProbe.Draws == 1 && result.Valid &&
                result.Card == TarotCard.Lovers && result.Caster == caster.NetworkObjectId &&
                result.Target == target.NetworkObjectId && result.Partner == partner.NetworkObjectId && result.ShareDelta == delta &&
                target.HungerAmountVar.Value == .5f && partner.HungerAmountVar.Value == .5f &&
                Exercises.Mice.All(r => r == target || r == partner || r.HungerAmountVar.Value == 1);
            Room.Trace($"Tarot share scene={scene} seed={plan.Seed} target={result.Target} partner={result.Partner} " +
                $"food={target.HungerAmountVar.Value:F2}/{partner.HungerAmountVar.Value:F2} delta={result.ShareDelta}");
            Check("the same pair shares one full bar with no bystander changes " + scene, shared);
            yield return Delay(.9f);
            Check("Lovers shows the split title and the viewer's own transfer or public names " + scene,
                TarotFace(TarotCard.Lovers, false, target, copy));
            TarotPicture("lovers-" + scene);
            Room.Retry();
            yield return Delay(.5f);
        }
        TarotProbe.Clear();
        var fake = TarotSeed(TarotCard.Fool, ally, falseFace: TarotCard.Lovers);
        Check("Fool can borrow the Lovers face for the aimed ally", fake.Seed > 0 && Tarot.Aim(caster) == ally);
        if (_failed != 0)
            yield break;
        TarotProbe.Seed = fake.Seed;
        yield return HubKey(Key.F);
        TarotProbe.Seed = 0;
        yield return Delay(.5f);
        Check("a false Lovers face has the plain title and no split or effect",
            TarotProbe.Draws == 1 && TarotProbe.Results == 1 && TarotFace(TarotCard.Lovers, true, ally, copy));
        TarotPicture("lovers-false");
        yield return Delay(.8f);
        Check("the false Lovers face resolves to Fool", TarotFace(TarotCard.Fool, false, ally, copy));
        Room.Retry();
        yield return Delay(.5f);
        TarotProbe.Clear();
        // 无搭档会触发重抽。单独回放这份兼容显示样本，不能当作一局真实配对。
        var single = new TarotResult
        {
            Caster = caster.NetworkObjectId,
            Target = ally.NetworkObjectId,
            Partner = ally.NetworkObjectId,
            Card = TarotCard.Lovers,
            Reveal = TarotCard.Lovers,
            Until = caster.NetworkManager.ServerTime.Time + Tarot.RevealSeconds
        };
        Session.SendTarot(caster.OwnerClientId, single);
        yield return Delay(.85f);
        Check("the no-partner display sample keeps the plain title and names the unpaired rat",
            TarotProbe.Draws == 0 && TarotProbe.Results == 1 && TarotProbe.Result.Equals(single) &&
            TarotFace(TarotCard.Lovers, false, ally, copy));
        TarotPicture("lovers-none");
        Room.Retry();
        yield return Delay(.5f);
        TarotProbe.Clear();
    }

    // 使用同一套练习切换和镜头重置，只有专项会主动选中指定的陪练鼠。
    private static void SwitchTarotBody(RatController rat) =>
        AccessTools.Method(typeof(Exercises), nameof(Exercises.SwitchSide), new[] { typeof(RatController) })
            .Invoke(null, new object[] { rat });

    private static IEnumerator CheckTarotSpectator(TarotCard card, TextTable copy, PickUpInteractable item, bool ghost = false)
    {
        var caster = Exercises.Mice[0];
        var target = Exercises.Mice[1];
        var chef = Exercises.Chef;
        var game = GameManager.instance;
        var plan = TarotSeed(card, target);
        var bystander = Exercises.Mice.Skip(2).First(r => r != plan.Partner);
        if (card == TarotCard.Tower && item)
            item.StartInteract(target);
        target.ChangeHungerAmountServerRpc(.25f - target.HungerAmountVar.Value);
        yield return Delay(.2f);
        bool ready = TarotOnAlly(caster, target) && plan.Seed > 0 && target.HungerAmountVar.Value == .25f &&
            (card != TarotCard.Tower || item && target.HeldObject == item && item.HeldBy == target) &&
            (card != TarotCard.Lovers || plan.Partner && plan.Partner.HungerAmountVar.Value == 1);
        Check($"{card} spectator check begins with an actual ally target", ready);
        if (!ready)
            yield break;
        TarotProbe.Seed = plan.Seed;
        TarotProbe.DelayDelivery = true;
        try
        {
            yield return HubKey(Key.F);
            TarotProbe.DelayDelivery = false;
            TarotProbe.Seed = 0;
            float expected = TarotRules.Fullness(card, .25f, 1);
            bool Resolved() => target.HungerAmountVar.Value == expected && Jobs.State(caster).Wait > 0 &&
                (card != TarotCard.Tower || !target.HeldObject && !item.HeldBy && TarotProbe.Alerts == 1) &&
                (card != TarotCard.Lovers || plan.Partner.HungerAmountVar.Value == expected);
            bool sent = TarotProbe.Pending.Count == 1 && TarotProbe.Draws == 1 && TarotProbe.Results == 0 &&
                !TarotPanel && Resolved();
            Check($"{card} resolves before the single local connection receives it", sent);
            if (!sent)
                yield break;
            var message = TarotProbe.Pending[0];
            Check($"the actual {card} targets the expected ally", message.Card.Valid && message.Card.Caster == caster.NetworkObjectId &&
                message.Card.Target == target.NetworkObjectId && message.Card.Card == card &&
                (card != TarotCard.Lovers || message.Card.Partner == plan.Partner.NetworkObjectId && message.Card.ShareDelta != 0));
            if (ghost)
            {
                game.CreateGhostRatServerRpc(caster.OwnerClientId, caster.OwnerClientId,
                    caster.CharacterController.transform.position + Vector3.up * .25f);
            }
            else
            {
                Exercises.SwitchSide();
                Room.Refresh();
                yield return null;
                Check($"chef is excluded before {card} delivery", game.GetControlledPlayerController() == chef &&
                    chef.IsControlled && chef.OwnerClientId == message.To && !Tarot.CanView(chef) &&
                    LocalView.TryGetActorFrame(chef, out var chefFrame) && !Tarot.CanView(chef, chefFrame));
                Session.SendTarot(message.To, message.Card);
                yield return Delay(.12f);
                Check($"a delayed {card} never reaches the chef", TarotProbe.Results == 0 && !TarotPanel && Resolved());
                SwitchTarotBody(bystander);
            }
            Room.Refresh();
            yield return Delay(.15f);
            var viewer = game.GetControlledPlayerController();
            Check($"{card} changing observers preserves the living reader and all four lesson seats",
                Exercises.Mice[0] == caster && Exercises.Mice[1] == target && Exercises.Mice.Distinct().Count() == 4);
            bool watching = viewer && viewer.IsControlled && viewer.OwnerClientId == message.To && Tarot.CanView(viewer) &&
                LocalView.TryGetActorFrame(viewer, out var view) && Tarot.CanView(viewer, view) &&
                (ghost ? viewer is GhostController spirit && !Projection.BodyOf(spirit) && view.Job == Job.Ghost :
                    viewer == bystander && viewer != plan.Partner && viewer != target && viewer != caster);
            Check($"{card} is addressed to a legitimate mouse-side observer, ghost={ghost}", watching);
            if (!watching)
                yield break;
            Session.SendTarot(message.To, message.Card);
            yield return Delay(.9f);
            Check($"the observer sees the named {card} without private changes, ghost={ghost}", TarotProbe.Results == 1 &&
                TarotProbe.Result.Equals(message.Card) && TarotFace(card, false, target, copy));
            Room.Trace($"Tarot observer card={card} ghost={ghost} viewer={viewer.NetworkObjectId} " +
                $"target={message.Card.Target} partner={message.Card.Partner} alerts={TarotProbe.Alerts}");
            TarotPicture(ghost ? "ghost" : "observer-" + card.ToString().ToLowerInvariant());
            if (ghost)
                yield break;
            if (card == TarotCard.Lovers)
            {
                // 同一连接在两帧间交给另一只鼠。原消息不重发，配对双方看到数字，旁观者只看名字。
                foreach (var next in new[] { target, plan.Partner, bystander })
                {
                    SwitchTarotBody((RatController)game.GetControlledPlayerController());
                    SwitchTarotBody(next);
                    Room.Refresh();
                    yield return Delay(.16f);
                    Check("Lovers only shows changes to the current pair member " + next.NetworkObjectId,
                        game.GetControlledPlayerController() == next && next.IsControlled && Resolved() &&
                        TarotProbe.Results == 1 && TarotProbe.Result.Equals(message.Card) && TarotFace(card, false, target, copy));
                }
            }
            // 切视角的第一帧就必须让牌面消失。不能等四秒后自然退场再验。
            var probe = new GameObject("Tarot observer transfer").AddComponent<MirrorPoseProbe>();
            try
            {
                yield return null;
                Check($"the bystander is still looking at {card} before the switch",
                    bystander.IsControlled && TarotPanel && TarotPanel.gameObject.activeInHierarchy);
                int changed = Time.frameCount;
                bool hidden = false;
                probe.Sample = () => hidden = Time.frameCount == changed && chef.IsControlled &&
                    (!TarotPanel || !TarotPanel.gameObject.activeInHierarchy);
                SwitchTarotBody(bystander);
                Room.Refresh();
                yield return null;
                Check($"the first chef frame hides the previous {card}", hidden);
            }
            finally { Object.Destroy(probe.gameObject); }
            yield return null;
            Check($"switching to chef clears a still-live {card} and rejects later delivery", chef.IsControlled &&
                game.GetControlledPlayerController() == chef && !TarotPanel && !Tarot.CanView(chef) &&
                message.Card.Until > chef.NetworkManager.ServerTime.Time && TarotProbe.Results == 1);
            Session.SendTarot(message.To, message.Card);
            yield return Delay(.12f);
            Check($"the chef cannot reopen {card} with a duplicate", !TarotPanel && TarotProbe.Results == 1 && Resolved());
            if (card == TarotCard.Sun)
                TarotPicture("chef-clear");
            Exercises.SwitchSide();
            Room.Refresh();
            yield return Delay(.25f);
            Check($"switching back cannot replay {card} or its effect", game.GetControlledPlayerController() == caster &&
                !TarotPanel && TarotProbe.Results == 1 && TarotProbe.Draws == 1 && Resolved());
        }
        finally
        {
            if (ghost)
                Room.Retry();
            else if (game.GetControlledPlayerController() is RatController active && active && active != caster)
                SwitchTarotBody(active);
            if (chef.IsControlled)
            {
                Exercises.SwitchSide();
                Room.Refresh();
            }
            TarotProbe.Clear();
        }
    }

    private static IEnumerator CheckTarotMole(TextTable copy)
    {
        var game = GameManager.instance;
        var mole = Exercises.Mice[0];
        var reader = Exercises.Mice[1];
        var chef = Exercises.Chef;
        yield return Delay(.5f);
        Check("retry retires the observer ghost", game.GetControlledPlayerController() == mole && !TarotPanel &&
            !game.AllPlayerControllers.Any(actor => actor is GhostController && actor && actor.IsSpawned));
        TarotProbe.Clear();
        var style = Session.Style;
        try
        {
            // 只预设另一席为塔罗师。被抱的鼠必须通过牧羊人的真实技能成为内鬼。
            Room.StartHunters(ChefStyle.Shepherd);
            var seats = Exercises.Mice.ToDictionary(r => Plugin.Seat(r), r => r == reader ? Job.Tarot : Job.None);
            Jobs.Start(seats, new Dictionary<ulong, ChefStyle> { [chef.OwnerClientId] = ChefStyle.Shepherd });
            Room.Refresh();
            yield return Delay(.75f);
            bool recruited = chef.HeldRat == mole && HunterShift();
            if (recruited)
                yield return ReleaseRecruit(mole);
            yield return Delay(.35f);
            bool watching = recruited && Exercises.Mole == mole && mole.IsControlled &&
                game.GetControlledPlayerController() == mole && Shepherd.IsMole(Plugin.Seat(mole)) &&
                LocalView.TryGetActorFrame(mole, out var frame) && frame.Job == Job.Mole &&
                Tarot.CanView(mole) && Tarot.CanView(mole, frame) && !TarotPanel;
            Check("the actual Shepherd recruit keeps the right to see cards", watching);
            if (!watching)
                yield break;
            Exercises.ControlMole(false);
            SwitchTarotBody(reader);
            var spot = mole.CharacterController.transform.position;
            var side = Vector3.ProjectOnPlane(reader.CharacterController.transform.position - spot, Vector3.up).normalized;
            reader.TeleportTo(spot + side * Exercises.TarotSpacing, Quaternion.LookRotation(-side));
            Physics.SyncTransforms();
            reader.FirstPersonCameraPosition.LookAt(DuelHitbox(mole).bounds.center);
            Room.Refresh();
            yield return Delay(.45f);
            yield return WaitForTarotRoom();
            var plan = TarotSeed(TarotCard.Moon, mole);
            float before = mole.HungerAmountVar.Value;
            bool ready = plan.Seed > 0 && before > 0 && game.GetControlledPlayerController() == reader &&
                Jobs.State(reader) is { Job: Job.Tarot, Wait: 0 } && TarotOnAlly(reader, mole) && TarotPrompt(mole);
            Room.Trace($"Tarot mole ready reader={reader.NetworkObjectId}/{Plugin.Seat(reader)} " +
                $"mole={mole.NetworkObjectId}/{Plugin.Seat(mole)} aim={Tarot.Aim(reader)?.NetworkObjectId} hunger={before:F3}");
            Check("a different reader can aim at a living mole", ready);
            if (!ready)
                yield break;
            TarotProbe.Seed = plan.Seed;
            TarotProbe.DelayDelivery = true;
            yield return HubKey(Key.F);
            TarotProbe.Seed = 0;
            TarotProbe.DelayDelivery = false;
            bool sent = TarotProbe.Pending.Count == 1 && TarotProbe.Results == 0 && TarotProbe.Draws == 1 &&
                Jobs.State(reader).Wait > 0 && mole.HungerAmountVar.Value == 0 && !mole.IsStunnedOrDead();
            Check("Moon from the actual F press empties the mole's stomach", sent);
            if (!sent)
                yield break;
            var message = TarotProbe.Pending[0];
            SwitchTarotBody(reader);
            Exercises.ControlMole(true);
            Room.Refresh();
            yield return null;
            Session.SendTarot(message.To, message.Card);
            yield return Delay(.9f);
            Room.Trace($"Tarot mole result seed={plan.Seed} card={message.Card.Card} target={message.Card.Target} " +
                $"before={before:F3} after={mole.HungerAmountVar.Value:F3} draws={TarotProbe.Draws}/{TarotProbe.Results}");
            Check("the mole sees who drew Moon for them and stays hungry",
                game.GetControlledPlayerController() == mole && Jobs.State(mole).Job == Job.Mole &&
                TarotProbe.Results == 1 && TarotProbe.Result.Equals(message.Card) && message.Card.Card == TarotCard.Moon &&
                message.Card.Caster == reader.NetworkObjectId && message.Card.Target == mole.NetworkObjectId &&
                mole.HungerAmountVar.Value == 0 && !mole.IsStunnedOrDead() && TarotFace(TarotCard.Moon, false, mole, copy));
            TarotPicture("mole-moon");
            Exercises.ControlMole(false);
            Room.Refresh();
            yield return Delay(.2f);
            Check("the Shepherd cannot see the mole's live card", chef.IsControlled && !TarotPanel &&
                message.Card.Until > chef.NetworkManager.ServerTime.Time && !Tarot.CanView(chef));
        }
        finally
        {
            Session.Style = style;
            Room.Select(Course.Sprint);
            TarotProbe.Clear();
        }
    }

    private static IEnumerator CheckTarotNames(TextTable copy)
    {
        var caster = Exercises.Mice[0];
        var target = Exercises.Mice[1];
        var first = caster.UserNameVar.Value;
        var second = target.UserNameVar.Value;
        string language = TextTable.Language;
        string preference = GameSettings.Current.LanguageName;
        try
        {
            foreach (var (locale, from, to) in new[]
            {
                ("English", "<b>A</b>", "B{1}%"),
                ("English", "ShadowCheeseHunter_2026_PLUS_XYZ", "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW"),
                // 原版名字最多 61 字节，合 20 个汉字。
                ("Chinese (Simplified)", "ShadowCheeseHunter_2026_PLUS_XYZ", "半夜三点还在偷奶酪的小老鼠阿橘和小麦呀"),
                ("Chinese (Simplified)", "", "A\\nB")
            })
            {
                if (TextTable.Language != locale)
                    SokLoc.instance.SetLanguage(locale);
                Room.Retry();
                yield return Delay(.55f);
                yield return WaitForTarotRoom();
                TarotProbe.Clear();
                bool missing = from.Length == 0;
                var card = missing ? TarotCard.Sun : TarotCard.Lovers;
                var plan = TarotSeed(card, target, missing ? null : caster);
                caster.UserNameVar.Value = from;
                target.UserNameVar.Value = to;
                target.ChangeHungerAmountServerRpc(.25f - target.HungerAmountVar.Value);
                yield return Delay(.2f);
                Check("the isolated names fixture keeps the real reader and aim in " + locale,
                    TextTable.Language == locale && caster.IsControlled && plan.Seed > 0 &&
                    Tarot.Aim(caster) == target && Jobs.State(caster).Wait == 0 && !TarotPanel);
                if (_failed != 0)
                    yield break;
                TarotProbe.Seed = plan.Seed;
                yield return HubKey(Key.F);
                TarotProbe.Seed = 0;
                yield return Delay(.85f);
                var result = TarotProbe.Result;
                string a = missing ? Words.JobName(Job.Tarot) : SwapRules.DisplayName(from);
                string b = missing ? copy["target.rat"] : SwapRules.DisplayName(to);
                Check("full names fit without interpreting tags or dropping the transfer amount in " + locale,
                    result.Valid && result.Card == card && result.Caster == caster.NetworkObjectId &&
                    result.Target == target.NetworkObjectId && TarotProbe.Draws == 1 && TarotProbe.Results == 1 &&
                    (missing || result.Partner == caster.NetworkObjectId && result.ShareDelta != 0) &&
                    TarotFace(card, false, target, copy, a, b));
                if (_failed != 0)
                    yield break;
                caster.UserNameVar.Value = "Maple";
                target.UserNameVar.Value = "Pine";
                yield return Delay(.35f);
                Check("late names fill only empty slots on the same unexpired card in " + locale,
                    TarotProbe.Result.Equals(result) && TarotProbe.Results == 1 &&
                    TarotFace(card, false, target, copy, missing ? "Maple" : a, missing ? "Pine" : b));
                if (from == "<b>A</b>")
                {
                    SokLoc.instance.SetLanguage("Chinese (Simplified)");
                    yield return Delay(.25f);
                    Check("switching language redraws the same names without another deal",
                        TextTable.Language == "Chinese (Simplified)" && TarotProbe.Draws == 1 && TarotProbe.Results == 1 &&
                        TarotProbe.Result.Equals(result) && TarotFace(card, false, target, copy, a, b));
                }
            }
        }
        finally
        {
            TarotProbe.Clear();
            if (TextTable.Language != language && !string.IsNullOrEmpty(language))
                SokLoc.instance.SetLanguage(language);
            caster.UserNameVar.Value = first;
            target.UserNameVar.Value = second;
        }
        yield return null;
        Check("name checks preserve the local language and profile",
            TextTable.Language == language && GameSettings.Current.LanguageName == preference);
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
            var complete = new HashSet<TarotCard>();
            CheckTarotOrder();
            if (Room.HasArg("-ratlab-tarot-lovers-only"))
            {
                Room.Select(Course.Tarot);
                yield return Delay(.5f);
                yield return CheckTarotShare(copy);
                if (_failed == 0)
                    yield return CheckTarotNames(copy);
                foreach (bool ghost in new[] { false, true })
                {
                    if (_failed != 0)
                        yield break;
                    Room.Retry();
                    yield return Delay(.5f);
                    yield return CheckTarotSpectator(TarotCard.Lovers, copy, null, ghost);
                }
                Room.Select(Course.Sprint);
                yield break;
            }
            if (Room.HasArg("-ratlab-tarot-last-only"))
            {
                Room.Select(Course.Tarot);
                Exercises.SelectTarot(TarotCard.Death);
                yield return CheckSelectedTarot(copy, TarotCard.Death, alternate: true);
                if (_failed == 0)
                    yield return CheckTarotLast(copy);
                Room.Select(Course.Sprint);
                yield return Delay(.45f);
                Check("leaving final draws restores four live practice rats and no ghost or card",
                    AfterlifeGhostCount() == 0 && game.RatControllers.Count(r => r && r.IsSpawned) == 4 &&
                    Exercises.Mice.All(r => r && !r.IsStunnedOrDead()) && !Room.Afterlife && !TarotPanel);
                yield break;
            }
            if (Room.HasArg("-ratlab-tarot-deck-only"))
            {
                Room.Trace("Tarot deck-only run covers the eight selected cards");
                yield return CheckTarotDeck(copy, complete, deckOnly: true);
                yield break;
            }
            Room.Select(Course.Tarot);
            yield return Delay(.65f);
            TarotProbe.Clear();
            bool start = Ready() && Exercises.SelectedTarot == TarotCard.None &&
                Exercises.TarotPartnerNear && TarotOnAlly(caster, ally);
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

            // 两鼠同向，斜前方约 0.22 米。原版抓取球比鼠身宽，正中射线只穿过抓取球。
            var eye = caster.FirstPersonCameraPosition;
            var origin = caster.CharacterController.transform.position;
            var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, forward);
            ally.TeleportTo(origin + forward * .17f + side * .14f, Quaternion.LookRotation(forward));
            Physics.SyncTransforms();
            yield return Delay(.25f);
            var ray = new Ray(eye.position, eye.forward);
            var grab = ally.GetComponentsInChildren<SphereCollider>().First(c => c.name == "GrabSize");
            var body = DuelHitbox(ally);
            Check("grazing only the native grab sphere keeps the self draw",
                Vector3.Distance(caster.CharacterController.bounds.center, ally.CharacterController.bounds.center) <= .25f &&
                grab.Raycast(ray, out _, .25f) && !body.Raycast(ray, out _, .25f) &&
                Tarot.Aim(caster) == caster && TarotPrompt(caster));

            // 中心刚超过 0.25 米，胶囊前端仍在射程内。房主也要拒绝先前瞄准的身体号。
            ally.TeleportTo(origin + forward * .26f, Quaternion.LookRotation(forward));
            Physics.SyncTransforms();
            yield return Delay(.25f);
            Check("a direct hit beyond the center distance limit still selects self",
                Vector3.Distance(caster.CharacterController.bounds.center, ally.CharacterController.bounds.center) > .25f &&
                body.Raycast(new Ray(eye.position, eye.forward), out _, .25f) && Tarot.Aim(caster) == caster && TarotPrompt(caster));
            Session.RequestTarot(ally.NetworkObjectId, Now());
            Check("an out-of-range request cannot turn into a self draw", TarotProbe.Results == 0 &&
                Jobs.State(caster).Wait == 0 && !TarotPanel);
            if (_failed != 0)
                yield break;
            Room.Assist(Key.G);
            yield return Delay(.25f);
            Check("G moves the partner outside the aim ray and keeps the prompt on self",
                Ready() && !Exercises.TarotPartnerNear && Tarot.Aim(caster) == caster && TarotPrompt(caster));
            Room.Assist(Key.G);
            yield return Delay(.25f);
            Check("G restores the real partner and the crosshair", Exercises.TarotPartnerNear && TarotOnAlly(caster, ally));

            foreach (var card in new[] { TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown,
                TarotCard.Fool, TarotCard.Lovers, TarotCard.Tower })
            {
                // 验一次完整自然冷却，第二次仍用同一局。余下各次从课程的重练入口重新开始。
                if (card != TarotCard.Moon)
                    Room.Retry();
                yield return Delay(.45f);
                TarotProbe.Clear();
                bool self = card is TarotCard.Sun or TarotCard.WheelDown or TarotCard.Fool;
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
                {
                    TarotPicture("self-ready");
                    yield return WaitForTarotRoom();
                }

                // 只安排起点。持物、昏迷和初始饱食均经过原版动作，抽牌后的变化只读。
                float[] food = { .125f, .375f, .625f, .9375f };
                for (int i = 0; i < mice.Length; i++)
                    mice[i].ChangeHungerAmountServerRpc(food[i] - mice[i].HungerAmountVar.Value);
                if (card == TarotCard.Tower)
                    item.StartInteract(ally);
                if (card == TarotCard.Fool)
                {
                    mice[2].StunClientRpc(8);
                    mice[3].StunClientRpc(8);
                }
                yield return Delay(.25f);
                bool staged = (self ? Tarot.Aim(caster) == caster : TarotOnAlly(caster, target)) &&
                    mice.Select(r => r.HungerAmountVar.Value).SequenceEqual(food) &&
                    (card != TarotCard.Tower || ally.HeldObject == item && item.HeldBy == ally) &&
                    (card != TarotCard.Fool || mice.Skip(2).All(r =>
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
                if (card == TarotCard.Lovers && TarotPerf.Enabled)
                    yield return TarotPerf.Ready();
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
                Check($"{card} one real F draw and one result for this connection", accepted);
                if (!accepted)
                    yield break;
                Check($"{card} four-second reveal and thirty-second cooldown", Tarot.RevealSeconds == 4 &&
                    state.Cooldown == 30 && state.Wait > 0 && System.Math.Abs(Now() + state.Wait - dealt - 30) < .05);
                Check($"{card} exact hunger change for all four bodies", CorrectFood());
                if (card == TarotCard.Lovers)
                {
                    int peer = System.Array.IndexOf(mice, plan.Partner);
                    float gain = target.HungerAmountVar.Value - food[who];
                    float loss = food[peer] - plan.Partner.HungerAmountVar.Value;
                    Room.Trace($"Tarot lovers target={target.NetworkObjectId} partner={outcome.Partner} " +
                        $"gain={gain:F5} loss={loss:F5} points={outcome.ShareDelta}");
                    Check("Lovers names the actual partner and reports the measured change on both sides",
                        plan.Partner != caster && outcome.Partner == plan.Partner.NetworkObjectId &&
                        gain > 0 && gain == loss && target.HungerAmountVar.Value == plan.Partner.HungerAmountVar.Value &&
                        outcome.ShareDelta == (int)System.Math.Round(gain * 100f));
                }
                else
                    Check($"{card} has no Lovers pairing", outcome.Partner == 0 && outcome.ShareDelta == 0);
                Check($"{card} does not revive or stun any body", TarotProbe.Woken.Count == 0 &&
                    mice.Select((r, i) => card == TarotCard.Fool && i >= 2 ?
                        r.RatStateVar.Value == RatController.RatState.Stunned && r.StunTimer > 0 :
                        r.RatStateVar.Value == RatController.RatState.Normal && r.StunTimer == 0).All(ok => ok));
                Check($"{card} only Tower alerts at the recipient and drops the original item", card == TarotCard.Tower ?
                    TarotProbe.Alerts == 1 && Vector3.Distance(TarotProbe.AlertPoint, point) < .05f &&
                    item && item.IsSpawned && !ally.HeldObject && !item.HeldBy : TarotProbe.Alerts == 0);
                if (card == TarotCard.Sun)
                {
                    yield return Until(dealt + .55);
                    var screen = GameCanvas.instance.GetScreen<GameScreen>();
                    bool previousBook = LayoutInput.Book;
                    Check("the first Sun is visible before opening the task book",
                        TarotPanel && TarotPanel.gameObject.activeInHierarchy && !InputController.instance.GetShowTodo());
                    try
                    {
                        LayoutInput.Book = true;
                        yield return Delay(.3f);
                        Check("the native task book hides the card without pausing its deadline",
                            InputController.instance.GetShowTodo() && screen.TodoList.localScale.x > .5f &&
                            (!TarotPanel || !TarotPanel.gameObject.activeInHierarchy) &&
                            TarotProbe.Result.Until == outcome.Until && TarotProbe.Results == 1 && CorrectFood());
                    }
                    finally { LayoutInput.Book = previousBook; }
                }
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
                if (card == TarotCard.Lovers && TarotPerf.Enabled)
                    yield return TarotPerf.Finish(outcome);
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
                complete.Add(card);
            }
            Room.Select(Course.Sprint);
            yield return Delay(.35f);
            Check("leaving clears the random reading and returns to sprint",
                Room.Current == Course.Sprint && !TarotPanel && Exercises.CurrentJob != Job.Tarot);
            if (_failed == 0)
                yield return CheckTarotCage(copy);
            if (_failed == 0)
                yield return CheckTarotShare(copy);
            if (_failed == 0)
                yield return CheckTarotNames(copy);
            foreach (var card in new[] { TarotCard.Sun, TarotCard.Moon, TarotCard.Tower, TarotCard.Lovers })
            {
                if (_failed != 0)
                    yield break;
                Room.Retry();
                yield return Delay(.45f);
                yield return CheckTarotSpectator(card, copy, item);
            }
            if (_failed == 0)
                Room.Retry();
            foreach (var card in new[] { TarotCard.Sun, TarotCard.Lovers })
            {
                if (_failed != 0)
                    yield break;
                yield return Delay(.45f);
                yield return CheckTarotSpectator(card, copy, item, ghost: true);
            }
            if (_failed == 0)
                yield return CheckTarotMole(copy);
            if (_failed == 0)
                yield return CheckTarotDeck(copy, complete);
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
