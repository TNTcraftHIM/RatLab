using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using RatLab.Advanced;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 把对局里的界面状态逐个摆出来拍照，-ratlab-hud-check -ratlab-preview。
// 位置、按键行和血条都是游戏自己画的，只有本人的状态帧由这里填，所以轮不到的职业和少见的提示也能拍到。
internal static partial class RoomChecks
{
    private delegate void Edit(ref Frame frame);

    [HarmonyPatch]
    private static class StagedHud
    {
        internal static Edit Frame;
        internal static Action After;
        internal static DuelState Duel;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-hud-check");

        [HarmonyPostfix, HarmonyPatch(typeof(Jobs), nameof(Jobs.State))]
        private static void State(ref Frame __result) => Frame?.Invoke(ref __result);

        [HarmonyPrefix, HarmonyPatch(typeof(NativeHud), nameof(NativeHud.Draw))]
        private static void Drawing(ref Frame state)
        {
            if (Duel.Phase != DuelPhase.None)
                state.Duel = Duel;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeHud), nameof(NativeHud.Draw))]
        private static void Drawn() => After?.Invoke();

        [HarmonyPrefix, HarmonyPatch(typeof(PracticeHud), nameof(PracticeHud.Draw))]
        private static bool Lesson() => false;
    }

    private static readonly Vector3 HudSpot = new(-0.89f, 0, -7.22f);
    private static int _hudSequence = 1000;

    private static IEnumerator HudShot(string name, Edit frame, float wait = .5f, Action once = null, Action after = null)
    {
        (StagedHud.Frame, StagedHud.After) = (frame, after);
        // 上一张的横幅和结果不能留到这一张。
        NativeHud.Reset();
        Room.Refresh();
        yield return null;
        once?.Invoke();
        yield return Delay(wait);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        foreach (var label in screen.GetComponentsInChildren<TextMeshProUGUI>().Where(t => t.isTextTruncated))
            Check($"{name} cuts off \"{label.text}\"", false);
        Snapshot((SokLoc.instance.CurrentLanguage == "English" ? "g-en-" : "g-") + name, width: 1920, height: 1080);
        (StagedHud.Frame, StagedHud.After) = (null, null);
    }

    private static Edit RatFrame(Job job, Edit more = null) => (ref Frame f) =>
    {
        f.Job = job;
        (f.Wait, f.BoostUntil, f.Cooldown, f.Energy) = (0, 0, 0, 0);
        more?.Invoke(ref f);
    };

    private static Edit ChefFrame(ChefStyle style, Edit more = null) => (ref Frame f) =>
    {
        f.Job = Job.Chef;
        f.Style = style;
        (f.Wait, f.BoostUntil, f.Cooldown, f.Energy) = (0, 0, 0, 0);
        more?.Invoke(ref f);
    };

    private static Edit Signal(Cue cue, float seconds, Edit more = null)
    {
        double until = ServerNow + seconds;
        int sequence = ++_hudSequence;
        return (ref Frame f) =>
        {
            (f.Cue, f.CueUntil, f.Sequence) = (cue, until, sequence);
            more?.Invoke(ref f);
        };
    }

    private static void MeasureText(GameScreen screen)
    {
        var view = (RectTransform)screen.transform;
        void Line(string kind, TMP_Text text)
        {
            var corners = new Vector3[4];
            text.rectTransform.GetWorldCorners(corners);
            Vector2 low = view.InverseTransformPoint(corners[0]), high = view.InverseTransformPoint(corners[2]);
            float scale = text.transform.lossyScale.y / view.lossyScale.y;
            var material = text.fontSharedMaterial;
            string outline = material.HasProperty(ShaderUtilities.ID_OutlineWidth)
                ? $"{material.GetFloat(ShaderUtilities.ID_OutlineWidth):F2}/{material.GetColor(ShaderUtilities.ID_OutlineColor)}" : "none";
            var path = text.name;
            for (var up = text.transform.parent; up && up != view; up = up.parent)
                path = up.name + "/" + path;
            Room.Trace(FormattableString.Invariant($"MEASURE {kind} {path} size={text.fontSize * scale:F1} auto={text.enableAutoSizing} color=#{ColorUtility.ToHtmlStringRGBA(text.color)} font={text.font.name} style={text.fontStyle} material={material.name} outline={outline} rect=({low.x - view.rect.xMin:F0},{low.y - view.rect.yMin:F0})-({high.x - view.rect.xMin:F0},{high.y - view.rect.yMin:F0}) text={text.text?.Replace("\n", "|")}"));
        }
        Room.Trace(FormattableString.Invariant($"MEASURE hunger=#{ColorUtility.ToHtmlStringRGB(screen.HungerBar.color)} sprint=#{ColorUtility.ToHtmlStringRGB(screen.SprintBar.color)} notice=#{ColorUtility.ToHtmlStringRGB(screen.GameMessageElementPrefab.NormalColor)} permanent=#{ColorUtility.ToHtmlStringRGB(screen.GameMessageElementPrefab.PermanentColor)}"));
        Room.Trace(FormattableString.Invariant($"MEASURE canvas {view.rect.width:F0}x{view.rect.height:F0} screen={UnityEngine.Screen.width}x{UnityEngine.Screen.height}"));
        foreach (var text in screen.GetComponentsInChildren<TMP_Text>(true))
            Line(text.isActiveAndEnabled ? "live" : "idle", text);
        foreach (var text in screen.AlertMessageElementPrefab.GetComponentsInChildren<TMP_Text>(true))
            Line("alert", text);
        foreach (var row in screen.InteractElements.Where(row => row.gameObject.activeInHierarchy).Take(1))
        {
            var cap = (RectTransform)row.ControlText.transform.parent;
            var paper = cap.GetComponent<UnityEngine.UI.Image>();
            Room.Trace($"MEASURE keycap size={cap.rect.size} text={row.ControlText.rectTransform.rect.size} sprite={paper?.sprite?.name} type={paper?.type} ppu={paper?.pixelsPerUnitMultiplier} color={paper?.color} on={string.Join(",", cap.GetComponents<Component>().Select(c => c.GetType().Name))}");
        }
        foreach (var image in screen.AlertMessageElementPrefab.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            Room.Trace($"MEASURE alert image {image.name} size={image.rectTransform.sizeDelta} color={image.color} sprite={(image.sprite ? image.sprite.name : "none")}");
        foreach (var text in screen.GameMessageElementPrefab.GetComponentsInChildren<TMP_Text>(true))
            Line("message", text);
    }

    private static IEnumerator CheckHud()
    {
        if (Room.HasArg("-ratlab-english"))
            SokLoc.instance.SetLanguage("English");
        Room.Select(Course.Sprint);
        yield return Delay(.8f);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var mate = Exercises.Mice[1];
        foreach (var mouse in Exercises.Mice.Skip(2))
            Hide(mouse, true);
        var forward = Vector3.forward;
        StandAt(chef, HudSpot + forward * 3.2f + Vector3.right * 1.2f, -forward);
        StandAt(mate, HudSpot + forward * 2f + Vector3.left * .5f, -forward);

        // ---- 鼠 ----
        yield return Watch(rat, HudSpot, HudSpot + forward * 2.5f + Vector3.up * .3f);
        MeasureText(screen);
        yield return HudShot("rat-plain", RatFrame(Job.None));
        foreach (var job in new[] { Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Puppeteer, Job.Shaman, Job.Medium,
            Job.Magician, Job.Wisp, Job.Tarot, Job.Mole })
        {
            yield return HudShot($"rat-{job.ToString().ToLowerInvariant()}-ready", RatFrame(job, (ref Frame f) => f.Energy = 8));
            yield return HudShot($"rat-{job.ToString().ToLowerInvariant()}-cool", RatFrame(job, (ref Frame f) => (f.Wait, f.Cooldown, f.Energy) = (17, 30, 1)), .25f);
        }
        double soon = ServerNow + 12;
        yield return HudShot("rat-wildcard", RatFrame(Job.Shaman, (ref Frame f) => f.RotationAt = soon));
        yield return HudShot("rat-wildcard-gap", RatFrame(Job.None, (ref Frame f) => f.RotationAt = soon));
        double scouting = ServerNow + 30;
        yield return HudShot("rat-scout-active", RatFrame(Job.Scout, (ref Frame f) => (f.BoostUntil, f.Energy) = (scouting, 8)), .9f);
        yield return Watch(rat, HudSpot, HudSpot - forward * 2.5f + Vector3.up * .3f);
        yield return HudShot("rat-scout-behind", RatFrame(Job.Scout, (ref Frame f) => (f.BoostUntil, f.Energy) = (scouting, 8)), .9f);
        yield return Watch(rat, HudSpot, HudSpot + forward * 2.5f + Vector3.up * .3f);
        double burst = ServerNow + 4;
        yield return HudShot("rat-fighter-active", RatFrame(Job.Fighter, (ref Frame f) => (f.BoostUntil, f.Wait, f.Cooldown) = (burst, 45, 45)));

        foreach (var (name, cue, seconds) in new[] { ("warn", Cue.Windup, 1.6f), ("listen", Cue.Listening, 2.5f), ("detected", Cue.Detected, 3f),
            ("follow", Cue.FollowWindup, 1.2f), ("rooted", Cue.Rooted, 1.4f), ("watched", Cue.Watched, 9f), ("quiet", Cue.Quiet, 1f) })
            yield return HudShot("rat-echo-" + name, RatFrame(Job.Scout, Signal(cue, seconds, (ref Frame f) => f.Energy = 8)), .4f);
        double hunt = ServerNow + 18;
        yield return HudShot("rat-hunted", RatFrame(Job.Shaman, (ref Frame f) => (f.HuntUntil, f.HuntTier) = (hunt, 3)));
        yield return HudShot("rat-swapped", RatFrame(Job.Shaman), .5f,
            () => NativeHud.Announce(Words.Events.Format("swap.other", "小奶酪")));
        yield return HudShot("rat-swap-held", RatFrame(Job.Shaman), .5f,
            () => NativeHud.Announce(Words.Events.Format("swap.held", "小奶酪"), urgent: true));
        yield return HudShot("rat-mole-now", RatFrame(Job.Mole), .5f,
            () => NativeHud.Announce(NativeHud.Text["round.mole"], duration: 2.5f));
        yield return HudShot("rat-result", RatFrame(Job.Shaman, (ref Frame f) => (f.Wait, f.Cooldown) = (44, 45)), .5f,
            () => NativeHud.Say(new ThunderOutcome(true, false, 1, 0).Describe(key => Shaman.Text[key], (key, n) => Shaman.Text.Format(key, n)), 2f));
        yield return HudShot("rat-refused", RatFrame(Job.Magician), .4f,
            () => NativeHud.Refused(Words.Events["swap.miss"]));

        // 自己受伤、中毒，队友中毒。
        double hurt = ServerNow;
        void Injure(ulong actor, bool poison)
        {
            TrapView.Apply(new Cast { Kind = EffectKind.Trap, Actor = actor, Start = hurt, X = .4f, Yaw = TrapSignal.Injury });
            if (poison)
                TrapView.Apply(new Cast { Kind = EffectKind.Trap, Actor = actor, Start = hurt, X = 38, Z = 60, Yaw = TrapSignal.Poison });
        }
        Edit hurtFrame = RatFrame(Job.Shaman, (ref Frame f) => f.TrapMeters = 12);
        yield return HudShot("rat-mate-poisoned", hurtFrame, .6f, () => Injure(mate.NetworkObjectId, true), () => TrapView.Tick());
        yield return Watch(rat, HudSpot, HudSpot - forward * 2.5f + Vector3.up * .3f);
        yield return HudShot("rat-mate-poisoned-behind", hurtFrame, .6f, () => Injure(mate.NetworkObjectId, true), () => TrapView.Tick());
        yield return Watch(rat, HudSpot, HudSpot + forward * 2.5f + Vector3.up * .3f);
        TrapView.Clear();

        // 被抱着和在笼里。
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        grip.PickUpRatServerRpc(new NetworkBehaviourReference(rat), new NetworkBehaviourReference(chef));
        yield return Delay(.5f);
        yield return HudShot("rat-held", RatFrame(Job.None));
        yield return HudShot("rat-held-fighter", RatFrame(Job.Fighter, (ref Frame f) => f.Struggle = 3));
        yield return HudShot("rat-held-fighter-cool", RatFrame(Job.Fighter, (ref Frame f) => (f.Wait, f.Cooldown, f.Struggle) = (20, 45, 1)));
        yield return HudShot("rat-held-magician", RatFrame(Job.Magician));
        yield return HudShot("rat-held-scout", RatFrame(Job.Scout, (ref Frame f) => f.Energy = 8));
        yield return HudShot("rat-held-hunted", RatFrame(Job.Fighter, (ref Frame f) => (f.HuntUntil, f.HuntTier) = (ServerNow + 15, 2)));

        // ---- 厨师 ----
        chef.ControllingClientIdVar.Value = GameManager.instance.NetworkManagerReal.LocalClientId;
        rat.ControllingClientIdVar.Value = RatStatus.Parked;
        yield return Delay(.6f);
        yield return HudShot("chef-carry", ChefFrame(ChefStyle.Hunter, (ref Frame f) => f.CarryBoost = 20));
        yield return HudShot("chef-carry-shepherd", ChefFrame(ChefStyle.Shepherd));
        grip.DropRatServerRpc(new NetworkBehaviourReference(rat), new NetworkBehaviourReference(chef));
        yield return Delay(.4f);
        StandAt(rat, HudSpot + forward * 3f + Vector3.left * 1.5f, -forward);
        yield return Watch(chef, HudSpot - forward * .5f, HudSpot + forward * 3f + Vector3.up * .4f);
        foreach (var style in new[] { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd, ChefStyle.Hunter,
            ChefStyle.Gunslinger, ChefStyle.Exile, ChefStyle.Gambler })
        {
            string name = "chef-" + style.ToString().ToLowerInvariant();
            yield return HudShot(name + "-ready", ChefFrame(style));
            yield return HudShot(name + "-cool", ChefFrame(style, (ref Frame f) => (f.Wait, f.Cooldown) = (23, 60)), .25f);
        }
        yield return HudShot("chef-hunt-preview", ChefFrame(ChefStyle.Hunter, (ref Frame f) => f.HuntTier = 2));
        double chase = ServerNow + 17;
        yield return HudShot("chef-hunt-active", ChefFrame(ChefStyle.Hunter, (ref Frame f) =>
            (f.HuntUntil, f.HuntTier, f.BoostUntil) = (chase, 3, chase)));
        yield return HudShot("chef-echo-scan", ChefFrame(ChefStyle.Listen, Signal(Cue.Listening, 2.4f)), .4f);
        yield return HudShot("chef-echo-heard", ChefFrame(ChefStyle.Listen, Signal(Cue.Heard, 5f)), .5f, () =>
        {
            foreach (var mouse in new[] { rat, mate })
            {
                var at = mouse.CharacterController.bounds.center;
                NativeHud.Echo(new Cast { Kind = EffectKind.Echo, Actor = mouse.NetworkObjectId, Start = ServerNow + 3, X = at.x, Y = at.y, Z = at.z });
            }
            NativeHud.Echo(new Cast { Kind = EffectKind.Echo, Actor = 9999, Start = ServerNow + 3, X = HudSpot.x - 8, Y = .1f, Z = HudSpot.z - 5 });
        });
        // 一群鼠同时被听见，旁边还有一次真警报。
        yield return HudShot("chef-crowd", ChefFrame(ChefStyle.Listen, Signal(Cue.Heard, 5f)), .5f, () =>
        {
            var spots = new[] { (0f, 0f), (-1.6f, 1.2f), (1.3f, 2.1f), (-2.8f, 3.5f), (.4f, 4.4f), (2.6f, 4.9f), (-9f, -4f), (8f, -5f) };
            for (int i = 0; i < spots.Length; i++)
                NativeHud.Echo(new Cast
                {
                    Kind = EffectKind.Echo,
                    Actor = 9000 + (ulong)i,
                    Start = ServerNow + 3,
                    X = HudSpot.x + spots[i].Item1,
                    Y = .1f,
                    Z = HudSpot.z + 3 + spots[i].Item2
                });
            // 同一只鼠再被听见，只挪动原来那个。
            NativeHud.Echo(new Cast { Kind = EffectKind.Echo, Actor = 9000, Start = ServerNow + 3, X = HudSpot.x + .5f, Y = .1f, Z = HudSpot.z + 3.4f });
            screen.ShowAlertMessage(HudSpot + forward * 5.5f + Vector3.right * 1.9f + Vector3.up * .9f, "ratlab-gallery");
            NativeHud.Source(screen.AlertMessageParent.GetComponentsInChildren<AlertMessageElement>().Last(pin => pin.Id == "ratlab-gallery"), "trap.source");
        });
        Room.Trace($"HUD crowd marks={screen.AlertMessageElements.Count(pin => pin.Id?.StartsWith("ratlab-echo-900", StringComparison.Ordinal) == true)}");
        screen.ClearMessages();
        yield return HudShot("chef-echo-miss", ChefFrame(ChefStyle.Listen, Signal(Cue.Miss, 1f, (ref Frame f) => (f.Wait, f.Cooldown) = (30, 60))), .4f);
        yield return HudShot("chef-hunt-mark", ChefFrame(ChefStyle.Hunter, (ref Frame f) => (f.HuntUntil, f.HuntTier, f.BoostUntil) = (chase, 1, chase)), .5f, () =>
        {
            var at = rat.CharacterController.bounds.center;
            NativeHud.HuntMarker(new Cast { Kind = EffectKind.Echo, Actor = rat.NetworkObjectId, Start = ServerNow + 3, X = at.x, Y = at.y, Z = at.z });
        });
        yield return HudShot("chef-move-cage", ChefFrame(ChefStyle.Listen, (ref Frame f) => f.MoveWait = 0));
        yield return HudShot("chef-no-grab", ChefFrame(ChefStyle.Listen, (ref Frame f) => f.GripLock = 2.6f));
        yield return HudShot("chef-immune", ChefFrame(ChefStyle.Listen, (ref Frame f) => f.EscapeLock = 8));
        yield return HudShot("chef-cage-moved", ChefFrame(ChefStyle.Scarecrow, (ref Frame f) => f.MoveWait = 55), .7f, () => NativeHud.CageMoved(2));
        yield return HudShot("chef-cage-moved-behind", ChefFrame(ChefStyle.Scarecrow, (ref Frame f) => f.MoveWait = 55), .7f, () => NativeHud.CageMoved(5));
        screen.ClearMessages();
        foreach (var source in new[] { "trap.source", "poison.source", null })
        {
            yield return HudShot("chef-alert-" + (source ?? "kitchen").Split('.')[0], ChefFrame(ChefStyle.Listen), .6f, () =>
            {
                screen.ShowAlertMessage(HudSpot + forward * 4 + Vector3.right * .3f, "ratlab-gallery");
                if (source != null)
                    NativeHud.Source(screen.AlertMessageParent.GetChild(screen.AlertMessageParent.childCount - 1).GetComponent<AlertMessageElement>(), source);
            });
            screen.ClearMessages();
            yield return null;
        }
        // 准星正对着那个地方时，字要让开。
        yield return HudShot("chef-aimed-trap", ChefFrame(ChefStyle.Listen), .6f, () =>
        {
            var cam = GameCamera.instance.Cam.transform;
            screen.ShowAlertMessage(cam.position + cam.forward * 4 + Vector3.down * .02f, "ratlab-gallery");
            NativeHud.Source(screen.AlertMessageParent.GetChild(screen.AlertMessageParent.childCount - 1).GetComponent<AlertMessageElement>(), "trap.source");
        });
        screen.ClearMessages();
        yield return HudShot("chef-sentry-alert", ChefFrame(ChefStyle.Scarecrow), .6f, () => NativeHud.Sentry(HudSpot + forward * 4 + Vector3.right * .3f));
        screen.ClearMessages();
        yield return HudShot("chef-exile-fail", ChefFrame(ChefStyle.Exile, (ref Frame f) => (f.Wait, f.Cooldown) = (23, 60)), .6f, () =>
            NativeHud.ExileReturned(new Cast { Kind = EffectKind.ExileFailed, Actor = chef.NetworkObjectId, Start = ServerNow, X = HudSpot.x, Y = .1f, Z = HudSpot.z + 4 }));
        screen.ClearMessages();
        ulong recruited = Plugin.Seat(rat) + 1;
        yield return HudShot("chef-mole-down", ChefFrame(ChefStyle.Shepherd, Signal(Cue.MoleDown, 4f, (ref Frame f) => f.MoleOwnerPlusOne = recruited)), .4f);
        // 批处理没有键盘，三选一要有当前设备才显示。
        if (UnityEngine.InputSystem.Keyboard.current == null)
            UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        var offer = ChefOffer.Draw(ChefStyle.Hunter, 6, count => 0);
        Room.Trace($"HUD offer={offer.Count} keyboard={UnityEngine.InputSystem.Keyboard.current != null} pad={InputController.instance.CurrentSchemeIsController}");
        yield return HudShot("chef-choice", ChefFrame(ChefStyle.Hunter), .6f,
            after: () => ChefChoiceHud.Draw(screen, offer, 7));
        Frame intro = default;
        yield return HudShot("chef-intro", ChefFrame(ChefStyle.Hunter, (ref Frame f) => intro = f), .6f, after: () => RoleIntro.Show(screen, intro));
        RoleIntro.Hide();

        yield return Watch(rat, HudSpot, HudSpot + forward * 2.5f + Vector3.up * .3f);
        // 决斗和跳绳只画上方的条，不进场地。
        foreach (var phase in new[] { DuelPhase.Active, DuelPhase.Lost })
        {
            StagedHud.Duel = Challenge(chef, rat, phase == DuelPhase.Active ? 8 : 1.4) with { Phase = phase };
            yield return HudShot("rat-duel-" + phase.ToString().ToLowerInvariant(), RatFrame(Job.None), .4f);
        }
        StagedHud.Duel = default;
        var rope = AccessTools.Property(typeof(ExileCourse), nameof(ExileCourse.Rope));
        rope.SetValue(null, new RopeRound(1, gap: true));
        // 进场那条消息和跳绳条同时在，看两处会不会挤到一起。
        yield return HudShot("rat-rope", RatFrame(Job.None), .4f,
            () => NativeHud.Notify(Exiler.Text.Format("exile.entered", Words.StyleName(ChefStyle.Exile)), 3f), ExileHud.Draw);
        screen.ClearMessages();
        rope.SetValue(null, null);
        ExileHud.Clear();
        yield return HudShot("rat-intro", RatFrame(Job.Shaman, (ref Frame f) => intro = f), .6f, after: () => RoleIntro.Show(screen, intro));
        RoleIntro.Hide();
        Exercises.ToCage();
        yield return HudShot("rat-caged", RatFrame(Job.Shaman, (ref Frame f) => f.CageMultiplier = 4), .8f);
        yield return HudShot("rat-many", RatFrame(Job.Puppeteer, Signal(Cue.Detected, 4f, (ref Frame f) =>
            (f.HuntUntil, f.HuntTier, f.CageMultiplier, f.BoostUntil) = (ServerNow + 12, 3, 4, ServerNow + 1.8))), .5f,
            () => NativeHud.Say(NativeHud.Text["listen.quiet"], 2f));
        Room.Select(Course.Sprint);
    }
}
