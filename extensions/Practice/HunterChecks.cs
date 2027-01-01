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
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var previous = Session.Style;
        DrillInput.Move = Vector2.zero;
        try
        {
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
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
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
        yield return HubKey(Key.E);
        Check("one E releases the same mole and hands over control only after both grip references clear",
            !chef.HeldRat && !rat.IsHeldByChef && !rat.IsInCage() && !chef.IsControlled &&
            rat.IsControlled && Exercises.Mole == rat && Shepherd.Recruit == rat &&
            GameManager.instance.GetControlledPlayerController() == rat);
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
            state.Wait == 0 && state.Cooldown == Tuning.Current.ChefCd && Jobs.State(chef).MoleOwnerPlusOne == owner + 1 &&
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
        // 保留前内鬼嘴里的另一份实物，换人时既不能被抢走，也不能给新内鬼减冷却。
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
        if (chef.HeldRat == second && grip.CanBeInteractedBy(chef))
            grip.StartInteract(chef);
        Check("chef can release the refused passenger", !chef.IsHoldingItem && !second.IsHeldByChef);
        if (chef.IsHoldingItem)
            yield break;

        Room.HunterY();
        yield return Delay(.3f);
        Check("live replacement is offered only while holding a new rat", chef.HeldRat == second &&
            Shepherd.CanRecruitHeld(chef) && HunterLabel(ShepherdRole.Text["shepherd.replace-mole"]));
        var before = mole.CharacterController.transform.position;
        float hunger = mole.HungerAmountVar.Value;
        float nextHunger = second.HungerAmountVar.Value;
        bool replaced = HunterShift();
        Check("Shift exchanges the live mole without moving or feeding the old one or dropping the new one",
            replaced && Shepherd.Recruit == second && Shepherd.IsMole(next) && !Shepherd.IsMole(owner) &&
            chef.HeldRat == second && second.IsHeldByChef && !second.IsControlled && chef.IsControlled && !mole.IsControlled &&
            Jobs.State(second).Job == Job.Mole && Jobs.State(mole).Job == Job.None && !mole.IsStunnedOrDead() &&
            Near(mole.CharacterController.transform.position, before) && mole.HungerAmountVar.Value == hunger &&
            second.HungerAmountVar.Value == nextHunger &&
            mole.HeldObject == carried && carried.HeldBy == mole && Jobs.State(chef).MoleOwnerPlusOne == next + 1 &&
            Jobs.State(chef).Cue != Cue.MoleDown && Round.Id == round && CaughtScore() == caught);
        if (!replaced || _failed != 0)
            yield break;
        yield return ReleaseRecruit(second);
        yield return Delay(.3f);
        var inherited = Jobs.State(second);
        Room.Trace($"Mole replacement {owner}->{next} deadline={deadline:F4}->{Deadline(second):F4} wait={inherited.Wait:F3}");
        Check("live replacement inherits the report deadline and cannot immediately report", inherited.Wait > 0 &&
            inherited.Cooldown == state.Cooldown && System.Math.Abs(Deadline(second) - deadline) < .01 &&
            MoleVision.TryRead(second, out var eye) && !Shepherd.Report(second, eye) && Jobs.State(chef).Wait == 0 &&
            HunterLabel("内鬼"));
        Room.HunterG();
        bool watchingChef = chef.IsControlled && !second.IsControlled;
        Room.HunterG();
        yield return Delay(.25f);
        Check("G follows only the new mole without changing either seat", watchingChef &&
            game.GetControlledPlayerController() == second && second.CanControlCharacter() && !mole.IsControlled &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r) && System.Math.Abs(Deadline(second) - deadline) < .01);
        // 第二只鼠仍满腹。吃掉完整一份与第一只饥饿鼠有相同的冷却折扣。
        second.ChangeHungerAmountServerRpc(1f);
        Check("the replacement starts this meal at full hunger", second.HungerAmountVar.Value == 1f);
        yield return CheckMoleFood();
        Check("the first mouse still holds its own cheese after the second finishes eating",
            carried && carried.IsSpawned && carried.HeldBy == mole && mole.HeldObject == carried);
        if (_failed != 0)
            yield break;
        carried.Drop(mole);
        Room.HunterG();
        yield return Delay(.25f);

        // 练习中的无人陪练走原版死亡 RPC，仍由上一个拥有者保留席位直到下一次 Shift。
        Check("the live mole has an outstanding report before death", Jobs.State(second).Wait > 0);
        second.KillMeServerRpc();
        yield return Delay(.35f);
        bool pending = Exercises.MoleDown && Exercises.Mole == second && Shepherd.CanRecruit && Shepherd.IsMole(next) &&
            !Shepherd.IsMole(owner) && chef.IsControlled && !chef.IsHoldingItem &&
            second.ControllingClientIdVar.Value == Exercises.VesselSeat && Round.ControlledPlayer(next) == second &&
            Jobs.State(chef).Cue == Cue.MoleDown && Jobs.State(second) is { Job: Job.Mole, Wait: 0 } &&
            HunterLabel(ShepherdRole.Text["shepherd.vacant"]) && HubLabel("Goal") == NativeHud.Text["shepherd.down"] &&
            HubLabel("Action") == PracticeHud.Copy["mole.dead"];
        Check("native death clears the report timer and notifies the chef without transferring the seat", pending);
        Snapshot("shepherd-death");
        if (!pending)
            yield break;
        Room.HunterY();
        yield return Delay(.3f);
        Exercises.ControlMole(true);
        bool stayed = game.GetControlledPlayerController() == chef && !second.IsControlled;
        Room.HunterG();
        Room.HunterT();
        Check("neither direct control nor G or T follows the dead mole", stayed && chef.IsControlled &&
            game.GetControlledPlayerController() == chef && !second.IsControlled && chef.HeldRat == mole &&
            Round.Id == round && Exercises.MoleDown && HunterLabel(ShepherdRole.Text["shepherd.recruit"]));

        // Recheck eligibility at Shift time, even after Y prepared a valid passenger.
        foreach (var other in mice.Skip(2))
            other.StunClientRpc(1f);
        Check("replacement still needs another free enemy at Shift", !HunterShift() &&
            chef.HeldRat == mole && Shepherd.IsMole(next) && !Shepherd.IsMole(owner) && Jobs.State(second).Wait == 0);
        yield return Delay(1.3f);
        bool fresh = HunterShift();
        Check("Shift fills the vacancy with a ready report while the new mole is held", fresh && Shepherd.Recruit == mole &&
            Shepherd.IsMole(owner) && !Shepherd.IsMole(next) && !Shepherd.CanRecruit && chef.HeldRat == mole &&
            mole.IsHeldByChef && !mole.IsControlled && chef.IsControlled && !second.IsControlled &&
            second.RatStateVar.Value == RatController.RatState.Dead && Jobs.State(second).Job == Job.None &&
            Jobs.State(mole) is { Job: Job.Mole, Wait: 0 } && Jobs.State(chef).MoleOwnerPlusOne == owner + 1 &&
            Jobs.State(chef).Cue != Cue.MoleDown && Round.Id == round && CaughtScore() == caught);
        if (!fresh)
            yield break;
        yield return ReleaseRecruit(mole);
        yield return Delay(1.45f);
        Check("no practice ghost steals control and the new report can actually be used",
            game.GetControlledPlayerController() == mole && mole.CanControlCharacter() && !second.IsControlled &&
            !game.AllPlayerControllers.Any(p => p is GhostController && p.IsSpawned) &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r) && MoleVision.TryRead(mole, out var freshEye) &&
            Shepherd.Report(mole, freshEye) && Jobs.State(mole).Wait > 0);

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
        yield return CheckMoleRole();
        if (_failed == 0)
            yield return CheckShepherdCarry(gun: true);
        if (_failed == 0)
            yield return CheckShepherdCarry(gun: false);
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
        bool marked = MoleVision.TryRead(first, out var view) && Shepherd.Report(first, view);
        double report = Now() + Jobs.State(first).Wait;
        Room.HunterG();
        yield return Delay(.2f);
        double jump = ShepherdJump.Until(chef);
        Check("a fresh mole report opens an actual teleport window", marked && jump > Now() && Shepherd.CanJump(chef));
        Room.HunterY();
        yield return Delay(.2f);
        var start = chef.CharacterController.transform.position;
        bool swapped = chef.HeldRat == second && HunterShift();
        var restored = Jobs.State(first);
        Room.Trace($"Live mole swap fighter={skill:F3}->{Now() + restored.Wait:F3} " +
            $"report={report:F3}->{Now() + Jobs.State(second).Wait:F3} oldJump={jump:F3} now={Now():F3}");
        Check("the former fighter regains its original role and remaining personal cooldown", swapped &&
            !Shepherd.IsMole(owner) && restored.Job == Job.Fighter && restored.Wait > 0 &&
            System.Math.Abs(skill - Now() - restored.Wait) < .01 && !first.IsStunnedOrDead());
        Check("recruitment takes priority over the old jump and transfers only the report timer", swapped &&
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
            Check($"{scene} one F opens the original report window", chef.IsControlled && !mole.IsControlled &&
                Session.LastReport.Count == 2 && until > Now() && readyAt > until && (gun ? Carried() : !chef.IsHoldingItem));
            if (_failed != 0)
                yield break;
            if (!gun && item.CanBeInteractedBy(chef))
                item.StartInteract(chef);
            yield return Delay(.25f);
            var (mark, landing) = ShepherdDestination(chef);
            Check($"{scene} the same window offers Shift with the item in hand", AtHand() && Shepherd.CanJump(chef) &&
                ShepherdJump.Until(chef) == until && mark.Kind == EffectKind.Echo &&
                CalloutLabel(NativeHud.Text.Format("shepherd.callout-ready", PracticeHud.SprintKey)) &&
                HubLabel("Goal") == PracticeHud.Copy.Prompt("mole.jump", PracticeHud.SprintKey));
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
                mole.HungerAmountVar.Value == .25f &&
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
        Check("chef sees the teleport prompt during a successful report", chef.IsControlled &&
            Shepherd.CanJump(chef) && HunterLabel(NativeHud.StyleName(ChefStyle.Shepherd)) && CalloutLabel(jumpPrompt));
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
        double expected = reportedAt + Tuning.Current.ChefCd;
        double actual = now + state.Wait;
        bool repeated = Shepherd.Report(mole, view);
        Room.Trace($"Mole report clock start={reportedAt:F4} now={now:F4} expected={expected:F4} " +
            $"actual={actual:F4} chefWait={Jobs.State(chef).Wait:F4} repeated={repeated}");
        Check("report cooldown belongs to the mole only", state.Cooldown == Tuning.Current.ChefCd && state.Wait > 0 &&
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
        // 手册「牧羊人和内鬼」的 75% 门槛。两次按键用同一轮报点，第一次不够，第二次刚好。
        double until = ShepherdJump.Until(chef);
        mole.HungerAmountVar.Value = .7499f;
        Check("just below 75% leaves the original window, position and hunger untouched",
            until > 0 && !HunterShift() && ShepherdJump.Until(chef) == until && Near(cook.position, origin) &&
            mole.HungerAmountVar.Value == .7499f);
        mole.HungerAmountVar.Value = .75f;
        bool jumped = HunterShift();
        var actualPoint = cook.position;
        float moved = Vector3.Distance(actualPoint, origin);
        float error = Vector3.Distance(actualPoint, destination);
        Room.Trace($"Shepherd after Shift frame={Time.frameCount} jumped={jumped} " +
            $"actual={actualPoint:F3} moved={moved:F4} error={error:F4} held={chef.IsHoldingItem} until={Jobs.State(chef).BoostUntil:F4}");
        Check("Shift moves only the chef near the closest safe reported position",
            firstSafe.Kind == EffectKind.Echo && jumped && moved > .45f && error < .05f && !chef.IsHoldingItem);
        Check("landing at the 75% threshold spends exactly the remaining hunger", jumped && mole.HungerAmountVar.Value == 0);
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
    }
}
