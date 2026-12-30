using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static bool TestingHunger { get; private set; }

    private static IEnumerator CheckHunters()
    {
        var previous = Session.Style;
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.StartHunters(ChefStyle.Listen);
            foreach (var next in new[] { ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd,
                ChefStyle.Hunter, ChefStyle.Doorman, ChefStyle.Gambler, ChefStyle.Listen })
            {
                Room.StartHunters(TrainingRules.NextStyle(Session.Style));
                yield return Delay(.4f);
                var chef = Exercises.Chef;
                Check($"chef lesson V reaches {next}", Room.Current == Course.Listening && Session.Style == next &&
                    Room.SeparateSeats == (next is ChefStyle.Shepherd or ChefStyle.Hunter or ChefStyle.Gambler) &&
                    chef.IsControlled && Jobs.State(chef).Style == next && (next == ChefStyle.Shepherd
                        ? chef.HeldRat == Exercises.Mice[0] : !chef.IsHoldingItem));
            }
            yield return CheckShepherd();
        }
        finally
        {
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

    private static bool HunterShift() => HunterShift(out _);

    private static bool HunterShift(out bool pressed)
    {
        DrillInput.PressSprint = true;
        pressed = LocalView.ActionPressed();
        DrillInput.PressSprint = false;
        return pressed && Room.TryChefSkill();
    }

    private static bool HunterLabel(string text)
    {
        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        return root && root.GetComponentsInChildren<TextMeshProUGUI>().Any(label => label.isActiveAndEnabled && label.text == text);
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
            !Shepherd.Recruited && HunterLabel("牧羊人") && HunterLabel("策反并放走"));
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
        mole.HungerAmountVar.Value = .48f;
        bool recruited = HunterShift();
        Check("Shift recruits, releases both grip references and restores hunger without cage points", recruited &&
            !chef.HeldRat && !mole.IsHeldByChef && !mole.IsInCage() && CaughtScore() == caught &&
            mole.HungerAmountVar.Value == 1f && Shepherd.IsMole(owner));
        if (!recruited)
            yield break;
        yield return Delay(.75f);
        var state = Jobs.State(mole);
        Check("only the former passenger gets the mole role and personal report clock", mole == Exercises.Mole &&
            game.GetControlledPlayerController() == mole && mole.CanControlCharacter() && !chef.IsControlled &&
            state.Job == Job.Mole && state.Actor == mole.NetworkObjectId && state.MoleOwnerPlusOne == owner + 1 &&
            state.Wait == 0 && state.Cooldown == Tuning.Current.ChefCd && Jobs.State(chef).MoleOwnerPlusOne == owner + 1 &&
            mice.Skip(1).All(r => Jobs.State(r).Job != Job.Mole && !Shepherd.IsMole(Plugin.Seat(r))) &&
            HunterLabel("内鬼鼠") && !Jobs.Use(mole));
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

        if (!chef.IsControlled)
            Room.HunterG();
        yield return Delay(.25f);
        var second = mice[1];
        var grip = second.GetComponentInChildren<RatPickupInteractable>();
        grip.StartInteract(chef);
        Check("second live passenger cannot replace the mole", chef.HeldRat == second && !HunterShift() &&
            !Room.TryChefSkill() && chef.HeldRat == second && Shepherd.IsMole(owner) && !Shepherd.CanRecruit &&
            Jobs.State(second).Job != Job.Mole);
        Room.HunterY();
        Check("chef Y with occupied hands keeps the current mole alive", !Exercises.MoleDown &&
            chef.HeldRat == second && Shepherd.IsMole(owner));
        yield return Delay(.65f);
        if (chef.HeldRat == second && grip.CanBeInteractedBy(chef))
            grip.StartInteract(chef);
        Check("chef can release the refused passenger", !chef.IsHoldingItem && !second.IsHeldByChef);
        if (chef.IsHoldingItem)
            yield break;

        double Deadline(RatController rat) => rat.NetworkManager.ServerTime.Time + Jobs.State(rat).Wait;
        double deadline = Deadline(mole);
        int round = Round.Id;
        ulong next = Plugin.Seat(second);
        Room.HunterY();
        yield return Delay(.3f);
        bool pending = Exercises.MoleDown && Exercises.Mole == mole && Shepherd.CanRecruit && Shepherd.IsMole(owner) &&
            !Shepherd.IsMole(next) && chef.HeldRat == second && second.IsHeldByChef && chef.IsControlled &&
            mole.ControllingClientIdVar.Value == Exercises.VesselSeat && Round.ControlledPlayer(owner) == mole &&
            Jobs.State(chef).Cue == Cue.MoleDown && Jobs.State(mole).Job == Job.Mole &&
            Jobs.State(second).Job == Job.None && System.Math.Abs(Deadline(mole) - deadline) < .01;
        Check("chef Y creates a real vacancy and holds a new rat without transferring the seat", pending);
        if (!pending)
            yield break;
        Exercises.ControlMole(true);
        bool stayed = game.GetControlledPlayerController() == chef && !mole.IsControlled;
        Room.HunterG();
        Room.HunterT();
        Check("neither direct control nor G or T follows the dead mole", stayed && chef.IsControlled &&
            game.GetControlledPlayerController() == chef && !mole.IsControlled && chef.HeldRat == second &&
            Round.Id == round && Exercises.MoleDown && HunterLabel("策反并放走"));

        // Recheck eligibility at Shift time, even after Y prepared a valid passenger.
        foreach (var other in mice.Skip(2))
            other.StunClientRpc(1f);
        Check("replacement still needs another free enemy at Shift", !HunterShift() &&
            chef.HeldRat == second && Shepherd.IsMole(owner) && !Shepherd.IsMole(next) &&
            System.Math.Abs(Deadline(mole) - deadline) < .01);
        yield return Delay(1.3f);
        bool replaced = HunterShift();
        Check("Shift transfers the one mole seat only after a successful release", replaced && Exercises.Mole == second &&
            Shepherd.IsMole(next) && !Shepherd.IsMole(owner) && !Shepherd.CanRecruit && !chef.HeldRat &&
            !second.IsHeldByChef && second.IsControlled && !chef.IsControlled && !mole.IsControlled &&
            mole.RatStateVar.Value == RatController.RatState.Dead && Jobs.State(mole).Job == Job.None &&
            Jobs.State(second).Job == Job.Mole && Jobs.State(chef).MoleOwnerPlusOne == next + 1 &&
            Jobs.State(chef).Cue != Cue.MoleDown && Round.Id == round && CaughtScore() == caught);
        if (!replaced)
            yield break;
        yield return Delay(.3f);
        var inherited = Jobs.State(second);
        Room.Trace($"Mole replacement {owner}->{next} deadline={deadline:F4}->{Deadline(second):F4} wait={inherited.Wait:F3}");
        Check("new mole inherits the old report deadline and cannot immediately report", inherited.Wait > 0 &&
            inherited.Cooldown == state.Cooldown && System.Math.Abs(Deadline(second) - deadline) < .01 &&
            MoleVision.TryRead(second, out var eye) && !Shepherd.Report(second, eye) && Jobs.State(chef).Wait == 0 &&
            HunterLabel("内鬼鼠"));
        Room.HunterG();
        bool watchingChef = chef.IsControlled && !second.IsControlled;
        Room.HunterG();
        yield return Delay(1.45f);
        Check("G follows only the new mole and no practice ghost steals control", watchingChef &&
            game.GetControlledPlayerController() == second && second.CanControlCharacter() && !mole.IsControlled &&
            !game.AllPlayerControllers.Any(p => p is GhostController && p.IsSpawned) &&
            mice.All(r => Round.ControlledPlayer(Plugin.Seat(r)) == r) && System.Math.Abs(Deadline(second) - deadline) < .01);

        Room.Select(Course.Listening);
        yield return Delay(.25f);
        Check("restarting shepherd restores the original four seats and clears replacement state",
            Round.Id != round && !Exercises.Mole && !Shepherd.Recruited && Shepherd.CanRecruit &&
            chef.IsControlled && chef.HeldRat == mole && !Exercises.MoleDown && Jobs.State(chef).Cue != Cue.MoleDown &&
            Session.LastReport.Count == 0 && mice.All(r => !r.IsStunnedOrDead() && Jobs.State(r).Job == Job.None &&
                Jobs.State(r).MoleOwnerPlusOne == 0 && Round.ControlledPlayer(Plugin.Seat(r)) == r));
        Check("a fresh shepherd run starts with a ready report", HunterShift() && Exercises.Mole == mole &&
            Jobs.State(mole).Wait == 0);

        // F 的练习适配器在同帧切回厨师。复练时直接走房主判定，保留内鬼视角检查自己的回显。
        yield return Delay(.75f);
        int alerts = SignalAlerts.Count;
        bool reported = MoleVision.TryRead(mole, out var view) && Shepherd.Report(mole, view);
        yield return Delay(.25f);
        var labels = screen.GetComponentsInChildren<TextMeshProUGUI>();
        Check("the mole sees both silent diamonds with names and no chef markers",
            reported && mole.IsControlled && Session.LastReport.Count == 2 && SignalAlerts.Count == alerts &&
            mice.Skip(1).Take(2).All(rat =>
            {
                var pin = screen.GetAlertWithId($"ratlab-mole-{rat.NetworkObjectId}");
                string name = NativeHud.Text.Format("mole.mark", rat.UserNameVar.Value.ToString());
                return SignalPin(pin) && Vector3.Distance(pin.WorldPos, rat.CharacterController.transform.position) < .05f &&
                    labels.Count(t => t.isActiveAndEnabled && t.text == name) == 1 &&
                    !screen.GetAlertWithId($"ratlab-echo-{rat.NetworkObjectId}");
            }));
        Snapshot("mole-report");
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
        try
        {
            TestingHunger = true;
            game.InTestModeVar.Value = false;
            yield return Delay(.95f);
            float loss = baseline - other.HungerAmountVar.Value;
            float expected = (Time.time - start) / game.HungerTimeVar.Value;
            float moleLoss = 1f - mole.HungerAmountVar.Value;
            Room.Trace($"Mole hunger in normal play expected={expected:F6} control={loss:F6} recruit={moleLoss:F6}");
            Check("ordinary mouse loses hunger at the native rate", Round.Active && loss > 0 &&
                Mathf.Abs(loss - expected) < expected * .15f);
            Check("only the mole stays fed across native hunger ticks", moleLoss < loss / 2 &&
                moleLoss <= Time.deltaTime / game.HungerTimeVar.Value + .0001f);
        }
        finally
        {
            if (game && game.IsSpawned)
                game.InTestModeVar.Value = true;
            TestingHunger = false;
        }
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
        var hud = new TextTable(typeof(NativeHud), "hud");
        string jumpHint = hud.Format("shepherd.target", HudArt.Binding("Sprint"));
        Room.Trace($"Shepherd during report: markers={Marked(left)}/{Marked(right)} " +
            $"jump={Shepherd.CanJump(chef)} hint={HunterLabel(jumpHint)} until={Jobs.State(chef).BoostUntil:F2}");
        Check("chef sees the teleport prompt during a successful report", chef.IsControlled &&
            Shepherd.CanJump(chef) && HunterLabel(NativeHud.StyleName(ChefStyle.Shepherd)) && HunterLabel(jumpHint));
        Check("chef receives two silent diamonds without a self or rear marker", chef.IsControlled &&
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
        Check("the same two markers remain fixed after both reported mice move",
            targets.Select((rat, i) => pins[i] == screen.GetAlertWithId(Id(rat)) && Marked(rat) &&
                Vector3.Distance(rat.CharacterController.transform.position, pins[i].WorldPos) > .4f).All(ok => ok));
        Check($"walking toward both reports applies one 25% boost (peak {peak:F3})",
            Vector3.Dot(cook.position - start, cook.forward) > .01f && Mathf.Abs(peak - 1.25f) < .025f);
        Snapshot("shepherd-report");
        var origin = cook.position;
        var molePosition = mole.CharacterController.transform.position;
        // Unity 的有序 FirstOrDefault 仍会对后续候选执行谓词。找到安全点就退出，避免覆盖已选落点。
        static Vector3 Point(Cast mark) => new(mark.X, mark.Y, mark.Z);
        var ordered = reports.OrderBy(mark => (Point(mark) - origin).sqrMagnitude).ThenBy(mark => mark.Actor);
        Cast firstSafe = default;
        Vector3 destination = default;
        foreach (var mark in ordered)
        {
            if (!ShepherdLanding.Try(chef, Point(mark), out var landing))
                continue;
            firstSafe = mark;
            destination = landing;
            break;
        }
        var candidates = string.Join(" / ", reports.Select(mark =>
            $"{mark.Actor}@{Point(mark):F3} d2={(Point(mark) - origin).sqrMagnitude:F6}"));
        Room.Trace($"Shepherd before Shift frame={Time.frameCount} origin={origin:F3} grounded={chef.CharacterController.isGrounded} " +
            $"marks={candidates} chosen={firstSafe.Kind}/{firstSafe.Actor} expected={destination:F3}");
        bool jumped = HunterShift(out bool pressed);
        var actualPoint = cook.position;
        float moved = Vector3.Distance(actualPoint, origin);
        float error = Vector3.Distance(actualPoint, destination);
        Room.Trace($"Shepherd after Shift frame={Time.frameCount} pressed={pressed} jumped={jumped} " +
            $"actual={actualPoint:F3} moved={moved:F4} error={error:F4} held={chef.IsHoldingItem} until={Jobs.State(chef).BoostUntil:F4}");
        Check("Shift moves only the chef near the closest safe reported position",
            firstSafe.Kind == EffectKind.Echo && jumped && moved > .45f && error < .05f && !chef.IsHoldingItem);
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
            HunterLabel("内鬼鼠") && !screen.GetAlertWithId(Id(left)) && !screen.GetAlertWithId(Id(right)));
    }
}
