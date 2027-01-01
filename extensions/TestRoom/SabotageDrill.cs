using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 每次重练都重开餐厅。这里只布置原版机关，推进和回退仍由实际任务处理。
internal static class SabotageDrill
{
    private static readonly TextTable Copy = new(typeof(SabotageDrill), "sabotage");
    private static readonly GameGoal[] Goals =
    {
        GameGoal.RingBell, GameGoal.HackComputer, GameGoal.OverflowSinkKitchen, GameGoal.EmptyBeerTaps, ServiceTask.Paper
    };

    internal static readonly PracticeEntry Entry = new("sabotage", () => Title, () => Active, () => Room.ChangeMap(Entry));
    internal static bool Active => _station && TestTasks.IsSabotage;
    internal static string Title => Copy["title"];
    internal static string NextLabel => Copy["next"];
    private static int _selection;
    private static GameGoal Goal => Goals[_selection];
    private static Component _station;
    private static Vector3 _ratStart;
    private static bool _pulling;

    internal static string Action
    {
        get
        {
            if (!Active || !_station)
                return Copy["intro"];
            if (_pulling)
                return Copy["pulling"];
            if (_station is OpenFaucetInteractable or BeerTapInteractable)
            {
                var valve = (Interactable)_station;
                bool open = valve is BeerTapInteractable tap ? tap.IsOpenVar.Value :
                    valve.GetComponentInParent<SinkOverflow>().IsOpenVar.Value;
                return open && TaskKick.CanKick(Goal)
                    ? Copy.Prompt("close", InputController.instance.GetActionDisplayString(valve.InteractionKey))
                    : Copy["finished"];
            }
            return CounterKick.CanKick(_station)
                ? Copy.Prompt("hold", HudArt.Binding("Interact_Use"), KickAction.Duration)
                : Copy["finished"];
        }
    }

    internal static string Hint
    {
        get
        {
            string progress = !Active || !_station ? Copy["stations"] : _station switch
            {
                BellInteractable bell => Copy.Format("bell", bell.RingTimesVar.Value, GameDifficultySettings.Current.BellRingAmount),
                Computer pc => Copy.Format("computer", pc.CurrentPuzzleIndexVar.Value, pc.Puzzles.Count),
                OpenFaucetInteractable tap => Copy.Format("sink", tap.GetComponentInParent<SinkOverflow>().FillAmountVar.Value * 100f),
                BeerTapInteractable tap => Copy.Format("beer", tap.GetComponentInParent<BeerTapGoal>().TimeOpenAmount),
                _ => Copy.Format("paper", PaperTask.Status, PaperTaskRules.Pulls)
            };
            return Copy.Format("controls", progress);
        }
    }

    internal static void Next()
    {
        if (Active && Room.ChangeMap(Entry))
            _selection = (_selection + 1) % Goals.Length;
    }

    internal static bool Start()
    {
        if (!Exercises.Chef.IsControlled)
            Exercises.SwitchSide();
        // 只有原版地面能站稳、实际准星能命中的机关才开放。
        for (int i = 0; i < Goals.Length; i++)
        {
            if (Prepare())
                return true;
            if (Goal == ServiceTask.Paper)
                ServiceTask.Reset();
            Room.Trace($"Skipping unavailable sabotage station {Goal}");
            _selection = (_selection + 1) % Goals.Length;
        }
        return false;
    }

    private static bool Prepare()
    {
        var first = Goal == ServiceTask.Paper ? GameGoal.RingBell : Goal;
        var spare = first == GameGoal.RingBell ? GameGoal.HackComputer : GameGoal.RingBell;
        PracticeGoals.Replace((int)first, (int)GameGoal.ChewCables, (int)GameGoal.PushBottle, (int)spare);
        if (Goal == ServiceTask.Paper)
            ServiceTask.DrawPractice(GameManager.instance, GoalPool.Paper);
        if (!ServiceTask.Revealed(Goal))
            return false;
        _station = Goal switch
        {
            GameGoal.RingBell => Object.FindAnyObjectByType<BellInteractable>(),
            GameGoal.HackComputer => Object.FindAnyObjectByType<Computer>(),
            GameGoal.OverflowSinkKitchen => Object.FindObjectsByType<OpenFaucetInteractable>(FindObjectsSortMode.None)
                .FirstOrDefault(tap => tap.GetComponentInParent<SinkOverflow>() is { } sink && sink.GameGoal == Goal),
            GameGoal.EmptyBeerTaps => Object.FindObjectsByType<BeerTapInteractable>(FindObjectsSortMode.None)
                .OrderBy(tap => tap.transform.position.z).FirstOrDefault(),
            _ => PaperTask.Nearest()
        };
        if (!_station || (_station is Unity.Netcode.NetworkBehaviour device && (!device.IsSpawned || !device.isActiveAndEnabled)) ||
            !FaceStation(_station))
            return false;

        var difficulty = GameDifficultySettings.Current;
        switch (_station)
        {
            case BellInteractable bell:
                bell.RingTimesVar.Value = difficulty.BellRingAmount / 2;
                return CounterKick.CanKick(bell);
            case Computer pc:
                Exercises.ResetComputer(pc);
                if (pc.Puzzles.Count < 3)
                    return false;
                int solved = Mathf.Max(2, pc.Puzzles.Count / 2);
                pc.IsBeingHackedVar.Value = true;
                pc.CurrentPuzzleIndexVar.Value = solved;
                pc.PuzzleTextVar.Value = pc.Puzzles[solved].GetText();
                return CounterKick.CanKick(pc);
            case OpenFaucetInteractable faucet:
                var sink = faucet.GetComponentInParent<SinkOverflow>();
                sink.FillAmountVar.Value = .5f;
                sink.IsOpenVar.Value = true;
                return true;
            case BeerTapInteractable tap:
                tap.GetComponentInParent<BeerTapGoal>().TimeOpenAmount = difficulty.BeerTapOpenTime * .5f;
                tap.IsOpenVar.Value = true;
                return true;
            case PaperDispenser rack:
                // 纸架按实际间隔抽两张。准备完再把输入交给厨师，避免鼠身挡住准星。
                _ratStart = Exercises.Mice[0].CharacterController.transform.position;
                Exercises.SwitchSide();
                TestTasks.FaceTarget(rack);
                if (rack.CanBeInteractedBy(Exercises.Mice[0]))
                    rack.CompleteInstantInteraction(Exercises.Mice[0]);
                _pulling = PaperTask.Status == 1;
                if (!_pulling)
                    ReturnToChef();
                return _pulling;
            default:
                return false;
        }
    }

