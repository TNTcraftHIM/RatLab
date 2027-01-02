using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static bool TestingHunger { get; private set; }

    private static IEnumerator CheckHunters()
    {
        // 整套检查里，披物课刚移除了临时键鼠。新键盘能读到 E，原版动作表却可能仍未配对。
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        var previous = Session.Style;
        DrillInput.Move = Vector2.zero;
        try
        {
            if (keyboard != null || mouse != null)
            {
                input.SchemeOverride = ControlScheme.KeyboardMouse;
                actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                actions.Enable();
            }
            Room.StartHunters(ChefStyle.Listen);
            foreach (var next in new[] { ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd,
                ChefStyle.Hunter, ChefStyle.Gambler, ChefStyle.Listen })
            {
                Room.StartHunters(TrainingRules.NextStyle(Session.Style));
                yield return Delay(.4f);
                var chef = Exercises.Chef;
                Check($"chef lesson V reaches {next}", Room.Current == Course.Listening && Session.Style == next &&
                    Room.SeparateSeats == (next is ChefStyle.Scarecrow or ChefStyle.Shepherd or ChefStyle.Hunter or ChefStyle.Gambler) &&
                    chef.IsControlled && Jobs.State(chef).Style == next && (next == ChefStyle.Shepherd
                        ? chef.HeldRat == Exercises.Mice[0] : !chef.IsHoldingItem));
            }
            yield return CheckShepherd();
        }
        finally
        {
            foreach (var action in disabled)
                action.Disable();
            actions.devices = devices;
            input.SchemeOverride = scheme;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            DrillInput.Move = null;
            DrillInput.PressUse = false;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = DrillInput.PressTaunt = false;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.4f);
        Check("leaving shepherd practice clears identity and restores control", !Shepherd.Recruited && !Exercises.Chef.IsHoldingItem &&
            Exercises.Mice[0].IsControlled && Exercises.Mice.All(r => !r.IsPoisoned && !r.IsStunnedOrDead() &&
                Jobs.State(r).MoleOwnerPlusOne == 0) && GameManager.instance.InTestModeVar.Value);
    }

    private static bool HunterShift() => Room.TryChefSkill();

    private static bool HunterLabel(string text)
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        return root && root.GetComponentsInChildren<TextMeshProUGUI>().Any(label => label.isActiveAndEnabled && label.text == text);
    }

    private static bool CalloutLabel(string text)
    {
        var callout = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Skill feedback");
        return callout && callout.gameObject.activeInHierarchy &&
            callout.GetComponentsInChildren<TextMeshProUGUI>().Any(label => label.isActiveAndEnabled && label.text == text);
    }

    private static bool ShepherdPrompt() => HunterLabel(NativeHud.StyleName(ChefStyle.Shepherd)) &&
        CalloutLabel(NativeHud.Text.Format("shepherd.callout-ready", PracticeHud.SprintKey)) &&
        HubLabel("Goal") == PracticeHud.Copy.Prompt("mole.jump", PracticeHud.SprintKey) &&
        HubLabel("Action") == PracticeHud.Copy["mole.chef"];

    // 读原版活鼠眼睛的实际材质，不拿技能状态或标记是否还在代替。
    private static Material EyeMaterial(RatController rat) =>
        rat.RatAnimation.EyeTransform.GetComponent<SkinnedMeshRenderer>().sharedMaterial;

    private static bool OnlyMoleRed(RatController mole)
    {
        var red = Exercises.Chef.Visuals.GetComponentInChildren<ChefEyeUpdater>(true).RobotEyeChasing;
        return red && Exercises.Mice.All(rat => (EyeMaterial(rat) == red) == (rat == mole));
    }

    private static IEnumerator CheckEyesAfterJump(RatController mole, Material original, double until)
    {
        yield return null;
        var red = Exercises.Chef.Visuals.GetComponentInChildren<ChefEyeUpdater>(true).RobotEyeChasing;
        bool stayedRed = mole.NetworkManager.ServerTime.Time < until;
        while (mole.NetworkManager.ServerTime.Time < until)
        {
            stayedRed &= EyeMaterial(mole) == red;
            yield return null;
        }
        Check("landing early keeps the reporting mole's red eyes until the original deadline", stayedRed);
        // MoleEyes.Tick 在 LateUpdate 恢复，越过截止时刻后还要等这一帧画完。
        yield return null;
        Check("the original eye material returns at the report deadline", EyeMaterial(mole) == original);
    }

    private static IEnumerator ReleaseRecruit(RatController rat, bool preview = false)
    {
        var chef = Exercises.Chef;
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        bool Held() => chef.IsControlled && !rat.IsControlled && chef.HeldRat == rat && rat.IsHeldByChef &&
            rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef && Shepherd.Recruit == rat &&
            Exercises.Mole != rat && Jobs.State(rat).Job == Job.Mole;
        Check("Shift changes the passenger's role and keeps the chef in control of both native grip references", Held());
        if (!Held())
            yield break;
        Room.HunterG();
        float limit = Time.unscaledTime + 1.5f;
        while (Held() && !grip.CanBeInteractedBy(chef) && Time.unscaledTime < limit)
            yield return null;
        Check("G cannot take over the passenger before the native release becomes available", Held() && grip.CanBeInteractedBy(chef));
        if (!Held() || !grip.CanBeInteractedBy(chef))
            yield break;
        if (preview)
            Snapshot("shepherd-recruited-held");
        var use = InputController.instance.PlayerInput.actions["Interact_Use"];
        bool pressed = false;
        void Used(InputAction.CallbackContext action) => pressed |= action.control == Keyboard.current.eKey;
        use.performed += Used;
        try
        { yield return HubKey(Key.E); }
        finally { use.performed -= Used; }
        bool released = !chef.HeldRat && !rat.IsHeldByChef && !rat.IsInCage() && !chef.IsControlled &&
            rat.IsControlled && Exercises.Mole == rat && Shepherd.Recruit == rat &&
            GameManager.instance.GetControlledPlayerController() == rat;
        Room.Trace($"Shepherd E use={pressed} chefHeld={chef.HeldRat == rat} ratHeld={rat.IsHeldByChef} " +
            $"chefControl={chef.IsControlled} ratControl={rat.IsControlled} released={released}");
        Check("one E releases the same mole and hands over control only after both grip references clear", pressed && released);
    }

    private static IEnumerator CheckShepherd()
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var chef = Exercises.Chef;
        var mice = Exercises.Mice;
        var mole = mice[0];
        Room.StartHunters(ChefStyle.Shepherd);
        yield return Delay(.65f);
        Check("shepherd begins with a live passenger", chef.IsControlled && chef.HeldRat == mole &&
            !Shepherd.Recruited && HunterLabel("牧羊人") && HunterLabel(ShepherdRole.Text["shepherd.recruit"]));
        var shepherdIcon = CheckSkillMeter("Shepherd ready to recruit", SkillReady);
        mole.StunClientRpc(1f);
        Check("stunned passenger is not recruited", !HunterShift() && !Room.TryChefSkill() &&
            !Shepherd.Recruited && chef.HeldRat == mole);
        mole.ReviveClientRpc();
        foreach (var other in mice.Skip(1))
            other.StunClientRpc(1f);
        Check("last eligible mouse cannot be recruited", !Room.TryChefSkill() && chef.HeldRat == mole &&
            !Shepherd.Recruited && Jobs.State(chef).Wait == 0);

        Room.StartHunters(ChefStyle.Shepherd);
        yield return Delay(.75f);
        ulong owner = Plugin.Seat(mole);
        int CaughtScore()
        {
            int count = 0;
            for (int i = 0; i < game.ScoreDatas.Count; i++)
                if (game.ScoreDatas[i].IsChefData)
                    count += game.ScoreDatas[i].GetValue(ScoreDataField_Chef.RatsCaught);
            return count;
        }
        int caught = CaughtScore();
        mole.HungerAmountVar.Value = .98f;
        bool recruited = HunterShift();
        Check("Shift recruits without dropping, feeding or cage points", recruited &&
            chef.HeldRat == mole && mole.IsHeldByChef && !mole.IsInCage() && CaughtScore() == caught &&
            mole.HungerAmountVar.Value == .98f && Shepherd.IsMole(owner));
        if (!recruited)
            yield break;
        yield return Delay(.2f);
        CheckSkillMeter("Shepherd holding the new Mole", SkillBlocked);
        Check("the held mole cannot report and a repeated Shift leaves the grip untouched",
            !HunterShift() && !Room.TryChefSkill() && !Shepherd.CanJump(chef) && Jobs.State(mole).Wait == 0 &&
            !Shepherd.Report(mole, new MoleView { Actor = mole.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
        yield return ReleaseRecruit(mole, preview: true);
        if (_failed != 0)
            yield break;
        yield return Delay(.75f);
        var state = Jobs.State(mole);
        Check("only the former passenger gets the mole role and personal report clock", mole == Exercises.Mole &&
            game.GetControlledPlayerController() == mole && mole.CanControlCharacter() && !chef.IsControlled &&
            state.Job == Job.Mole && state.Actor == mole.NetworkObjectId && state.MoleOwnerPlusOne == owner + 1 &&
            state.Wait == 0 && state.Cooldown == ShepherdRole.ReportSeconds && state.Cooldown == 45 &&
            Jobs.State(chef).MoleOwnerPlusOne == owner + 1 &&
            mice.Skip(1).All(r => Jobs.State(r).Job != Job.Mole && !Shepherd.IsMole(Plugin.Seat(r))) &&
            HunterLabel("内鬼") && !Jobs.Use(mole));
        var moleIcon = CheckSkillMeter("Mole ready to report", SkillReady);
        Check("switching from Shepherd to Mole changes the displayed icon", moleIcon != shepherdIcon);
        Check("separate practice seats still share one local network connection",
            game.NetworkManagerReal.ConnectedClientsIds.Count == 1 && Plugin.Seat(chef) != owner &&
            Round.ControlledPlayer(Plugin.Seat(chef)) == chef &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r && r.OwnerClientId == chef.OwnerClientId));
        yield return CheckMoleHunger(mole, mice[1]);
        Snapshot("shepherd-mole");
        // 首次离屏渲染可能占用很长一帧，先让原版更新服务器时钟，再发报点输入。
        yield return null;
        yield return CheckMoleReport(mole, chef, screen);
        if (chef.IsControlled)
            Room.HunterG();
        yield return CheckMoleFood();

        if (_failed != 0)
            yield break;
        // 拒绝活换时不改变持物、饱食度或报点截止时间。
        Room.HunterY();
        var carried = mole.HeldObject;
        Room.HunterG();
        yield return Delay(.25f);
        var second = mice[1];
        var grip = second.GetComponentInChildren<RatPickupInteractable>();
        double Deadline(RatController rat) => rat.NetworkManager.ServerTime.Time + Jobs.State(rat).Wait;
        double deadline = Deadline(mole);
        int round = Round.Id;
        ulong next = Plugin.Seat(second);
        Room.HunterY();
        Check("chef Y holds a second live rat without replacing the current mole", carried && carried.HeldBy == mole &&
            !Exercises.MoleDown && chef.HeldRat == second && second.IsHeldByChef && Shepherd.IsMole(owner) &&
            Jobs.State(second).Job == Job.None && !Shepherd.CanRecruit);
        Room.HunterY();
        Check("chef Y with occupied hands cannot exchange passengers", !Exercises.MoleDown &&
            chef.HeldRat == second && Shepherd.IsMole(owner) && System.Math.Abs(Deadline(mole) - deadline) < .01);
        yield return Delay(.65f);
        float hunger = mole.HungerAmountVar.Value;
        Check("a live mole blocks both the recruit prompt and Shift even with a new passenger",
            !Shepherd.CanRecruitHeld(chef) && !HunterShift() && Shepherd.Recruit == mole && Shepherd.IsMole(owner) &&
            chef.HeldRat == second && second.IsHeldByChef && Jobs.State(second).Job == Job.None &&
            mole.HeldObject == carried && carried.HeldBy == mole && mole.HungerAmountVar.Value == hunger &&
            System.Math.Abs(Deadline(mole) - deadline) < .01 &&
            HubLabel("Goal") == PracticeHud.Copy.Prompt("chef.drop", PracticeHud.UseKey));
        if (chef.HeldRat == second && grip.CanBeInteractedBy(chef))
            grip.StartInteract(chef);
        Check("chef can release the refused passenger", !chef.IsHoldingItem && !second.IsHeldByChef);
        if (chef.IsHoldingItem)
            yield break;

        carried.Drop(mole);
        yield return Delay(.25f);

        // 练习中的无人陪练走原版死亡 RPC，仍由上一个拥有者保留席位直到下一次 Shift。
        Check("the live mole has an outstanding report before death", Jobs.State(mole).Wait > 0);
        mole.KillMeServerRpc();
        yield return Delay(.35f);
        bool pending = Exercises.MoleDown && Exercises.Mole == mole && Shepherd.CanRecruit && Shepherd.IsMole(owner) &&
            !Shepherd.IsMole(next) && chef.IsControlled && !chef.IsHoldingItem &&
            mole.ControllingClientIdVar.Value == Exercises.VesselSeat && Round.ControlledPlayer(owner) == mole &&
            Jobs.State(chef).Cue == Cue.MoleDown && Jobs.State(mole) is { Job: Job.Mole, Wait: > 0 } &&
            System.Math.Abs(Deadline(mole) - deadline) < .01 &&
            HunterLabel(ShepherdRole.Text["shepherd.vacant"]) && HubLabel("Goal") == NativeHud.Text["shepherd.down"] &&
            HubLabel("Action") == PracticeHud.Copy["mole.dead"];
        Check("native death keeps the report deadline and notifies the chef without transferring the seat", pending);
        Snapshot("shepherd-death");
        if (!pending)
            yield break;
        Room.HunterY();
        yield return Delay(.3f);
        Exercises.ControlMole(true);
        bool stayed = game.GetControlledPlayerController() == chef && !mole.IsControlled;
        Room.HunterG();
        Room.HunterT();
        Check("neither direct control nor G or T follows the dead mole", stayed && chef.IsControlled &&
            game.GetControlledPlayerController() == chef && !mole.IsControlled && chef.HeldRat == second &&
            Round.Id == round && Exercises.MoleDown && HunterLabel(ShepherdRole.Text["shepherd.recruit"]));

        // Recheck eligibility at Shift time, even after Y prepared a valid passenger.
        foreach (var other in mice.Skip(2))
            other.StunClientRpc(1f);
        Check("replacement still needs another free enemy at Shift", !HunterShift() &&
            chef.HeldRat == second && Shepherd.IsMole(owner) && !Shepherd.IsMole(next) &&
            System.Math.Abs(Deadline(mole) - deadline) < .01);
        yield return Delay(1.3f);
        float nextHunger = second.HungerAmountVar.Value;
        bool fresh = HunterShift();
        Check("Shift fills the vacancy with the report still cooling down and the new mole still held",
            fresh && Shepherd.Recruit == second && Shepherd.IsMole(next) && !Shepherd.IsMole(owner) &&
            !Shepherd.CanRecruit && chef.HeldRat == second && second.IsHeldByChef && !second.IsControlled &&
            chef.IsControlled && !mole.IsControlled && second.HungerAmountVar.Value == nextHunger &&
            mole.RatStateVar.Value == RatController.RatState.Dead && Jobs.State(mole).Job == Job.None &&
            Jobs.State(second) is { Job: Job.Mole, Wait: > 0 } && Jobs.State(chef).MoleOwnerPlusOne == next + 1 &&
            Jobs.State(chef).Cue != Cue.MoleDown && Round.Id == round && CaughtScore() == caught);
        if (!fresh)
            yield break;
        yield return ReleaseRecruit(second);
        yield return Delay(1.45f);
        var inherited = Jobs.State(second);
        Room.Trace($"Mole replacement {owner}->{next} deadline={deadline:F4}->{Deadline(second):F4} wait={inherited.Wait:F3}");
        Check("the replacement inherits the report deadline and cannot immediately report", inherited.Wait > 0 &&
            inherited.Cooldown == state.Cooldown && System.Math.Abs(Deadline(second) - deadline) < .01 &&
            MoleVision.TryRead(second, out var eye) && !Shepherd.Report(second, eye) && Jobs.State(chef).Wait == 0 &&
            second.HungerAmountVar.Value == nextHunger && HunterLabel("内鬼") &&
            HubLabel("Goal") == PracticeHud.Copy["mole.cooldown"]);
        Room.HunterG();
        bool watchingChef = chef.IsControlled && !second.IsControlled;
        Room.HunterG();
        yield return Delay(.25f);
        Check("G follows only the new mole and no practice ghost steals control", watchingChef &&
            game.GetControlledPlayerController() == second && second.CanControlCharacter() && !mole.IsControlled &&
            !game.AllPlayerControllers.Any(p => p is GhostController && p.IsSpawned) &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r) && System.Math.Abs(Deadline(second) - deadline) < .01);
        second.ChangeHungerAmountServerRpc(1f);
        Check("the replacement starts this meal at full hunger", second.HungerAmountVar.Value == 1f);
        yield return CheckMoleFood();

        Room.Select(Course.Listening);
        yield return Delay(.25f);
        Check("restarting shepherd restores the original four seats and clears replacement state",
            Round.Id != round && !Exercises.Mole && !Shepherd.Recruited && Shepherd.CanRecruit &&
            chef.IsControlled && chef.HeldRat == mole && !Exercises.MoleDown && Jobs.State(chef).Cue != Cue.MoleDown &&
            Session.LastReport.Count == 0 && mice.All(r => !r.IsStunnedOrDead() && Jobs.State(r).Job == Job.None &&
                Jobs.State(r).MoleOwnerPlusOne == 0 && Round.ControlledPlayer(Plugin.Seat(r)) == r));
        Check("a fresh shepherd run starts with a ready report", HunterShift() && Shepherd.Recruit == mole &&
            Jobs.State(mole).Wait == 0);
        yield return ReleaseRecruit(mole);

        // F 的练习适配器在同帧切回厨师。复练时直接走房主判定，保留内鬼视角检查自己的回显。
        yield return Delay(.75f);
        int alerts = SignalAlerts.Count;
        bool reported = MoleVision.TryRead(mole, out var view) && Shepherd.Report(mole, view);
        yield return Delay(.25f);
        Check("the mole sees both silent marks and no chef markers",
            reported && mole.IsControlled && Session.LastReport.Count == 2 && SignalAlerts.Count == alerts &&
            HunterLabel(MoleRole.Text.Format("mole.reported", 2)) &&
            mice.Skip(1).Take(2).All(rat =>
            {
                var pin = screen.GetAlertWithId($"ratlab-mole-{rat.NetworkObjectId}");
                return SignalPin(pin) && Vector3.Distance(pin.WorldPos, rat.CharacterController.transform.position) < .05f &&
                    !screen.GetAlertWithId($"ratlab-echo-{rat.NetworkObjectId}");
            }));
        Snapshot("mole-report");
        // 内鬼端每帧给原版锚点续时，不能因此重置已经变淡的叹号。
        var molePins = mice.Skip(1).Take(2).Select(r => screen.GetAlertWithId($"ratlab-mole-{r.NetworkObjectId}")).ToArray();
        var moleAlpha = molePins.Select(MarkAlpha).ToArray();
        yield return Delay(.4f);
        CheckFadingPair("Mole", molePins, moleAlpha);
        yield return CheckMoleSelfReport(chefView: false);
        if (_failed == 0)
            yield return CheckMoleSelfReport(chefView: true);
        yield return CheckMoleRole();
        if (_failed == 0)
            yield return CheckShepherdCarry(gun: true);
        if (_failed == 0)
            yield return CheckShepherdCarry(gun: false);
    }

    // 练习按 F 会切回厨师。另跑一次同样的取景，只调用房主裁决，留在内鬼视角检查回显。
    private static IEnumerator CheckMoleSelfReport(bool chefView)
    {
        Room.StartHunters(ChefStyle.Shepherd);
        var chef = Exercises.Chef;
        var mice = Exercises.Mice;
        var mole = mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        yield return Delay(.7f);
        Check("the self-ping drill starts with a new mole", chef.HeldRat == mole && HunterShift());
        if (_failed != 0)
            yield break;
        yield return ReleaseRecruit(mole);
        if (_failed != 0)
            yield break;

        // 让两只前排陪练和内鬼交换前后排，三只自由鼠都落在镜头后面。
        var start = mole.CharacterController.transform.position;
        var front = (mice[1].CharacterController.transform.position + mice[2].CharacterController.transform.position) / 2;
        var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(front - start, Vector3.up));
        foreach (var rat in mice.Skip(1).Take(2))
            rat.TeleportTo(start + rat.CharacterController.transform.position - front, facing);
        mole.TeleportTo(front, facing);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return Delay(.45f);
        bool read = MoleVision.TryRead(mole, out var view);
        Check("no free rat is visible before the self-ping", read && MoleVision.TryCreate(mole, view, out var sight) &&
            mice.Skip(1).All(r => RatStatus.CanLocate(r) && !sight.Seen(r)));
        var point = mole.CharacterController.transform.position;
        var eyes = EyeMaterial(mole);
        int alerts = SignalAlerts.Count;
        if (chefView)
            yield return HubKey(Key.F);
        else
            Check("the host accepts the empty view", Shepherd.Report(mole, view));
        var reports = Session.LastReport;
        var state = Jobs.State(mole);
        double now = chef.NetworkManager.ServerTime.Time;
        double until = ShepherdJump.Until(chef);
        Check("empty view costs 50 points, opens the same three-second window and starts the same cooldown",
            reports.Count == 1 && reports[0].Kind == EffectKind.Echo && reports[0].Actor == mole.NetworkObjectId &&
            reports[0].Yaw == 0 && Vector3.Distance(ReportPoint(reports[0]), point) < .05f &&
            reports[0].Start == until && until > now && ShepherdJump.Seconds == 3 &&
            mole.HungerAmountVar.Value == .5f && state.Cooldown == ShepherdRole.ReportSeconds &&
            System.Math.Abs(now + state.Wait - (until - 3 + state.Cooldown)) < .01 && Jobs.State(chef).Wait == 0 &&
            !Shepherd.Report(mole, view) && mole.HungerAmountVar.Value == .5f && reports.Count == 1);
        if (_failed != 0)
            yield break;
        mole.TeleportTo(start, facing);
        yield return Delay(.25f);
        Check("a self-ping also turns only the reporting mole's eyes red",
            eyes && eyes != EyeMaterial(mole) && OnlyMoleRed(mole));
        var pin = screen.GetAlertWithId($"ratlab-{(chefView ? "echo" : "mole")}-{mole.NetworkObjectId}");
        Check("only the viewer's silent marker remains at the original self-ping after the mole moves",
            SignalPin(pin) && SignalAlerts.Count == alerts && Vector3.Distance(pin.WorldPos, point) < .05f &&
            Vector3.Distance(pin.WorldPos, mole.CharacterController.transform.position) > .4f &&
            !screen.GetAlertWithId($"ratlab-{(chefView ? "mole" : "echo")}-{mole.NetworkObjectId}"));
        string self = MoleRole.Text["mole.empty"];
        if (!chefView)
        {
            Check("the mole sees that it pinged itself", mole.IsControlled && HunterLabel(self));
            yield break;
        }
        Check("the chef gets the same teleport prompts as for visible rats", chef.IsControlled && Shepherd.CanJump(chef) &&
            ShepherdPrompt() && !HunterLabel(self) && !CalloutLabel(self));
        Check("Shift lands by the original self-ping without charging again",
            ShepherdLanding.Try(chef, point, out var landing) && HunterShift() &&
            Vector3.Distance(chef.CharacterController.transform.position, landing) < .05f &&
            mole.HungerAmountVar.Value == .5f && !Shepherd.CanJump(chef));
        yield return CheckEyesAfterJump(mole, eyes, until);
    }

    private static IEnumerator CheckMoleRole()
    {
        // 牧羊人课默认全是普通鼠。只给首位分配格斗家，先让本人实际用招再抓回，不预填冷却。
        Room.StartHunters(ChefStyle.Shepherd);
        var chef = Exercises.Chef;
        var first = Exercises.Mice[0];
        var second = Exercises.Mice[1];
        ulong owner = Plugin.Seat(first);
        var seats = Exercises.Mice.ToDictionary(r => Plugin.Seat(r), r => r == first ? Job.Fighter : Job.None);
        Jobs.Start(seats, new Dictionary<ulong, ChefStyle> { [chef.OwnerClientId] = ChefStyle.Shepherd });
        RoleRuntime.Launch();
        Room.Refresh();
        yield return Delay(.75f);
        var grip = first.GetComponentInChildren<RatPickupInteractable>();
        if (chef.HeldRat == first && grip.CanBeInteractedBy(chef))
            grip.StartInteract(chef);
        Exercises.SwitchSide();
        Room.Refresh();
        yield return Delay(.4f);
        double Now() => chef.NetworkManager.ServerTime.Time;
        bool ready = first.CanControlCharacter() && !chef.HeldRat && !first.IsHeldByChef &&
            Jobs.State(first) is { Job: Job.Fighter, Wait: 0 };
        if (ready)
            RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
        var fighter = Jobs.State(first);
        bool used = ready && fighter.BoostUntil > Now();
        double skill = Now() + fighter.Wait;
        Check("the first rat spends its own fighter cooldown before recruitment", used && skill > Now() + 5);
        Exercises.SwitchSide();
        first.ControllingClientIdVar.Value = Exercises.VesselSeat;
        Room.Refresh();
        if (!used)
            yield break;
        grip.StartInteract(chef);
        yield return Delay(.2f);
        Check("the same fighter is recruited while held", chef.HeldRat == first && HunterShift() &&
            chef.IsControlled && Jobs.State(first) is { Job: Job.Mole, Wait: 0 } && first.IsHeldByChef);
        yield return ReleaseRecruit(first);
        if (_failed != 0)
            yield break;
        yield return Delay(.45f);
        var eyes = EyeMaterial(first);
        bool marked = MoleVision.TryRead(first, out var view) && Shepherd.Report(first, view);
        double report = Now() + Jobs.State(first).Wait;
        Room.HunterG();
        yield return Delay(.2f);
        double jump = ShepherdJump.Until(chef);
        Check("a fresh mole report opens an actual teleport window", marked && jump > Now() && Shepherd.CanJump(chef) &&
            eyes != EyeMaterial(first) && OnlyMoleRed(first));
        Room.HunterY();
        yield return Delay(.2f);
        var start = chef.CharacterController.transform.position;
        Check("holding a new passenger cannot displace the live mole or use its current jump",
            chef.HeldRat == second && !HunterShift() && Shepherd.IsMole(owner) && ShepherdJump.Until(chef) == jump);
        first.KillMeServerRpc();
        yield return Delay(.2f);
        Check("death cancels the live jump and restores the eyes before the chef recruits again", Exercises.MoleDown &&
            EyeMaterial(first) == eyes && Shepherd.CanRecruitHeld(chef) && Now() < jump &&
            ShepherdJump.Until(chef) == 0 && Jobs.State(chef).BoostUntil == 0);
        bool swapped = chef.HeldRat == second && HunterShift();
        // 单机陪练没有自己的幽灵。按重练的方式恢复原身体，只核对复活后的职业和任务界面。
        first.Health = 1;
        first.RatStateVar.Value = RatController.RatState.Normal;
        Room.Refresh();
        var restored = Jobs.State(first);
        Room.Trace($"Mole replacement fighter={skill:F3}->{Now() + restored.Wait:F3} " +
            $"report={report:F3}->{Now() + Jobs.State(second).Wait:F3} oldJump={jump:F3} now={Now():F3}");
        Check("the former fighter regains its original role and remaining personal cooldown", swapped &&
            !Shepherd.IsMole(owner) && restored.Job == Job.Fighter && restored.Wait > 0 &&
            System.Math.Abs(skill - Now() - restored.Wait) < .01 && !first.IsStunnedOrDead());
        Check("replacement transfers only the report timer without reopening the old jump", swapped &&
            chef.HeldRat == second && second.IsHeldByChef && Jobs.State(second).Job == Job.Mole &&
            System.Math.Abs(report - Now() - Jobs.State(second).Wait) < .01 && Now() < jump &&
            Near(start, chef.CharacterController.transform.position) && ShepherdJump.Until(chef) == 0 &&
            Jobs.State(chef).BoostUntil == 0 && !Shepherd.CanJump(chef));
        yield return ReleaseRecruit(second);
        Room.HunterG();
        Check("the chef cannot use the previous mole's landing after switching", chef.IsControlled &&
            !HunterShift() && !Room.TryChefSkill() && Near(start, chef.CharacterController.transform.position));
        if (_failed == 0)
            yield return CheckMoleTasks(second, first);
    }

    private static IEnumerator CheckMoleHunger(RatController mole, RatController other)
    {
        // 原版测试模式把所有鼠的自然扣减设为零。仅在已验证的单人副本中短暂恢复原生饥饿。
        var game = GameManager.instance;
        if (!Round.Active || !Room.HasArg("-ratlab-verify") || !game.InTestModeVar.Value)
        {
            Check("local isolation required for the hunger comparison", false);
            yield break;
        }
        float start = Time.time;
        float baseline = other.HungerAmountVar.Value;
        float before = mole.HungerAmountVar.Value;
        try
        {
            TestingHunger = true;
            game.InTestModeVar.Value = false;
            yield return Delay(.95f);
            Check("the live practice mole stays connected during the native hunger check",
                !Shepherd.CanRecruit && Jobs.State(Exercises.Chef).Cue != Cue.MoleDown);
            float loss = baseline - other.HungerAmountVar.Value;
            float expected = (Time.time - start) / game.HungerTimeVar.Value;
            float moleLoss = before - mole.HungerAmountVar.Value;
            Room.Trace($"Mole hunger in normal play expected={expected:F6} control={loss:F6} recruit={moleLoss:F6}");
            Check("ordinary mouse loses hunger at the native rate", Round.Active && loss > 0 &&
                Mathf.Abs(loss - expected) < expected * .15f);
            Check("the mole loses hunger at the same native rate", moleLoss > 0 &&
                Mathf.Abs(moleLoss - loss) <= Time.deltaTime / game.HungerTimeVar.Value + .0001f);
        }
        finally
        {
            if (game && game.IsSpawned)
                game.InTestModeVar.Value = true;
            TestingHunger = false;
        }
    }

    private static Vector3 ReportPoint(Cast mark) => new(mark.X, mark.Y, mark.Z);

    // 第一个安全落点即停止。FirstOrDefault 的谓词可能被继续调用，覆盖已算好的坐标。
    private static (Cast Mark, Vector3 Point) ShepherdDestination(ChefController chef)
    {
        var origin = chef.CharacterController.transform.position;
        var ordered = Session.LastReport.OrderBy(mark => (ReportPoint(mark) - origin).sqrMagnitude).ThenBy(mark => mark.Actor);
        foreach (var mark in ordered)
            if (ShepherdLanding.Try(chef, ReportPoint(mark), out var landing))
                return (mark, landing);
        return default;
    }

    // 持枪进窗口和开窗后捡物各跑一遍。借餐厅原物，不用试射室的临时装弹和持枪保护。
    private static IEnumerator CheckShepherdCarry(bool gun)
    {
        string scene = gun ? "shepherd-gun" : "shepherd-cheese";
        Room.StartHunters(ChefStyle.Shepherd);
        var chef = Exercises.Chef;
        var mole = Exercises.Mice[0];
        var cook = chef.CharacterController.transform;
        double Now() => chef.NetworkManager.ServerTime.Time;
        yield return Delay(.7f);
        Check($"{scene} starts with a legal recruitment", chef.HeldRat == mole && HunterShift() &&
            Shepherd.Recruit == mole && !Shepherd.CanJump(chef));
        if (_failed != 0)
            yield break;
        yield return ReleaseRecruit(mole);
        if (_failed != 0)
            yield break;
        yield return Delay(.45f);
        var item = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.isActiveAndEnabled && p.IsOwner && p.HoldableByChef && !p.HeldBy &&
                p.LastHeldBy is null && p.TryGetComponent<Rigidbody>(out _) &&
                p.TryGetComponent<Unity.Netcode.Components.NetworkTransform>(out var sync) && sync.CanCommitToTransform &&
                (gun ? p.TryGetComponent<GunInteractable>(out var weapon) && weapon.IsSpawned : p.ItemId == "cheese"))
            .OrderBy(p => p.HoldRadius).FirstOrDefault();
        Check($"{scene} has an unused original item and a ready mole", item && mole.IsControlled &&
            mole.HungerAmountVar.Value == 1f && Session.LastReport.Count == 0 && Jobs.State(mole).Wait == 0);
        if (_failed != 0)
            yield break;
        var home = new Pose(item.transform.position, item.transform.rotation);
        ulong id = item.NetworkObjectId;
        var originalGun = item.GetComponent<GunInteractable>();
        int rounds = gun ? originalGun.BulletCountVar.Value : 0;
        bool SameItem() => item && item.IsSpawned && item.NetworkObjectId == id &&
            (!gun || originalGun && originalGun.IsSpawned && originalGun.BulletCountVar.Value == rounds);
        bool Carried() => SameItem() && !chef.HeldRat && PropPickup.Held(chef, item);
        Vector3 GripOffset() => item.holdOffset -
            (item.HoldPosition ? item.transform.TransformVector(item.HoldPosition.localPosition) : Vector3.zero);
        bool AtHand() => Carried() &&
            Vector3.Distance(item.transform.position, chef.GetItemPosition() + GripOffset()) < .08f;
        try
        {
            if (gun)
            {
                Room.HunterG();
                if (item.CanBeInteractedBy(chef))
                    item.StartInteract(chef);
                yield return Delay(.25f);
                Check($"{scene} cannot jump before the report", chef.IsControlled && AtHand() &&
                    !HunterShift() && !Room.TryChefSkill() && !Shepherd.CanJump(chef));
                if (_failed != 0)
                    yield break;
                Room.HunterG();
                yield return Delay(.25f);
            }
            yield return HubKey(Key.F);
            double until = ShepherdJump.Until(chef);
            double readyAt = Now() + Jobs.State(mole).Wait;
            Check($"{scene} one F pays once and opens the original report window", chef.IsControlled && !mole.IsControlled &&
                mole.HungerAmountVar.Value == .5f &&
                Session.LastReport.Count == 2 && until > Now() && readyAt > until && (gun ? Carried() : !chef.IsHoldingItem));
            if (_failed != 0)
                yield break;
            if (!gun && item.CanBeInteractedBy(chef))
                item.StartInteract(chef);
            yield return Delay(.25f);
            var (mark, landing) = ShepherdDestination(chef);
            Check($"{scene} the same window offers Shift with the item in hand", AtHand() && Shepherd.CanJump(chef) &&
                ShepherdJump.Until(chef) == until && mark.Kind == EffectKind.Echo &&
                ShepherdPrompt());
            if (_failed != 0)
                yield break;
            var start = cook.position;
            var mouse = mole.CharacterController.transform.position;
            // HardSetPosition 以转身前的握点偏移定位，随后才写入新朝向。先查同帧，再等原版更新。
            var offset = GripOffset();
            bool jumped = HunterShift();
            float error = Vector3.Distance(item.transform.position, chef.GetItemPosition() + offset);
            var look = Vector3.ProjectOnPlane(ReportPoint(mark) - landing, Vector3.up);
            Room.Trace($"{scene} Shift={jumped} origin={start:F3} expected={landing:F3} actual={cook.position:F3} handError={error:F4}");
            Check($"{scene} Shift lands facing the nearest safe ping with the same item immediately", jumped &&
                Vector3.Distance(cook.position, start) > .45f && Vector3.Distance(cook.position, landing) < .05f &&
                Vector3.Angle(cook.forward, look) < 1f && Carried() && error < .04f);
            yield return Delay(.2f);
            Check($"{scene} item follows after physics, mole stays put and the window is spent once",
                AtHand() && Near(mouse, mole.CharacterController.transform.position) && Shepherd.Recruit == mole &&
                mole.HungerAmountVar.Value == .5f &&
                Jobs.State(mole).Job == Job.Mole && System.Math.Abs(readyAt - Now() - Jobs.State(mole).Wait) < .01 &&
                ShepherdJump.Until(chef) == 0 && Jobs.State(chef).BoostUntil == 0 && !HunterShift() && !Room.TryChefSkill());
            Snapshot(scene);
            Room.HunterT();
            yield return Delay(.3f);
            Check($"{scene} restaging returns the chef with the same item and no new teleport",
                AtHand() && Vector3.Distance(cook.position, start) < .06f && !Shepherd.CanJump(chef));
        }
        finally
        {
            if (item && item.IsSpawned && PropPickup.Held(chef, item))
                item.Drop(chef);
            if (item && item.IsSpawned && !item.HeldBy && (!item.LastHeldBy || item.LastHeldBy == chef))
            {
                item.LastHeldBy = null;
                Restaurant.MoveUnused(item, home);
            }
        }
        Check($"{scene} the original item returns home without changing its owner or ammo", SameItem() &&
            !item.HeldBy && item.IsOwner && !chef.IsHoldingItem && Near(item.GetComponent<Rigidbody>().position, home.position));
    }

    private static IEnumerator CheckMoleReport(RatController mole, ChefController chef, GameScreen screen)
    {
        var mice = Exercises.Mice;
        var left = mice[1];
        var right = mice[2];
        var behind = mice[3];
        bool read = MoleVision.TryRead(mole, out var view);
        bool created = MoleVision.TryCreate(mole, view, out var sight);
        var cam = GameCamera.instance.Cam;
        Vector3 View(RatController rat) => cam.WorldToViewportPoint(rat.CharacterController.bounds.center);
        Room.Trace($"Mole eye={cam.transform.position:F3} heading={cam.transform.forward:F3} fov={view.Fov:F2} viewport={View(left):F3}/{View(right):F3}/{View(behind):F3}");
        Check("two visible mice in the real camera and one behind the observer", read && created &&
            view.Actor == mole.NetworkObjectId && VisibleRat(left) && VisibleRat(right) && View(behind).z < 0 &&
            sight.Seen(left) && sight.Seen(right) && !sight.Seen(behind));
        if (!read || !created)
            yield break;
        var wrong = view;
        wrong.Actor = left.NetworkObjectId;
        Check("another body or another sender cannot spend the report", !Shepherd.Report(mole, wrong) &&
            !Shepherd.Report(left, wrong) && Jobs.State(mole).Wait == 0 && Session.LastReport.Count == 0);

        // 同一个屏内目标，插入真实不透明碰撞面再撤走。检查原版可见点的遮挡和恢复。
        var wall = new GameObject("Practice sight blocker");
        try
        {
            var eye = mole.FirstPersonCameraPosition.position;
            var target = right.CharacterController.bounds.center;
            wall.transform.SetPositionAndRotation(Vector3.Lerp(eye, target, .68f), Quaternion.LookRotation(target - eye));
            wall.AddComponent<BoxCollider>().size = new Vector3(.48f, .55f, .04f);
            Physics.SyncTransforms();
            Check("on-screen mouse behind a solid collider is not reportable",
                Physics.Linecast(eye, target, out var hit, right.VisibilityCheckMask, QueryTriggerInteraction.Ignore) &&
                hit.collider.gameObject == wall && !sight.Seen(right) && sight.Seen(left));
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }
        Check("revealing the same mouse restores sight", sight.Seen(right));
        // 手册「牧羊人和内鬼」的报点门槛。先少一点，再刚好够用。
        var eyes = EyeMaterial(mole);
        mole.HungerAmountVar.Value = .4999f;
        yield return Delay(.2f);
        Check("below 50% only the mole gets a hunger prompt and nothing is spent",
            HunterLabel(MoleRole.Text["mole.hungry"]) && HubLabel("Goal") == MoleRole.Text["mole.hungry"] &&
            !Shepherd.Report(mole, view) && mole.HungerAmountVar.Value == .4999f && Jobs.State(mole).Wait == 0 &&
            Session.LastReport.Count == 0 && !Shepherd.CanJump(chef));
        yield return null;
        Check("refusing a ping leaves the original eye material alone", eyes && EyeMaterial(mole) == eyes);
        // 红眼通知缺失截止时间时，只丢掉这条。下一次真实按键和红眼仍应生效。
        var reporter = Plugin.Seat(mole);
        RoleRuntime.View.Signal(RoleRuntime.Of(Job.Mole).Key, reporter, MoleEyes.Report, System.Array.Empty<byte>(), reporter);
        Check("a truncated eye signal leaves the mole view usable",
            EyeMaterial(mole) == eyes && RoleRuntime.View.BlockedBy == "mole.hungry");
        mole.HungerAmountVar.Value = .5f;
        // 先让内鬼拿上真奶酪。传送后继续用同一块测试进食和报点冷却。
        Room.HunterY();
        var cheese = mole.HeldObject;
        Check("the mole carries a meal into the report", cheese && cheese.HeldBy == mole);
        var targets = new[] { left, right };
        var points = targets.ToDictionary(r => r.NetworkObjectId, r => r.CharacterController.transform.position);
        int alerts = SignalAlerts.Count;
        double cast = chef.NetworkManager.ServerTime.Time;
        DrillInput.PressTaunt = true;
        yield return null;
        DrillInput.PressTaunt = false;
        yield return Delay(.25f);
        var reports = Session.LastReport;
        string Id(RatController rat) => $"ratlab-echo-{rat.NetworkObjectId}";
        Room.Trace($"Mole report owner={Plugin.Seat(mole)} actors={string.Join(",", reports.Select(c => c.Actor))} expected={left.NetworkObjectId},{right.NetworkObjectId} chef={chef.IsControlled} wait={Jobs.State(mole).Wait:F2}");
        Check("F queues one chef Echo per visible rat with one expiry", reports.Count == 2 &&
            reports[0].Actor != reports[1].Actor && reports[0].Start == reports[1].Start &&
            ShepherdJump.MarkerSeconds == 3f && System.Math.Abs(reports[0].Start - cast - 3) < .2 &&
            reports.All(marker => marker.Kind == EffectKind.Echo && points.TryGetValue(marker.Actor, out var point) &&
                Vector3.Distance(point, new Vector3(marker.X, marker.Y, marker.Z)) < .05f));
        bool Marked(RatController rat)
        {
            var pin = screen.GetAlertWithId(Id(rat));
            return SignalPin(pin) && pin.transform.localScale.x > .1f &&
                Vector3.Distance(pin.WorldPos, points[rat.NetworkObjectId]) < .05f;
        }
        string jumpPrompt = NativeHud.Text.Format("shepherd.callout-ready", PracticeHud.SprintKey);
        Room.Trace($"Shepherd during report: markers={Marked(left)}/{Marked(right)} " +
            $"jump={Shepherd.CanJump(chef)} callout={CalloutLabel(jumpPrompt)} until={Jobs.State(chef).BoostUntil:F2}");
        Check("one F at 50% pays for both marks and immediately offers the chef a teleport",
            chef.IsControlled && mole.HungerAmountVar.Value == 0 && Shepherd.CanJump(chef) && ShepherdPrompt());
        Check("a successful report turns only the reporting mole's eyes red", eyes != EyeMaterial(mole) && OnlyMoleRed(mole));
        Check("chef receives two silent marks without a self or rear marker", chef.IsControlled &&
            Marked(left) && Marked(right) && SignalAlerts.Count == alerts &&
            !screen.GetAlertWithId(Id(mole)) && !screen.GetAlertWithId(Id(behind)));
        screen.UpdateRatStats();
        Check("chef report excludes the mole without removing the physical body",
            GameManager.instance.RatCage.GetRatReport().FreeCount == 4 && screen.LatestRatReport.FreeCount == 3);
        // 标记与冷却都从原版服务器时钟算起。按标记到期时刻反推报点时刻，不能假定等待期间只过了一个短帧。
        var state = Jobs.State(mole);
        double now = mole.NetworkManager.ServerTime.Time;
        double reportedAt = reports.Count == 2 ? reports[0].Start - ShepherdJump.MarkerSeconds : double.NaN;
        double expected = reportedAt + ShepherdRole.ReportSeconds;
        double actual = now + state.Wait;
        bool repeated = Shepherd.Report(mole, view);
        Room.Trace($"Mole report clock start={reportedAt:F4} now={now:F4} expected={expected:F4} " +
            $"actual={actual:F4} chefWait={Jobs.State(chef).Wait:F4} repeated={repeated}");
        Check("report cooldown belongs to the mole only", state.Cooldown == ShepherdRole.ReportSeconds && state.Wait > 0 &&
            System.Math.Abs(actual - expected) < .01 && Jobs.State(chef).Wait == 0 &&
            !repeated && reports.Count == 2 && Jobs.State(mole).Wait == state.Wait);
        if (!chef.IsControlled)
            yield break;
        // 两只陪练都离开报点。沿原方向走几个物理步，像循迹课一样扣除上一帧惯性和原版摩擦。
        var pins = targets.Select(r => screen.GetAlertWithId(Id(r))).ToArray();
        var initialAlpha = pins.Select(MarkAlpha).ToArray();
        var cook = chef.CharacterController.transform;
        var start = cook.position;
        foreach (var rat in targets)
            rat.TeleportTo(points[rat.NetworkObjectId] + Vector3.right * .7f, rat.CharacterController.transform.rotation);
        float normal = chef.Acceleration * Time.fixedDeltaTime, peak = 0;
        var step = new WaitForFixedUpdate();
        DrillInput.Move = Vector2.up;
        for (int i = 0; i < 6; i++)
        {
            var before = chef.Velocity;
            yield return step;
            var thrust = chef.Velocity / chef.Drag - before;
            peak = Mathf.Max(peak, Vector3.Dot(thrust, cook.forward) / normal);
        }
        DrillInput.Move = Vector2.zero;
        // 几个物理步可能挤在同一帧，等一次画布刷新再比较各自的透明度。
        yield return null;
        Check("the same two marks stay at the reported positions after both mice move",
            SignalAlerts.Count == alerts && targets.Select((rat, i) => pins[i] == screen.GetAlertWithId(Id(rat)) && Marked(rat) &&
                Vector3.Distance(rat.CharacterController.transform.position, pins[i].WorldPos) > .4f).All(ok => ok));
        CheckFadingPair("Shepherd", pins, initialAlpha);
        Check($"walking toward both reports applies one 25% boost (peak {peak:F3})",
            Vector3.Dot(cook.position - start, cook.forward) > .01f && Mathf.Abs(peak - 1.25f) < .025f);
        Snapshot("shepherd-report");
        var origin = cook.position;
        var molePosition = mole.CharacterController.transform.position;
        var (firstSafe, destination) = ShepherdDestination(chef);
        var candidates = string.Join(" / ", reports.Select(mark =>
            $"{mark.Actor}@{ReportPoint(mark):F3} d2={(ReportPoint(mark) - origin).sqrMagnitude:F6}"));
        Room.Trace($"Shepherd before Shift frame={Time.frameCount} origin={origin:F3} grounded={chef.CharacterController.isGrounded} " +
            $"marks={candidates} chosen={firstSafe.Kind}/{firstSafe.Actor} expected={destination:F3}");
        double until = ShepherdJump.Until(chef);
        bool jumped = HunterShift();
        var actualPoint = cook.position;
        float moved = Vector3.Distance(actualPoint, origin);
        float error = Vector3.Distance(actualPoint, destination);
        Room.Trace($"Shepherd after Shift frame={Time.frameCount} jumped={jumped} " +
            $"actual={actualPoint:F3} moved={moved:F4} error={error:F4} held={chef.IsHoldingItem} until={Jobs.State(chef).BoostUntil:F4}");
        Check("Shift moves only the chef near the closest safe reported position",
            firstSafe.Kind == EffectKind.Echo && jumped && moved > .45f && error < .05f && !chef.IsHoldingItem);
        Check("Shift still works with no hunger left after reporting", jumped && mole.HungerAmountVar.Value == 0);
        Check("the mole keeps both position and held cheese",
            Vector3.Distance(molePosition, mole.CharacterController.transform.position) < .01f &&
            cheese && cheese.HeldBy == mole && mole.HeldObject == cheese);
        Check("the successful report allows only one teleport and preserves the mole's cooldown",
            !Shepherd.CanJump(chef) && !Room.TryChefSkill() && Jobs.State(chef).BoostUntil == 0 &&
            System.Math.Abs(Jobs.State(mole).Wait + mole.NetworkManager.ServerTime.Time - expected) < .01);
        foreach (var rat in targets)
            rat.TeleportTo(points[rat.NetworkObjectId], rat.CharacterController.transform.rotation);
        Room.HunterG();
        yield return Delay(.2f);
        Check("switching back to the mole cannot reveal the chef markers", mole.IsControlled &&
            HunterLabel("内鬼") && !screen.GetAlertWithId(Id(left)) && !screen.GetAlertWithId(Id(right)));
        yield return CheckEyesAfterJump(mole, eyes, until);
    }
}
