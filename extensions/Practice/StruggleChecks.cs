using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static readonly Color SkillReady = new Color32(129, 232, 148, 255);
    private static readonly Color SkillRunning = new Color32(255, 201, 72, 255);
    private static readonly Color SkillBlocked = new Color32(165, 170, 177, 255);

    // 读主技能条的实物。进度为零时玩家看到的是底带，不能只核对填充色。
    private static Rect CheckSkillMeter(string phase, Color expected)
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill/Ability");
        var fill = root ? root.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
        var paper = root ? root.Find("Paper")?.GetComponent<Image>() : null;
        var icon = root ? root.Find("Role")?.GetComponent<RawImage>() : null;
        Check($"{phase} has the expected skill colors and a visible role icon",
            fill && fill.isActiveAndEnabled && fill.color == expected &&
            paper && paper.isActiveAndEnabled && paper.color == Color.Lerp(expected, Color.white, .42f) &&
            icon && icon.isActiveAndEnabled && icon.texture && !icon.raycastTarget &&
            icon.uvRect.width is > 0 and < 1 && icon.uvRect.height is > 0 and < 1);
        return icon ? icon.uvRect : default;
    }

    private static void StartStruggle(Job job)
    {
        Room.Select(Course.Struggle);
        if (Exercises.StruggleJob != job)
            Exercises.StruggleG();
    }

    private static IEnumerator PressPullKey()
    {
        // 让原版 RatController.Update 读取一帧本人嘲讽键，包含抱持时的真实输入条件。
        try
        {
            DrillInput.PressTaunt = true;
            yield return null;
        }
        finally
        {
            DrillInput.PressTaunt = false;
        }
    }

    // 每次按键走原版 RPC。最后一次按下后立即返回，供调用方核对挣脱冷却的起点。
    private static IEnumerator PressForEscape(RatController rat)
    {
        int required = Fighter.EscapePresses;
        for (int count = Jobs.State(rat).Struggle; count < required; count++)
        {
            if (count != 0)
                yield return Delay(.13f);
            if (!rat.IsHeldByChef || Jobs.State(rat).Struggle != count)
            {
                Check($"fighter keeps the same grip until press {count + 1}", false);
                yield break;
            }
            rat.TauntServerRpc();
        }
    }

    private static void CheckPullHud(RatController rat, int press, bool escape)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var row = screen.InteractElements.Find(e => e && e.Enable && e.isActiveAndEnabled &&
            e.ControlName?.ToLowerInvariant() == "taunt");
        var meter = screen.transform.Find("RatLab Skill/Ability");
        var time = meter ? meter.Find("Time")?.GetComponent<TextMeshProUGUI>() : null;
        var reserve = meter ? meter.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
        var state = Jobs.State(rat);
        var copy = NativeHud.Text;
        int total = escape ? Fighter.EscapePresses : 2;
        int left = total - press;
        string progress = left == 0 ? copy["action.struggle"] :
            left == 1 ? copy[escape ? "escape.last" : "struggle.last"] :
            copy.Format(escape ? "escape.more" : "struggle.more", left);
        var center = screen.StatusBarText;
        Room.Trace($"Struggle press={press} job={state.Job} count={state.Struggle} key={row?.ControlText.text} " +
            $"action={row?.InteractText.text} bar={screen.StatusBar.fillAmount:F3} center={center?.text} " +
            $"label={time?.text} wait={state.Wait:F3} immunity={state.EscapeLock:F3}");
        Check($"struggle press {press} shows the original taunt binding", row && row.InteractText.text == copy["action.struggle"] &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(row.ControlName));
        Check($"center bar shows {press}/{total} and the remaining presses", !rat.GetCurrentInteractable() &&
            screen.StatusBar.isActiveAndEnabled && screen.StatusBar.transform.parent.localScale.x > .95f &&
            Mathf.Abs(screen.StatusBar.fillAmount - press / (float)total) < .001f && center && center.isActiveAndEnabled &&
            !center.isTextTruncated && center.text == progress);
        var hint = screen.transform.Find("RatLab Skill/Hint")?.GetComponent<TextMeshProUGUI>();
        Check("the center instruction is not repeated in the corner", !hint || !hint.isActiveAndEnabled ||
            string.IsNullOrEmpty(hint.text));
        if (state.Job == Job.Fighter && state.Wait == 0 && state.EscapeLock == 0)
            Check("the skill meter does not duplicate the center progress", time && time.isActiveAndEnabled &&
                time.text == copy["blocked.held"] && reserve && reserve.isActiveAndEnabled && reserve.fillAmount == 0);
        else if (state.Job == Job.Fighter)
        {
            string key = state.Wait > 0 ? "meter.cooldown" : "meter.immunity";
            int seconds = Mathf.CeilToInt(state.Wait > 0 ? state.Wait : state.EscapeLock);
            // 本帧或上一帧的文字可能分属相邻两秒。
            Check($"the skill meter retains {key} during a short pull", time && time.isActiveAndEnabled &&
                seconds > 0 && (time.text == copy.Format(key, seconds) || time.text == copy.Format(key, seconds + 1)));
        }
        else
            Check("an ordinary passenger has no skill meter", !time || !time.isActiveAndEnabled);
    }

    // 原版 Update 在未交互时先缩小救援条。等本帧练习的 LateUpdate 画完再量，避免抓到两次绘制之间的状态。
    private static IEnumerator CheckPullPair(RatController rat, bool fighter)
    {
        var probe = new GameObject("Practice struggle HUD").AddComponent<MirrorPoseProbe>();
        try
        {
            yield return new WaitForFixedUpdate();
            CheckPullHud(rat, 0, fighter);
            for (int press = 1; press <= 2; press++)
            {
                DrillInput.PressTaunt = true;
                yield return null;
                DrillInput.PressTaunt = false;
                int index = press;
                bool sampled = false;
                probe.Sample = () =>
                {
                    sampled = true;
                    var state = Jobs.State(rat);
                    Check($"struggle {state.Job} press {index} counts once and leaves the grip intact",
                        rat.IsControlled && rat.IsHeldByChef && Exercises.Chef.HeldRat == rat &&
                        state.Struggle == (fighter ? index : index % 2) && state.Wait == 0);
                    CheckPullHud(rat, index, fighter);
                    if (fighter)
                        Snapshot(index == 1 ? "struggle-first" : "struggle-second");
                    else if (index == 2)
                    {
                        // 同一服务器时刻提交下一组，第二键须被拒绝，保留已攒的半组。
                        Check("a throttled second press cannot spend the next half-pull", Jobs.Use(rat) &&
                            Jobs.State(rat).Struggle == 1 && !Jobs.Use(rat) && Jobs.State(rat).Struggle == 1);
                    }
                };
                yield return null;
                Check($"struggle press {press} reached the rendered HUD", sampled);
            }
        }
        finally
        {
            DrillInput.PressTaunt = false;
            probe.Sample = null;
            Object.Destroy(probe.gameObject);
        }
    }

    // 用真实房规开一局。短冷却会先于厨师免疫结束，便于独立核对两种提示。
    private static IEnumerator CheckEscapeImmunityHud(RatController rat)
    {
        var role = RoleRuntime.Of(Job.Fighter);
        var numbers = role.Numbers.ToList();
        var presses = role.Settings[numbers.IndexOf(Fighter.Escape)];
        var cooldown = role.Settings[numbers.IndexOf(Fighter.CooldownNumber)];
        var config = role.Plugin.Config;
        var saved = (Presses: presses.Value, Cooldown: cooldown.Value, config.SaveOnConfigSet);
        int required = Fighter.Escape.Initial - Fighter.Escape.Step;
        try
        {
            config.SaveOnConfigSet = false;
            presses.Value = required;
            cooldown.Value = Fighter.CooldownNumber.Min;
            Room.Select(Course.Struggle);
        }
        finally
        {
            presses.Value = saved.Presses;
            cooldown.Value = saved.Cooldown;
            config.SaveOnConfigSet = saved.SaveOnConfigSet;
        }

        yield return Delay(.65f);
        Check("the fighter uses the host's locked escape count and cooldown",
            Fighter.EscapePresses == required && Fighter.CooldownSeconds == Fighter.CooldownNumber.Min);
        var sample = new WaitForFixedUpdate();
        for (int i = 0; i < required; i++)
        {
            yield return sample;
            Check($"the same grip has {i} accepted presses", rat.IsHeldByChef && Jobs.State(rat).Struggle == i);
            CheckPullHud(rat, i, true);
            yield return PressPullKey();
            yield return Delay(.13f);
        }
        Check("the configured final press releases the fighter", !rat.IsHeldByChef && !Exercises.Chef.HeldRat &&
            Jobs.State(Exercises.Chef).EscapeLock > 0);
        yield return Delay(Fighter.CooldownSeconds);
        Exercises.StruggleY();
        yield return Delay(.4f);
        yield return sample;
        Check("only chef immunity prevents the next escape", rat.IsHeldByChef &&
            Jobs.State(rat) is { Wait: 0, EscapeLock: > 0, Struggle: 0 });
        CheckSkillMeter("Fighter held while the chef is immune", SkillBlocked);
        CheckPullHud(rat, 0, false);
        yield return PressPullKey();
        yield return sample;
        CheckPullHud(rat, 1, false);
        // 免疫到期前按下的第一键仍只算拉扯。下一组才重新显示完整的挣脱目标。
        yield return Delay(Jobs.State(rat).EscapeLock + .35f);
        yield return sample;
        Check("the first ordinary press survives the end of immunity",
            Jobs.State(rat) is { EscapeLock: 0, Wait: 0, Struggle: 1 } && LocalView.OrdinaryHalf);
        CheckPullHud(rat, 1, false);
        yield return PressPullKey();
        yield return Delay(.25f);
        yield return sample;
        Check("the next pair starts a fresh escape count", Jobs.State(rat).Struggle == 0 && !LocalView.OrdinaryHalf);
        CheckPullHud(rat, 0, true);
    }

    private static IEnumerator CheckStruggle()
    {
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var move = DrillInput.Move;
        int swap = Exercises.SwapScene;
        bool Held() => rat.IsControlled && !chef.IsControlled && rat.IsHeldByChef && chef.HeldRat == rat;
        try
        {
            DrillInput.Move = Vector2.zero;
            StartStruggle(Job.Fighter);
            yield return Delay(.65f);
            Check("O begins as a held fighter with an available escape", Held() && Fighter.EscapePresses >= 2 &&
                Jobs.State(rat) is { Job: Job.Fighter, Struggle: 0, Wait: 0 } && Room.ShowSkills);
            CheckSkillMeter("Fighter ready to escape", SkillReady);
            if (Fighter.EscapePresses > 2)
            {
                yield return CheckPullPair(rat, true);
                yield return Delay(.35f);
                yield return new WaitForFixedUpdate();
                Check("a finished pair stays on the fighter's long bar", Jobs.State(rat).Struggle == 2);
                CheckPullHud(rat, 2, true);
            }
            yield return PressForEscape(rat);
            var escaped = Jobs.State(rat);
            double now = rat.NetworkManager.ServerTime.Time;
            double escapeReady = Jobs.EscapeReadyAt(Plugin.Seat(rat));
            Check("the final valid press escapes and protects against regrab without spending the burst",
                !rat.IsHeldByChef && !chef.HeldRat && escaped.Struggle == 0 && escaped.Cooldown == 45 &&
                escaped.Wait == 0 && escaped.BoostUntil == 0 && System.Math.Abs(escapeReady - now - 45) < .08 &&
                Capture.BlockSecondsLeft(chef.OwnerClientId) > 0 && Jobs.State(chef).EscapeLock > 9);
            Exercises.StruggleY();
            Check("Y respects the immediate regrab protection", !chef.HeldRat && !rat.IsHeldByChef);
            yield return Delay(Balance.GrabLockSeconds + .2f);
            CheckSkillMeter("Fighter burst ready after escape", SkillReady);
            Exercises.StruggleY();
            yield return Delay(.25f);
            CheckSkillMeter("Fighter held again on cooldown", SkillBlocked);
            yield return new WaitForFixedUpdate();
            CheckPullHud(rat, 0, false);
            yield return PressPullKey();
            Check("cooling fighter still gets the first half-pull", Held() && Jobs.State(rat).Struggle == 1);
            yield return new WaitForFixedUpdate();
            CheckPullHud(rat, 1, false);
            yield return PressPullKey();
            Check("cooling fighter pulls without banking escape progress", Held() && Jobs.State(rat).Struggle == 0 &&
                System.Math.Abs(Jobs.State(rat).Wait + rat.NetworkManager.ServerTime.Time - escapeReady) < .1);

            Exercises.StruggleY();
            yield return Delay(.2f);
            double burstAt = rat.NetworkManager.ServerTime.Time;
            RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
            var burst = Jobs.State(rat);
            Check("a manual burst starts its own cooldown and leaves the escape deadline intact",
                !rat.IsHeldByChef && !chef.HeldRat && burst.Wait is > 44.8f and <= 45 &&
                System.Math.Abs(burst.BoostUntil - burstAt - 4) < .08 && Jobs.EscapeReadyAt(Plugin.Seat(rat)) == escapeReady);
            yield return Delay(.2f);
            CheckSkillMeter("Fighter burst active while escape cools down", SkillRunning);

            Exercises.StruggleG();
            yield return Delay(.6f);
            Check("G starts an ordinary mouse in a fresh grip", Held() &&
                Jobs.State(rat) is { Job: Job.None, Struggle: 0, Wait: 0 });
            yield return CheckPullPair(rat, false);
            yield return Delay(.3f);
            for (int press = 4; press <= 11; press++)
            {
                rat.TauntServerRpc();
                Check($"ordinary press {press} cannot escape", Held() && Jobs.State(rat).Struggle == press % 2 &&
                    Jobs.State(rat).BoostUntil == 0 && Jobs.State(rat).Wait == 0);
                yield return Delay(.13f);
            }
            Exercises.StruggleY();
            Exercises.StruggleY();
            Check("dropping and regrabbing clears the unfinished pair", Held() && Jobs.State(rat).Struggle == 0);
            Room.Select(Course.Struggle);
            Check("R retains the ordinary mouse and clears progress", Held() &&
                Jobs.State(rat) is { Job: Job.None, Struggle: 0 });
            Exercises.StruggleG();
            Check("G returns to fighter with fresh controls", Held() && Jobs.State(rat) is { Job: Job.Fighter, Wait: 0 });

            yield return CheckEscapeImmunityHud(rat);
            Exercises.SwapScene = 2;
            Room.Select(Course.Swap);
            yield return Delay(.6f);
            yield return new WaitForFixedUpdate();
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            Check("a usable swap keeps its own action and no struggle bar", string.IsNullOrEmpty(screen.StatusBarText.text) &&
                screen.StatusBar.transform.parent.localScale.x < .05f && screen.InteractElements.Exists(row =>
                    row && row.Enable && row.isActiveAndEnabled && row.ControlName?.ToLowerInvariant() == "taunt" &&
                    row.InteractText.text == Magician.Text["magician.action"]));
            bool ready = Held();
            yield return PressPullKey();
            yield return Delay(.3f);
            Check("a held magician's ready skill takes priority over tugging", ready && !rat.IsHeldByChef &&
                chef.HeldRat && chef.HeldRat != rat && rat.IsInCage() &&
                Jobs.State(rat) is { Job: Job.Magician, Wait: > 0, Struggle: 0 });
        }
        finally
        {
            Exercises.SwapScene = swap;
            DrillInput.Move = move;
            DrillInput.PressTaunt = false;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator CheckPull()
    {
        StartStruggle(Job.Fighter);
        var mouse = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var body = chef.CharacterController.transform;
        yield return Delay(.6f);
        Check("O puts the original live mouse in the chef's hands", chef.HeldRat == mouse &&
            mouse.IsHeldByChef && mouse.CanControlCharacter());
        var start = body.position;
        var right = body.right;
        float heading = body.eulerAngles.y;
        float pitch = chef.CameraPositionTransform.localEulerAngles.x;
        float maxTurn = 0, maxStep = 0, peak = 0;
        float lastHeading = heading;
        var last = body.position;
        yield return PressPullKey();
        yield return Delay(.25f);
        Check("one F stores half of a tug without changing the chef's position or heading",
            Jobs.State(mouse).Struggle == 1 && LayoutDrills.Flat(body.position - start).magnitude < .02f &&
            Mathf.Abs(Mathf.DeltaAngle(heading, body.eulerAngles.y)) < .05f);
        yield return PressPullKey();
        Check("the second F completes one pair", Jobs.State(mouse) is { Struggle: 2, Wait: 0 });
        float until = Time.fixedTime + .75f;
        var step = new WaitForFixedUpdate();
        while (Time.fixedTime < until)
        {
            yield return step;
            float yaw = body.eulerAngles.y;
            maxTurn = Mathf.Max(maxTurn, Mathf.Abs(Mathf.DeltaAngle(lastHeading, yaw)));
            peak = Mathf.Max(peak, Mathf.Abs(Mathf.DeltaAngle(heading, yaw)));
            maxStep = Mathf.Max(maxStep, LayoutDrills.Flat(body.position - last).magnitude);
            last = body.position;
            lastHeading = yaw;
        }
        float travel = Vector3.Dot(body.position - start, right);
        float turn = Mathf.DeltaAngle(heading, body.eulerAngles.y);
        Room.Trace($"Tug side={travel:F4} maxStep={maxStep:F4} yaw={turn:F3} peak={peak:F3} maxTurn={maxTurn:F3}");
        Check("one pair pulls smoothly toward the turn and leaves ten degrees for the chef to correct",
            Mathf.Abs(travel) is > .34f and < .42f && travel * turn > 0 &&
            maxStep < 3f * Time.fixedDeltaTime + .002f && maxTurn < 78f * Time.fixedDeltaTime + .05f &&
            Mathf.Abs(turn) is > 9f and < 11f && peak - Mathf.Abs(turn) < .1f &&
            Mathf.Abs(Mathf.DeltaAngle(pitch, chef.CameraPositionTransform.localEulerAngles.x)) < .05f &&
            mouse.IsHeldByChef && chef.HeldRat == mouse);
        float second = body.eulerAngles.y;
        yield return PressPullKey();
        yield return PressPullKey();
        for (int i = 0; i < Mathf.RoundToInt(.1f / Time.fixedDeltaTime); i++)
            yield return step;
        float released = body.eulerAngles.y;
        float partial = Mathf.Abs(Mathf.DeltaAngle(second, released));
        Exercises.StruggleY();
        var drop = body.position;
        yield return Delay(.65f);
        float drift = Mathf.Abs(Mathf.DeltaAngle(released, body.eulerAngles.y));
        Room.Trace($"Tug interrupted={partial:F3} driftAfterDrop={drift:F3}");
        Check("a mid-pull drop stops force immediately and keeps the angle already reached",
            partial is > 2f and < 9f && !chef.HeldRat && !mouse.IsHeldByChef &&
            LayoutDrills.Flat(body.position - drop).magnitude < .02f && drift < .05f &&
            Jobs.State(mouse).Struggle == 0);
        Room.StartHunters(ChefStyle.Scarecrow);
        yield return Delay(.4f);
        Room.Assist(Key.Y);
        yield return Delay(Mathf.Min(.2f, (float)Sentry.Seconds * .4f));
        Check("Y starts the rat-side sentry preview with the real warning", mouse.IsControlled && !chef.IsControlled &&
            Jobs.State(mouse).Cue == Cue.Watched && SentryFeedback(GameCanvas.instance.GetScreen<GameScreen>()) ==
            NativeHud.Text["sentry.chasing"]);
        Snapshot("warden-demo");
        // 追逐中立刻折返。等它先抓住鼠再折返会自动接手，由 CheckSentryReturn 验证。
        var robot = FieldEffects.ChefDouble;
        Room.Assist(Key.Y);
        Check("Y returns to the original Warden for a recall before the catch", chef.IsControlled && !mouse.IsControlled &&
            robot && FieldEffects.ChefDouble == robot && !Sentry.Holding && Jobs.State(mouse).Cue == Cue.Watched &&
            Room.TryChefSkill() && Recall.Pending(chef.NetworkObjectId));
        yield return Delay(Recall.Windup + .2f);
        Check("recall does not queue a grab or impose an extra lock", !robot && !Sentry.Holding &&
            !chef.HeldRat && !mouse.IsHeldByChef && Jobs.State(chef).GripLock == 0);
    }
}