    // 沿用 GoalsPair.KickRound 的落脚搜索，手动破坏用正式射线，阀门还要够到原版交互点。
    private static bool FaceStation(Component station)
    {
        var chef = Exercises.Chef;
        var body = chef.CharacterController;
        var eye = chef.CameraPositionTransform;
        int layers = LayerMask.GetMask("Default", "DontPush");
        var points = station.GetComponentsInChildren<Collider>().Where(c => c.enabled)
            .Select(c => c.bounds.center).Append(station.transform.position).ToArray();
        foreach (float distance in new[] { 1.35f, 1.7f, 1.05f })
            for (int yaw = 0; yaw < 360; yaw += 30)
            {
                var offset = Quaternion.Euler(0, yaw, 0) * Vector3.forward * distance;
                var ground = new Vector3(points[0].x, .2f, points[0].z) + offset;
                if (!Physics.Raycast(ground, Vector3.down, out var floor, .3f, layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .95f || Physics.CheckCapsule(floor.point + Vector3.up * (body.radius + .03f),
                        floor.point + Vector3.up * (body.height - body.radius), body.radius, layers, QueryTriggerInteraction.Ignore))
                    continue;
                var feet = floor.point + Vector3.up * .03f;
                Exercises.FaceChef(feet, points[0]);
                Physics.SyncTransforms();
                foreach (var point in points)
                {
                    eye.rotation = Quaternion.LookRotation(point - eye.position);
                    if (!AimedAt(chef, station))
                        continue;
                    if (point != points[0])
                        Exercises.FaceChef(feet, point);
                    eye.rotation = Quaternion.LookRotation(point - eye.position);
                    Exercises.SnapView();
                    return true;
                }
            }
        return false;
    }

    private static bool AimedAt(ChefController chef, Component station)
    {
        var eye = chef.CameraPositionTransform;
        if (station is not (OpenFaucetInteractable or BeerTapInteractable))
            return CounterKick.Aim(chef) == station &&
                DuelAim.ValidView(chef.CharacterController, eye, eye.position, eye.forward, 1f);
        var point = station.transform.position;
        if (station is OpenFaucetInteractable)
        {
            if (!station.TryGetComponent<Collider>(out var faucet))
                return false;
            point = faucet.bounds.center;
        }
        return ServiceGoals.InReach(chef, point) && Physics.Raycast(eye.position, eye.forward, out var hit, chef.MaxGrabDistance) &&
            hit.collider.GetComponentInParent<Interactable>() == station;
    }

    private static void ReturnToChef()
    {
        Exercises.Mice[0].TeleportTo(_ratStart, Quaternion.identity);
        Exercises.SwitchSide();
        _pulling = false;
    }

    internal static void Draw(bool inGame)
    {
        if (!Active)
            return;
        if (inGame && _pulling && _station is PaperDispenser rack)
        {
            var rat = Exercises.Mice[0];
            if (PaperTask.Status < 2 && rack.CanBeInteractedBy(rat))
            {
                TestTasks.FaceTarget(rack);
                rack.CompleteInstantInteraction(rat);
            }
            if (PaperTask.Status >= 2)
            {
                ReturnToChef();
                Room.Refresh();
            }
        }
        KickPrompt.Draw(inGame && !_pulling ? Exercises.Chef : null);
    }

    internal static void Reset()
    {
        KickPrompt.Reset();
        TaskKick.Reset();
        _station = null;
        _pulling = false;
    }
}
